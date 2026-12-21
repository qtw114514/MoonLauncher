using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui.Plugins;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetHostFixTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-widget-host-fix-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Fact]
        public async Task ResizeDoesNotRebucketAndSamePositionMoveDoesNotRebucket()
        {
            var manager = new HostWidgetManager();
            manager.Items.Add(CreateWidget("a", "1", "p1", "top-left", 0, 200));
            manager.Items.Add(CreateWidget("b", "1", "p1", "auto", 0, 200));
            var host = new WidgetUiHostViewModel(manager, new StubResources(), null, new InlineDispatcher());
            await host.ReloadAsync();

            int leftEvents = 0;
            host.HomeCardsTopLeft.CollectionChanged += delegate { leftEvents++; };

            host.ResizeHomeCard("p1", "a", 500, 300);
            Assert.Equal(0, leftEvents);
            Assert.Equal(500, host.HomeCardsTopLeft[0].Width);
            Assert.Equal(300, host.HomeCardsTopLeft[0].Height);

            host.MoveHomeCard("p1", "a", "top-left");
            Assert.Equal(0, leftEvents);

            host.MoveHomeCard("p1", "a", "bottom-right");
            Assert.Contains(host.HomeCardsBottomRight, c => c.WidgetId == "a");
        }

        [Fact]
        public async Task DefaultWidthClampsSmallValuesToMinimum()
        {
            var manager = new HostWidgetManager();
            manager.Items.Add(CreateWidget("w179", "1", "p1", "top-left", 179, 200));
            manager.Items.Add(CreateWidget("w1", "1", "p1", "top-left", 1, 200));
            manager.Items.Add(CreateWidget("w0", "1", "p1", "top-left", 0, 200));
            var host = new WidgetUiHostViewModel(manager, new StubResources(), null, new InlineDispatcher());
            await host.ReloadAsync();

            Assert.Equal(180, host.HomeCards.Single(c => c.WidgetId == "w179").Width);
            Assert.Equal(180, host.HomeCards.Single(c => c.WidgetId == "w1").Width);
            Assert.True(double.IsNaN(host.HomeCards.Single(c => c.WidgetId == "w0").Width));
        }

        [Fact]
        public async Task ReloadPrunesOnlyUninstalledPluginLayoutsAndKeepsDisabledCards()
        {
            Directory.CreateDirectory(_directory);
            using (var settings = new CoreSettings(Path.Combine(_directory, "settings.json")))
            {
                var layouts = JNode.CreateObject();
                layouts["gone|w"] = LayoutEntry();
                layouts["keep|enabled"] = LayoutEntry();
                layouts["keep|disabled"] = LayoutEntry();
                settings.SetNode("widgetHomeLayouts", layouts);

                var manager = new HostWidgetManager { ReturnNullSnapshot = false };
                manager.Items.Add(CreateWidget("enabled", "1", "keep", "top-left", 0, 200));
                manager.Items.Add(CreateWidget("disabled", "1", "keep", "top-left", 0, 200, false));

                var host = new WidgetUiHostViewModel(manager, new StubResources(), null, new InlineDispatcher(), settings);
                await host.ReloadAsync();

                JNode root = settings.GetNode("widgetHomeLayouts");
                Assert.Null(root["gone|w"]);
                Assert.NotNull(root["keep|enabled"]);
                Assert.NotNull(root["keep|disabled"]);
            }
        }

        [Fact]
        public async Task NullSnapshotDoesNotPruneSavedLayouts()
        {
            Directory.CreateDirectory(_directory);
            using (var settings = new CoreSettings(Path.Combine(_directory, "settings.json")))
            {
                var layouts = JNode.CreateObject();
                layouts["keep|w"] = LayoutEntry();
                settings.SetNode("widgetHomeLayouts", layouts);
                var manager = new HostWidgetManager { ReturnNullSnapshot = true };
                var host = new WidgetUiHostViewModel(manager, new StubResources(), null, new InlineDispatcher(), settings);
                await host.ReloadAsync();
                Assert.NotNull(settings.GetNode("widgetHomeLayouts")["keep|w"]);
            }
        }

        [Theory]
        [InlineData("signature", "ErrorSignature")]
        [InlineData("hash", "ErrorHashMismatch")]
        [InlineData("size", "ErrorHashMismatch")]
        [InlineData("manifest", "ErrorInvalid")]
        public void InstallPackageExceptionsMapToSpecificMessages(string code, string expectedProperty)
        {
            var manager = new InstallManager { Error = new WidgetPackageException(code, "detail") };
            var dialogs = new RecordingDialogs();
            CreateWidgetsViewModel(manager, dialogs).InstallFileCommand.Execute("x.mlp");

            string expected = expectedProperty == "ErrorSignature" ? L.Widgets.ErrorSignature
                : expectedProperty == "ErrorHashMismatch" ? L.Widgets.ErrorHashMismatch
                : L.Widgets.ErrorInvalid;
            Assert.Equal(expected, Assert.Single(dialogs.Messages));
        }

        [Fact]
        public void InstallVersionConflictMapsToVersionInstalledMessage()
        {
            var manager = new InstallManager { Error = new InvalidOperationException("widget package version is already installed: p 1.0.0") };
            var dialogs = new RecordingDialogs();
            CreateWidgetsViewModel(manager, dialogs).InstallFileCommand.Execute("x.mlp");
            Assert.Equal(L.Widgets.ErrorVersionInstalled, Assert.Single(dialogs.Messages));
        }

        private static WidgetsViewModel CreateWidgetsViewModel(IWidgetManager manager, RecordingDialogs dialogs)
        {
            return new WidgetsViewModel(new InlineDispatcher(), manager, new StubPicker(), dialogs, new StubNotifications(), new StubNavigation());
        }

        private static JNode LayoutEntry()
        {
            var entry = JNode.CreateObject();
            entry["position"] = JNode.CreateString("top-left");
            entry["width"] = JNode.CreateNumber(200);
            entry["height"] = JNode.CreateNumber(220);
            return entry;
        }

        private static InstalledWidget CreateWidget(string id, string version, string pluginId, string position, int width, int height, bool enabled = true)
        {
            return new InstalledWidget(pluginId, id, version, id, string.Empty, string.Empty, enabled, "l0", null,
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    Position = position,
                    Width = width,
                    Height = height,
                    Layout = new WidgetLayoutNodeDefinition { Type = "box", Child = new WidgetLayoutNodeDefinition { Type = "text", Content = id } }
                });
        }

        private sealed class HostWidgetManager : IWidgetManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public bool ReturnNullSnapshot;
            public event EventHandler Changed { add { } remove { } }
            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(ReturnNullSnapshot ? null : new List<InstalledWidget>(Items) as IList<InstalledWidget>);
            }
            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken) { return Task.FromResult(0); }
        }

        private sealed class InstallManager : IWidgetManager
        {
            public Exception Error;
            public event EventHandler Changed { add { } remove { } }
            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<InstalledWidget>>(new List<InstalledWidget>());
            }
            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken)
            {
                if (Error != null) throw Error;
                return Task.FromResult(new WidgetInstallResult("p", "1", new List<InstalledWidget>()));
            }
            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken) { return Task.FromResult(0); }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class StubResources : IWidgetResourceService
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

        private sealed class StubPicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }

        private sealed class RecordingDialogs : IDialogService
        {
            public readonly List<string> Messages = new List<string>();
            public Task ShowMessageAsync(string title, string message) { Messages.Add(message); return Task.FromResult(0); }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(false); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.FromResult(0); }
        }

        private sealed class StubNotifications : INotificationService
        {
            public void Show(string title, string message) { }
        }

        private sealed class StubNavigation : INavigationService
        {
            public event Action CurrentPageChanged { add { } remove { } }
            public string CurrentPageKey { get { return string.Empty; } }
            public bool CanGoBack { get { return false; } }
            public void NavigateTo(string pageKey) { }
            public void Back() { }
        }
    }
}
