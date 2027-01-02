using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.L1;
using MoonLauncher.Plugins.Manifests;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WidgetEffectAndThemeTests : IDisposable
    {
        private readonly string _tempDir;

        public WidgetEffectAndThemeTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ml-effect-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            ThemeTokens.ClearAllPluginThemeOverrides();
        }

        public void Dispose()
        {
            ThemeTokens.ClearAllPluginThemeOverrides();
            if (Directory.Exists(_tempDir))
            {
                try
                {
                    Directory.Delete(_tempDir, true);
                }
                catch
                {
                }
            }
        }

        [Fact]
        public void EffectParser_ParsesAllSevenPrimitives()
        {
            string json = "{\"nodes\":["
                + "{\"type\":\"backdrop\"},"
                + "{\"type\":\"blur\",\"radius\":12},"
                + "{\"type\":\"displace\",\"normalMap\":\"lens\",\"strength\":20},"
                + "{\"type\":\"chromaticAberration\",\"offset\":2.5},"
                + "{\"type\":\"specularRim\",\"lightX\":0.2,\"lightY\":0.1,\"intensity\":0.9,\"sharpness\":4},"
                + "{\"type\":\"tint\",\"color\":\"#FFFFFF\",\"opacity\":0.25},"
                + "{\"type\":\"noise\",\"strength\":0.03}"
                + "]}";
            WidgetEffectGraphDefinition graph = WidgetEffectParser.Parse(JNode.Parse(json), "effect");
            Assert.Equal(7, graph.Nodes.Count);
            Assert.Equal("backdrop", graph.Nodes[0].Type);
            Assert.Equal(12, graph.Nodes[1].Radius);
            Assert.Equal("lens", graph.Nodes[2].NormalMap);
            Assert.Equal(20, graph.Nodes[2].Strength);
            Assert.Equal(2.5, graph.Nodes[3].Offset);
            Assert.Equal(0.9, graph.Nodes[4].Intensity);
            Assert.Equal("#FFFFFF", graph.Nodes[5].Color);
            Assert.Equal(0.03, graph.Nodes[6].Strength);
        }

        [Fact]
        public void EffectParser_EnforcesMaxNodesAndValidTypes()
        {
            string tooMany = "{\"nodes\":["
                + "{\"type\":\"backdrop\"},{\"type\":\"backdrop\"},{\"type\":\"backdrop\"},"
                + "{\"type\":\"backdrop\"},{\"type\":\"backdrop\"},{\"type\":\"backdrop\"},"
                + "{\"type\":\"backdrop\"},{\"type\":\"backdrop\"},{\"type\":\"backdrop\"}]}";
            Assert.Throws<PluginManifestException>(() => WidgetEffectParser.Parse(JNode.Parse(tooMany), "effect"));

            string unknown = "{\"nodes\":[{\"type\":\"raymarch\"}]}";
            Assert.Throws<PluginManifestException>(() => WidgetEffectParser.Parse(JNode.Parse(unknown), "effect"));
        }

        [Fact]
        public void ThemeTokens_PluginOverrideAppliesAndRollsBack()
        {
            string originalAccent = ThemeTokens.ColorAccent;
            double originalRadius = ThemeTokens.EffectiveCornerRadiusWidget;
            string originalMaterial = ThemeTokens.ActiveMaterial;

            bool applied = ThemeTokens.ApplyPluginThemeOverride(
                "demo.plugin",
                "#128696",
                26,
                "liquidGlass",
                new Dictionary<string, string>
                {
                    { "ColorSurface", "#FFF0F4FF" },
                    { "ColorForbiddenToken", "#FF000000" },
                });
            Assert.True(applied);
            Assert.Equal("#FF128696", ThemeTokens.ColorAccent);
            Assert.Equal(26, ThemeTokens.EffectiveCornerRadiusWidget);
            Assert.Equal("liquidGlass", ThemeTokens.ActiveMaterial);
            Assert.Equal("#FFF0F4FF", ThemeTokens.ColorSurface);
            Assert.False(ThemeTokens.ApplyPluginThemeOverride("bad", null, null, "invalid", null));

            bool cleared = ThemeTokens.ClearPluginThemeOverride("demo.plugin");
            Assert.True(cleared);
            Assert.Equal(originalAccent, ThemeTokens.ColorAccent);
            Assert.Equal(originalRadius, ThemeTokens.EffectiveCornerRadiusWidget);
            Assert.Equal(originalMaterial, ThemeTokens.ActiveMaterial);
        }

        [Fact]
        public async Task MainProcessHostBridge_HandlesStateCommandKvThemeEffectAndAsset()
        {
            var commands = new L0CommandDispatcher();
            bool ran = false;
            commands.Register("theme.toggle", () => { ran = true; return Task.CompletedTask; });
            var uiBridge = new LauncherWidgetHostBridge(
                commands,
                () => LauncherWidgetHostBridge.BuildLauncherStateJson(
                    "avalonia", "light", "#FF3B6CE3", "zh-CN", "home", "1.21.4", 3, "Steve", "Offline", false));
            WidgetEffectUpdatedEventArgs lastEffect = null;
            uiBridge.WidgetEffectUpdated += (s, e) => lastEffect = e;

            using (var hostBridge = new MainProcessHostBridge("demo.wasm", _tempDir, uiBridge))
            {
                string state = await hostBridge.HandleAsync("host.state.get", "{}", CancellationToken.None);
                Assert.Contains("avalonia", state);
                Assert.Contains("1.21.4", state);

                string cmdResult = await hostBridge.HandleAsync("host.command.run", "{\"id\":\"theme.toggle\"}", CancellationToken.None);
                Assert.True(ran);
                Assert.Contains("\"ok\":true", cmdResult);

                await hostBridge.HandleAsync("host.kv.set", "{\"key\":\"count\",\"value\":\"7\"}", CancellationToken.None);
                string kvGet = await hostBridge.HandleAsync("host.kv.get", "{\"key\":\"count\"}", CancellationToken.None);
                Assert.Contains("\"7\"", kvGet);

                await hostBridge.HandleAsync(
                    "host.ui.setTheme",
                    "{\"accent\":\"#C93B74\",\"cornerRadiusWidget\":22,\"material\":\"liquidGlass\"}",
                    CancellationToken.None);
                Assert.Equal("#FFC93B74", ThemeTokens.ColorAccent);
                Assert.Equal(22, ThemeTokens.EffectiveCornerRadiusWidget);

                byte[] rgba = new byte[4 * 4 * 4];
                string b64 = Convert.ToBase64String(rgba);
                await hostBridge.HandleAsync(
                    "host.ui.setAsset",
                    "{\"id\":\"lens\",\"width\":4,\"height\":4,\"rgbaBase64\":\"" + b64 + "\"}",
                    CancellationToken.None);
                Assert.Single(hostBridge.SnapshotAssets());

                await hostBridge.HandleAsync(
                    "host.ui.setEffect",
                    "{\"widgetId\":\"glass\",\"effect\":{\"nodes\":[{\"type\":\"displace\",\"normalMap\":\"lens\",\"strength\":14}]}}",
                    CancellationToken.None);
                Assert.NotNull(lastEffect);
                Assert.Equal("glass", lastEffect.WidgetId);
                Assert.Single(lastEffect.Assets);

                await hostBridge.HandleAsync("host.ui.clearTheme", "{}", CancellationToken.None);
                Assert.Equal(ThemeTokens.CornerRadiusWidget, ThemeTokens.EffectiveCornerRadiusWidget);
            }
        }
    }
}
