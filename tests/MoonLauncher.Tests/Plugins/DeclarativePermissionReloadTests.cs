using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Plugins.L0;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class DeclarativePermissionReloadTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-declarative-perm-" + Guid.NewGuid().ToString("N"));
        private string InstallDirectory => Path.Combine(_directory, "installed");
        private string SettingsPath => Path.Combine(_directory, "settings.json");
        private string SourcePath => Path.Combine(_directory, "source.mlp");

        [Fact]
        public async Task HotReloadRejectsGlobalSlotsAndKindChange()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(SourcePath, BuildJson("l0", "1.0.0", "Old", null));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(SourcePath, CancellationToken.None);

                File.WriteAllText(SourcePath, BuildJson("l1", "2.0.0", "Nav", "nav.items"));
                await Task.Delay(1500);
                AssertSingleOld(await manager.GetWidgetsAsync(CancellationToken.None));

                File.WriteAllText(SourcePath, BuildJson("l1", "2.1.0", "Theme", "theme.tokens"));
                await Task.Delay(1500);
                AssertSingleOld(await manager.GetWidgetsAsync(CancellationToken.None));

                File.WriteAllText(SourcePath, BuildJson("l1", "3.0.0", "KindOnly", null));
                await Task.Delay(1500);
                AssertSingleOld(await manager.GetWidgetsAsync(CancellationToken.None));
            }

            using (var restarted = CreateManager())
            {
                AssertSingleOld(await restarted.GetWidgetsAsync(CancellationToken.None));
            }
        }

        [Fact]
        public async Task EnsureLoadedFallsBackToInternalCopyOnUngrantedExternalEdit()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(SourcePath, BuildJson("l0", "1.0.0", "Old", null));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(SourcePath, CancellationToken.None);
            }

            File.WriteAllText(SourcePath, BuildJson("l1", "9.0.0", "Escalated", "app.page"));
            using (var restarted = CreateManager())
            {
                AssertSingleOld(await restarted.GetWidgetsAsync(CancellationToken.None));
            }
        }

        [Fact]
        public async Task GrantedL1UiScopeAllowsHotReloadAndRestart()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(SourcePath, BuildJson("l1", "1.0.0", "Old", "nav.items"));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(SourcePath, new[] { "ui-scope:l1" }, CancellationToken.None);
                File.WriteAllText(SourcePath, BuildJson("l1", "1.1.0", "New", "nav.items"));

                bool updated = false;
                DateTime deadline = DateTime.UtcNow.AddSeconds(10);
                while (DateTime.UtcNow < deadline)
                {
                    IList<InstalledWidget> widgets = await manager.GetWidgetsAsync(CancellationToken.None);
                    if (widgets.Count == 1 && widgets[0].Version == "1.1.0" && widgets[0].Title == "New")
                    {
                        updated = true;
                        break;
                    }

                    await Task.Delay(100);
                }

                Assert.True(updated);
            }

            using (var restarted = CreateManager())
            {
                IList<InstalledWidget> widgets = await restarted.GetWidgetsAsync(CancellationToken.None);
                Assert.Single(widgets);
                Assert.Equal("1.1.0", widgets[0].Version);
                Assert.Equal("l1", widgets[0].Kind);
            }
        }

        private static void AssertSingleOld(IList<InstalledWidget> widgets)
        {
            Assert.Single(widgets);
            Assert.Equal("1.0.0", widgets[0].Version);
            Assert.Equal("Old", widgets[0].Title);
            Assert.Equal("l0", widgets[0].Kind);
        }

        private static string BuildJson(string kind, string version, string title, string slot)
        {
            string slotField = slot == null ? string.Empty : ",\"slot\":\"" + slot + "\"";
            return "{\"schema\":1,\"id\":\"scoped-live\",\"version\":\"" + version + "\",\"kind\":\"" + kind
                + "\",\"primitives\":[{\"type\":\"widget\",\"id\":\"main\",\"title\":\"" + title + "\"" + slotField + "}]}";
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
