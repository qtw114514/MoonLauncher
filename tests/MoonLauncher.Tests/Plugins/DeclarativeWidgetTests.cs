using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Json;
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
            string json = "{\n// comment with \"quote, and } ] ,\n\"url\":\"https://example.com/a\\\"b,//kept/*x*/\",/* block\ncomment */\n\"items\":[1,2,],}\n";
            JNode node = ManifestJson.Parse(json);
            Assert.Equal("https://example.com/a\"b,//kept/*x*/", node["url"].AsString());
            Assert.Equal(2, node["items"].Count);

            L0PluginManifest manifest = L0ManifestParser.Parse("{\n\"schema\":1,\"id\":\"jsonc-plugin\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"slot\":\"home.right\",}],// end\n}");
            Assert.Single(manifest.Primitives);
        }

        [Fact]
        public void RejectsGlobalSlotsPlainTextL1AndHostVersionAboveLauncher()
        {
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(
                "{\"schema\":1,\"id\":\"global-card\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"nav.items\"}]}"));
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(
                "{\"schema\":1,\"id\":\"fake-l1\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\"}]}"));
        }

        [Fact]
        public async Task MissingHostsAreReportedTogetherAndFutureHostVersionIsRejected()
        {
            Directory.CreateDirectory(_directory);
            string hosted = Path.Combine(_directory, "hosted.mlp");
            File.WriteAllText(hosted, "{\"schema\":1,\"id\":\"hosted-l0\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"a.example.com\",\"b.example.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\"}]}");

            string future = Path.Combine(_directory, "future.mlp");
            File.WriteAllText(future, "{\"schema\":1,\"id\":\"future-l0\",\"version\":\"1.0.0\",\"minHostVersion\":\"99.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\"}]}");

            using (var manager = CreateManager())
            {
                WidgetPackageException error = await Assert.ThrowsAsync<WidgetPackageException>(() =>
                    manager.InstallAsync(hosted, new[] { "a.example.com" }, CancellationToken.None));
                Assert.Equal("permission", error.Code);
                Assert.Single(error.MissingPermissions);
                Assert.Contains("b.example.com", error.MissingPermissions);

                await Assert.ThrowsAsync<PluginManifestException>(() =>
                    manager.InstallAsync(future, CancellationToken.None));
            }
        }

        [Fact]
        public async Task PlainTextMlpInstallsDisabledLocalizesSnapshotsAndUninstallsWithoutDeletingSource()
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
                    Assert.False(result.Widgets[0].IsEnabled);
                    InstalledWidget snapshot = Assert.Single(await manager.GetWidgetsAsync(CancellationToken.None));
                    Assert.Equal("中文标题", snapshot.Title);
                    Assert.Equal("%title", snapshot.Description);
                    Assert.Equal("正文", snapshot.Contribution.Layout.Content);
                    Assert.Equal("默认", snapshot.Contribution.Slots["query"].DefaultValue);

                    snapshot.Contribution.Slots["query"].DefaultValue = "mutated";
                    snapshot.Contribution.Layout.Content = "mutated";
                    IList<InstalledWidget> clean = await manager.GetWidgetsAsync(CancellationToken.None);
                    Assert.Equal("默认", clean[0].Contribution.Slots["query"].DefaultValue);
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
            File.WriteAllText(source, BuildFile("live-widget", "1.0.0", "Old title"));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(source, CancellationToken.None);
                File.WriteAllText(source, BuildFile("live-widget", "1.1.0", "New title"));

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

            File.WriteAllText(source, BuildFile("live-widget", "1.2.0", "Restart title"));
            using (var restarted = CreateManager())
            {
                IList<InstalledWidget> widgets = await restarted.GetWidgetsAsync(CancellationToken.None);
                Assert.Single(widgets);
                Assert.Equal("1.2.0", widgets[0].Version);
            }
        }

        private static string BuildFile(string id, string version, string title)
        {
            return "{\"schema\":1,\"id\":\"" + id + "\",\"version\":\"" + version + "\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"main\",\"title\":\"" + title + "\",\"slot\":\"home.right\"}]}";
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
