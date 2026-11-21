using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Http
{
    // 多路竞速：前一个源 StaggerMilliseconds 内没开始传输就并发下一个，谁先开流用谁
    public sealed class RacingDownloader
    {
        // 2.5s 竞速间隔来自产品需求（任务一第 7 条）
        public const int StaggerMilliseconds = 2500;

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
        }

        public Task DownloadAsync(IList<string> urls, string destinationPath, IProgress<long> progress, CancellationToken cancellationToken)
        {
            return DownloadOnceAsync(urls, destinationPath, progress, cancellationToken);
        }

        public async Task DownloadAsync(IList<string> urls, string destinationPath, string sha1, long size, IProgress<long> progress, CancellationToken cancellationToken)
        {
            if (urls == null || urls.Count == 0)
            {
                throw new ArgumentException("at least one source url is required", "urls");
            }

            var remaining = new List<string>(urls);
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
                await CancelLosersAsync(pending).ConfigureAwait(false);

                try
                {
                    await CopyToFileAsync(winner, tempPath, progress, cancellationToken).ConfigureAwait(false);
                    MoveIntoPlace(tempPath, fullPath);
                    return winnerUrl;
                }
                catch
                {
                    TryDelete(tempPath);
                    throw;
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
            return new NetHttpClient().OpenStreamAsync(url, cancellationToken);
        }

        private static async Task CancelLosersAsync(List<KeyValuePair<Task<Stream>, string>> pending)
        {
            foreach (var pair in pending)
            {
                try
                {
                    Task<Stream> task = pair.Key;
                    if (await Task.WhenAny(task, Task.Delay(2000)).ConfigureAwait(false) == task
                        && task.Status == TaskStatus.RanToCompletion)
                    {
                        task.Result.Dispose();
                    }
                }
                catch
                {
                }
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
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException)
                    {
                        // .NET Framework 的响应流读取不理会取消令牌，取消时表现为 IOException
                        if (cancellationToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }

                        throw;
                    }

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
