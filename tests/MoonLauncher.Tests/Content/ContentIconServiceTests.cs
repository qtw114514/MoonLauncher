using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class ContentIconServiceTests
    {
        [Fact]
        public async Task SecondFetchOfSameUrlHitsCacheWithoutDownloading()
        {
            var http = new FakeIconHttp();
            http.Bytes["https://example.test/a.png"] = new byte[] { 1, 2, 3 };
            var service = new ContentIconService(http);

            byte[] first = await service.FetchAsync("https://example.test/a.png", CancellationToken.None);
            byte[] second = await service.FetchAsync("https://example.test/a.png", CancellationToken.None);

            Assert.Equal(new byte[] { 1, 2, 3 }, first);
            Assert.Same(first, second);
            Assert.Equal(1, http.GetBytesCalls);
        }

        [Fact]
        public async Task FailedUrlIsBlacklistedAndNotRequestedAgain()
        {
            var http = new FakeIconHttp();
            http.Errors["https://example.test/bad.png"] = new HttpStatusException(404, "https://example.test/bad.png", string.Empty);
            var service = new ContentIconService(http);

            byte[] first = await service.FetchAsync("https://example.test/bad.png", CancellationToken.None);
            byte[] second = await service.FetchAsync("https://example.test/bad.png", CancellationToken.None);

            Assert.Null(first);
            Assert.Null(second);
            Assert.Equal(1, http.GetBytesCalls);
        }

        [Fact]
        public async Task FailedIconIsRetriedAfterFailureCooldown()
        {
            string url = "https://example.test/retry-icon.png";
            var http = new FakeIconHttp();
            http.Errors[url] = new System.IO.IOException("boom");
            var service = new ContentIconService(http);

            Assert.Null(await service.FetchAsync(url, CancellationToken.None));
            Assert.Null(await service.FetchAsync(url, CancellationToken.None));
            Assert.Equal(1, http.GetUrlCalls(url));

            TimeSpan previous = MoonLauncher.Core.Content.ContentIconService.FailureCooldown;
            try
            {
                MoonLauncher.Core.Content.ContentIconService.FailureCooldown = TimeSpan.Zero;
                var http2 = new FakeIconHttp();
                http2.Errors[url] = new System.IO.IOException("boom");
                var service2 = new ContentIconService(http2);
                Assert.Null(await service2.FetchAsync(url, CancellationToken.None));
                Assert.Null(await service2.FetchAsync(url, CancellationToken.None));
                Assert.Equal(2, http2.GetUrlCalls(url));
            }
            finally
            {
                MoonLauncher.Core.Content.ContentIconService.FailureCooldown = previous;
            }
        }

        [Fact]
        public async Task EmptyResponseTreatedAsFailure()
        {
            var http = new FakeIconHttp();
            http.Bytes["https://example.test/empty.png"] = new byte[0];
            var service = new ContentIconService(http);

            byte[] first = await service.FetchAsync("https://example.test/empty.png", CancellationToken.None);
            byte[] second = await service.FetchAsync("https://example.test/empty.png", CancellationToken.None);

            Assert.Null(first);
            Assert.Null(second);
            Assert.Equal(1, http.GetBytesCalls);
        }

        [Fact]
        public async Task CacheEvictsLeastRecentlyUsedBytesAboveSixteenMebibytes()
        {
            const string firstUrl = "https://example.test/first.png";
            const string secondUrl = "https://example.test/second.png";
            const string thirdUrl = "https://example.test/third.png";
            var http = new FakeIconHttp();
            http.Bytes[firstUrl] = new byte[6 * 1024 * 1024];
            http.Bytes[secondUrl] = new byte[6 * 1024 * 1024];
            http.Bytes[thirdUrl] = new byte[6 * 1024 * 1024];
            var service = new ContentIconService(http);

            await service.FetchAsync(firstUrl, CancellationToken.None);
            await service.FetchAsync(secondUrl, CancellationToken.None);
            await service.FetchAsync(firstUrl, CancellationToken.None);
            await service.FetchAsync(thirdUrl, CancellationToken.None);
            await service.FetchAsync(secondUrl, CancellationToken.None);
            await service.FetchAsync(thirdUrl, CancellationToken.None);

            Assert.Equal(4, http.GetBytesCalls);
            Assert.Equal(1, http.GetUrlCalls(firstUrl));
            Assert.Equal(2, http.GetUrlCalls(secondUrl));
            Assert.Equal(1, http.GetUrlCalls(thirdUrl));
        }

        [Fact]
        public async Task FailedUrlHistoryHasABoundedCapacity()
        {
            const int failureCapacity = 1024;
            var http = new FakeIconHttp();
            var service = new ContentIconService(http);
            for (int i = 0; i <= failureCapacity; i++)
            {
                string url = "https://example.test/failure-" + i + ".png";
                http.Errors[url] = new HttpStatusException(404, url, string.Empty);
                Assert.Null(await service.FetchAsync(url, CancellationToken.None));
            }

            string oldest = "https://example.test/failure-0.png";
            string newest = "https://example.test/failure-" + failureCapacity + ".png";
            int calls = http.GetBytesCalls;
            Assert.Null(await service.FetchAsync(oldest, CancellationToken.None));
            Assert.Equal(calls + 1, http.GetBytesCalls);
            Assert.Null(await service.FetchAsync(newest, CancellationToken.None));
            Assert.Equal(calls + 1, http.GetBytesCalls);
        }

        [Fact]
        public async Task ConcurrentFetchesOfSameUrlShareOneRequest()
        {
            const string url = "https://example.test/shared.png";
            var release = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var http = new FakeIconHttp { BytesHandler = requestUrl => release.Task };
            var service = new ContentIconService(http);

            Task<byte[]> first = service.FetchAsync(url, CancellationToken.None);
            Task<byte[]> second = service.FetchAsync(url, CancellationToken.None);
            release.SetResult(new byte[] { 4, 5, 6 });
            byte[][] results = await Task.WhenAll(first, second);

            Assert.Same(results[0], results[1]);
            Assert.Equal(new byte[] { 4, 5, 6 }, results[0]);
            Assert.Equal(1, http.GetBytesCalls);
        }

        [Fact]
        public async Task CancellingOneSharedCallerLeavesOtherCallerRunning()
        {
            const string url = "https://example.test/shared-cancellation.png";
            var release = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var http = new FakeIconHttp { BytesHandler = requestUrl => release.Task };
            var service = new ContentIconService(http);
            var cts = new CancellationTokenSource();
            Task<byte[]> cancelled = service.FetchAsync(url, cts.Token);
            Task<byte[]> waiting = service.FetchAsync(url, CancellationToken.None);
            try
            {
                cts.Cancel();
                Task observed = await Task.WhenAny(cancelled, Task.Delay(TimeSpan.FromSeconds(10)));
                Assert.Same(cancelled, observed);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
                Assert.False(waiting.IsCompleted);

                release.SetResult(new byte[] { 7, 8 });
                Assert.Equal(new byte[] { 7, 8 }, await waiting);
                Assert.Equal(1, http.GetBytesCalls);
            }
            finally
            {
                release.TrySetResult(new byte[] { 7, 8 });
                cts.Dispose();
            }
        }

        [Fact]
        public async Task CancelledQueuedRequestDoesNotBlockItsReplacement()
        {
            const string queuedUrl = "https://example.test/queued.png";
            var allSlotsUsed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int started = 0;
            var http = new FakeIconHttp
            {
                BytesHandler = async url =>
                {
                    if (url.IndexOf("/active-", StringComparison.Ordinal) >= 0)
                    {
                        if (Interlocked.Increment(ref started) == 8)
                        {
                            allSlotsUsed.TrySetResult(true);
                        }

                        await release.Task;
                    }

                    return new byte[] { 3 };
                }
            };
            var service = new ContentIconService(http);
            var active = new Task<byte[]>[8];
            for (int i = 0; i < active.Length; i++)
            {
                active[i] = service.FetchAsync("https://example.test/active-" + i + ".png", CancellationToken.None);
            }

            await allSlotsUsed.Task;
            var cts = new CancellationTokenSource();
            Task<byte[]> queued = service.FetchAsync(queuedUrl, cts.Token);
            try
            {
                cts.Cancel();
                Task observed = await Task.WhenAny(queued, Task.Delay(TimeSpan.FromSeconds(10)));
                Assert.Same(queued, observed);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
                Assert.Equal(0, http.GetUrlCalls(queuedUrl));

                Task<byte[]> replacement = service.FetchAsync(queuedUrl, CancellationToken.None);
                release.SetResult(true);
                await Task.WhenAll(active);
                Assert.Equal(new byte[] { 3 }, await replacement);
                Assert.Equal(1, http.GetUrlCalls(queuedUrl));
                Assert.Equal(8, http.MaxConcurrentCalls);
            }
            finally
            {
                release.TrySetResult(true);
                cts.Dispose();
            }
        }

        [Fact]
        public async Task DistinctFetchesUseAtMostEightConcurrentRequests()
        {
            var allSlotsUsed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int started = 0;
            var http = new FakeIconHttp
            {
                BytesHandler = async url =>
                {
                    if (Interlocked.Increment(ref started) == 8)
                    {
                        allSlotsUsed.TrySetResult(true);
                    }

                    await release.Task;
                    return new byte[] { 1 };
                }
            };
            var service = new ContentIconService(http);
            var fetches = new Task<byte[]>[20];
            for (int i = 0; i < fetches.Length; i++)
            {
                fetches[i] = service.FetchAsync("https://example.test/concurrent-" + i + ".png", CancellationToken.None);
            }

            Task startedSignal = await Task.WhenAny(allSlotsUsed.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            Assert.Same(allSlotsUsed.Task, startedSignal);
            Assert.Equal(8, http.MaxConcurrentCalls);
            release.SetResult(true);
            await Task.WhenAll(fetches);
            Assert.Equal(8, http.MaxConcurrentCalls);
            Assert.Equal(20, http.GetBytesCalls);
        }

        [Fact]
        public async Task EmptyUrlSkippedWithoutRequest()
        {
            var http = new FakeIconHttp();
            var service = new ContentIconService(http);

            Assert.Null(await service.FetchAsync(null, CancellationToken.None));
            Assert.Null(await service.FetchAsync(string.Empty, CancellationToken.None));
            Assert.Equal(0, http.GetBytesCalls);
        }

        private sealed class FakeIconHttp : IHttpClient
        {
            private readonly Dictionary<string, int> _urlCalls = new Dictionary<string, int>(StringComparer.Ordinal);
            private int _activeCalls;
            private int _getBytesCalls;
            private int _maxConcurrentCalls;

            public readonly Dictionary<string, byte[]> Bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public readonly Dictionary<string, Exception> Errors = new Dictionary<string, Exception>(StringComparer.Ordinal);
            public Func<string, Task<byte[]>> BytesHandler { get; set; }
            public int GetBytesCalls { get { return _getBytesCalls; } }
            public int MaxConcurrentCalls { get { return _maxConcurrentCalls; } }

            public int GetUrlCalls(string url)
            {
                int calls;
                return _urlCalls.TryGetValue(url, out calls) ? calls : 0;
            }

            public Task<byte[]> GetBytesAsync(string url)
            {
                return GetBytesAsync(url, CancellationToken.None);
            }

            public async Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref _getBytesCalls);
                lock (_urlCalls)
                {
                    int calls;
                    _urlCalls.TryGetValue(url, out calls);
                    _urlCalls[url] = calls + 1;
                }

                int active = Interlocked.Increment(ref _activeCalls);
                int previous;
                do
                {
                    previous = _maxConcurrentCalls;
                    if (active <= previous)
                    {
                        break;
                    }
                }
                while (Interlocked.CompareExchange(ref _maxConcurrentCalls, active, previous) != previous);

                try
                {
                    if (BytesHandler != null)
                    {
                        return await BytesHandler(url);
                    }

                    Exception error;
                    if (Errors.TryGetValue(url, out error))
                    {
                        throw error;
                    }

                    byte[] bytes;
                    if (!Bytes.TryGetValue(url, out bytes))
                    {
                        throw new InvalidOperationException("no fake bytes for " + url);
                    }

                    return bytes;
                }
                finally
                {
                    Interlocked.Decrement(ref _activeCalls);
                }
            }

            public Task<JNode> GetJsonAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }
        }
    }
}
