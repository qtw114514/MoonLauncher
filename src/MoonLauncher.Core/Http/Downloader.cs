using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Http
{
    public sealed class Downloader
    {
        private static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan ReconnectStallLimit = TimeSpan.FromMinutes(10);
        private const long SlowWindowMilliseconds = 10000;
        private const long SlowWindowMinBytes = 16L * 1024 * 10;

        private const int BufferBytes = 64 * 1024;
        private const long MinSegmentBytes = 4L * 1024 * 1024;
        private const long SegmentGranularityBytes = 2L * 1024 * 1024;
        private const int MaxSegments = 16;
        private const int MaxAttemptsPerUrl = 2;
        private const int SegmentStateMagic = 0x4D4C5332;
        private static readonly object GlobalConcurrencyGate = new object();
        private static readonly LinkedList<SlotWaiter> GlobalWaiters = new LinkedList<SlotWaiter>();
        private static readonly SemaphoreSlim GlobalExtraSegmentGate = new SemaphoreSlim(32, 32);
        private static int _globalActiveDownloads;
        internal const int MaxFileConcurrency = 128;

        internal static int DefaultFileConcurrency
        {
            get { return Math.Max(1, Math.Min(32, Environment.ProcessorCount * 4)); }
        }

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
            var seen = new HashSet<string>(PlatformInfo.PathComparer);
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
            var stallClock = System.Diagnostics.Stopwatch.StartNew();
            long lastProgressBytes = itemProgress.ReportedBytes;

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
                                    DeleteSegmentArtifacts(tempPath);
                                }

                                throw new IOException("downloaded file failed size or hash validation: " + url);
                            }

                            MoveIntoPlace(item, fullPath, tempPath);
                            if (mightHaveParts)
                            {
                                DeleteSegmentArtifacts(tempPath);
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
                            if (ex is SizeLimitExceededException)
                            {
                                TryDelete(tempPath);
                                DeleteSegmentArtifacts(tempPath);
                            }

                            if (IsSourceGone(ex))
                            {
                                Log.Warn("download source returned client error, switching source: " + url + " (" + ex.Message + ")");
                                break;
                            }

                            var httpStatus = ex as HttpStatusException;
                            if (httpStatus != null && (httpStatus.Status == 408 || httpStatus.Status == 429))
                            {
                                sawOffline = true;
                                offlineError = ex;
                                Log.Warn("download source throttled or timed out, reconnecting: " + url + " (" + ex.Message + ")");
                                break;
                            }

                            if (ex is SourceSpeedException || ex is HeaderTimeoutException)
                            {
                                sawOffline = true;
                                offlineError = ex;
                                Log.Warn("download source too slow, switching source: " + url + " (" + ex.Message + ")");
                                break;
                            }

                            if (NetWatch.IsOffline(ex))
                            {
                                sawOffline = true;
                                offlineError = ex;
                                if (candidates.Count > 1)
                                {
                                    Log.Warn("download source unreachable, switching source: " + url + " (" + ex.Message + ")");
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
                                if (candidates.Count > 1)
                                {
                                    Log.Warn("download source failed after retries, switching source: " + url + " (" + ex.Message + ")");
                                }

                                break;
                            }

                            Log.Warn("download attempt " + attempts + " failed, retrying: " + url + " (" + ex.Message + ")");
                        }
                    }
                }

                long currentBytes = itemProgress.ReportedBytes;
                if (currentBytes > lastProgressBytes)
                {
                    lastProgressBytes = currentBytes;
                    stallClock.Restart();
                }

                if (!sawOffline || options == null || options.OfflineWait == null)
                {
                    break;
                }

                TimeSpan stallLimit = options.ReconnectStallLimit > TimeSpan.Zero ? options.ReconnectStallLimit : ReconnectStallLimit;
                if (stallClock.Elapsed >= stallLimit)
                {
                    Log.Warn("download stalled without progress for " + stallLimit.TotalMinutes + " minutes: " + item.LocalPath);
                    break;
                }

                offlineRounds++;
                reporter.BeginOfflineWait();
                try
                {
                    await options.OfflineWait(offlineError ?? lastError, ct).ConfigureAwait(false);
                }
                catch (TimeoutException) when (!ct.IsCancellationRequested)
                {
                }
                finally
                {
                    reporter.EndOfflineWait();
                    int backoffSeconds = Math.Min(10, 1 << Math.Min(offlineRounds - 1, 3));
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private async Task DownloadFromUrlAsync(DownloadItem item, string url, string tempPath, DownloadOptions options, ItemProgressHandle itemProgress, SpeedLimiter limiter, CancellationToken ct)
        {
            SegmentState savedState;
            bool hasSegmentState = TryReadSegmentState(tempPath, out savedState);
            if (!hasSegmentState && File.Exists(SegmentStatePath(tempPath)))
            {
                DeleteSegmentArtifacts(tempPath);
                TryDelete(tempPath);
                itemProgress.Restart();
            }

            long existing = hasSegmentState ? 0 : (File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0);
            if (hasSegmentState && item.Size >= 0 && item.Size != savedState.TotalLength)
            {
                DeleteSegmentArtifacts(tempPath);
                TryDelete(tempPath);
                itemProgress.Restart();
                existing = 0;
                hasSegmentState = false;
            }
            else if (item.Size >= 0 && existing > item.Size)
            {
                TryDelete(tempPath);
                itemProgress.Restart();
                existing = 0;
            }
            else if (existing > 0 && string.IsNullOrEmpty(item.Sha1) && string.IsNullOrEmpty(item.Sha512))
            {
                TryDelete(tempPath);
                itemProgress.Restart();
                existing = 0;
            }

            if (hasSegmentState || (existing == 0 && item.Size >= MinSegmentBytes))
            {
                long knownTotal = hasSegmentState ? savedState.TotalLength : item.Size;
                int plannedSegments = knownTotal >= MinSegmentBytes
                    ? (int)Math.Min(MaxSegments, knownTotal / SegmentGranularityBytes)
                    : 0;
                if (plannedSegments >= 2)
                {
                    long firstLength = (knownTotal / plannedSegments) + (knownTotal % plannedSegments > 0 ? 1 : 0);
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
                            EnsureWithinKnownSize(item, firstProbe.TotalLength);
                            DeleteSegmentArtifacts(tempPath);
                            await CopyToFileAsync(firstProbe.Stream, tempPath, false, -1, options, itemProgress, limiter, ct, null, item.Size).ConfigureAwait(false);
                            return;
                        }

                        long totalLength = firstProbe.TotalLength > 0 ? firstProbe.TotalLength : knownTotal;
                        if (firstProbe.StatusCode == 206 && totalLength == knownTotal)
                        {
                            ownershipTransferred = true;
                            await DownloadSegmentsAsync(url, tempPath, 0, totalLength, plannedSegments, firstProbe.Stream, item, firstProbe.EntityTag, options, itemProgress, limiter, ct).ConfigureAwait(false);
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

                if (hasSegmentState)
                {
                    DeleteSegmentArtifacts(tempPath);
                    TryDelete(tempPath);
                    itemProgress.Restart();
                    existing = 0;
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
                EnsureWithinKnownSize(item, probe.TotalLength);

                if (probe.StatusCode == 200)
                {
                    if (existing > 0)
                    {
                        existing = 0;
                        DeleteSegmentArtifacts(tempPath);
                        itemProgress.Restart();
                    }
                    else if (probe.AcceptsRanges && probe.TotalLength >= MinSegmentBytes)
                    {
                        int segments = (int)Math.Min(MaxSegments, probe.TotalLength / SegmentGranularityBytes);
                        if (segments >= 2)
                        {
                            transferred = true;
                            await DownloadSegmentsAsync(url, tempPath, 0, probe.TotalLength, segments, probe.Stream, item, probe.EntityTag, options, itemProgress, limiter, ct).ConfigureAwait(false);
                            return;
                        }
                    }
                }
                else if (probe.AcceptsRanges && probe.TotalLength > existing)
                {
                    long remaining = probe.TotalLength - existing;
                    int segments = (int)Math.Min(MaxSegments, probe.TotalLength / SegmentGranularityBytes);
                    if (remaining >= MinSegmentBytes && segments >= 2)
                    {
                        probe.Stream.Dispose();
                        transferred = true;
                        await DownloadSegmentsAsync(url, tempPath, existing, probe.TotalLength, segments, null, item, probe.EntityTag, options, itemProgress, limiter, ct).ConfigureAwait(false);
                        return;
                    }
                }

                bool append = probe.StatusCode == 206 && existing > 0;
                if (!append)
                {
                    DeleteSegmentArtifacts(tempPath);
                }

                await CopyToFileAsync(probe.Stream, tempPath, append, -1, options, itemProgress, limiter, ct, null, item.Size).ConfigureAwait(false);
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
            long prefixLength,
            long total,
            int segments,
            Stream firstSegmentStream,
            DownloadItem item,
            string entityTag,
            DownloadOptions options,
            ItemProgressHandle itemProgress,
            SpeedLimiter limiter,
            CancellationToken ct)
        {
            long baseLength = total / segments;
            long extra = total % segments;
            var offsets = new long[segments];
            var lengths = new long[segments];
            long offset = 0;
            for (int i = 0; i < segments; i++)
            {
                offsets[i] = offset;
                lengths[i] = baseLength + (i < extra ? 1 : 0);
                offset += lengths[i];
            }

            bool hasHash = !string.IsNullOrEmpty(item.Sha1) || !string.IsNullOrEmpty(item.Sha512);
            SegmentState saved;
            bool stateReadable = TryReadSegmentState(tempPath, out saved);
            bool sameSource = stateReadable
                && string.Equals(saved.SourceUrl, url, StringComparison.Ordinal)
                && (string.IsNullOrEmpty(saved.EntityTag) || string.IsNullOrEmpty(entityTag) || string.Equals(saved.EntityTag, entityTag, StringComparison.Ordinal));
            int initialMask;
            if (stateReadable
                && (hasHash || sameSource)
                && saved.TotalLength == total
                && saved.SegmentCount == segments
                && File.Exists(tempPath)
                && new FileInfo(tempPath).Length == total)
            {
                initialMask = saved.CompletedMask;
            }
            else
            {
                initialMask = 0;
                for (int i = 0; i < segments; i++)
                {
                    if (!stateReadable || sameSource || hasHash)
                    {
                        if (offsets[i] + lengths[i] <= prefixLength)
                        {
                            initialMask |= 1 << i;
                        }
                    }
                }

                using (var preallocate = new FileStream(tempPath, !stateReadable || sameSource || hasHash ? FileMode.OpenOrCreate : FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    if (preallocate.Length != total)
                    {
                        preallocate.SetLength(total);
                    }
                }

                WriteSegmentState(SegmentStatePath(tempPath), total, segments, initialMask, url, entityTag);
            }

            var session = new SegmentWriteSession(tempPath, total, segments, initialMask, url, entityTag);
            var tasks = new List<Task>(segments);
            for (int i = 0; i < segments; i++)
            {
                if (session.IsCompleted(i))
                {
                    if (i == 0 && firstSegmentStream != null)
                    {
                        firstSegmentStream.Dispose();
                    }

                    continue;
                }

                tasks.Add(RunSegmentAsync(
                    url,
                    tempPath,
                    offsets[i],
                    lengths[i],
                    i == 0 ? firstSegmentStream : null,
                    i,
                    session,
                    options,
                    itemProgress,
                    limiter,
                    ct));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
            session.Clear();
        }

        private async Task RunSegmentAsync(
            string url,
            string tempPath,
            long offset,
            long length,
            Stream openedStream,
            int index,
            SegmentWriteSession session,
            DownloadOptions options,
            ItemProgressHandle itemProgress,
            SpeedLimiter limiter,
            CancellationToken ct)
        {
            if (openedStream != null)
            {
                using (openedStream)
                {
                    await CopyToFileAsync(openedStream, tempPath, false, length, options, itemProgress, limiter, ct, offset).ConfigureAwait(false);
                }
            }
            else
            {
                await GlobalExtraSegmentGate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    RangeStreamResult result = await OpenRangeStreamWithTimeoutAsync(url, offset, offset + length - 1, ct).ConfigureAwait(false);
                    try
                    {
                        if (result.StatusCode != 206)
                        {
                            throw new IOException("range request for segment was rejected with HTTP " + result.StatusCode + ": " + url);
                        }

                        await CopyToFileAsync(result.Stream, tempPath, false, length, options, itemProgress, limiter, ct, offset).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (result.Stream != null)
                        {
                            result.Stream.Dispose();
                        }
                    }
                }
                finally
                {
                    GlobalExtraSegmentGate.Release();
                }
            }

            session.MarkCompleted(index);
        }

        private async Task<RangeStreamResult> OpenRangeStreamWithTimeoutAsync(string url, long from, long to, CancellationToken ct)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(HeaderTimeout);
                try
                {
                    RangeStreamResult result = await _http.OpenRangeStreamAsync(url, from, to, timeout.Token).ConfigureAwait(false);
                    if (result.StatusCode == 206 && result.ContentRangeFrom.HasValue
                        && result.ContentRangeFrom.Value != from)
                    {
                        if (result.Stream != null) result.Stream.Dispose();
                        throw new InvalidDataException("range response offset mismatch: " + url);
                    }

                    return result;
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
            CancellationToken ct,
            long? writeOffset = null,
            long hardFileLimit = -1)
        {
            var buffer = new byte[BufferBytes];
            using (var file = writeOffset.HasValue
                ? new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, BufferBytes, true)
                : new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, BufferBytes, true))
            {
                long written = 0;
                if (writeOffset.HasValue)
                {
                    file.Seek(writeOffset.Value, SeekOrigin.Begin);
                    written = writeOffset.Value;
                }
                else if (append)
                {
                    written = file.Length;
                }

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

                    if (hardFileLimit >= 0 && written + read > hardFileLimit)
                    {
                        throw new SizeLimitExceededException(
                            "downloaded stream exceeds expected size (" + hardFileLimit + " bytes): " + path);
                    }

                    await file.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                    written += read;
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

                if (maxBytes >= 0 && remaining > 0)
                {
                    throw new IOException("unexpected end of stream: " + path);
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

        private static void EnsureWithinKnownSize(DownloadItem item, long reportedTotal)
        {
            if (item.Size >= 0 && reportedTotal > item.Size)
            {
                throw new SizeLimitExceededException(
                    "reported size " + reportedTotal + " exceeds expected " + item.Size + " bytes");
            }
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

            if (result.Count == 0)
            {
                foreach (string url in item.Urls)
                {
                    if (!string.IsNullOrEmpty(url) && seen.Add(url))
                    {
                        result.Add(url);
                    }
                }
            }

            return result;
        }

        private static bool IsSourceGone(Exception ex)
        {
            var status = ex as HttpStatusException;
            return status != null && status.Status >= 400 && status.Status < 500
                && status.Status != 408 && status.Status != 429;
        }

        private sealed class SizeLimitExceededException : IOException
        {
            internal SizeLimitExceededException(string message)
                : base(message)
            {
            }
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

        private static string SegmentStatePath(string tempPath)
        {
            return tempPath + ".seg";
        }

        private static string LegacyPartPath(string tempPath, int index)
        {
            return tempPath + ".part" + index;
        }

        private static void DeleteSegmentArtifacts(string tempPath)
        {
            TryDelete(SegmentStatePath(tempPath));
            for (int i = 0; i < MaxSegments; i++)
            {
                TryDelete(LegacyPartPath(tempPath, i));
            }
        }

        private static bool TryReadSegmentState(string tempPath, out SegmentState state)
        {
            state = null;
            string path = SegmentStatePath(tempPath);
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 65536)
                {
                    return false;
                }

                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream))
                {
                    if (reader.ReadInt32() != SegmentStateMagic) return false;
                    long total = reader.ReadInt64();
                    int segments = reader.ReadInt32();
                    int mask = reader.ReadInt32();
                    string sourceUrl = reader.ReadString();
                    string entityTag = reader.ReadString();
                    if (total <= 0 || segments < 2 || segments > MaxSegments || mask < 0 || string.IsNullOrEmpty(sourceUrl))
                    {
                        return false;
                    }

                    state = new SegmentState(total, segments, mask, sourceUrl, entityTag);
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                return false;
            }
        }

        private static void WriteSegmentState(string statePath, long total, int segments, int mask, string sourceUrl, string entityTag)
        {
            using (var stream = new FileStream(statePath, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(SegmentStateMagic);
                writer.Write(total);
                writer.Write(segments);
                writer.Write(mask);
                writer.Write(sourceUrl ?? string.Empty);
                writer.Write(entityTag ?? string.Empty);
            }
        }

        private static long CompletedSegmentBytes(SegmentState state)
        {
            long baseLength = state.TotalLength / state.SegmentCount;
            long extra = state.TotalLength % state.SegmentCount;
            long bytes = 0;
            for (int i = 0; i < state.SegmentCount; i++)
            {
                if ((state.CompletedMask & (1 << i)) != 0)
                {
                    bytes += baseLength + (i < extra ? 1 : 0);
                }
            }

            return bytes;
        }

        private sealed class SegmentState
        {
            public SegmentState(long totalLength, int segmentCount, int completedMask, string sourceUrl, string entityTag)
            {
                TotalLength = totalLength;
                SegmentCount = segmentCount;
                CompletedMask = completedMask;
                SourceUrl = sourceUrl;
                EntityTag = entityTag;
            }

            public long TotalLength { get; private set; }
            public int SegmentCount { get; private set; }
            public int CompletedMask { get; private set; }
            public string SourceUrl { get; private set; }
            public string EntityTag { get; private set; }
        }

        private sealed class SegmentWriteSession
        {
            private readonly string _statePath;
            private readonly string _sourceUrl;
            private readonly string _entityTag;
            private readonly object _gate = new object();
            private int _mask;

            public SegmentWriteSession(string tempPath, long total, int segments, int initialMask, string sourceUrl, string entityTag)
            {
                _statePath = SegmentStatePath(tempPath);
                _sourceUrl = sourceUrl;
                _entityTag = entityTag;
                Total = total;
                Segments = segments;
                _mask = initialMask;
            }

            public long Total { get; private set; }
            public int Segments { get; private set; }

            public bool IsCompleted(int index)
            {
                return (_mask & (1 << index)) != 0;
            }

            public void MarkCompleted(int index)
            {
                lock (_gate)
                {
                    _mask |= 1 << index;
                    WriteSegmentState(_statePath, Total, Segments, _mask, _sourceUrl, _entityTag);
                }
            }

            public void Clear()
            {
                TryDelete(_statePath);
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

            public long ReportedBytes
            {
                get { return Interlocked.Read(ref _reportedBytes); }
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
                if (checkParts)
                {
                    SegmentState state;
                    if (TryReadSegmentState(tempPath, out state))
                    {
                        return CompletedSegmentBytes(state);
                    }

                    long legacyBytes = FileLength(tempPath);
                    for (int i = 0; i < MaxSegments; i++)
                    {
                        legacyBytes += FileLength(LegacyPartPath(tempPath, i));
                    }

                    return legacyBytes;
                }

                return FileLength(tempPath);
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
                    long elapsedMs = (now - _windowStart) * 1000 / Stopwatch.Frequency;
                    if (elapsedMs >= WindowMilliseconds)
                    {
                        long drained = (elapsedMs * limit) / WindowMilliseconds;
                        _windowBytes = Math.Max(0, _windowBytes - drained);
                        _windowStart = now;
                    }

                    _windowBytes += bytes;
                    if (_windowBytes <= limit)
                    {
                        return;
                    }

                    long overBytes = _windowBytes - limit;
                    delay = (int)Math.Max(1, Math.Min(WindowMilliseconds, (overBytes * WindowMilliseconds + limit - 1) / limit));
                }

                if (delay > 0)
                {
                    await Task.Delay(delay, ct).ConfigureAwait(false);
                }
            }
        }
    }
}
