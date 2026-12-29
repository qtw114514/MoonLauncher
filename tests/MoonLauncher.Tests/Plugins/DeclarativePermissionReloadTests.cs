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
        public async Task HotReloadRejectsUngrantedHostsGlobalSlotsAndKindChange()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(SourcePath, BuildJson("l0", "1.0.0", "Old", "home.right", null));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(SourcePath, CancellationToken.None);

                File.WriteAllText(SourcePath, BuildJson("l0", "2.0.0", "NewHost", "home.right", "evil.example.com"));
                await Task.Delay(1500);
                AssertSingleOld(await manager.GetWidgetsAsync(CancellationToken.None));

                File.WriteAllText(SourcePath, BuildJson("l0", "2.1.0", "Nav", "nav.items", null));
                await Task.Delay(1500);
                AssertSingleOld(await manager.GetWidgetsAsync(CancellationToken.None));

                File.WriteAllText(SourcePath, BuildJson("l1", "3.0.0", "KindChange", "home.right", null));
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
            File.WriteAllText(SourcePath, BuildJson("l0", "1.0.0", "Old", "home.right", null));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(SourcePath, CancellationToken.None);
            }

            File.WriteAllText(SourcePath, BuildJson("l0", "9.0.0", "Escalated", "home.right", "evil.example.com"));
            using (var restarted = CreateManager())
            {
                AssertSingleOld(await restarted.GetWidgetsAsync(CancellationToken.None));
            }
        }

        [Fact]
        public async Task GrantedHostsAllowHotReloadAndRestart()
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(SourcePath, BuildJson("l0", "1.0.0", "Old", "home.right", "api.example.com"));
            using (var manager = CreateManager())
            {
                await manager.InstallAsync(SourcePath, new[] { "api.example.com" }, CancellationToken.None);
                File.WriteAllText(SourcePath, BuildJson("l0", "1.1.0", "New", "home.right", "api.example.com"));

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
                Assert.Equal(new[] { "api.example.com" }, widgets[0].Hosts);
            }
        }

        private static void AssertSingleOld(IList<InstalledWidget> widgets)
        {
            Assert.Single(widgets);
            Assert.Equal("1.0.0", widgets[0].Version);
            Assert.Equal("Old", widgets[0].Title);
            Assert.Equal("l0", widgets[0].Kind);
        }

        private static string BuildJson(string kind, string version, string title, string slot, string host)
        {
            string hostsField = host == null ? string.Empty : ",\"hosts\":[\"" + host + "\"]";
            return "{\"schema\":1,\"id\":\"scoped-live\",\"version\":\"" + version + "\",\"kind\":\"" + kind
                + "\"" + hostsField + ",\"primitives\":[{\"type\":\"widget\",\"id\":\"main\",\"title\":\"" + title + "\",\"slot\":\"" + slot + "\"}]}";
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
