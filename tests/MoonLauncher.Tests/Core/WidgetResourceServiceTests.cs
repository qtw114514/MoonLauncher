using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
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
        public async Task BlocksUnauthorizedHttpWildcardPortAndLookalikeHosts()
        {
            var allowed = new List<string> { "launchercontent.mojang.com" };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://launchercontent.mojang.com.evil.test/a.png", allowed, 60, false, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("http://launchercontent.mojang.com/a.png", allowed, 60, false, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://launchercontent.mojang.com:8443/a.png", allowed, 60, false, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://user:pw@launchercontent.mojang.com/a.png", allowed, 60, false, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://launchercontent.mojang.com/a.png#frag", allowed, 60, false, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                _service.FetchImageAsync("https://sub.launchercontent.mojang.com/a.png", new List<string> { "*.launchercontent.mojang.com" }, 60, false, CancellationToken.None));
            Assert.Equal(0, _http.Requests);
        }

        [Fact]
        public async Task ExtractsScalarPathsAndBoundedLists()
        {
            string json = "{\"entries\":[" +
                "{\"title\":\"One\",\"playPageImage\":{\"url\":\"/images/one.png\"},\"count\":42,\"flag\":true,\"empty\":null}," +
                "{\"title\":\"Two\",\"playPageImage\":{\"url\":\"/images/two.png\"}}," +
                "{\"title\":\"Three\",\"playPageImage\":{\"url\":\"/images/three.png\"}}]}";
            _http.Map(JsonUrl, Encoding.UTF8.GetBytes(json));
            var scalars = new Dictionary<string, string>
            {
                { "title", "entries[0].title" },
                { "img", "entries[0].playPageImage.url" },
                { "count", "entries[0].count" },
                { "flag", "entries[0].flag" },
                { "null", "entries[0].empty" },
                { "missing", "entries[5].title" },
                { "wrongType", "entries[0].title.foo" },
            };
            var lists = new Dictionary<string, WidgetListExtractDefinition>
            {
                {
                    "items",
                    new WidgetListExtractDefinition
                    {
                        Path = "entries",
                        MaxItems = 2,
                        Fields = new Dictionary<string, string> { { "title", "title" } },
                    }
                },
            };

            WidgetFetchResult result = await _service.FetchJsonAsync(
                JsonUrl, scalars, lists, new List<string> { "launchercontent.mojang.com" }, 60, false, CancellationToken.None);

            Assert.Equal("One", result.Values["title"]);
            Assert.Equal("/images/one.png", result.Values["img"]);
            Assert.Equal("42", result.Values["count"]);
            Assert.Equal("True", result.Values["flag"]);
            Assert.Equal(string.Empty, result.Values["null"]);
            Assert.Equal(string.Empty, result.Values["missing"]);
            Assert.Equal(string.Empty, result.Values["wrongType"]);
            Assert.Equal(2, result.Lists["items"].Count);
            Assert.Equal("One", result.Lists["items"][0]["title"]);
            Assert.Equal("Two", result.Lists["items"][1]["title"]);
            Assert.Equal("https://launchercontent.mojang.com/images/one.png", WidgetResourceService.ResolveRelativeUrl(JsonUrl, result.Values["img"]));
        }

        [Fact]
        public async Task FetchTextExtractsRegexAndEnforcesTimeout()
        {
            const string url = "https://www.minecraft.net/articles";
            _http.Map(url, Encoding.UTF8.GetBytes("<html><h1>Latest Drop</h1><p>Summary line</p></html>"));
            var rules = new Dictionary<string, WidgetRegexExtractDefinition>
            {
                { "title", new WidgetRegexExtractDefinition { Regex = "<h1>([^<]+)</h1>", Group = 1 } },
                { "summary", new WidgetRegexExtractDefinition { Regex = "<p>([^<]+)</p>", Group = 1 } },
                { "missing", new WidgetRegexExtractDefinition { Regex = "<h2>([^<]+)</h2>", Group = 1 } },
            };

            WidgetFetchResult result = await _service.FetchTextAsync(
                url, rules, new List<string> { "www.minecraft.net" }, 60, false, CancellationToken.None);

            Assert.Equal("Latest Drop", result.Values["title"]);
            Assert.Equal("Summary line", result.Values["summary"]);
            Assert.Equal(string.Empty, result.Values["missing"]);

            const string evilUrl = "https://www.minecraft.net/redos";
            _http.Map(evilUrl, Encoding.UTF8.GetBytes(new string('a', 40) + "!"));
            var evilRules = new Dictionary<string, WidgetRegexExtractDefinition>
            {
                { "bad", new WidgetRegexExtractDefinition { Regex = "(a+)+$", Group = 0 } },
            };

            await Assert.ThrowsAsync<RegexMatchTimeoutException>(() =>
                _service.FetchTextAsync(evilUrl, evilRules, new List<string> { "www.minecraft.net" }, 60, true, CancellationToken.None));
        }

        [Fact]
        public async Task UsesCacheWithinTtlSupportsBypassAndRefreshesAfterExpiry()
        {
            var allowed = new List<string> { "launchercontent.mojang.com" };
            _http.Map(JsonUrl, Encoding.UTF8.GetBytes("{\"v\":\"one\"}"));
            var extract = new Dictionary<string, string> { { "v", "v" } };

            WidgetFetchResult first = await _service.FetchJsonAsync(JsonUrl, extract, null, allowed, 3600, false, CancellationToken.None);
            _http.Map(JsonUrl, Encoding.UTF8.GetBytes("{\"v\":\"two\"}"));
            WidgetFetchResult cached = await _service.FetchJsonAsync(JsonUrl, extract, null, allowed, 3600, false, CancellationToken.None);
            Assert.Equal("one", first.Values["v"]);
            Assert.Equal("one", cached.Values["v"]);
            Assert.Equal(1, _http.Requests);

            WidgetFetchResult bypassed = await _service.FetchJsonAsync(JsonUrl, extract, null, allowed, 3600, true, CancellationToken.None);
            Assert.Equal("two", bypassed.Values["v"]);
            Assert.Equal(2, _http.Requests);

            _http.Map(JsonUrl, Encoding.UTF8.GetBytes("{\"v\":\"three\"}"));
            string cacheFile = Directory.GetFiles(Path.Combine(_dir, "cache"))[0];
            File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow.AddHours(-2));
            WidgetFetchResult refreshed = await _service.FetchJsonAsync(JsonUrl, extract, null, allowed, 3600, false, CancellationToken.None);
            Assert.Equal("three", refreshed.Values["v"]);
            Assert.Equal(3, _http.Requests);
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
