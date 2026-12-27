using System;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;
using SettingsVm = MoonLauncher.ViewModels.Settings.SettingsViewModel;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetSettingsMigrationTests : IDisposable
    {
        private readonly string _dir;

        public WidgetSettingsMigrationTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-widget-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void SelectSectionWidgetsSwitchesToCommonAndSetsFlagsExclusively()
        {
            SettingsVm vm = CreateViewModel();
            vm.SelectSection("sec-java");
            Assert.True(vm.IsAdvancedMode);

            vm.SelectSection("sec-widgets");

            Assert.Equal("sec-widgets", vm.SelectedSection);
            Assert.True(vm.IsCommonMode);
            Assert.False(vm.IsAdvancedMode);
            Assert.True(vm.IsWidgetsSection);
            Assert.False(vm.IsLaunchSection);
            Assert.False(vm.IsUpdateSection);
            Assert.Equal(L.Widgets.Title, vm.WidgetsSectionLabel);

            vm.SelectSection("widgets");
            Assert.Equal("sec-widgets", vm.SelectedSection);
            Assert.True(vm.IsWidgetsSection);
        }

        [Fact]
        public void AvaloniaNavigationRedirectsLegacyWidgetsRouteToSettingsSection()
        {
            SettingsVm vm = CreateViewModel();
            var nav = new MoonLauncher.Avalonia.Services.NavigationService();
            int redirects = 0;
            nav.WidgetsSectionRedirect = () => { redirects++; vm.SelectSection("sec-widgets"); };

            nav.NavigateTo(PageKeys.Widgets);

            Assert.Equal(PageKeys.Settings, nav.CurrentPageKey);
            Assert.Equal(1, redirects);
            Assert.True(vm.IsWidgetsSection);
            Assert.False(nav.CanGoBack);

            nav.NavigateTo(PageKeys.Home);
            nav.NavigateTo(PageKeys.Widgets);
            Assert.Equal(PageKeys.Settings, nav.CurrentPageKey);
            Assert.Equal(2, redirects);
            nav.Back();
            Assert.Equal(PageKeys.Home, nav.CurrentPageKey);

            nav.NavigateTo(PageKeys.Settings);
            nav.NavigateTo(PageKeys.Widgets);
            Assert.Equal(PageKeys.Settings, nav.CurrentPageKey);
            Assert.Equal(3, redirects);
        }

        [Fact]
        public void TuiNavigationRedirectsLegacyWidgetsRouteToSettingsSection()
        {
            SettingsVm vm = CreateViewModel();
            var nav = new MoonLauncher.Tui.Services.NavigationService();
            int redirects = 0;
            nav.WidgetsSectionRedirect = () => { redirects++; vm.SelectSection("sec-widgets"); };

            nav.NavigateTo(PageKeys.Home);
            nav.NavigateTo(PageKeys.Widgets);

            Assert.Equal(PageKeys.Settings, nav.CurrentPageKey);
            Assert.Equal(1, redirects);
            Assert.True(vm.IsCommonMode && vm.IsWidgetsSection);

            nav.NavigateTo(PageKeys.Widgets);
            Assert.Equal(2, redirects);
            nav.Back();
            Assert.Equal(PageKeys.Home, nav.CurrentPageKey);
        }

        private SettingsVm CreateViewModel()
        {
            return new SettingsVm(
                new WsInlineDispatcher(),
                new CoreSettings(Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json")),
                new WsFakeShell(),
                null,
                null,
                null);
        }

        private sealed class WsInlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class WsFakeShell : IShellService
        {
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }
    }
}
