using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class WidgetManagerTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-widgets-" + Guid.NewGuid().ToString("N"));
        private string InstallDirectory
        {
            get { return Path.Combine(_directory, "installed"); }
        }

        private string SettingsPath
        {
            get { return Path.Combine(_directory, "settings.json"); }
        }

        [Fact]
        public async Task EmptyManagerReturnsEmptyList()
        {
            var manager = CreateManager();

            IList<InstalledWidget> widgets = await manager.GetWidgetsAsync(CancellationToken.None);

            Assert.Empty(widgets);
        }

        [Fact]
        public async Task InstallRegistersAllWidgetsDisabledAndWritesFile()
        {
            var manager = CreateManager();
            int changes = 0;
            manager.Changed += (s, e) => changes++;
            string source = WritePlugin("sample-widgets", "1.0.0",
                "{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"description\":\"Minecraft news\",\"icon\":\"news\",\"slot\":\"home.right\"}," +
                "{\"type\":\"widget\",\"id\":\"mods\",\"title\":\"Mods\",\"slot\":\"home.right\"}");

            WidgetInstallResult result = await manager.InstallAsync(source, CancellationToken.None);

            Assert.Equal("sample-widgets", result.PluginId);
            Assert.Equal("1.0.0", result.Version);
            Assert.Equal(2, result.Widgets.Count);
            Assert.All(result.Widgets, w => Assert.False(w.IsEnabled));
            Assert.Equal("News", result.Widgets[1].Title);
            Assert.Equal("Minecraft news", result.Widgets[1].Description);
            Assert.Equal("news", result.Widgets[1].Icon);
            Assert.Equal(string.Empty, result.Widgets[0].Description);
            Assert.True(File.Exists(Path.Combine(InstallDirectory, "sample-widgets.json")));
            Assert.Equal(1, changes);

            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);
            Assert.Equal(2, snapshot.Count);
            Assert.Equal("mods", snapshot[0].WidgetId);
            Assert.Equal("news", snapshot[1].WidgetId);
        }

        [Fact]
        public async Task DuplicateInstallIsRejectedWithoutChangingState()
        {
            var manager = CreateManager();
            string source = WritePlugin("sample", "1.0.0", "{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(source, CancellationToken.None);
            await manager.SetEnabledAsync("sample", "news", true, CancellationToken.None);
            int changes = 0;
            manager.Changed += (s, e) => changes++;

            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.InstallAsync(source, CancellationToken.None));

            Assert.Equal(0, changes);
            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);
            Assert.Single(snapshot);
            Assert.True(snapshot[0].IsEnabled);
        }

        [Fact]
        public async Task InstallWithoutWidgetPrimitiveIsRejected()
        {
            var manager = CreateManager();
            int changes = 0;
            manager.Changed += (s, e) => changes++;
            string source = WritePlugin("no-widgets", "1.0.0",
                "{\"type\":\"locale\",\"culture\":\"zh-CN\",\"entries\":{\"a.b\":\"x\"}}");

            await Assert.ThrowsAsync<PluginManifestException>(() => manager.InstallAsync(source, CancellationToken.None));

            Assert.Equal(0, changes);
            Assert.Empty(await manager.GetWidgetsAsync(CancellationToken.None));
            Assert.Empty(Directory.Exists(InstallDirectory) ? Directory.GetFiles(InstallDirectory) : new string[0]);
            Assert.False(new MoonLauncher.Core.Settings.Settings(SettingsPath).GetBool("plugins.no-widgets.widgets.a.enabled", false));
        }

        [Fact]
        public async Task CorruptManifestIsRejectedAndLeavesNoResidue()
        {
            var manager = CreateManager();
            int changes = 0;
            manager.Changed += (s, e) => changes++;
            Directory.CreateDirectory(_directory);
            string source = Path.Combine(_directory, "broken.json");
            File.WriteAllText(source, "{not json");

            await Assert.ThrowsAsync<PluginManifestException>(() => manager.InstallAsync(source, CancellationToken.None));

            Assert.Equal(0, changes);
            Assert.Empty(await manager.GetWidgetsAsync(CancellationToken.None));
            Assert.Empty(Directory.Exists(InstallDirectory) ? Directory.GetFiles(InstallDirectory) : new string[0]);
        }

        [Fact]
        public async Task EnableAndDisableAreIndependentAndSurviveRestart()
        {
            var manager = CreateManager();
            string source = WritePlugin("sample", "1.0.0",
                "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"},{\"type\":\"widget\",\"id\":\"b\",\"title\":\"B\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(source, CancellationToken.None);

            InstalledWidget enabled = await manager.SetEnabledAsync("sample", "a", true, CancellationToken.None);

            Assert.True(enabled.IsEnabled);
            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);
            Assert.True(snapshot[0].IsEnabled);
            Assert.False(snapshot[1].IsEnabled);

            var restarted = CreateManager();
            IList<InstalledWidget> restored = await restarted.GetWidgetsAsync(CancellationToken.None);
            Assert.True(restored[0].IsEnabled);
            Assert.False(restored[1].IsEnabled);
        }

        [Fact]
        public async Task RepeatedSetToSameStateDoesNotNotify()
        {
            var manager = CreateManager();
            string source = WritePlugin("sample", "1.0.0", "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(source, CancellationToken.None);
            await manager.SetEnabledAsync("sample", "a", true, CancellationToken.None);
            int changes = 0;
            manager.Changed += (s, e) => changes++;

            InstalledWidget snapshot = await manager.SetEnabledAsync("sample", "a", true, CancellationToken.None);

            Assert.True(snapshot.IsEnabled);
            Assert.Equal(0, changes);
        }

        [Fact]
        public async Task MissingPluginOrWidgetIsRejected()
        {
            var manager = CreateManager();
            string source = WritePlugin("sample", "1.0.0", "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(source, CancellationToken.None);

            await Assert.ThrowsAsync<KeyNotFoundException>(() => manager.SetEnabledAsync("other", "a", true, CancellationToken.None));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => manager.SetEnabledAsync("sample", "missing", true, CancellationToken.None));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => manager.UninstallAsync("other", CancellationToken.None));
        }

        [Fact]
        public async Task UninstallRemovesFileStatesAndKeepsOtherPlugins()
        {
            var manager = CreateManager();
            string first = WritePlugin("first", "1.0.0",
                "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"},{\"type\":\"widget\",\"id\":\"b\",\"title\":\"B\",\"slot\":\"home.right\"}");
            string second = WritePlugin("second", "1.0.0", "{\"type\":\"widget\",\"id\":\"c\",\"title\":\"C\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(first, CancellationToken.None);
            await manager.InstallAsync(second, CancellationToken.None);
            await manager.SetEnabledAsync("first", "a", true, CancellationToken.None);
            await manager.SetEnabledAsync("second", "c", true, CancellationToken.None);
            int changes = 0;
            manager.Changed += (s, e) => changes++;

            await manager.UninstallAsync("first", CancellationToken.None);

            Assert.Equal(1, changes);
            Assert.False(File.Exists(Path.Combine(InstallDirectory, "first.json")));
            Assert.True(File.Exists(Path.Combine(InstallDirectory, "second.json")));
            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);
            Assert.Single(snapshot);
            Assert.Equal("second", snapshot[0].PluginId);
            Assert.True(snapshot[0].IsEnabled);

            var settings = new MoonLauncher.Core.Settings.Settings(SettingsPath);
            Assert.False(settings.GetBool("plugins.first.widgets.a.enabled", false));
            Assert.Null(settings.GetNode("plugins.first"));
        }

        [Fact]
        public async Task UninstallDisabledWidgetAlsoWorks()
        {
            var manager = CreateManager();
            string source = WritePlugin("sample", "1.0.0", "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(source, CancellationToken.None);

            await manager.UninstallAsync("sample", CancellationToken.None);

            Assert.Empty(await manager.GetWidgetsAsync(CancellationToken.None));
            Assert.False(File.Exists(Path.Combine(InstallDirectory, "sample.json")));
        }

        [Fact]
        public async Task SnapshotIsDetachedAndReadingDoesNotNotify()
        {
            var manager = CreateManager();
            string source = WritePlugin("sample", "1.0.0", "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"}");
            await manager.InstallAsync(source, CancellationToken.None);
            int changes = 0;
            manager.Changed += (s, e) => changes++;

            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);
            snapshot.Add(new InstalledWidget("fake", "fake", "0.0.0", "Fake", string.Empty, string.Empty, true));
            IList<InstalledWidget> again = await manager.GetWidgetsAsync(CancellationToken.None);

            Assert.Single(again);
            Assert.Equal(0, changes);
        }

        [Fact]
        public async Task SnapshotOrderIsStableByPluginAndWidgetId()
        {
            var manager = CreateManager();
            await manager.InstallAsync(WritePlugin("zeta", "1.0.0", "{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"}"), CancellationToken.None);
            await manager.InstallAsync(WritePlugin("alpha", "1.0.0",
                "{\"type\":\"widget\",\"id\":\"b\",\"title\":\"B\",\"slot\":\"home.right\"},{\"type\":\"widget\",\"id\":\"a\",\"title\":\"A\",\"slot\":\"home.right\"}"), CancellationToken.None);

            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);

            Assert.Equal(3, snapshot.Count);
            Assert.Equal("alpha", snapshot[0].PluginId);
            Assert.Equal("a", snapshot[0].WidgetId);
            Assert.Equal("alpha", snapshot[1].PluginId);
            Assert.Equal("b", snapshot[1].WidgetId);
            Assert.Equal("zeta", snapshot[2].PluginId);
        }

        private WidgetManager CreateManager()
        {
            return new WidgetManager(InstallDirectory, new MoonLauncher.Core.Settings.Settings(SettingsPath));
        }

        private string WritePlugin(string id, string version, string primitives)
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, id + "-source.json");
            File.WriteAllText(path, "{\"schema\":1,\"id\":\"" + id + "\",\"version\":\"" + version + "\",\"kind\":\"l0\",\"primitives\":[" + primitives + "]}");
            return path;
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
