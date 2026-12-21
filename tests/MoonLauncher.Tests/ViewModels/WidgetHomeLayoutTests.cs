using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetHomeLayoutTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "MoonLauncher-WidgetHomeLayoutTests", Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Fact]
        public async Task ExplicitPositionsAndAutoBalancingPopulateQuadrants()
        {
            var manager = new LayoutWidgetManager();
            manager.Items.Add(CreateWidget("explicit-tl", "top-left", 0, 0));
            manager.Items.Add(CreateWidget("explicit-tr", "top-right", 0, 0));
            manager.Items.Add(CreateWidget("explicit-bl", "bottom-left", 0, 0));
            manager.Items.Add(CreateWidget("explicit-br", "bottom-right", 0, 0));
            manager.Items.Add(CreateWidget("auto-1", "auto", 0, 0));
            manager.Items.Add(CreateWidget("auto-2", "unknown", 0, 0));

            var host = CreateHost(manager);
            await host.ReloadAsync();

            Assert.Equal(2, host.HomeCardsTopLeft.Count);
            Assert.Equal(2, host.HomeCardsTopRight.Count);
            Assert.Single(host.HomeCardsBottomLeft);
            Assert.Single(host.HomeCardsBottomRight);
            Assert.Equal("explicit-tl", host.HomeCardsTopLeft[0].WidgetId);
            Assert.Equal("auto-1", host.HomeCardsTopLeft[1].WidgetId);
            Assert.Equal("auto-2", host.HomeCardsTopRight[1].WidgetId);

            var autoManager = new LayoutWidgetManager();
            for (int i = 0; i < 5; i++)
            {
                autoManager.Items.Add(CreateWidget("a" + i, "auto", 0, 0));
            }

            var autoHost = CreateHost(autoManager);
            await autoHost.ReloadAsync();
            Assert.Equal(new[] { "a0", "a4" }, autoHost.HomeCardsTopLeft.Select(card => card.WidgetId));
            Assert.Equal(new[] { "a1" }, autoHost.HomeCardsTopRight.Select(card => card.WidgetId));
            Assert.Equal(new[] { "a2" }, autoHost.HomeCardsBottomLeft.Select(card => card.WidgetId));
            Assert.Equal(new[] { "a3" }, autoHost.HomeCardsBottomRight.Select(card => card.WidgetId));
        }

        [Fact]
        public async Task HomeBoxRelaxesMinMaxHeightAndCardDefaultsComeFromContribution()
        {
            var manager = new LayoutWidgetManager();
            manager.Items.Add(CreateWidget("w", "top-right", 333, 50));
            var host = CreateHost(manager);
            await host.ReloadAsync();

            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            Assert.Same(host, card.Host);
            Assert.Equal("top-right", card.Position);
            Assert.Equal(333, card.Width);
            Assert.Equal(100, card.Height);
            var box = Assert.IsType<WidgetBoxNodeViewModel>(card.Root);
            Assert.Equal(0, box.MinHeight);
            Assert.Equal(10000, box.MaxHeight);

            var defaultBox = new WidgetBoxNodeViewModel();
            Assert.Equal(140, defaultBox.MinHeight);
            Assert.Equal(240, defaultBox.MaxHeight);
        }

        [Fact]
        public async Task MoveAndResizePersistAcrossHostReloads()
        {
            Directory.CreateDirectory(_directory);
            string settingsPath = Path.Combine(_directory, "settings.json");
            var manager = new LayoutWidgetManager();
            manager.Items.Add(CreateWidget("w", "auto", 0, 0));
            using (var settings = new CoreSettings(settingsPath))
            {
                var host = CreateHost(manager, settings);
                await host.ReloadAsync();
                host.MoveHomeCard("p", "w", "bottom-right");
                host.ResizeHomeCard("p", "w", 500, 300);
                settings.SaveNow();
            }

            using (var reloadedSettings = new CoreSettings(settingsPath))
            {
                var host2 = CreateHost(manager, reloadedSettings);
                await host2.ReloadAsync();
                WidgetCardViewModel card = Assert.Single(host2.HomeCards);
                Assert.Equal("bottom-right", card.Position);
                Assert.Equal(500, card.Width);
                Assert.Equal(300, card.Height);
                Assert.Contains(card, host2.HomeCardsBottomRight);
                Assert.DoesNotContain(card, host2.HomeCardsTopLeft);
            }
        }

        [Fact]
        public async Task ResizeClampsAndResetRestoresContributionDefaultsAndClearsOverride()
        {
            Directory.CreateDirectory(_directory);
            var settings = new CoreSettings(Path.Combine(_directory, "settings.json"));
            var manager = new LayoutWidgetManager();
            manager.Items.Add(CreateWidget("w", "top-right", 333, 410));
            var host = CreateHost(manager, settings);
            await host.ReloadAsync();

            host.ResizeHomeCard("p", "w", 10, 5000);
            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            Assert.Equal(180, card.Width);
            Assert.Equal(900, card.Height);
            host.ResizeHomeCard("p", "w", 0, double.NaN);
            Assert.True(double.IsNaN(card.Width));
            Assert.Equal(900, card.Height);
            host.ResizeHomeCard("p", "w", double.NaN, double.PositiveInfinity);
            Assert.True(double.IsNaN(card.Width));
            Assert.Equal(900, card.Height);

            host.MoveHomeCard("p", "w", "invalid");
            host.MoveHomeCard("p", "w", "bottom-left");
            host.ResizeHomeCard("p", "w", 420, 260);
            await host.ReloadAsync();
            card = Assert.Single(host.HomeCards);
            Assert.Equal("bottom-left", card.Position);
            Assert.Equal(420, card.Width);
            Assert.Equal(260, card.Height);

            host.ResetHomeCardLayout("p", "w");
            Assert.Equal("top-right", card.Position);
            Assert.Equal(333, card.Width);
            Assert.Equal(410, card.Height);
            Assert.Single(host.HomeCardsTopRight);
            Assert.Empty(host.HomeCardsBottomLeft);
            JNode root = settings.GetNode("widgetHomeLayouts");
            Assert.True(root == null || root["p|w"] == null);

            await host.ReloadAsync();
            card = Assert.Single(host.HomeCards);
            Assert.Equal("top-right", card.Position);
            Assert.Equal(333, card.Width);
            Assert.Equal(410, card.Height);
        }

        [Fact]
        public void NullSettingsOperationsAndHintsWork()
        {
            var manager = new LayoutWidgetManager();
            manager.Items.Add(CreateWidget("w", "auto", 0, 0));
            var host = CreateHost(manager);
            host.HomeCards.Add(new WidgetCardViewModel { PluginId = "p", WidgetId = "w", Position = "auto", Width = double.NaN, Height = 220 });
            host.MoveHomeCard("p", "w", "top-right");
            Assert.Equal("top-right", host.HomeCards[0].Position);
            Assert.Single(host.HomeCardsTopRight);
            host.ResizeHomeCard("p", "w", 200, 200);
            host.ResetHomeCardLayout("p", "w");

            Assert.False(string.IsNullOrEmpty(L.Widgets.MoveHint));
            Assert.NotEqual("widgets.moveHint", L.Widgets.MoveHint);
            Assert.False(string.IsNullOrEmpty(L.Widgets.ResizeHint));
            Assert.NotEqual("widgets.resizeHint", L.Widgets.ResizeHint);
            Assert.False(string.IsNullOrEmpty(L.Widgets.ResetLayoutHint));
            Assert.NotEqual("widgets.resetLayout", L.Widgets.ResetLayoutHint);
        }

        private static WidgetUiHostViewModel CreateHost(LayoutWidgetManager manager, CoreSettings settings = null)
        {
            return new WidgetUiHostViewModel(manager, new LayoutResourceService(), null, new LayoutDispatcher(), settings);
        }

        private static InstalledWidget CreateWidget(string id, string position, int width, int height)
        {
            return new InstalledWidget(
                "p",
                id,
                "1",
                id,
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    Position = position,
                    Width = width,
                    Height = height,
                    Layout = new WidgetLayoutNodeDefinition { Type = "box", Child = new WidgetLayoutNodeDefinition { Type = "text", Content = id } },
                });
        }

        private sealed class LayoutDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class LayoutResourceService : IWidgetResourceService
        {
            public Task<IDictionary<string, string>> FetchFieldsAsync(string url, IDictionary<string, string> extract, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                return Task.FromResult<IDictionary<string, string>>(new Dictionary<string, string>());
            }

            public Task<byte[]> FetchImageAsync(string url, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                return Task.FromResult<byte[]>(null);
            }
        }

        private sealed class LayoutWidgetManager : IWidgetManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public event EventHandler Changed { add { } remove { } }
            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken) { return Task.FromResult<IList<InstalledWidget>>(new List<InstalledWidget>(Items)); }
            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken) { return Task.FromResult(new WidgetInstallResult("p", "1", Items)); }
            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken) { return Task.FromResult(Items[0]); }
            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken) { return Task.FromResult(0); }
        }
    }
}
