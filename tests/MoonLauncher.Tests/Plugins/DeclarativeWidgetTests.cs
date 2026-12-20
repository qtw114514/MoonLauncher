using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class DeclarativeWidgetTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-declarative-" + Guid.NewGuid().ToString("N"));
        private string InstallDirectory => Path.Combine(_directory, "installed");
        private string SettingsPath => Path.Combine(_directory, "settings.json");

        [Fact]
        public void JsoncSupportsCommentsUrlsEscapesAndTrailingCommas()
        {
            string json = "{\n// comment with \"quote, and } ] ,\n\"url\":\"http://example.com/a\\\"b,//kept/*x*/\",/* block\ncomment */\n\"items\":[1,2,],}\n";
            JNode node = ManifestJson.Parse(json);
            Assert.Equal("http://example.com/a\"b,//kept/*x*/", node["url"].AsString());
            Assert.Equal(2, node["items"].Count);

            L0PluginManifest manifest = L0ManifestParser.Parse("{\n\"schema\":1,\"id\":\"jsonc-plugin\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",}],// end\n}");
            Assert.Single(manifest.Primitives);
        }

        [Fact]
        public void L0RejectsGlobalSlotsWhileL1AcceptsGlobalSlots()
        {
            string global = "{\"type\":\"widget\",\"id\":\"global-card\",\"slot\":\"nav.items\"}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.ParseDeclarative(DeclarativeJson("l0", global)));

            L0PluginManifest l1 = L0ManifestParser.ParseDeclarative(DeclarativeJson("l1", global));
            Assert.Equal("l1", l1.Kind);
            var widget = Assert.IsType<L0WidgetPrimitive>(l1.Primitives[0]);
            Assert.Equal("nav.items", widget.Contribution.Slot);
            Assert.Equal(1800, widget.Contribution.CacheSeconds);

            L1PluginManifest packageManifest = L1ManifestParser.Parse("{\"schema\":1,\"id\":\"l1-pkg\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"entry\":\"a.dll\",\"sha256\":\"" + new string('0', 64) + "\",\"widgets\":[{\"type\":\"widget\",\"id\":\"w\",\"slot\":\"home.right\",\"layout\":{\"type\":\"box\",\"backgroundImage\":\"bg.png\"}}]}");
            Assert.Equal("bg.png", packageManifest.Widgets[0].Contribution.Layout.BackgroundImage);
        }

        [Fact]
        public async Task MissingPermissionsAreReportedTogether()
        {
            string source = Path.Combine(_directory, "scoped.mlp");
            Directory.CreateDirectory(_directory);
            File.WriteAllText(source, "{\"schema\":1,\"id\":\"scoped-l1\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"permissions\":[{\"type\":\"network\",\"domain\":\"a.example.com\"},{\"type\":\"network\",\"domain\":\"b.example.com\"}],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"slot\":\"app.page\"}]}");

            using (var manager = CreateManager())
            {
                WidgetPackageException error = await Assert.ThrowsAsync<WidgetPackageException>(() =>
                    manager.InstallAsync(source, new[] { "a.example.com" }, CancellationToken.None));
                Assert.Equal("permission", error.Code);
                Assert.Equal(2, error.MissingPermissions.Count);
                Assert.Contains("b.example.com", error.MissingPermissions);
                Assert.Contains("ui-scope:l1", error.MissingPermissions);
            }
        }

        [Fact]
        public async Task PlainTextMlpInstallsEnabledLocalizesSnapshotsAndUninstallsWithoutDeletingSource()
        {
            CultureInfo previous = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
                string primitives = "{\"type\":\"widget\",\"id\":\"news\",\"title\":\"@meta.title\",\"description\":\"%title\",\"slot\":\"home.right\",\"slots\":{\"query\":{\"type\":\"text\",\"default\":\"@meta.default\"}},\"layout\":{\"type\":\"text\",\"content\":\"@meta.body\"}},{\"type\":\"locale\",\"culture\":\"zh-CN\",\"entries\":{\"meta.title\":\"中文标题\",\"meta.default\":\"默认\",\"meta.body\":\"正文\"}},{\"type\":\"locale\",\"culture\":\"en-US\",\"entries\":{\"meta.title\":\"English title\"}}";
                string source = Path.Combine(_directory, "localized.mlp");
                Directory.CreateDirectory(_directory);
                File.WriteAllText(source, "{\"schema\":1,\"id\":\"localized\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[" + primitives + "]}");

                using (var manager = CreateManager())
                {
                    WidgetInstallResult result = await manager.InstallAsync(source, CancellationToken.None);
                    Assert.True(result.Widgets[0].IsEnabled);
                    InstalledWidget snapshot = Assert.Single(await manager.GetWidgetsAsync(CancellationToken.None));
                    Assert.Equal("中文标题", snapshot.Title);
                    Assert.Equal("%title", snapshot.Description);
                    Assert.Equal("正文", snapshot.Contribution.Layout.Content);
                    Assert.Equal("默认", snapshot.Contribution.Defaults["query"]);
                    Assert.Equal("正文", snapshot.Contribution.Layout.Content);

                    snapshot.Contribution.Defaults["query"] = "mutated";
                    snapshot.Contribution.Layout.Content = "mutated";
                    IList<InstalledWidget> clean = await manager.GetWidgetsAsync(CancellationToken.None);
                    Assert.Equal("默认", clean[0].Contribution.Defaults["query"]);
                    Assert.Equal("正文", clean[0].Contribution.Layout.Content);

                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                    clean = await manager.GetWidgetsAsync(CancellationToken.None);
                    Assert.Equal("English title", clean[0].Title);
                    Assert.Equal("正文", clean[0].Contribution.Layout.Content);

                    await manager.UninstallAsync("localized", CancellationToken.None);
                    Assert.True(File.Exists(source));
                    Assert.False(File.Exists(Path.Combine(InstallDirectory, "localized.mlp")));
                    Assert.Empty(await manager.GetWidgetsAsync(CancellationToken.None));
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        }

        [Fact]
        public async Task ExternalSourceEditTriggersHotReloadAndRestartReadsSource()
        {
            string source = Path.Combine(_directory, "live.mlp");
            Directory.CreateDirectory(_directory);
            File.WriteAllText(source, DeclarativeFile("live-widget", "1.0.0", "Old title"));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(source, CancellationToken.None);
                File.WriteAllText(source, DeclarativeFile("live-widget", "1.1.0", "New title"));

                bool updated = false;
                DateTime deadline = DateTime.UtcNow.AddSeconds(10);
                while (DateTime.UtcNow < deadline)
                {
                    IList<InstalledWidget> widgets = await manager.GetWidgetsAsync(CancellationToken.None);
                    if (widgets.Count == 1 && widgets[0].Version == "1.1.0" && widgets[0].Title == "New title")
                    {
                        updated = true;
                        break;
                    }

                    await Task.Delay(100);
                }

                Assert.True(updated);

                File.WriteAllText(source, "{ invalid json");
                await Task.Delay(1200);
                IList<InstalledWidget> retained = await manager.GetWidgetsAsync(CancellationToken.None);
                Assert.Equal("1.1.0", retained[0].Version);
            }

            File.WriteAllText(source, DeclarativeFile("live-widget", "1.2.0", "Restart title"));
            using (var restarted = CreateManager())
            {
                IList<InstalledWidget> widgets = await restarted.GetWidgetsAsync(CancellationToken.None);
                Assert.Single(widgets);
                Assert.Equal("1.2.0", widgets[0].Version);
            }
        }

        private static string DeclarativeFile(string id, string version, string title)
        {
            return "{\"schema\":1,\"id\":\"" + id + "\",\"version\":\"" + version + "\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"main\",\"title\":\"" + title + "\"}]}";
        }

        private static string DeclarativeJson(string kind, string widget)
        {
            return "{\"schema\":1,\"id\":\"demo-plugin\",\"version\":\"1.0.0\",\"kind\":\"" + kind + "\",\"primitives\":[" + widget + "]}";
        }

        private WidgetManager CreateManager()
        {
            return new WidgetManager(InstallDirectory, new MoonLauncher.Core.Settings.Settings(SettingsPath));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }
    }
}
