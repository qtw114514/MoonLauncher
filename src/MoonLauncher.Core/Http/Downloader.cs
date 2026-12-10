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
        private static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(10);
        // 低速看门狗：窗口内收到字节低于阈值就换源。阈值约合 17 KB/s——
        // 实测病态边缘节点约 4 KB/s（有数据流动，零数据 stall 检测抓不到），正常源 2.8 MB/s
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);
        private const long SlowWindowMilliseconds = 10000;
        private const long SlowWindowMinBytes = 128L * 1024 * 10;

        private const int BufferBytes = 64 * 1024;
        private const long MinSegmentBytes = 4L * 1024 * 1024;
        private const long SegmentGranularityBytes = 2L * 1024 * 1024;
        private const int MaxSegments = 8;
        private const int MaxAttemptsPerUrl = 2;
        private const int ConcurrencyPollMilliseconds = 25;
        private static readonly object GlobalConcurrencyGate = new object();
        private static int _globalActiveDownloads;
        internal const int DefaultFileConcurrency = 8;
        internal const int MaxFileConcurrency = 16;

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

        // 测试注入短窗口；生产走上面的默认常量
        internal Downloader(IHttpClient http, SettingsStore settings, TimeSpan slowWindow, long slowWindowMinBytes)
            : this(http, settings)
        {
            _slowWindowMilliseconds = (long)slowWindow.TotalMilliseconds;
            _slowWindowMinBytes = slowWindowMinBytes;
        }

        private async Task AcquireGlobalSlotAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (GlobalConcurrencyGate)
                {
                    int limit = _settings == null
                        ? DefaultFileConcurrency
                        : _settings.GetInt("download.threads", DefaultFileConcurrency);
                    limit = Math.Max(1, Math.Min(MaxFileConcurrency, limit));
                    if (_globalActiveDownloads < limit)
                    {
                        _globalActiveDownloads++;
                        return;
                    }
                }

                await Task.Delay(ConcurrencyPollMilliseconds, cancellationToken).ConfigureAwait(false);
            }
        }

        private static void ReleaseGlobalSlot()
        {
            lock (GlobalConcurrencyGate)
            {
                _globalActiveDownloads--;
            }
        }

        // HTTP、镜像设置与测试窗口共享，进度事件按实例隔离
        public Downloader CreateIsolated()
        {
            return new Downloader(
                _http,
                _settings,
                TimeSpan.FromMilliseconds(_slowWindowMilliseconds),
                _slowWindowMinBytes);
        }

        // 计时器线程触发，订阅方自行切回 UI 线程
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
            try
            {
                var tasks = new List<Task>();
                foreach (DownloadItem item in pending)
                {
                    tasks.Add(RunOneAsync(item, options, reporter, limiter, errorGate, errors, batchCancellation, ct));
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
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

        private async Task RunOneAsync(
            DownloadItem item,
            DownloadOptions options,
            ProgressReporter reporter,
            SpeedLimiter limiter,
            object errorGate,
            List<Exception> errors,
            CancellationTokenSource batchCancellation,
            CancellationToken externalToken)
        {
            bool acquired = false;
            CancellationToken ct = batchCancellation.Token;
            try
            {
                await AcquireGlobalSlotAsync(ct).ConfigureAwait(false);
                acquired = true;
                await DownloadOneAsync(item, options, reporter, limiter, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested || externalToken.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (!externalToken.IsCancellationRequested)
            {
                lock (errorGate)
                {
                    errors.Add(ex);
                }

                batchCancellation.Cancel();
            }
            finally
            {
                if (acquired)
                {
                    ReleaseGlobalSlot();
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
            Exception lastError = null;
            foreach (string url in ResolveCandidates(item, options))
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
                        reporter.BeginAttempt(item, url);
                        await DownloadFromUrlAsync(item, url, tempPath, options, reporter, limiter, ct).ConfigureAwait(false);
                        if (!item.MatchesFile(tempPath, false))
                        {
                            TryDelete(tempPath);
                            DeleteParts(tempPath);
                            throw new IOException("downloaded file failed size or hash validation: " + url);
                        }

                        MoveIntoPlace(item, fullPath, tempPath);
                        DeleteParts(tempPath);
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
                        if (IsSourceGone(ex) || ex is SourceSpeedException)
                        {
                            break;
                        }

                        if (NetWatch.IsOffline(ex))
                        {
                            if (options != null && options.OfflineWait != null)
                            {
                                bool waitTimedOut = false;
                                reporter.BeginOfflineWait();
                                try
                                {
                                    await options.OfflineWait(ex, ct).ConfigureAwait(false);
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

                                attempts++;
                                if (attempts >= MaxAttemptsPerUrl)
                                {
                                    break;
                                }

                                continue;
                            }

                            throw;
                        }

                        attempts++;
                        if (attempts >= MaxAttemptsPerUrl)
                        {
                            break;
                        }
                    }
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private async Task DownloadFromUrlAsync(DownloadItem item, string url, string tempPath, DownloadOptions options, ProgressReporter reporter, SpeedLimiter limiter, CancellationToken ct)
        {
            long existing = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;

            RangeStreamResult probe = await OpenRangeStreamWithTimeoutAsync(url, existing, -1, ct).ConfigureAwait(false);
            try
            {
                if (probe.StatusCode == 416)
                {
                    // 临时文件可能已完整，交给落盘前校验判定
                    return;
                }

                EnsureNotHtml(item, probe);

                if (probe.StatusCode == 200)
                {
                    // 服务端无视 Range，丢弃旧临时文件全量重写
                    existing = 0;
                    DeleteParts(tempPath);
                    reporter.Restart(item);
                }
                else if (probe.AcceptsRanges && probe.TotalLength > existing)
                {
                    long remaining = probe.TotalLength - existing;
                    int segments = (int)Math.Min(MaxSegments, remaining / SegmentGranularityBytes);
                    if (remaining >= MinSegmentBytes && segments >= 2)
                    {
                        long totalLength = probe.TotalLength;
                        probe.Stream.Dispose();
                        await DownloadSegmentsAsync(item, url, tempPath, existing, totalLength, segments, options, reporter, limiter, ct).ConfigureAwait(false);
                        return;
                    }
                }

                bool append = probe.StatusCode == 206 && existing > 0;
                await CopyToFileAsync(item, probe.Stream, tempPath, append, options, reporter, limiter, ct).ConfigureAwait(false);
            }
            finally
            {
                if (probe.Stream != null)
                {
                    probe.Stream.Dispose();
                }
            }
        }

        private async Task DownloadSegmentsAsync(DownloadItem item, string url, string tempPath, long start, long total, int segments, DownloadOptions options, ProgressReporter reporter, SpeedLimiter limiter, CancellationToken ct)
        {
            long remaining = total - start;
            long baseLength = remaining / segments;
            long extra = remaining % segments;
            var lengths = new long[segments];
            var tasks = new List<Task>();
            long offset = start;
            for (int i = 0; i < segments; i++)
            {
                long length = baseLength + (i < extra ? 1 : 0);
                lengths[i] = length;
                tasks.Add(DownloadSegmentAsync(item, url, PartPath(tempPath, i), offset, length, options, reporter, limiter, ct));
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

        private async Task DownloadSegmentAsync(DownloadItem item, string url, string partPath, long start, long length, DownloadOptions options, ProgressReporter reporter, SpeedLimiter limiter, CancellationToken ct)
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

                await CopyToFileAsync(item, result.Stream, partPath, have > 0, options, reporter, limiter, ct).ConfigureAwait(false);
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
                    // 等响应头超时按普通错误换源处理；用 IOException 避免被 NetWatch.IsOffline 归入断网族
                    throw new IOException("no response headers within " + (int)HeaderTimeout.TotalSeconds + "s: " + url);
                }
            }
        }

        private async Task CopyToFileAsync(DownloadItem item, Stream source, string path, bool append, DownloadOptions options, ProgressReporter reporter, SpeedLimiter limiter, CancellationToken ct)
        {
            var buffer = new byte[BufferBytes];
            using (var file = new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, BufferBytes, true))
            {
                long windowStart = Stopwatch.GetTimestamp();
                long windowBytes = 0;
                while (true)
                {
                    if (options != null && options.Checkpoint != null)
                    {
                        long beforePause = Stopwatch.GetTimestamp();
                        options.Checkpoint();
                        // 暂停期间不产生数据，把暂停时长从窗口里扣除，否则长暂停被误判成低速
                        windowStart += Stopwatch.GetTimestamp() - beforePause;
                    }

                    int read = await ReadWithStallGuardAsync(source, buffer, ct).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    await file.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                    reporter.Add(item, read);

                    long beforeLimit = Stopwatch.GetTimestamp();
                    await limiter.WaitAsync(read, ct).ConfigureAwait(false);
                    // 限速等待是用户设定，不算网络慢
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

        private static async Task<int> ReadWithStallGuardAsync(Stream source, byte[] buffer, CancellationToken ct)
        {
            Task<int> readTask = source.ReadAsync(buffer, 0, buffer.Length, ct);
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
                // .NET Framework 的响应流读取不理会取消令牌，取消时表现为 IOException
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

        // 主备地址逐个展开再合并去重：只展开首地址会丢掉调用方给出的备用地址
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
                // 目标已被其他进程写好且校验通过，直接接受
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

        private sealed class ProgressReporter : IDisposable
        {
            // 未知大小按 256 KiB 估算，均值下限 64 KiB
            private const int IntervalMilliseconds = 700;

            private readonly Downloader _owner;
            private readonly long _knownBytes;
            private readonly int _unknownCount;
            private readonly Timer _timer;
            private readonly object _gate = new object();
            private readonly Dictionary<string, long> _itemBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            private readonly Action<bool> _offlineWaitChanged;
            private long _received;
            private long _lastReceived;
            private string _currentSource = string.Empty;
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

                    long current = CurrentBytes(item);
                    _itemBytes[TempPath(item)] = current;
                    received += current;
                }

                _knownBytes = known;
                _unknownCount = unknown;
                _received = received;
                _lastReceived = received;
                _timer = new Timer(Tick, null, IntervalMilliseconds, IntervalMilliseconds);
            }

            public void BeginAttempt(DownloadItem item, string url)
            {
                string path = TempPath(item);
                long current = CurrentBytes(item);
                lock (_gate)
                {
                    long reported;
                    Uri uri;
                    _currentSource = Uri.TryCreate(url, UriKind.Absolute, out uri) ? uri.Host : string.Empty;
                    _itemBytes.TryGetValue(path, out reported);
                    _itemBytes[path] = current;
                    Interlocked.Add(ref _received, current - reported);
                    Interlocked.Exchange(ref _lastReceived, Interlocked.Read(ref _received));
                }
            }

            public void Restart(DownloadItem item)
            {
                string path = TempPath(item);
                lock (_gate)
                {
                    long reported;
                    _itemBytes.TryGetValue(path, out reported);
                    _itemBytes[path] = 0;
                    Interlocked.Add(ref _received, -reported);
                }
            }

            public void Add(DownloadItem item, long bytes)
            {
                string path = TempPath(item);
                lock (_gate)
                {
                    long reported;
                    _itemBytes.TryGetValue(path, out reported);
                    _itemBytes[path] = reported + bytes;
                    Interlocked.Add(ref _received, bytes);
                }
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

            private static string TempPath(DownloadItem item)
            {
                return Path.GetFullPath(item.LocalPath) + ".mltmp";
            }

            private static long CurrentBytes(DownloadItem item)
            {
                string path = TempPath(item);
                long bytes = FileLength(path);
                for (int i = 0; i < MaxSegments; i++)
                {
                    bytes += FileLength(PartPath(path, i));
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
                string source;
                lock (_gate)
                {
                    if (_offlineWaitCount > 0)
                    {
                        Interlocked.Exchange(ref _lastReceived, received);
                        return;
                    }

                    source = _currentSource;
                }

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
