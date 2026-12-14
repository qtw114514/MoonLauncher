using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.Avalonia.Converters;
using MoonLauncher.Avalonia.Views;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.Avalonia
{
    [Collection("AvaloniaHeadless")]
    public sealed class LoaderSelectionPanelTests
    {
        [AvaloniaFact]
        public async Task ExpandedForgeCardShowsVersionsAndOptiFineToggle()
        {
            Application app = Application.Current;
            if (app.Styles.Count == 0) app.Styles.Add(new global::Avalonia.Themes.Fluent.FluentTheme());
            if (!app.Resources.ContainsKey("IconKeyConverter")) app.Resources["IconKeyConverter"] = new IconKeyConverter();
            app.Resources["Brush.TextPrimary"] = global::Avalonia.Media.Brushes.White;
            app.Resources["Brush.TextSecondary"] = global::Avalonia.Media.Brushes.Gray;
            app.Resources["Brush.TextTertiary"] = global::Avalonia.Media.Brushes.Gray;
            app.Resources["Brush.Accent"] = global::Avalonia.Media.Brushes.Blue;
            app.Resources["Brush.AccentSoft"] = global::Avalonia.Media.Brushes.DarkBlue;
            app.Resources["Brush.AccentText"] = global::Avalonia.Media.Brushes.White;
            app.Resources["Brush.SurfaceSubtle"] = global::Avalonia.Media.Brushes.Black;
            app.Resources["Brush.Surface"] = global::Avalonia.Media.Brushes.Black;
            app.Resources["Brush.Line"] = global::Avalonia.Media.Brushes.Gray;
            app.Resources["Brush.ControlHoverTransparent"] = global::Avalonia.Media.Brushes.DarkGray;
            app.Resources["Brush.Success"] = global::Avalonia.Media.Brushes.Green;
            app.Resources["Brush.Warning"] = global::Avalonia.Media.Brushes.Orange;

            var vm = new LoaderSelectionViewModel(new StubService());
            var panel = new LoaderSelectionPanel { DataContext = vm };
            var window = new Window { Content = panel, Width = 700, Height = 600 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            await vm.LoadAsync("1.12.2", VersionLoader.Fabric, null, false, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var lists = panel.GetVisualDescendants().OfType<ListBox>().ToList();
            var list = Assert.Single(lists, l => l.IsEffectivelyVisible && l.Bounds.Height > 0);
            Assert.NotNull(list.ItemsSource);
            Assert.True(list.GetVisualDescendants().OfType<ListBoxItem>().Count() >= 2);

            var fabricCard = vm.Cards.First(c => c.Loader == VersionLoader.Fabric);
            var optiFineToggle = panel.GetVisualDescendants().OfType<ToggleButton>()
                .Last(t => ReferenceEquals(t.DataContext, fabricCard));
            Assert.True(optiFineToggle.IsEffectivelyVisible);
            Assert.True(optiFineToggle.IsEnabled);
            Assert.False(vm.ShowOptiFineVersionPicker);

            optiFineToggle.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(vm.ShowOptiFineVersionPicker);
            Assert.True(vm.HasWarning);
            Assert.Contains("OptiFine", vm.SelectionSummary);
            var optiFineList = Assert.Single(lists, l => l.IsEffectivelyVisible && !ReferenceEquals(l, list));
            Assert.Equal(2, optiFineList.ItemsSource.Cast<object>().Count());
            Assert.NotNull(vm.SelectedOptiFineVersion);

            vm.ToggleCardCommand.Execute(vm.Cards[0]);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.False(list.IsEffectivelyVisible);
            var vanillaOptiFine = panel.GetVisualDescendants().OfType<ToggleButton>()
                .Last(t => ReferenceEquals(t.DataContext, vm.Cards[0]));
            Assert.True(vanillaOptiFine.IsEffectivelyVisible);
            Assert.True(vanillaOptiFine.IsEnabled);

            vm.ToggleCardCommand.Execute(vm.Cards[0]);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.False(vanillaOptiFine.IsEffectivelyVisible);

            window.Close();
        }

        private sealed class StubService : IInstallService
        {
            public Task<List<LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<LoaderVersionInfo>
                {
                    new LoaderVersionInfo { Version = "14.23.5.2860", Label = "14.23.5.2860", IsStable = true },
                    new LoaderVersionInfo { Version = "14.23.5.2859", Label = "14.23.5.2859", IsStable = true },
                });
            }

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null) => Task.FromResult(mcVersion);
            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false) => Task.FromResult(mcVersion);
            public Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, LoaderInstallOptions options = null) => Task.FromResult(mcVersion);
            public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken) => Task.CompletedTask;
            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken) => Task.FromResult(new List<string>());
            public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken) => Task.CompletedTask;
            public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken) => Task.CompletedTask;
            public void RemoveOptiFineMod(string versionId, VersionLoader loader) { }
            public Task DeleteVersionAsync(string versionId) => Task.CompletedTask;
        }
    }
}
