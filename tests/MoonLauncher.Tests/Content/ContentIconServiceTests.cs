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
            public readonly Dictionary<string, byte[]> Bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public readonly Dictionary<string, Exception> Errors = new Dictionary<string, Exception>(StringComparer.Ordinal);
            public int GetBytesCalls { get; private set; }

            public Task<byte[]> GetBytesAsync(string url)
            {
                GetBytesCalls++;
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

                return Task.FromResult(bytes);
            }

            public Task<JNode> GetJsonAsync(string url)
            {
                throw new NotSupportedException();
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }

            public Task<string> GetStringAsync(string url)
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

            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
            {
                throw new NotSupportedException();
            }
        }
    }
}
