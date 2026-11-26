using System;
using System.IO;
using System.Net;
using System.Net.Http;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class NetHttpClientProxyTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-proxy-" + Guid.NewGuid().ToString("N"));

        public NetHttpClientProxyTests()
        {
            Directory.CreateDirectory(_dir);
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

        private MoonLauncher.Core.Settings.Settings NewSettings(string proxy)
        {
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json"));
            if (proxy != null)
            {
                settings.Set("network.proxy", proxy);
            }

            return settings;
        }

        [Fact]
        public void SystemModeKeepsDefaultProxyBehavior()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("system"));

            Assert.True(handler.UseProxy);
            Assert.Null(handler.Proxy);
        }

        [Fact]
        public void MissingSettingDefaultsToSystem()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings(null));

            Assert.True(handler.UseProxy);
            Assert.Null(handler.Proxy);
        }

        [Fact]
        public void DirectModeDisablesProxy()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("direct"));

            Assert.False(handler.UseProxy);
        }

        [Fact]
        public void CustomAddressBecomesWebProxy()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("http://127.0.0.1:7890"));

            Assert.True(handler.UseProxy);
            var proxy = Assert.IsType<WebProxy>(handler.Proxy);
            Assert.Equal(new Uri("http://127.0.0.1:7890"), proxy.Address);
        }

        [Fact]
        public void InvalidAddressFallsBackToSystem()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("not a uri"));

            Assert.True(handler.UseProxy);
            Assert.Null(handler.Proxy);
        }
    }
}
