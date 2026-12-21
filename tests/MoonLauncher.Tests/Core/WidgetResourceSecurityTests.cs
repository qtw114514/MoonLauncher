using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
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
        public void ExactRuleDoesNotMatchSubdomainsAndNormalizesTrailingDotAndCase()
        {
            var allowed = new List<string> { "Example.COM." };
            Assert.NotNull(WidgetResourceService.ValidateUrl("https://example.com./a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://sub.example.com/a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://notexample.com/a.png", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://example.com.evil.test/a.png", allowed));
        }

        [Fact]
        public void WildcardMatchesSubdomainsOnly()
        {
            var allowed = new List<string> { "*.example.com" };
            Assert.NotNull(WidgetResourceService.ValidateUrl("https://a.example.com/x", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://example.com/x", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://badexample.com/x", allowed));
        }

        [Fact]
        public void PortPolicyAllowsDefaultPortsOrExplicitRulePortOnly()
        {
            var bare = new List<string> { "example.com" };
            Assert.NotNull(WidgetResourceService.ValidateUrl("http://example.com:80/a", bare));
            Assert.NotNull(WidgetResourceService.ValidateUrl("https://example.com:443/a", bare));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("http://example.com:8080/a", bare));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://example.com:8443/a", bare));

            var explicitRule = new List<string> { "example.com:8443" };
            Assert.NotNull(WidgetResourceService.ValidateUrl("https://example.com:8443/a", explicitRule));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://example.com:443/a", explicitRule));
        }

        [Fact]
        public void RedirectTargetsToLoopbackMetadataOrUntrustedHostFailValidation()
        {
            var allowed = new List<string> { "cdn.example.com" };
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("http://127.0.0.1/latest", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("http://169.254.169.254/latest", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://internal.evil.test/x", allowed));
            Assert.Throws<UnauthorizedAccessException>(() => WidgetResourceService.ValidateUrl("https://user:pw@cdn.example.com/x", allowed));
        }

        [Theory]
        [InlineData("127.0.0.1", false)]
        [InlineData("10.1.2.3", false)]
        [InlineData("172.16.0.1", false)]
        [InlineData("172.31.255.255", false)]
        [InlineData("172.32.0.1", true)]
        [InlineData("192.168.1.1", false)]
        [InlineData("169.254.169.254", false)]
        [InlineData("0.0.0.0", false)]
        [InlineData("224.0.0.1", false)]
        [InlineData("100.64.0.1", false)]
        [InlineData("8.8.8.8", true)]
        [InlineData("::1", false)]
        [InlineData("::", false)]
        [InlineData("fc00::1", false)]
        [InlineData("fe80::1", false)]
        [InlineData("ff02::1", false)]
        [InlineData("::ffff:127.0.0.1", false)]
        [InlineData("2606:4700:4700::1111", true)]
        public void PublicUnicastClassification(string ip, bool expected)
        {
            Assert.Equal(expected, WidgetResourceService.IsPublicUnicast(IPAddress.Parse(ip)));
        }

        [Fact]
        public async Task OversizedDelegateDownloadLeavesNoCacheFiles()
        {
            string cacheDir = Path.Combine(_dir, "cache");
            var service = new WidgetResourceService(_downloader, cacheDir, async (item, options, ct) =>
            {
                byte[] payload = new byte[4 * 1024 * 1024 + 128];
                File.WriteAllBytes(item.LocalPath, payload);
                await Task.CompletedTask;
                return item.LocalPath;
            });

            await Assert.ThrowsAsync<IOException>(() => service.FetchFieldsAsync(
                "https://example.com/data.json",
                new Dictionary<string, string> { { "a", "a" } },
                new List<string> { "example.com" },
                60,
                CancellationToken.None));

            Assert.False(Directory.Exists(cacheDir) && Directory.GetFiles(cacheDir).Length > 0);
        }

        [Fact]
        public async Task RealHttpPathBlocksRedirectToDisallowedPortAndCleansUp()
        {
            int port = GetFreePort();
            string prefix = "http://127.0.0.1:" + port + "/";
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add(prefix);
                listener.Start();
                var serverTask = Task.Run(async () =>
                {
                    HttpListenerContext ctx = await listener.GetContextAsync();
                    ctx.Response.StatusCode = 302;
                    ctx.Response.RedirectLocation = "http://127.0.0.1:9/metadata";
                    ctx.Response.Close();
                });

                var service = new WidgetResourceService(
                    _downloader,
                    Path.Combine(_dir, "real-cache"),
                    null,
                    (host, ct) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }));

                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.FetchImageAsync(
                    prefix + "start.png",
                    new List<string> { "127.0.0.1:" + port },
                    60,
                    CancellationToken.None));

                await serverTask.WaitAsync(TimeSpan.FromSeconds(5));
                listener.Stop();
            }

            string cacheDir = Path.Combine(_dir, "real-cache");
            Assert.False(Directory.Exists(cacheDir) && Directory.GetFiles(cacheDir).Length > 0);
        }

        [Fact]
        public async Task RealHttpPathRejectsPrivateDnsResolutionAndOversizedChunkedStream()
        {
            int port = GetFreePort();
            string prefix = "http://127.0.0.1:" + port + "/";
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add(prefix);
                listener.Start();

                var privateDnsService = new WidgetResourceService(
                    _downloader,
                    Path.Combine(_dir, "dns-cache"),
                    null,
                    (host, ct) => Task.FromResult(new[] { IPAddress.Parse("127.0.0.1") }));

                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => privateDnsService.FetchImageAsync(
                    prefix + "dns.png",
                    new List<string> { "127.0.0.1:" + port },
                    60,
                    CancellationToken.None));

                var serverTask = Task.Run(async () =>
                {
                    HttpListenerContext ctx = await listener.GetContextAsync();
                    ctx.Response.SendChunked = true;
                    byte[] chunk = new byte[1024 * 1024];
                    try
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            await ctx.Response.OutputStream.WriteAsync(chunk, 0, chunk.Length);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        try { ctx.Response.Close(); } catch { }
                    }
                });

                var chunkedService = new WidgetResourceService(
                    _downloader,
                    Path.Combine(_dir, "chunk-cache"),
                    null,
                    (host, ct) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }));

                await Assert.ThrowsAsync<IOException>(() => chunkedService.FetchFieldsAsync(
                    prefix + "big.json",
                    new Dictionary<string, string> { { "a", "a" } },
                    new List<string> { "127.0.0.1:" + port },
                    60,
                    CancellationToken.None));

                await Task.WhenAny(serverTask, Task.Delay(TimeSpan.FromSeconds(5)));
                listener.Stop();
            }

            string chunkCache = Path.Combine(_dir, "chunk-cache");
            Assert.False(Directory.Exists(chunkCache) && Directory.GetFiles(chunkCache).Length > 0);
        }

        private static int GetFreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
