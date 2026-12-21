using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Plugins;
using Xunit;

namespace MoonLauncher.Tests.Core
{
    public sealed class WidgetResourceServiceTests : IDisposable
    {
        private const string JsonUrl = "https://launchercontent.mojang.com/news.json";
        private readonly string _dir;
        private readonly FakeHttp _http;
        private readonly WidgetResourceService _service;

        public WidgetResourceServiceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-widget-res-" + Guid.NewGuid().ToString("N"));
            _http = new FakeHttp();
            _service = new WidgetResourceService(new Downloader(_http, null), Path.Combine(_dir, "cache"), FakeDownloadAsync);
        }

        private async Task<string> FakeDownloadAsync(DownloadItem item, DownloadOptions options, CancellationToken cancellationToken)
        {
            RangeStreamResult result = await _http.OpenRangeStreamAsync(item.Urls[0], 0, -1, cancellationToken);
            using (result.Stream)
            using (var file = new FileStream(item.LocalPath, FileMode.Create, FileAccess.Write))
            {
                await result.Stream.CopyToAsync(file, 81920, cancellationToken);
            }

            return item.LocalPath;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task BlocksUnauthorizedAndLookalikeDomains()
        {
            var allowed = new List<string> { "launchercontent.mojang.com" };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://launchercontent.mojang.com.evil.test/a.png", allowed, 60, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://evil.test/a.png", allowed, 60, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://user:pw@launchercontent.mojang.com/a.png", allowed, 60, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("ftp://launchercontent.mojang.com/a.png", allowed, 60, CancellationToken.None));
            Assert.Equal(0, _http.Requests);
        }

        [Fact]
        public async Task WildcardAllowsSubdomainsButNotRootOrLookalikes()
        {
            var allowed = new List<string> { "*.mojang.com" };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://mojang.com/a.png", allowed, 60, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://notmojang.com/a.png", allowed, 60, CancellationToken.None));

            _http.Map("https://cdn.mojang.com/a.png", new byte[] { 137, 80, 78, 71 });
            byte[] bytes = await _service.FetchImageAsync("https://cdn.mojang.com/a.png", allowed, 60, CancellationToken.None);
            Assert.Equal(new byte[] { 137, 80, 78, 71 }, bytes);
        }

        [Fact]
        public async Task ExtractsDotPathsArraysAndResolvesRelativeImageUrl()
        {
            string json = "{\"entries\":[{\"title\":\"Hello\",\"playPageImage\":{\"url\":\"/images/card.png\"},\"count\":42,\"flag\":true,\"empty\":null}]}";
            _http.Map(JsonUrl, Encoding.UTF8.GetBytes(json));
            var extract = new Dictionary<string, string>
            {
                { "title", "entries[0].title" },
                { "img", "entries[0].playPageImage.url" },
                { "count", "entries[0].count" },
                { "flag", "entries[0].flag" },
                { "null", "entries[0].empty" },
                { "missing", "entries[3].title" },
                { "wrongType", "entries[0].title.foo" }
            };

            IDictionary<string, string> fields = await _service.FetchFieldsAsync(
                JsonUrl, extract, new List<string> { "launchercontent.mojang.com" }, 60, CancellationToken.None);

            Assert.Equal("Hello", fields["title"]);
            Assert.Equal("https://launchercontent.mojang.com/images/card.png", fields["img"]);
            Assert.Equal("42", fields["count"]);
            Assert.Equal("True", fields["flag"]);
            Assert.Equal(string.Empty, fields["null"]);
            Assert.Equal(string.Empty, fields["missing"]);
            Assert.Equal(string.Empty, fields["wrongType"]);
            Assert.Equal(extract.Count, fields.Count);
        }

        [Fact]
        public async Task UsesCacheWithinTtlAndRefreshesAfterExpiry()
        {
            var allowed = new List<string> { "localhost:8080" };
            const string url = "http://localhost:8080/news.json";
            _http.Map(url, Encoding.UTF8.GetBytes("{\"v\":\"one\"}"));
            var extract = new Dictionary<string, string> { { "v", "v" } };

            IDictionary<string, string> first = await _service.FetchFieldsAsync(url, extract, allowed, 3600, CancellationToken.None);
            _http.Map(url, Encoding.UTF8.GetBytes("{\"v\":\"two\"}"));
            IDictionary<string, string> cached = await _service.FetchFieldsAsync(url, extract, allowed, 3600, CancellationToken.None);
            Assert.Equal("one", first["v"]);
            Assert.Equal("one", cached["v"]);
            Assert.Equal(1, _http.Requests);

            string cacheFile = Directory.GetFiles(Path.Combine(_dir, "cache"))[0];
            File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow.AddHours(-2));
            IDictionary<string, string> refreshed = await _service.FetchFieldsAsync(url, extract, allowed, 3600, CancellationToken.None);
            Assert.Equal("two", refreshed["v"]);
            Assert.Equal(2, _http.Requests);
        }

        private sealed class FakeHttp : IHttpClient
        {
            private readonly Dictionary<string, byte[]> _routes = new Dictionary<string, byte[]>();
            public int Requests;

            public void Map(string url, byte[] content)
            {
                _routes[url] = content;
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                byte[] content;
                if (!_routes.TryGetValue(url, out content))
                {
                    throw new InvalidOperationException("No route for " + url);
                }

                Requests++;
                return Task.FromResult(new RangeStreamResult(new MemoryStream(content), 200, content.Length, false, "application/octet-stream"));
            }

            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }
    }
}
