using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Plugins;
using Xunit;

namespace MoonLauncher.Tests.Core
{
    public sealed class WidgetResourceSecurityTests : IDisposable
    {
        private readonly string _dir;
        private readonly Downloader _downloader;

        public WidgetResourceSecurityTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-widget-sec-" + Guid.NewGuid().ToString("N"));
            _downloader = new Downloader(new NetHttpClient(), null);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_dir))
                {
                    Directory.Delete(_dir, true);
                }
            }
            catch
            {
            }
        }

        [Fact]
        public void ExactHostRuleDoesNotMatchSubdomainsWildcardsOrCustomPorts()
        {
            var allowed = new List<string> { "Example.COM." };
            Assert.NotNull(WidgetResourceService.ValidateUrl("https://example.com./a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://sub.example.com/a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("http://example.com/a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://example.com:8443/a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://a.example.com/x", new List<string> { "*.example.com" }));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://example.com:8443/a", new List<string> { "example.com:8443" }));
        }

        [Theory]
        [InlineData("127.0.0.1", false)]
        [InlineData("10.1.2.3", false)]
        [InlineData("172.16.0.1", false)]
        [InlineData("172.31.255.255", false)]
        [InlineData("172.32.0.1", true)]
        [InlineData("192.168.1.1", false)]
        [InlineData("192.0.2.1", false)]
        [InlineData("198.18.0.1", false)]
        [InlineData("198.51.100.1", false)]
        [InlineData("203.0.113.1", false)]
        [InlineData("169.254.169.254", false)]
        [InlineData("0.0.0.0", false)]
        [InlineData("224.0.0.1", false)]
        [InlineData("100.64.0.1", false)]
        [InlineData("8.8.8.8", true)]
        [InlineData("::1", false)]
        [InlineData("::", false)]
        [InlineData("fc00::1", false)]
        [InlineData("fe80::1", false)]
        [InlineData("fec0::1", false)]
        [InlineData("ff02::1", false)]
        [InlineData("2001:db8::1", false)]
        [InlineData("64:ff9b::1", false)]
        [InlineData("::ffff:127.0.0.1", false)]
        [InlineData("2606:4700:4700::1111", true)]
        public void PublicUnicastClassification(string ip, bool expected)
        {
            Assert.Equal(expected, WidgetResourceService.IsPublicUnicast(IPAddress.Parse(ip)));
        }

        [Fact]
        public async Task OversizedJsonAndImageLimitsLeaveNoCacheResidue()
        {
            string jsonCache = Path.Combine(_dir, "json-cache");
            var jsonService = new WidgetResourceService(_downloader, jsonCache, async (item, options, ct) =>
            {
                File.WriteAllBytes(item.LocalPath, new byte[512 * 1024 + 1]);
                await Task.CompletedTask;
                return item.LocalPath;
            });

            await Assert.ThrowsAsync<IOException>(() => jsonService.FetchJsonAsync(
                "https://example.com/data.json",
                new Dictionary<string, string> { { "a", "a" } },
                null,
                new List<string> { "example.com" },
                60,
                false,
                CancellationToken.None));
            Assert.False(Directory.Exists(jsonCache) && Directory.GetFiles(jsonCache).Length > 0);

            string imageCache = Path.Combine(_dir, "img-cache");
            var imageService = new WidgetResourceService(_downloader, imageCache, async (item, options, ct) =>
            {
                File.WriteAllBytes(item.LocalPath, new byte[2 * 1024 * 1024 + 1]);
                await Task.CompletedTask;
                return item.LocalPath;
            });

            await Assert.ThrowsAsync<IOException>(() => imageService.FetchImageAsync(
                "https://example.com/big.png",
                new List<string> { "example.com" },
                60,
                false,
                CancellationToken.None));
            Assert.False(Directory.Exists(imageCache) && Directory.GetFiles(imageCache).Length > 0);
        }

        [Fact]
        public async Task HttpPathBlocksUntrustedRedirectAndPrivateDnsAndOversizedStream()
        {
            using (var redirectHandler = new StubMessageHandler(req =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location = new Uri("https://evil.example.com/secret");
                return response;
            }))
            {
                string cacheDir = Path.Combine(_dir, "redirect-cache");
                var service = new WidgetResourceService(
                    _downloader,
                    cacheDir,
                    null,
                    (host, ct) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }),
                    redirectHandler);

                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.FetchImageAsync(
                    "https://cdn.example.com/start.png",
                    new List<string> { "cdn.example.com" },
                    60,
                    false,
                    CancellationToken.None));
                Assert.False(Directory.Exists(cacheDir) && Directory.GetFiles(cacheDir).Length > 0);
            }

            using (var okHandler = new StubMessageHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[16]),
            }))
            {
                var privateDnsService = new WidgetResourceService(
                    _downloader,
                    Path.Combine(_dir, "dns-cache"),
                    null,
                    (host, ct) => Task.FromResult(new[] { IPAddress.Parse("127.0.0.1") }),
                    okHandler);

                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => privateDnsService.FetchImageAsync(
                    "https://cdn.example.com/dns.png",
                    new List<string> { "cdn.example.com" },
                    60,
                    false,
                    CancellationToken.None));
            }

            using (var hugeHandler = new StubMessageHandler(req => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[512 * 1024 + 64]),
            }))
            {
                string chunkCache = Path.Combine(_dir, "chunk-cache");
                var hugeService = new WidgetResourceService(
                    _downloader,
                    chunkCache,
                    null,
                    (host, ct) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }),
                    hugeHandler);

                await Assert.ThrowsAsync<IOException>(() => hugeService.FetchJsonAsync(
                    "https://cdn.example.com/big.json",
                    new Dictionary<string, string> { { "a", "a" } },
                    null,
                    new List<string> { "cdn.example.com" },
                    60,
                    false,
                    CancellationToken.None));
                Assert.False(Directory.Exists(chunkCache) && Directory.GetFiles(chunkCache).Length > 0);
            }
        }

        private sealed class StubMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _factory;

            public StubMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> factory)
            {
                _factory = factory;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_factory(request));
            }
        }
    }
}
