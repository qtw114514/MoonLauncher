using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Http
{
    public static class SourceRacer
    {
        public const int DefaultStaggerMilliseconds = 600;
        public const int DefaultSourceTimeoutMilliseconds = 10000;

        public static async Task<T> RaceAsync<T>(
            IList<string> urls,
            Func<string, CancellationToken, Task<T>> fetch,
            CancellationToken cancellationToken,
            int staggerMs = DefaultStaggerMilliseconds,
            int sourceTimeoutMs = DefaultSourceTimeoutMilliseconds)
        {
            if (urls == null || urls.Count == 0)
            {
                throw new ArgumentException("at least one source url is required", "urls");
            }

            if (fetch == null)
            {
                throw new ArgumentNullException("fetch");
            }

            IList<string> ordered = MirrorRules.OrderByHealth(urls);
            if (ordered.Count == 1)
            {
                return await RunSingleAsync(ordered[0], fetch, sourceTimeoutMs, cancellationToken).ConfigureAwait(false);
            }

            var raceCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bool disposeOnExit = true;
            try
            {
                var pending = new List<AttemptEntry<T>>();
                int next = 0;
                Exception lastError = null;
                Task delayTask = null;

                LaunchNext(ordered, ref next, pending, fetch, sourceTimeoutMs, raceCts.Token);

                while (pending.Count > 0 || next < ordered.Count)
                {
                    if (delayTask == null && next < ordered.Count)
                    {
                        delayTask = staggerMs > 0
                            ? Task.Delay(staggerMs, raceCts.Token)
                            : Task.CompletedTask;
                    }

                    var waiting = new List<Task>(pending.Count + (delayTask != null ? 1 : 0));
                    for (int i = 0; i < pending.Count; i++)
                    {
                        waiting.Add(pending[i].Task);
                    }

                    if (delayTask != null)
                    {
                        waiting.Add(delayTask);
                    }

                    Task done = await Task.WhenAny(waiting).ConfigureAwait(false);
                    if (done == delayTask)
                    {
                        delayTask = null;
                        if (next < ordered.Count)
                        {
                            LaunchNext(ordered, ref next, pending, fetch, sourceTimeoutMs, raceCts.Token);
                        }

                        continue;
                    }

                    int index = -1;
                    for (int i = 0; i < pending.Count; i++)
                    {
                        if (pending[i].Task == done)
                        {
                            index = i;
                            break;
                        }
                    }

                    AttemptEntry<T> completed = pending[index];
                    pending.RemoveAt(index);

                    if (done.Status == TaskStatus.RanToCompletion)
                    {
                        T result = completed.Task.Result;
                        MirrorRules.ReportSuccess(completed.Url);
                        raceCts.Cancel();
                        if (pending.Count > 0)
                        {
                            disposeOnExit = false;
                            DisposeWhenSettled(pending, raceCts);
                        }

                        return result;
                    }

                    if (done.Exception != null)
                    {
                        lastError = done.Exception.GetBaseException();
                    }
                    else if (done.IsCanceled && !cancellationToken.IsCancellationRequested)
                    {
                        lastError = new TimeoutException("source timed out: " + completed.Url);
                    }

                    MirrorRules.ReportFailure(completed.Url);

                    if (pending.Count == 0 && next < ordered.Count)
                    {
                        delayTask = null;
                        LaunchNext(ordered, ref next, pending, fetch, sourceTimeoutMs, raceCts.Token);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (lastError != null)
                {
                    throw lastError;
                }

                throw new IOException(L.Http.AllSourcesFailed);
            }
            finally
            {
                if (disposeOnExit)
                {
                    raceCts.Dispose();
                }
            }
        }

        public static Task<string> GetStringAsync(
            IHttpClient http,
            IList<string> urls,
            CancellationToken cancellationToken,
            Func<string, bool> validator = null,
            int staggerMs = DefaultStaggerMilliseconds,
            int sourceTimeoutMs = DefaultSourceTimeoutMilliseconds)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            var netHttp = http as NetHttpClient;
            return RaceAsync(
                urls,
                async (url, ct) =>
                {
                    string text = netHttp != null
                        ? await netHttp.GetStringOnceAsync(url, ct).ConfigureAwait(false)
                        : await http.GetStringAsync(url, ct).ConfigureAwait(false);
                    if (validator != null && !validator(text))
                    {
                        throw new InvalidDataException("source returned invalid response: " + url);
                    }

                    return text;
                },
                cancellationToken,
                staggerMs,
                sourceTimeoutMs);
        }

        public static Task<JNode> GetJsonAsync(
            IHttpClient http,
            IList<string> urls,
            Func<string, Dictionary<string, string>> headersForUrl,
            CancellationToken cancellationToken,
            Func<JNode, bool> validator = null,
            int staggerMs = DefaultStaggerMilliseconds,
            int sourceTimeoutMs = DefaultSourceTimeoutMilliseconds)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            var netHttp = http as NetHttpClient;
            return RaceAsync(
                urls,
                async (url, ct) =>
                {
                    Dictionary<string, string> headers = headersForUrl == null ? null : headersForUrl(url);
                    JNode json;
                    if (netHttp != null)
                    {
                        json = await netHttp.GetJsonOnceAsync(url, headers, ct).ConfigureAwait(false);
                    }
                    else if (headers != null)
                    {
                        json = await http.GetJsonAsync(url, headers, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        json = await http.GetJsonAsync(url, ct).ConfigureAwait(false);
                    }

                    if (validator != null && !validator(json))
                    {
                        throw new InvalidDataException("source returned invalid json: " + url);
                    }

                    return json;
                },
                cancellationToken,
                staggerMs,
                sourceTimeoutMs);
        }

        public static Task<byte[]> GetBytesAsync(
            IHttpClient http,
            IList<string> urls,
            CancellationToken cancellationToken,
            int staggerMs = DefaultStaggerMilliseconds,
            int sourceTimeoutMs = DefaultSourceTimeoutMilliseconds)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            var netHttp = http as NetHttpClient;
            return RaceAsync(
                urls,
                async (url, ct) =>
                {
                    byte[] bytes = netHttp != null
                        ? await netHttp.GetBytesOnceAsync(url, ct).ConfigureAwait(false)
                        : await http.GetBytesAsync(url, ct).ConfigureAwait(false);
                    if (bytes == null || bytes.Length == 0)
                    {
                        throw new InvalidDataException("empty response: " + url);
                    }

                    return bytes;
                },
                cancellationToken,
                staggerMs,
                sourceTimeoutMs);
        }

        private static async Task<T> RunSingleAsync<T>(
            string url,
            Func<string, CancellationToken, Task<T>> fetch,
            int sourceTimeoutMs,
            CancellationToken cancellationToken)
        {
            try
            {
                T value = await ExecuteWithTimeoutAsync(url, fetch, sourceTimeoutMs, cancellationToken).ConfigureAwait(false);
                MirrorRules.ReportSuccess(url);
                return value;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                MirrorRules.ReportFailure(url);
                throw;
            }
        }

        private static void LaunchNext<T>(
            IList<string> urls,
            ref int next,
            List<AttemptEntry<T>> pending,
            Func<string, CancellationToken, Task<T>> fetch,
            int sourceTimeoutMs,
            CancellationToken raceToken)
        {
            string url = urls[next++];
            Task<T> task;
            try
            {
                task = ExecuteWithTimeoutAsync(url, fetch, sourceTimeoutMs, raceToken);
            }
            catch (Exception ex)
            {
                task = Task.FromException<T>(ex);
            }

            task.ContinueWith(ObserveFault, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            pending.Add(new AttemptEntry<T>(url, task));
        }

        private static async Task<T> ExecuteWithTimeoutAsync<T>(
            string url,
            Func<string, CancellationToken, Task<T>> fetch,
            int sourceTimeoutMs,
            CancellationToken parentToken)
        {
            if (sourceTimeoutMs <= 0)
            {
                return await fetch(url, parentToken).ConfigureAwait(false);
            }

            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(parentToken))
            {
                timeoutCts.CancelAfter(sourceTimeoutMs);
                try
                {
                    return await fetch(url, timeoutCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!parentToken.IsCancellationRequested)
                {
                    throw new TimeoutException("source timed out: " + url);
                }
            }
        }

        private static void DisposeWhenSettled<T>(List<AttemptEntry<T>> pending, CancellationTokenSource raceCts)
        {
            var tasks = new Task[pending.Count];
            for (int i = 0; i < pending.Count; i++)
            {
                tasks[i] = pending[i].Task;
            }

            Task.WhenAll(tasks).ContinueWith(
                t =>
                {
                    if (t.IsFaulted)
                    {
                        ObserveFault(t);
                    }

                    raceCts.Dispose();
                },
                TaskContinuationOptions.ExecuteSynchronously);
        }

        private static void ObserveFault(Task task)
        {
            var ignored = task.Exception;
        }

        private sealed class AttemptEntry<T>
        {
            public AttemptEntry(string url, Task<T> task)
            {
                Url = url;
                Task = task;
            }

            public string Url { get; private set; }
            public Task<T> Task { get; private set; }
        }
    }
}
