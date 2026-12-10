using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class NetWatchTests : IDisposable
    {
        private readonly Func<string, CancellationToken, Task<bool>> _originalProbe;

        public NetWatchTests()
        {
            _originalProbe = NetWatch.ProbeAsync;
        }

        public void Dispose()
        {
            NetWatch.ProbeAsync = _originalProbe;
        }

        [Fact]
        public void TimeoutExceptionIsOffline()
        {
            Assert.True(NetWatch.IsOffline(new TimeoutException()));
        }

        [Fact]
        public void SocketExceptionIsOffline()
        {
            Assert.True(NetWatch.IsOffline(new SocketException((int)SocketError.NetworkUnreachable)));
            Assert.True(NetWatch.IsOffline(new SocketException((int)SocketError.ConnectionRefused)));
        }

        [Fact]
        public void HttpRequestExceptionWrappingSocketIsOffline()
        {
            var error = new HttpRequestException("send failed", new SocketException((int)SocketError.HostUnreachable));

            Assert.True(NetWatch.IsOffline(error));
        }

        [Fact]
        public void HttpRequestExceptionWrappingIOExceptionIsOffline()
        {
            var error = new HttpRequestException("send failed", new IOException("connection aborted"));

            Assert.True(NetWatch.IsOffline(error));
        }

        [Fact]
        public void DnsFailureIsNotOffline()
        {
            // DNS 解析失败是「这个源不存在」，等网络恢复等不来它，应直接换源
            Assert.False(NetWatch.IsOffline(new SocketException((int)SocketError.HostNotFound)));
            Assert.False(NetWatch.IsOffline(new SocketException((int)SocketError.NoData)));
            Assert.False(NetWatch.IsOffline(
                new HttpRequestException("send failed", new SocketException((int)SocketError.HostNotFound))));
        }

        [Fact]
        public void HttpStatusExceptionIsNotOffline()
        {
            Assert.False(NetWatch.IsOffline(new HttpStatusException(403, "https://example.com/f", string.Empty)));
        }

        [Fact]
        public void BareHttpRequestExceptionIsNotOffline()
        {
            // NetHttpClient 对非 2xx 抛裸 HttpRequestException，不能误判成断网
            Assert.False(NetWatch.IsOffline(new HttpRequestException("HTTP 500 for https://example.com/f")));
        }

        [Fact]
        public void PlainIOExceptionIsNotOffline()
        {
            Assert.False(NetWatch.IsOffline(new IOException("disk full")));
        }

        [Fact]
        public void ArgumentExceptionIsNotOffline()
        {
            Assert.False(NetWatch.IsOffline(new ArgumentException("bad arg")));
        }

        [Fact]
        public async Task WaitOnlineProbesBaiduThenMicrosoftAndReturnsOnFirstSuccess()
        {
            var probed = new List<string>();
            NetWatch.ProbeAsync = (url, ct) =>
            {
                probed.Add(url);
                return Task.FromResult(probed.Count >= 2);
            };

            await NetWatch.WaitOnlineAsync(CancellationToken.None);

            Assert.Equal(2, probed.Count);
            Assert.Contains("baidu.com", probed[0]);
            Assert.Contains("microsoft.com", probed[1]);
        }

        [Fact]
        public async Task WaitOnlineRetriesNextRoundAfterFullFailure()
        {
            var probed = new List<string>();
            NetWatch.ProbeAsync = (url, ct) =>
            {
                probed.Add(url);
                return Task.FromResult(probed.Count > 2);
            };

            await NetWatch.WaitOnlineAsync(CancellationToken.None);

            // 第一轮百度、微软都失败，1.5s 后第二轮百度成功
            Assert.Equal(3, probed.Count);
            Assert.Contains("baidu.com", probed[2]);
        }

        [Fact]
        public async Task WaitOnlineThrowsOnCancel()
        {
            NetWatch.ProbeAsync = (url, ct) => Task.FromResult(false);
            using (var cts = new CancellationTokenSource(100))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    NetWatch.WaitOnlineAsync(cts.Token));
            }
        }

        [Fact]
        public async Task WaitOnlineTimesOutWhenProbesKeepFailing()
        {
            NetWatch.ProbeAsync = (url, ct) => Task.FromResult(false);
            await Assert.ThrowsAsync<TimeoutException>(() =>
                NetWatch.WaitOnlineAsync(null, TimeSpan.FromMilliseconds(150), CancellationToken.None));
        }

        [Fact]
        public void ProbeClientDoesNotRetainDiscardedProxyModes()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-netwatch-client-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(dir, "settings.json"));
                settings.Set("network.proxy", "direct");
                var first = NetWatch.GetProbeClient(settings);
                Assert.Same(first, NetWatch.GetProbeClient(settings));
                settings.Set("network.proxy", "http://127.0.0.1:7890");
                var second = NetWatch.GetProbeClient(settings);
                Assert.NotSame(first, second);
                settings.Set("network.proxy", "direct");
                Assert.NotSame(first, NetWatch.GetProbeClient(settings));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void ProbeHandlerRespectsProxySettings()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-netwatch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var directSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(dir, "direct.json"));
                directSettings.Set("network.proxy", "direct");
                using (var directHandler = NetWatch.CreateProbeHandler(directSettings))
                {
                    Assert.False(directHandler.UseProxy);
                }

                var customSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(dir, "custom.json"));
                customSettings.Set("network.proxy", "http://127.0.0.1:7890");
                using (var customHandler = NetWatch.CreateProbeHandler(customSettings))
                {
                    Assert.True(customHandler.UseProxy);
                    Assert.NotNull(customHandler.Proxy);
                    Assert.Equal("http://127.0.0.1:7890/", customHandler.Proxy.GetProxy(new Uri("https://www.microsoft.com")).ToString());
                }
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
