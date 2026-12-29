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
    public sealed class ClockWidgetLifecycleTests : IDisposable
    {
        private const string ClockManifest = @"{
  ""schema"": 1,
  ""id"": ""clock-widget"",
  ""version"": ""1.0.0"",
  ""kind"": ""l0"",
  ""primitives"": [
    {
      ""type"": ""widget"",
      ""id"": ""clock"",
      ""title"": ""时钟"",
      ""description"": ""显示当前时间的小组件。"",
      ""icon"": ""clock"",
      ""slot"": ""home.right""
    }
  ]
}";

        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-clock-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task ClockWidgetInstallsEnablesDisablesAndUninstalls()
        {
            Directory.CreateDirectory(_directory);
            string source = Path.Combine(_directory, "clock.json");
            File.WriteAllText(source, ClockManifest);
            var manager = new WidgetManager(Path.Combine(_directory, "installed"), new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "settings.json")));
            int changes = 0;
            manager.Changed += (s, e) => changes++;

            WidgetInstallResult installed = await manager.InstallAsync(source, CancellationToken.None);
            Assert.Equal("clock-widget", installed.PluginId);
            Assert.Single(installed.Widgets);
            Assert.False(installed.Widgets[0].IsEnabled);
            Assert.Equal("时钟", installed.Widgets[0].Title);

            InstalledWidget enabled = await manager.SetEnabledAsync("clock-widget", "clock", true, CancellationToken.None);
            Assert.True(enabled.IsEnabled);

            InstalledWidget disabled = await manager.SetEnabledAsync("clock-widget", "clock", false, CancellationToken.None);
            Assert.False(disabled.IsEnabled);

            await manager.UninstallAsync("clock-widget", CancellationToken.None);
            IList<InstalledWidget> snapshot = await manager.GetWidgetsAsync(CancellationToken.None);
            Assert.Empty(snapshot);
            Assert.False(File.Exists(Path.Combine(_directory, "installed", "clock-widget.json")));
            Assert.Equal(4, changes);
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
