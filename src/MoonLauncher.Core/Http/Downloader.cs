using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Http
{
    public sealed class Downloader
    {
        private static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);
        private const long SlowWindowMilliseconds = 10000;
        private const long SlowWindowMinBytes = 16L * 1024 * 10;

        private const int BufferBytes = 64 * 1024;
        private const long MinSegmentBytes = 4L * 1024 * 1024;
        private const long SegmentGranularityBytes = 2L * 1024 * 1024;
        private const int MaxSegments = 8;
        private const int MaxAttemptsPerUrl = 2;
        private static readonly object GlobalConcurrencyGate = new object();
        private static readonly LinkedList<SlotWaiter> GlobalWaiters = new LinkedList<SlotWaiter>();
        private static int _globalActiveDownloads;
        internal const int DefaultFileConcurrency = 32;
        internal const int MaxFileConcurrency = 128;

        private readonly IHttpClient _http;
        private readonly SettingsStore _settings;
        private readonly long _slowWindowMilliseconds;
        private readonly long _slowWindowMinBytes;

        public Downloader(IHttpClient http, SettingsStore settings)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _settings = settings;
            _slowWindowMilliseconds = SlowWindowMilliseconds;
            _slowWindowMinBytes = SlowWindowMinBytes;
        }

        internal Downloader(IHttpClient http, SettingsStore settings, TimeSpan slowWindow, long slowWindowMinBytes)
            : this(http, settings)
        {
            _slowWindowMilliseconds = (long)slowWindow.TotalMilliseconds;
            _slowWindowMinBytes = slowWindowMinBytes;
        }

        private static int ReadLimit(SettingsStore settings)
        {
            int limit = settings == null
                ? DefaultFileConcurrency
                : settings.GetInt("download.threads", DefaultFileConcurrency);
            return Math.Max(1, Math.Min(MaxFileConcurrency, limit));
        }

        private async Task AcquireGlobalSlotAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SlotWaiter waiter = null;
            LinkedListNode<SlotWaiter> node = null;
            lock (GlobalConcurrencyGate)
            {
                int limit = ReadLimit(_settings);
                if (_globalActiveDownloads < limit)
                {
                    _globalActiveDownloads++;
                    return;
                }

                waiter = new SlotWaiter(_settings);
                node = GlobalWaiters.AddLast(waiter);
            }

            CancellationTokenRegistration registration = default(CancellationTokenRegistration);
            if (cancellationToken.CanBeCanceled)
            {
                registration = cancellationToken.Register(() =>
                {
                    bool removed = false;
                    lock (GlobalConcurrencyGate)
                    {
                        if (node.List != null)
                        {
                            GlobalWaiters.Remove(node);
                            removed = true;
                        }
                    }

                    if (removed)
                    {
                        waiter.Completion.TrySetCanceled();
                    }
                });
            }

            try
            {
                await waiter.Completion.Task.ConfigureAwait(false);
            }
            finally
            {
                registration.Dispose();
            }

            if (cancellationToken.IsCancellationRequested)
            {
                ReleaseGlobalSlot();
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        private static void ReleaseGlobalSlot()
        {
            List<SlotWaiter> toWake = null;
            lock (GlobalConcurrencyGate)
            {
                _globalActiveDownloads--;
                LinkedListNode<SlotWaiter> current = GlobalWaiters.First;
                while (current != null)
                {
                    LinkedListNode<SlotWaiter> next = current.Next;
                    int limit = ReadLimit(current.Value.Settings);
                    if (_globalActiveDownloads < limit)
                    {
                        GlobalWaiters.Remove(current);
                        _globalActiveDownloads++;
                        if (toWake == null)
                        {
                            toWake = new List<SlotWaiter>();
                        }

                        toWake.Add(current.Value);
                    }

                    current = next;
                }
            }

            if (toWake != null)
            {
                for (int i = 0; i < toWake.Count; i++)
                {
                    toWake[i].Completion.TrySetResult(true);
                }
            }
        }

        public Downloader CreateIsolated()
        {
            return new Downloader(
                _http,
                _settings,
                TimeSpan.FromMilliseconds(_slowWindowMilliseconds),
                _slowWindowMinBytes);
        }

        public event Action<DownloadProgress> ProgressChanged;

        public async Task<string> DownloadFileAsync(DownloadItem item, DownloadOptions options, CancellationToken ct)
        {
            if (item == null)
            {
                throw new ArgumentNullException("item");
            }

            await AcquireGlobalSlotAsync(ct).ConfigureAwait(false);
            ProgressReporter reporter = null;
            try
            {
                reporter = new ProgressReporter(this, new List<DownloadItem> { item }, options == null ? null : options.OnOfflineWaitChanged);
                var limiter = new SpeedLimiter(options == null ? null : options.SpeedLimitBytesPerSecond);
                return await DownloadOneAsync(item, options, reporter, limiter, ct).ConfigureAwait(false);
            }
            finally
            {
                if (reporter != null)
                {
                    reporter.Dispose();
                }

                ReleaseGlobalSlot();
            }
        }

        public async Task RunAsync(IList<DownloadItem> items, DownloadOptions options, CancellationToken ct)
        {
            if (items == null)
            {
                throw new ArgumentNullException("items");
            }

            var unique = new List<DownloadItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DownloadItem item in items)
            {
                if (item == null)
                {
                    throw new ArgumentException("items contains null", "items");
                }

                if (seen.Add(item.LocalPath ?? string.Empty))
                {
                    unique.Add(item);
                }
            }

            bool verifyExistingContent = options == null || options.VerifyExistingContent;
            var skip = new bool[unique.Count];
            Parallel.For(
                0,
                unique.Count,
                new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct },
                i => skip[i] = unique[i].IsValid(true, verifyExistingContent));

            var pending = new List<DownloadItem>();
            for (int i = 0; i < unique.Count; i++)
            {
                if (!skip[i])
                {
                    pending.Add(unique[i]);
                }
            }

            if (pending.Count == 0)
            {
                return;
            }

            var reporter = new ProgressReporter(this, pending, options == null ? null : options.OnOfflineWaitChanged);
            var limiter = new SpeedLimiter(options == null ? null : options.SpeedLimitBytesPerSecond);
            var errors = new List<Exception>();
            var errorGate = new object();
            var batchCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
            int nextIndex = -1;
            int workerCount = Math.Min(pending.Count, MaxFileConcurrency);
            try
            {
                var workers = new Task[workerCount];
                for (int w = 0; w < workerCount; w++)
                {
                    workers[w] = RunWorkerAsync(
                        pending,
                        () => Interlocked.Increment(ref nextIndex),
                        options,
                        reporter,
                        limiter,
                        errorGate,
                        errors,
                        batchCancellation,
                        ct);
                }

                await Task.WhenAll(workers).ConfigureAwait(false);
            }
            finally
            {
                reporter.Dispose();
                batchCancellation.Dispose();
            }

            ct.ThrowIfCancellationRequested();

            if (errors.Count > 0)
            {
                var builder = new StringBuilder(L.Http.AllSourcesFailed);
                for (int i = 0; i < errors.Count && i < 5; i++)
                {
                    builder.Append(" | ").Append(errors[i].Message);
                }

                if (errors.Count > 5)
                {
                    builder.Append(" | +").Append(errors.Count - 5);
                }

                throw new IOException(builder.ToString(), errors[0]);
            }
        }

        private async Task RunWorkerAsync(
            List<DownloadItem> pending,
            Func<int> claimNext,
            DownloadOptions options,
            ProgressReporter reporter,
            SpeedLimiter limiter,
            object errorGate,
            List<Exception> errors,
            CancellationTokenSource batchCancellation,
            CancellationToken externalToken)
        {
            CancellationToken ct = batchCancellation.Token;
            while (!ct.IsCancellationRequested)
            {
                bool acquired = false;
                try
                {
                    await AcquireGlobalSlotAsync(ct).ConfigureAwait(false);
                    acquired = true;
                    if (ct.IsCancellationRequested)
                    {
                        return;
                    }

                    int index = claimNext();
                    if (index >= pending.Count)
                    {
                        return;
                    }

                    await DownloadOneAsync(pending[index], options, reporter, limiter, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested || externalToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (!externalToken.IsCancellationRequested)
                {
                    lock (errorGate)
                    {
                        errors.Add(ex);
                    }

                    batchCancellation.Cancel();
                    return;
                }
                finally
                {
                    if (acquired)
                    {
                        ReleaseGlobalSlot();
                    }
                }
            }
        }

        private async Task<string> DownloadOneAsync(DownloadItem item, DownloadOptions options, ProgressReporter reporter, SpeedLimiter limiter, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(item.LocalPath))
            {
                throw new ArgumentException("LocalPath is required", "item");
            }

            if (item.Urls == null || item.Urls.Count == 0)
            {
                throw new ArgumentException("at least one source url is required", "item");
            }

            string fullPath = Path.GetFullPath(item.LocalPath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = fullPath + ".mltmp";
            bool mightHaveParts = item.Size < 0 || item.Size >= MinSegmentBytes;
            ItemProgressHandle itemProgress = reporter.GetHandle(item, tempPath, mightHaveParts);
            List<string> candidates = ResolveCandidates(item, options);
            Exception lastError = null;
            int offlineRounds = 0;

            while (true)
            {
                bool sawOffline = false;
                Exception offlineError = null;

                foreach (string url in candidates)
                {
                    int attempts = 0;
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (options != null && options.Checkpoint != null)
                        {
                            options.Checkpoint();
                        }

                        try
                        {
                            itemProgress.BeginAttempt(url);
                            await DownloadFromUrlAsync(item, url, tempPath, options, itemProgress, limiter, ct).ConfigureAwait(false);
                            if (!item.MatchesFile(tempPath, false))
                            {
                                TryDelete(tempPath);
                                if (mightHaveParts)
                                {
                                    DeleteParts(tempPath);
                                }

                                throw new IOException("downloaded file failed size or hash validation: " + url);
                            }

                            MoveIntoPlace(item, fullPath, tempPath);
                            if (mightHaveParts)
                            {
                                DeleteParts(tempPath);
                            }

                            MirrorRules.ReportSuccess(url);
                            return url;
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            lastError = ex;
                            MirrorRules.ReportFailure(url);
                            if (IsSourceGone(ex) || ex is SourceSpeedException || ex is HeaderTimeoutException)
                            {
                                break;
                            }

                            if (NetWatch.IsOffline(ex))
                            {
                                sawOffline = true;
                                offlineError = ex;
                                if (candidates.Count > 1)
                                {
                                    break;
                                }

                                if (options == null || options.OfflineWait == null)
                                {
                                    throw;
                                }

                                break;
                            }

                            attempts++;
                            if (attempts >= MaxAttemptsPerUrl)
                            {
                                break;
                            }
                        }
                    }
                }

                if (!sawOffline)
                {
                    break;
                }

                if (options == null || options.OfflineWait == null)
                {
                    throw offlineError;
                }

                if (offlineRounds >= MaxAttemptsPerUrl - 1)
                {
                    break;
                }

                offlineRounds++;
                bool waitTimedOut = false;
                reporter.BeginOfflineWait();
                try
                {
                    await options.OfflineWait(offlineError, ct).ConfigureAwait(false);
                }
                catch (TimeoutException) when (!ct.IsCancellationRequested)
                {
                    waitTimedOut = true;
                }
                finally
                {
                    reporter.EndOfflineWait();
                }

                if (waitTimedOut)
                {
                    break;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private async Task DownloadFromUrlAsync(DownloadItem item, string url, string tempPath, DownloadOptions options, ItemProgressHandle itemProgress, SpeedLimiter limiter, CancellationToken ct)
        {
            long existing = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;

            if (existing == 0 && item.Size >= MinSegmentBytes && !File.Exists(PartPath(tempPath, 0)))
            {
                int plannedSegments = (int)Math.Min(MaxSegments, item.Size / SegmentGranularityBytes);
                if (plannedSegments >= 2)
                {
                    long firstLength = (item.Size / plannedSegments) + (item.Size % plannedSegments > 0 ? 1 : 0);
                    RangeStreamResult firstProbe = await OpenRangeStreamWithTimeoutAsync(url, 0, firstLength - 1, ct).ConfigureAwait(false);
                    bool ownershipTransferred = false;
                    try
                    {
                        if (firstProbe.StatusCode == 416)
                        {
                            return;
                        }

                        EnsureNotHtml(item, firstProbe);
                        if (firstProbe.StatusCode == 200)
                        {
                            await CopyToFileAsync(firstProbe.Stream, tempPath, false, -1, options, itemProgress, limiter, ct).ConfigureAwait(false);
                            return;
                        }

                        long totalLength = firstProbe.TotalLength > 0 ? firstProbe.TotalLength : item.Size;
                        if (firstProbe.StatusCode == 206 && totalLength == item.Size)
                        {
                            ownershipTransferred = true;
                            await DownloadSegmentsAsync(url, tempPath, 0, totalLength, plannedSegments, firstProbe.Stream, options, itemProgress, limiter, ct).ConfigureAwait(false);
                            return;
                        }
                    }
                    finally
                    {
                        if (!ownershipTransferred && firstProbe.Stream != null)
                        {
                            firstProbe.Stream.Dispose();
                        }
                    }
                }
            }

            RangeStreamResult probe = await OpenRangeStreamWithTimeoutAsync(url, existing, -1, ct).ConfigureAwait(false);
            bool transferred = false;
            try
            {
                if (probe.StatusCode == 416)
                {
                    return;
                }

                EnsureNotHtml(item, probe);

                if (probe.StatusCode == 200)
                {
                    if (existing > 0)
                    {
                        existing = 0;
                        DeleteParts(tempPath);
                        itemProgress.Restart();
                    }
                    else if (probe.AcceptsRanges && probe.TotalLength >= MinSegmentBytes)
                    {
                        int segments = (int)Math.Min(MaxSegments, probe.TotalLength / SegmentGranularityBytes);
                        if (segments >= 2 && !File.Exists(PartPath(tempPath, 0)))
                        {
                            transferred = true;
                            await DownloadSegmentsAsync(url, tempPath, 0, probe.TotalLength, segments, probe.Stream, options, itemProgress, limiter, ct).ConfigureAwait(false);
                            return;
                        }
                    }
                }
                else if (probe.AcceptsRanges && probe.TotalLength > existing)
                {
                    long remaining = probe.TotalLength - existing;
                    int segments = (int)Math.Min(MaxSegments, remaining / SegmentGranularityBytes);
                    if (remaining >= MinSegmentBytes && segments >= 2)
                    {
                        long totalLength = probe.TotalLength;
                        if (!File.Exists(PartPath(tempPath, 0)))
                        {
                            transferred = true;
                            await DownloadSegmentsAsync(url, tempPath, existing, totalLength, segments, probe.Stream, options, itemProgress, limiter, ct).ConfigureAwait(false);
                            return;
                        }

                        probe.Stream.Dispose();
                        await DownloadSegmentsAsync(url, tempPath, existing, totalLength, segments, null, options, itemProgress, limiter, ct).ConfigureAwait(false);
                        return;
                    }
                }

                bool append = probe.StatusCode == 206 && existing > 0;
                await CopyToFileAsync(probe.Stream, tempPath, append, -1, options, itemProgress, limiter, ct).ConfigureAwait(false);
            }
            finally
            {
                if (!transferred && probe.Stream != null)
                {
                    probe.Stream.Dispose();
                }
            }
        }

        private async Task DownloadSegmentsAsync(
            string url,
            string tempPath,
            long start,
            long total,
            int segments,
            Stream firstSegmentStream,
            DownloadOptions options,
            ItemProgressHandle itemProgress,
            SpeedLimiter limiter,
            CancellationToken ct)
        {
            long remaining = total - start;
            long baseLength = remaining / segments;
            long extra = remaining % segments;
            var lengths = new long[segments];
            var tasks = new List<Task>(segments);
            long offset = start;
            for (int i = 0; i < segments; i++)
            {
                long length = baseLength + (i < extra ? 1 : 0);
                lengths[i] = length;
                if (i == 0 && firstSegmentStream != null)
                {
                    tasks.Add(WriteOpenedSegmentAsync(firstSegmentStream, PartPath(tempPath, 0), length, options, itemProgress, limiter, ct));
                }
                else
                {
                    tasks.Add(DownloadSegmentAsync(url, PartPath(tempPath, i), offset, length, options, itemProgress, limiter, ct));
                }

                offset += length;
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);

            using (var target = new FileStream(tempPath, FileMode.Append, FileAccess.Write, FileShare.None, BufferBytes, true))
            {
                var buffer = new byte[BufferBytes];
                for (int i = 0; i < segments; i++)
                {
                    string partPath = PartPath(tempPath, i);
                    if (new FileInfo(partPath).Length != lengths[i])
                    {
                        throw new IOException("segment " + i + " has wrong length: " + url);
                    }

                    using (var part = new FileStream(partPath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferBytes, true))
                    {
                        while (true)
                        {
                            int read = await part.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false);
                            if (read <= 0)
                            {
                                break;
                            }

                            await target.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                        }
                    }
                }
            }

            DeleteParts(tempPath);
        }

        private async Task WriteOpenedSegmentAsync(
            Stream stream,
            string partPath,
            long length,
            DownloadOptions options,
            ItemProgressHandle itemProgress,
            SpeedLimiter limiter,
            CancellationToken ct)
        {
            using (stream)
            {
                await CopyToFileAsync(stream, partPath, false, length, options, itemProgress, limiter, ct).ConfigureAwait(false);
            }
        }

        private async Task DownloadSegmentAsync(
            string url,
            string partPath,
            long start,
            long length,
            DownloadOptions options,
            ItemProgressHandle itemProgress,
            SpeedLimiter limiter,
            CancellationToken ct)
        {
            long have = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
            if (have == length)
            {
                return;
            }

            if (have > length)
            {
                TryDelete(partPath);
                have = 0;
            }

            RangeStreamResult result = await OpenRangeStreamWithTimeoutAsync(url, start + have, start + length - 1, ct).ConfigureAwait(false);
            try
            {
                if (result.StatusCode != 206)
                {
                    throw new IOException("range request for segment was rejected with HTTP " + result.StatusCode + ": " + url);
                }

                await CopyToFileAsync(result.Stream, partPath, have > 0, length - have, options, itemProgress, limiter, ct).ConfigureAwait(false);
            }
            finally
            {
                if (result.Stream != null)
                {
                    result.Stream.Dispose();
                }
            }
        }

        private async Task<RangeStreamResult> OpenRangeStreamWithTimeoutAsync(string url, long from, long to, CancellationToken ct)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(HeaderTimeout);
                try
                {
                    return await _http.OpenRangeStreamAsync(url, from, to, timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new HeaderTimeoutException("no response headers within " + (int)HeaderTimeout.TotalSeconds + "s: " + url);
                }
            }
        }

        private async Task CopyToFileAsync(
            Stream source,
            string path,
            bool append,
            long maxBytes,
            DownloadOptions options,
            ItemProgressHandle itemProgress,
            SpeedLimiter limiter,
            CancellationToken ct)
        {
            var buffer = new byte[BufferBytes];
            using (var file = new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, BufferBytes, true))
            {
                long windowStart = Stopwatch.GetTimestamp();
                long windowBytes = 0;
                long remaining = maxBytes;
                while (maxBytes < 0 || remaining > 0)
                {
                    if (options != null && options.Checkpoint != null)
                    {
                        long beforePause = Stopwatch.GetTimestamp();
                        options.Checkpoint();
                        windowStart += Stopwatch.GetTimestamp() - beforePause;
                    }

                    int toRead = maxBytes < 0 ? buffer.Length : (int)Math.Min(buffer.Length, remaining);
                    int read = await ReadWithStallGuardAsync(source, buffer, toRead, ct).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    await file.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                    itemProgress.Add(read);
                    if (maxBytes >= 0)
                    {
                        remaining -= read;
                    }

                    long beforeLimit = Stopwatch.GetTimestamp();
                    await limiter.WaitAsync(read, ct).ConfigureAwait(false);
                    windowStart += Stopwatch.GetTimestamp() - beforeLimit;

                    windowBytes += read;
                    if (ElapsedMilliseconds(windowStart) >= _slowWindowMilliseconds)
                    {
                        if (windowBytes < _slowWindowMinBytes)
                        {
                            throw new SourceSpeedException(L.Http.TooSlow);
                        }

                        windowStart = Stopwatch.GetTimestamp();
                        windowBytes = 0;
                    }
                }
            }
        }

        private static long ElapsedMilliseconds(long startTimestamp)
        {
            return (Stopwatch.GetTimestamp() - startTimestamp) * 1000 / Stopwatch.Frequency;
        }

        private static async Task<int> ReadWithStallGuardAsync(Stream source, byte[] buffer, int count, CancellationToken ct)
        {
            Task<int> readTask = source.ReadAsync(buffer, 0, count, ct);
            Task done = await Task.WhenAny(readTask, Task.Delay(StallTimeout, ct)).ConfigureAwait(false);
            if (done != readTask)
            {
                ct.ThrowIfCancellationRequested();
                ObserveFault(readTask);
                throw new SourceSpeedException(L.Http.Stalled);
            }

            try
            {
                return await readTask.ConfigureAwait(false);
            }
            catch (IOException) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(ct);
            }
        }

        private static void EnsureNotHtml(DownloadItem item, RangeStreamResult result)
        {
            string contentType = result.ContentType;
            if (string.IsNullOrEmpty(contentType)
                || contentType.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return;
            }

            string extension = Path.GetExtension(item.LocalPath);
            if (string.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".htm", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            throw new IOException(L.Http.NotAFile);
        }

        private static List<string> ResolveCandidates(DownloadItem item, DownloadOptions options)
        {
            bool expand = options != null && options.CandidateExpander != null && item.UseMirror;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (string url in item.Urls)
            {
                if (string.IsNullOrEmpty(url))
                {
                    continue;
                }

                IList<string> expanded = expand ? options.CandidateExpander(url) : null;
                if (expanded == null)
                {
                    if (seen.Add(url))
                    {
                        result.Add(url);
                    }

                    continue;
                }

                foreach (string candidate in expanded)
                {
                    if (!string.IsNullOrEmpty(candidate) && seen.Add(candidate))
                    {
                        result.Add(candidate);
                    }
                }
            }

            return result;
        }

        private static bool IsSourceGone(Exception ex)
        {
            var status = ex as HttpStatusException;
            return status != null && (status.Status == 403 || status.Status == 404 || status.Status == 410);
        }

        private sealed class SourceSpeedException : IOException
        {
            internal SourceSpeedException(string message)
                : base(message)
            {
            }
        }

        private sealed class HeaderTimeoutException : IOException
        {
            internal HeaderTimeoutException(string message)
                : base(message)
            {
            }
        }

        private sealed class SlotWaiter
        {
            public SlotWaiter(SettingsStore settings)
            {
                Settings = settings;
                Completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            public SettingsStore Settings { get; private set; }
            public TaskCompletionSource<bool> Completion { get; private set; }
        }

        private static void MoveIntoPlace(DownloadItem item, string fullPath, string tempPath)
        {
            try
            {
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }

                File.Move(tempPath, fullPath);
            }
            catch (IOException) when (File.Exists(fullPath) && item.IsValid(false))
            {
                TryDelete(tempPath);
            }
        }

        private static string PartPath(string tempPath, int index)
        {
            return tempPath + ".part" + index;
        }

        private static void DeleteParts(string tempPath)
        {
            for (int i = 0; i < MaxSegments; i++)
            {
                TryDelete(PartPath(tempPath, i));
            }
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

        private static void ObserveFault(Task task)
        {
            var ignored = task.Exception;
        }

        private sealed class ItemProgressHandle
        {
            private readonly ProgressReporter _reporter;
            private readonly string _tempPath;
            private readonly bool _checkParts;
            private long _reportedBytes;

            public ItemProgressHandle(ProgressReporter reporter, string tempPath, bool checkParts, long initialBytes)
            {
                _reporter = reporter;
                _tempPath = tempPath;
                _checkParts = checkParts;
                _reportedBytes = initialBytes;
            }

            public void BeginAttempt(string url)
            {
                long current = ProgressReporter.CurrentBytes(_tempPath, _checkParts);
                long previous = Interlocked.Exchange(ref _reportedBytes, current);
                _reporter.OnAttemptStarted(url, current - previous);
            }

            public void Restart()
            {
                long previous = Interlocked.Exchange(ref _reportedBytes, 0);
                if (previous != 0)
                {
                    _reporter.AddBytes(-previous);
                }
            }

            public void Add(long bytes)
            {
                Interlocked.Add(ref _reportedBytes, bytes);
                _reporter.AddBytes(bytes);
            }
        }

        private sealed class ProgressReporter : IDisposable
        {
            private const int IntervalMilliseconds = 700;

            private readonly Downloader _owner;
            private readonly long _knownBytes;
            private readonly int _unknownCount;
            private readonly Timer _timer;
            private readonly object _gate = new object();
            private readonly Dictionary<string, ItemProgressHandle> _handles = new Dictionary<string, ItemProgressHandle>(StringComparer.OrdinalIgnoreCase);
            private readonly Action<bool> _offlineWaitChanged;
            private long _received;
            private long _lastReceived;
            private volatile string _currentSource = string.Empty;
            private int _offlineWaitCount;

            public ProgressReporter(Downloader owner, IList<DownloadItem> items, Action<bool> offlineWaitChanged = null)
            {
                _owner = owner;
                _offlineWaitChanged = offlineWaitChanged;
                long known = 0;
                long received = 0;
                int unknown = 0;
                foreach (DownloadItem item in items)
                {
                    if (item.Size >= 0)
                    {
                        known += item.Size;
                    }
                    else
                    {
                        unknown++;
                    }

                    if (!string.IsNullOrEmpty(item.LocalPath))
                    {
                        string tempPath = Path.GetFullPath(item.LocalPath) + ".mltmp";
                        bool checkParts = item.Size < 0 || item.Size >= MinSegmentBytes;
                        long current = CurrentBytes(tempPath, checkParts);
                        _handles[tempPath] = new ItemProgressHandle(this, tempPath, checkParts, current);
                        received += current;
                    }
                }

                _knownBytes = known;
                _unknownCount = unknown;
                _received = received;
                _lastReceived = received;
                _timer = new Timer(Tick, null, IntervalMilliseconds, IntervalMilliseconds);
            }

            public ItemProgressHandle GetHandle(DownloadItem item, string tempPath, bool checkParts)
            {
                lock (_gate)
                {
                    ItemProgressHandle handle;
                    if (_handles.TryGetValue(tempPath, out handle))
                    {
                        return handle;
                    }

                    long current = CurrentBytes(tempPath, checkParts);
                    handle = new ItemProgressHandle(this, tempPath, checkParts, current);
                    _handles[tempPath] = handle;
                    return handle;
                }
            }

            public void OnAttemptStarted(string url, long deltaBytes)
            {
                Uri uri;
                _currentSource = Uri.TryCreate(url, UriKind.Absolute, out uri) ? uri.Host : string.Empty;
                if (deltaBytes != 0)
                {
                    Interlocked.Add(ref _received, deltaBytes);
                    Interlocked.Add(ref _lastReceived, deltaBytes);
                }
            }

            public void AddBytes(long deltaBytes)
            {
                Interlocked.Add(ref _received, deltaBytes);
            }

            public void BeginOfflineWait()
            {
                Action<bool> notify = null;
                lock (_gate)
                {
                    _offlineWaitCount++;
                    if (_offlineWaitCount == 1)
                    {
                        notify = _offlineWaitChanged;
                    }
                }

                if (notify != null)
                {
                    notify(true);
                }
            }

            public void EndOfflineWait()
            {
                Action<bool> notify = null;
                lock (_gate)
                {
                    if (_offlineWaitCount == 0)
                    {
                        return;
                    }

                    _offlineWaitCount--;
                    if (_offlineWaitCount == 0)
                    {
                        notify = _offlineWaitChanged;
                    }
                }

                if (notify != null)
                {
                    notify(false);
                }
            }

            internal static long CurrentBytes(string tempPath, bool checkParts)
            {
                long bytes = FileLength(tempPath);
                if (checkParts)
                {
                    for (int i = 0; i < MaxSegments; i++)
                    {
                        bytes += FileLength(PartPath(tempPath, i));
                    }
                }

                return bytes;
            }

            private static long FileLength(string path)
            {
                try
                {
                    return File.Exists(path) ? new FileInfo(path).Length : 0;
                }
                catch (IOException)
                {
                    return 0;
                }
                catch (UnauthorizedAccessException)
                {
                    return 0;
                }
            }

            public void Dispose()
            {
                _timer.Dispose();
            }

            private void Tick(object state)
            {
                long received = Interlocked.Read(ref _received);
                lock (_gate)
                {
                    if (_offlineWaitCount > 0)
                    {
                        Interlocked.Exchange(ref _lastReceived, received);
                        return;
                    }
                }

                string source = _currentSource;
                long last = Interlocked.Exchange(ref _lastReceived, received);
                double speed = Math.Max(0, received - last) * 1000.0 / IntervalMilliseconds;
                long total = _unknownCount == 0 ? _knownBytes : -1;
                Action<DownloadProgress> handler = _owner.ProgressChanged;
                if (handler != null)
                {
                    handler(new DownloadProgress
                    {
                        ReceivedBytes = received,
                        TotalBytes = total,
                        SpeedBytesPerSecond = speed,
                        SourceName = source,
                    });
                }
            }
        }

        private sealed class SpeedLimiter
        {
            private const int WindowMilliseconds = 1000;

            private readonly Func<int> _limit;
            private readonly object _gate = new object();
            private long _windowStart;
            private long _windowBytes;

            public SpeedLimiter(Func<int> limit)
            {
                _limit = limit;
                _windowStart = Stopwatch.GetTimestamp();
            }

            public async Task WaitAsync(int bytes, CancellationToken ct)
            {
                if (_limit == null)
                {
                    return;
                }

                int limit = _limit();
                if (limit <= 0)
                {
                    return;
                }

                int delay;
                lock (_gate)
                {
                    long now = Stopwatch.GetTimestamp();
                    if ((now - _windowStart) * 1000 / Stopwatch.Frequency >= WindowMilliseconds)
                    {
                        _windowStart = now;
                        _windowBytes = 0;
                    }

                    _windowBytes += bytes;
                    if (_windowBytes <= limit)
                    {
                        return;
                    }

                    long elapsedMs = (now - _windowStart) * 1000 / Stopwatch.Frequency;
                    delay = (int)Math.Max(0, WindowMilliseconds - elapsedMs);
                }

                if (delay > 0)
                {
                    await Task.Delay(delay, ct).ConfigureAwait(false);
                }
            }
        }
    }
}
