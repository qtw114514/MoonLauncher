using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L1WidgetPluginTests : IClassFixture<PluginIntegrationFixture>
    {
        private readonly PluginIntegrationFixture _fixture;

        public L1WidgetPluginTests(PluginIntegrationFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task RealHostListsAndInvokesWidgetPlugin()
        {
            using (L1PluginProcess plugin = CreateWidgetProcess())
            {
                await plugin.StartAsync(CancellationToken.None);
                string widgets = await plugin.InvokeAsync("widget.list", "{}", CancellationToken.None);
                using (JsonDocument document = JsonDocument.Parse(widgets))
                {
                    JsonElement definition = Assert.Single(document.RootElement.EnumerateArray());
                    Assert.Equal("sample-widget", definition.GetProperty("id").GetString());
                    Assert.Equal("示例 L1 小组件", definition.GetProperty("title").GetString());
                    Assert.Equal("由独立插件进程提供计数器状态与 RPC 行为。", definition.GetProperty("description").GetString());
                    Assert.Equal("widgets", definition.GetProperty("icon").GetString());
                    Assert.False(definition.TryGetProperty("Id", out _));
                }

                string ping = await plugin.InvokeAsync("widget.invoke",
                    "{\"widgetId\":\"sample-widget\",\"method\":\"ping\",\"argumentsJson\":\"null\"}", CancellationToken.None);
                string echo = await plugin.InvokeAsync("widget.invoke",
                    "{\"widgetId\":\"sample-widget\",\"method\":\"echo\",\"argumentsJson\":\"{\\\"value\\\":42}\"}", CancellationToken.None);
                string pluginId = await plugin.InvokeAsync("plugin.id", "null", CancellationToken.None);

                Assert.Equal("{\"status\":\"ok\"}", ping);
                Assert.Equal("{\"value\":42}", echo);
                Assert.Equal("\"sample-l1-widget\"", pluginId);
            }
        }

        [Fact]
        public async Task RegularPluginRejectsReservedWidgetMethods()
        {
            var trust = new L1TrustPolicy();
            using (L1PluginProcess plugin = _fixture.CreateProcess(trust))
            {
                await plugin.StartAsync(CancellationToken.None);
                PluginRemoteException error = await Assert.ThrowsAsync<PluginRemoteException>(() =>
                    plugin.InvokeAsync("widget.list", "{}", CancellationToken.None));
                Assert.Equal(-32601, error.Code);
            }
        }

        [Theory]
        [InlineData("widget.list", "null")]
        [InlineData("widget.list", "{\"extra\":true}")]
        [InlineData("widget.invoke", "{}")]
        [InlineData("widget.invoke", "{\"widgetId\":\"sample-widget\",\"method\":\"ping\",\"argumentsJson\":\"null\",\"extra\":true}")]
        [InlineData("widget.unknown", "{}")]
        public async Task InvalidWidgetRequestsAreRejected(string method, string argumentsJson)
        {
            using (L1PluginProcess plugin = CreateWidgetProcess())
            {
                await plugin.StartAsync(CancellationToken.None);
                await Assert.ThrowsAsync<PluginRemoteException>(() =>
                    plugin.InvokeAsync(method, argumentsJson, CancellationToken.None));
            }
        }

        private L1PluginProcess CreateWidgetProcess()
        {
            string assemblyPath = typeof(SampleWidgetPlugin.SampleWidgetPlugin).Assembly.Location;
            string hash;
            using (var stream = File.OpenRead(assemblyPath))
            using (var sha = SHA256.Create())
            {
                hash = string.Concat(Array.ConvertAll(sha.ComputeHash(stream), value => value.ToString("x2")));
            }

            L1PluginManifest manifest = L1ManifestParser.Parse(
                "{\"schema\":1,\"id\":\"sample-l1-widget\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"SampleWidgetPlugin.dll\",\"sha256\":\"" + hash + "\"}");
            var trust = new L1TrustPolicy();
            trust.ConfirmUnsignedRisk(manifest);
            trust.Authorize(manifest, assemblyPath, true);
            return new L1PluginProcess(manifest, assemblyPath, new PluginHostOptions(_fixture.HostPath));
        }
    }
}
