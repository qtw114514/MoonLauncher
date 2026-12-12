using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Http
{
    public sealed class RacingDownloader
    {
        public const int StaggerMilliseconds = 600;
        public static readonly TimeSpan DefaultStallTimeout = TimeSpan.FromSeconds(10);

        private static readonly Lazy<NetHttpClient> DefaultClient = new Lazy<NetHttpClient>(() => new NetHttpClient());

        public delegate Task<Stream> OpenStreamAsync(string url, CancellationToken cancellationToken);

        private readonly OpenStreamAsync _openStream;
        private readonly Func<int> _speedLimit;

        public RacingDownloader()
            : this(null)
        {
        }

        public RacingDownloader(OpenStreamAsync openStream)
            : this(openStream, null)
        {
        }

        public RacingDownloader(OpenStreamAsync openStream, Func<int> speedLimitBytesPerSecond)
        {
            _openStream = openStream ?? DefaultOpenStream;
            _speedLimit = speedLimitBytesPerSecond;
            StallTimeout = DefaultStallTimeout;
        }

        public TimeSpan StallTimeout { get; set; }

        public async Task DownloadAsync(IList<string> urls, string destinationPath, IProgress<long> progress, CancellationToken cancellationToken)
        {
            if (urls == null || urls.Count == 0)
            {
                throw new ArgumentException("at least one source url is required", "urls");
            }

            var remaining = new List<string>(MirrorRules.OrderByHealth(urls));
            Exception lastError = null;
            while (remaining.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await DownloadOnceAsync(remaining, destinationPath, progress, cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (WinningSourceFailedException ex)
                {
                    lastError = ex.InnerException ?? ex;
                    if (!remaining.Remove(ex.Url) && remaining.Count > 0)
                    {
                        remaining.RemoveAt(0);
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    break;
                }
            }

            if (lastError is IOException)
            {
                throw lastError;
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        public async Task DownloadAsync(IList<string> urls, string destinationPath, string sha1, long size, IProgress<long> progress, CancellationToken cancellationToken)
        {
            if (urls == null || urls.Count == 0)
            {
                throw new ArgumentException("at least one source url is required", "urls");
            }

            var remaining = new List<string>(MirrorRules.OrderByHealth(urls));
            Exception lastError = null;
            while (remaining.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    string used = await DownloadOnceAsync(remaining, destinationPath, progress, cancellationToken).ConfigureAwait(false);
                    if (Matches(destinationPath, sha1, size))
                    {
                        return;
                    }

                    remaining.Remove(used);
                    lastError = new IOException("downloaded file failed size or SHA-1 validation");
                    TryDelete(destinationPath);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (WinningSourceFailedException ex)
                {
                    lastError = ex.InnerException ?? ex;
                    if (!remaining.Remove(ex.Url) && remaining.Count > 0)
                    {
                        remaining.RemoveAt(0);
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    if (remaining.Count == 1)
                    {
                        break;
                    }

                    remaining.RemoveAt(0);
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private async Task<string> DownloadOnceAsync(IList<string> urls, string destinationPath, IProgress<long> progress, CancellationToken cancellationToken)
        {
            if (urls == null || urls.Count == 0)
            {
                throw new ArgumentException("at least one source url is required", "urls");
            }

            if (string.IsNullOrEmpty(destinationPath))
            {
                throw new ArgumentNullException("destinationPath");
            }

            string fullPath = Path.GetFullPath(destinationPath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = fullPath + ".mltmp";
            TryDelete(tempPath);

            using (var raceCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                var pending = new List<KeyValuePair<Task<Stream>, string>>();
                int next = 0;
                Exception lastError = null;
                Task delayTask = null;
                Stream winner = null;
                string winnerUrl = null;

                Launch();

                void Launch()
                {
                    string url = urls[next++];
                    Task<Stream> task;
                    try
                    {
                        task = _openStream(url, raceCts.Token);
                    }
                    catch (Exception ex)
                    {
                        task = Task.FromException<Stream>(ex);
                    }

                    task.ContinueWith(ObserveFault, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                    pending.Add(new KeyValuePair<Task<Stream>, string>(task, url));
                }

                while (winner == null)
                {
                    if (pending.Count == 0 && next >= urls.Count)
                    {
                        break;
                    }

                    if (delayTask == null && next < urls.Count)
                    {
                        delayTask = Task.Delay(StaggerMilliseconds, raceCts.Token);
                    }

                    var waiting = new List<Task>();
                    foreach (var pair in pending)
                    {
                        waiting.Add(pair.Key);
                    }

                    if (delayTask != null)
                    {
                        waiting.Add(delayTask);
                    }

                    Task done = await Task.WhenAny(waiting).ConfigureAwait(false);
                    if (done == delayTask)
                    {
                        delayTask = null;
                        if (next < urls.Count)
                        {
                            Launch();
                        }

                        continue;
                    }

                    int index = pending.FindIndex(pair => pair.Key == done);
                    string completedUrl = pending[index].Value;
                    pending.RemoveAt(index);
                    if (done.Status == TaskStatus.RanToCompletion)
                    {
                        winner = ((Task<Stream>)done).Result;
                        winnerUrl = completedUrl;
                        break;
                    }

                    if (done.Exception != null)
                    {
                        lastError = done.Exception.GetBaseException();
                    }

                    MirrorRules.ReportFailure(completedUrl);

                    if (pending.Count == 0 && next < urls.Count)
                    {
                        delayTask = null;
                        Launch();
                    }
                }

                if (winner == null)
                {
                    raceCts.Cancel();
                    cancellationToken.ThrowIfCancellationRequested();
                    IOException failure = new IOException(L.Http.AllSourcesFailed);
                    if (lastError != null)
                    {
                        failure = new IOException(L.Http.AllSourcesFailed + " (" + lastError.Message + ")", lastError);
                    }

                    throw failure;
                }

                raceCts.Cancel();
                DisposeLosersInBackground(pending);

                try
                {
                    await CopyToFileAsync(winner, tempPath, progress, cancellationToken).ConfigureAwait(false);
                    MoveIntoPlace(tempPath, fullPath);
                    MirrorRules.ReportSuccess(winnerUrl);
                    return winnerUrl;
                }
                catch (OperationCanceledException)
                {
                    TryDelete(tempPath);
                    throw;
                }
                catch (Exception ex)
                {
                    MirrorRules.ReportFailure(winnerUrl);
                    TryDelete(tempPath);
                    throw new WinningSourceFailedException(winnerUrl, ex);
                }
            }
        }

        private static bool Matches(string path, string sha1, long size)
        {
            try
            {
                if (!File.Exists(path) || (size >= 0 && new FileInfo(path).Length != size))
                {
                    return false;
                }

                if (string.IsNullOrEmpty(sha1))
                {
                    return size >= 0;
                }

                using (var algorithm = System.Security.Cryptography.SHA1.Create())
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    string actual = BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", string.Empty);
                    return string.Equals(actual, sha1, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static Task<Stream> DefaultOpenStream(string url, CancellationToken cancellationToken)
        {
            return DefaultClient.Value.OpenStreamAsync(url, cancellationToken);
        }

        private static void DisposeLosersInBackground(List<KeyValuePair<Task<Stream>, string>> pending)
        {
            foreach (var pair in pending)
            {
                pair.Key.ContinueWith(
                    task =>
                    {
                        if (task.Status == TaskStatus.RanToCompletion && task.Result != null)
                        {
                            try
                            {
                                task.Result.Dispose();
                            }
                            catch
                            {
                            }
                        }
                        else if (task.IsFaulted)
                        {
                            ObserveFault(task);
                        }
                    },
                    TaskContinuationOptions.ExecuteSynchronously);
            }
        }

        private async Task CopyToFileAsync(Stream source, string tempPath, IProgress<long> progress, CancellationToken cancellationToken)
        {
            long total = 0;
            long started = Stopwatch.GetTimestamp();
            var buffer = new byte[1 << 16];
            using (source)
            using (var file = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
            {
                while (true)
                {
                    int read = await ReadWithStallGuardAsync(source, buffer, cancellationToken).ConfigureAwait(false);
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    if (read <= 0)
                    {
                        break;
                    }

                    await file.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                    total += read;
                    if (progress != null)
                    {
                        progress.Report(total);
                    }

                    int limit = _speedLimit == null ? 0 : _speedLimit();
                    if (limit > 0)
                    {
                        long expectedMs = total * 1000L / limit;
                        long elapsedMs = (Stopwatch.GetTimestamp() - started) * 1000L / Stopwatch.Frequency;
                        if (expectedMs > elapsedMs)
                        {
                            long wait = expectedMs - elapsedMs;
                            await Task.Delay((int)Math.Min(1000L, wait), cancellationToken).ConfigureAwait(false);
                        }
                    }
                }
            }
        }

        private async Task<int> ReadWithStallGuardAsync(Stream source, byte[] buffer, CancellationToken cancellationToken)
        {
            TimeSpan timeout = StallTimeout > TimeSpan.Zero ? StallTimeout : DefaultStallTimeout;
            using (var stallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                Task<int> readTask = source.ReadAsync(buffer, 0, buffer.Length, stallCts.Token);
                Task done = await Task.WhenAny(readTask, Task.Delay(timeout, stallCts.Token)).ConfigureAwait(false);
                if (done != readTask)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    stallCts.Cancel();
                    var ignored = readTask.ContinueWith(ObserveFault, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                    throw new IOException(L.Http.Stalled);
                }

                try
                {
                    return await readTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new IOException(L.Http.Stalled);
                }
                catch (IOException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }
        }

        private sealed class WinningSourceFailedException : Exception
        {
            public WinningSourceFailedException(string url, Exception inner)
                : base(inner == null ? L.Http.AllSourcesFailed : inner.Message, inner)
            {
                Url = url;
            }

            public string Url { get; private set; }
        }

        private static void MoveIntoPlace(string tempPath, string fullPath)
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            File.Move(tempPath, fullPath);
        }

        private static void ObserveFault(Task task)
        {
            var ignored = task.Exception;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
