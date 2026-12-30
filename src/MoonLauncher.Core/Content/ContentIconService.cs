using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Content
{
    // 图标 URL 可能重复出现在多行结果里；失败 URL 不重试
    public sealed class ContentIconService
    {
        private const int CacheCapacityBytes = 16 * 1024 * 1024;
        private const int FailedUrlCapacity = 1024;
        private const int ConcurrentRequestCapacity = 8;
        private const int IconTimeoutMilliseconds = 8000;
        private readonly object _sync = new object();
        private readonly IHttpClient _http;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly SemaphoreSlim _requestSlots = new SemaphoreSlim(ConcurrentRequestCapacity, ConcurrentRequestCapacity);
        private readonly Dictionary<string, LinkedListNode<CacheEntry>> _cache =
            new Dictionary<string, LinkedListNode<CacheEntry>>(StringComparer.Ordinal);
        private readonly LinkedList<CacheEntry> _cacheOrder = new LinkedList<CacheEntry>();
        internal static TimeSpan FailureCooldown = TimeSpan.FromSeconds(60);
        private readonly Dictionary<string, DateTime> _failed = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly LinkedList<string> _failedOrder = new LinkedList<string>();
        private readonly Dictionary<string, IconRequest> _inflight =
            new Dictionary<string, IconRequest>(StringComparer.Ordinal);
        private int _cacheBytes;

        public ContentIconService(IHttpClient http)
            : this(http, http is NetHttpClient ? ((NetHttpClient)http).Settings : null)
        {
        }

        public ContentIconService(IHttpClient http, MoonLauncher.Core.Settings.Settings settings)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            _http = http;
            _settings = settings;
        }

        public async Task<byte[]> FetchAsync(string url, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(url))
            {
                return null;
            }

            ct.ThrowIfCancellationRequested();
            IconRequest request;
            bool start = false;
            lock (_sync)
            {
                LinkedListNode<CacheEntry> cached;
                if (_cache.TryGetValue(url, out cached))
                {
                    _cacheOrder.Remove(cached);
                    _cacheOrder.AddFirst(cached);
                    return cached.Value.Bytes;
                }

                DateTime failedUntil;
                if (_failed.TryGetValue(url, out failedUntil))
                {
                    if (failedUntil > DateTime.UtcNow) return null;
                    _failed.Remove(url);
                    _failedOrder.Remove(url);
                }

                if (!_inflight.TryGetValue(url, out request) || request.Cancellation.IsCancellationRequested)
                {
                    request = new IconRequest();
                    _inflight[url] = request;
                    start = true;
                }

                request.Waiters++;
            }

            if (start)
            {
                _ = FetchAndCacheAsync(url, request);
            }

            try
            {
                return await WaitForCallerAsync(request, ct).ConfigureAwait(false);
            }
            finally
            {
                ReleaseWaiter(url, request);
            }
        }

        private static async Task<byte[]> WaitForCallerAsync(IconRequest request, CancellationToken ct)
        {
            if (!ct.CanBeCanceled)
            {
                return await request.Completion.Task.ConfigureAwait(false);
            }

            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ct.Register(() => cancelled.TrySetResult(true)))
            {
                Task completed = await Task.WhenAny(request.Completion.Task, cancelled.Task).ConfigureAwait(false);
                if (completed == cancelled.Task)
                {
                    ct.ThrowIfCancellationRequested();
                }
            }

            return await request.Completion.Task.ConfigureAwait(false);
        }

        private void ReleaseWaiter(string url, IconRequest request)
        {
            bool cancel = false;
            lock (_sync)
            {
                request.Waiters--;
                if (request.Waiters == 0 && !request.Completion.Task.IsCompleted)
                {
                    IconRequest current;
                    if (_inflight.TryGetValue(url, out current) && ReferenceEquals(current, request))
                    {
                        _inflight.Remove(url);
                    }

                    cancel = true;
                }
            }

            if (cancel)
            {
                try
                {
                    request.Cancellation.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private async Task FetchAndCacheAsync(string url, IconRequest request)
        {
            bool hasSlot = false;
            CancellationToken ct = request.Cancellation.Token;
            try
            {
                await _requestSlots.WaitAsync(ct).ConfigureAwait(false);
                hasSlot = true;
                byte[] bytes;
                try
                {
                    IList<string> candidates = ResolveIconCandidates(url);
                    bytes = await SourceRacer.GetBytesAsync(
                        _http,
                        candidates,
                        ct,
                        SourceRacer.DefaultStaggerMilliseconds,
                        IconTimeoutMilliseconds).ConfigureAwait(false);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    bytes = null;
                }

                ct.ThrowIfCancellationRequested();
                if (bytes == null || bytes.Length == 0)
                {
                    RememberFailure(url);
                    request.Completion.TrySetResult(null);
                    return;
                }

                Cache(url, bytes);
                request.Completion.TrySetResult(bytes);
            }
            catch (OperationCanceledException ex)
            {
                if (ct.IsCancellationRequested)
                {
                    request.Completion.TrySetCanceled();
                }
                else
                {
                    request.Completion.TrySetException(ex);
                }
            }
            catch (Exception ex)
            {
                request.Completion.TrySetException(ex);
            }
            finally
            {
                lock (_sync)
                {
                    IconRequest current;
                    if (_inflight.TryGetValue(url, out current) && ReferenceEquals(current, request))
                    {
                        _inflight.Remove(url);
                    }
                }

                if (hasSlot)
                {
                    _requestSlots.Release();
                }

                request.Cancellation.Dispose();
            }
        }

        private IList<string> ResolveIconCandidates(string url)
        {
            string mode = _settings == null
                ? MirrorRules.ModeMirrorFirst
                : _settings.GetString("download.modSource", MirrorRules.ModeMirrorFirst);
            IList<string> expanded = new MirrorRules(_settings).Expand(url, mode);
            if (expanded.Count == 0)
            {
                return new List<string> { url };
            }

            return expanded;
        }

        private void Cache(string url, byte[] bytes)
        {
            lock (_sync)
            {
                LinkedListNode<CacheEntry> existing;
                if (_cache.TryGetValue(url, out existing))
                {
                    RemoveCachedLocked(existing);
                }

                if (bytes.Length > CacheCapacityBytes)
                {
                    return;
                }

                var node = new LinkedListNode<CacheEntry>(new CacheEntry(url, bytes));
                _cache.Add(url, node);
                _cacheOrder.AddFirst(node);
                _cacheBytes += bytes.Length;
                while (_cacheBytes > CacheCapacityBytes)
                {
                    RemoveCachedLocked(_cacheOrder.Last);
                }
            }
        }

        private void RemoveCachedLocked(LinkedListNode<CacheEntry> node)
        {
            _cache.Remove(node.Value.Url);
            _cacheOrder.Remove(node);
            _cacheBytes -= node.Value.Bytes.Length;
        }

        private void RememberFailure(string url)
        {
            lock (_sync)
            {
                if (_failed.ContainsKey(url)) return;
                _failed[url] = DateTime.UtcNow.Add(FailureCooldown);
                _failedOrder.AddLast(url);
                if (_failedOrder.Count <= FailedUrlCapacity)
                {
                    return;
                }

                while (_failedOrder.Count > 0)
                {
                    string oldest = _failedOrder.First.Value;
                    _failedOrder.RemoveFirst();
                    if (_failed.Remove(oldest)) break;
                }
            }
        }

        private sealed class IconRequest
        {
            public IconRequest()
            {
                Completion = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                Cancellation = new CancellationTokenSource();
            }

            public TaskCompletionSource<byte[]> Completion { get; private set; }

            public CancellationTokenSource Cancellation { get; private set; }

            public int Waiters { get; set; }
        }

        private sealed class CacheEntry
        {
            public CacheEntry(string url, byte[] bytes)
            {
                Url = url;
                Bytes = bytes;
            }

            public string Url { get; private set; }

            public byte[] Bytes { get; private set; }
        }
    }
}
