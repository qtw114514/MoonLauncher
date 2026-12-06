using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui.Widgets;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Widgets
{
    public sealed class WidgetsViewModelTests
    {
        [Fact]
        public void ConstructorLoadsExistingWidgets()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(new InstalledWidget("p1", "w1", "1.0.0", "Clock", string.Empty, string.Empty, false));

            var viewModel = CreateViewModel(manager, new FakeFilePickerService(), new FakeDialogService());

            Assert.Single(viewModel.Widgets);
            Assert.True(viewModel.HasWidgets);
            Assert.False(viewModel.IsEmpty);
            Assert.Equal("Clock", viewModel.Widgets[0].Title);
        }

        [Fact]
        public void EmptyManagerShowsEmptyState()
        {
            var viewModel = CreateViewModel(new FakeWidgetManager(), new FakeFilePickerService(), new FakeDialogService());

            Assert.True(viewModel.IsEmpty);
            Assert.False(viewModel.HasWidgets);
        }

        [Fact]
        public void InstallPicksFileAndRefreshesRows()
        {
            var manager = new FakeWidgetManager();
            var picker = new FakeFilePickerService { Path = "clock.json" };
            var notifications = new FakeNotificationService();
            var viewModel = CreateViewModel(manager, picker, new FakeDialogService(), notifications);

            viewModel.InstallCommand.Execute(null);

            Assert.Equal(1, manager.InstallCalls);
            Assert.Equal("clock.json", manager.LastInstalledPath);
            Assert.Single(viewModel.Widgets);
            Assert.Single(notifications.Messages);
        }

        [Fact]
        public void InstallCancelledPickerDoesNothing()
        {
            var manager = new FakeWidgetManager();
            var viewModel = CreateViewModel(manager, new FakeFilePickerService(), new FakeDialogService());

            viewModel.InstallCommand.Execute(null);

            Assert.Equal(0, manager.InstallCalls);
        }

        [Fact]
        public void InstallFileCommandInstallsDroppedPathWithoutPicker()
        {
            var manager = new FakeWidgetManager();
            var picker = new FakeFilePickerService();
            var viewModel = CreateViewModel(manager, picker, new FakeDialogService());

            viewModel.InstallFileCommand.Execute("dropped.json");

            Assert.Equal(1, manager.InstallCalls);
            Assert.Equal("dropped.json", manager.LastInstalledPath);
            Assert.Equal(0, picker.Calls);
        }

        [Fact]
        public void InstallFileCommandIgnoresEmptyPath()
        {
            var manager = new FakeWidgetManager();
            var viewModel = CreateViewModel(manager, new FakeFilePickerService(), new FakeDialogService());

            viewModel.InstallFileCommand.Execute(null);
            viewModel.InstallFileCommand.Execute(string.Empty);

            Assert.Equal(0, manager.InstallCalls);
        }

        [Fact]
        public void InstallInvalidManifestShowsInvalidMessage()
        {
            var manager = new FakeWidgetManager { InstallError = new FormatException("bad json") };
            var dialogs = new FakeDialogService();
            var viewModel = CreateViewModel(manager, new FakeFilePickerService { Path = "x.json" }, dialogs);

            viewModel.InstallCommand.Execute(null);

            Assert.Contains(L.Widgets.ErrorInvalid, dialogs.Messages);
        }

        [Fact]
        public void InstallDuplicateShowsDuplicateMessage()
        {
            var manager = new FakeWidgetManager { InstallError = new InvalidOperationException("duplicate") };
            var dialogs = new FakeDialogService();
            var viewModel = CreateViewModel(manager, new FakeFilePickerService { Path = "x.json" }, dialogs);

            viewModel.InstallCommand.Execute(null);

            Assert.Contains(L.Widgets.ErrorDuplicate, dialogs.Messages);
        }

        [Fact]
        public void ToggleEnablesDisabledWidget()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(new InstalledWidget("p1", "w1", "1.0.0", "Clock", string.Empty, string.Empty, false));
            var viewModel = CreateViewModel(manager, new FakeFilePickerService(), new FakeDialogService());

            viewModel.ToggleCommand.Execute(viewModel.Widgets[0]);

            Assert.Equal("w1", manager.LastToggledWidget);
            Assert.True(manager.LastToggleValue);
            Assert.True(viewModel.Widgets[0].IsEnabled);
        }

        [Fact]
        public void UninstallRunsOnlyAfterConfirmation()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(new InstalledWidget("p1", "w1", "1.0.0", "Clock", string.Empty, string.Empty, true));
            var dialogs = new FakeDialogService { ConfirmResult = false };
            var viewModel = CreateViewModel(manager, new FakeFilePickerService(), dialogs);

            viewModel.UninstallCommand.Execute(viewModel.Widgets[0]);
            Assert.Null(manager.LastUninstalledPlugin);

            dialogs.ConfirmResult = true;
            viewModel.UninstallCommand.Execute(viewModel.Widgets[0]);
            Assert.Equal("p1", manager.LastUninstalledPlugin);
            Assert.True(viewModel.IsEmpty);
        }

        [Fact]
        public void BackCommandNavigatesBack()
        {
            var navigation = new FakeNavigationService();
            var viewModel = new WidgetsViewModel(
                new InlineDispatcher(),
                new FakeWidgetManager(),
                new FakeFilePickerService(),
                new FakeDialogService(),
                new FakeNotificationService(),
                navigation);

            viewModel.BackCommand.Execute(null);

            Assert.Equal(1, navigation.BackCalls);
        }

        private static WidgetsViewModel CreateViewModel(FakeWidgetManager manager, FakeFilePickerService picker, FakeDialogService dialogs, FakeNotificationService notifications = null)
        {
            return new WidgetsViewModel(
                new InlineDispatcher(),
                manager,
                picker,
                dialogs,
                notifications ?? new FakeNotificationService(),
                new FakeNavigationService());
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                action();
            }

            public void Send(Action action)
            {
                action();
            }
        }

        private sealed class FakeWidgetManager : IWidgetManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public int InstallCalls;
            public string LastInstalledPath;
            public Exception InstallError;
            public string LastToggledWidget;
            public bool LastToggleValue;
            public string LastUninstalledPlugin;

            public event EventHandler Changed;

            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<InstalledWidget>>(new List<InstalledWidget>(Items));
            }

            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken)
            {
                if (InstallError != null)
                {
                    throw InstallError;
                }

                InstallCalls++;
                LastInstalledPath = sourcePath;
                var widget = new InstalledWidget("p1", "w1", "1.0.0", "Clock", string.Empty, string.Empty, false);
                Items.Add(widget);
                RaiseChanged();
                return Task.FromResult(new WidgetInstallResult("p1", "1.0.0", new List<InstalledWidget> { widget }));
            }

            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken)
            {
                LastToggledWidget = widgetId;
                LastToggleValue = enabled;
                for (int i = 0; i < Items.Count; i++)
                {
                    if (Items[i].WidgetId == widgetId)
                    {
                        InstalledWidget old = Items[i];
                        Items[i] = new InstalledWidget(pluginId, widgetId, old.Version, old.Title, old.Description, old.Icon, enabled);
                        RaiseChanged();
                        return Task.FromResult(Items[i]);
                    }
                }

                throw new KeyNotFoundException(widgetId);
            }

            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken)
            {
                LastUninstalledPlugin = pluginId;
                Items.RemoveAll(item => item.PluginId == pluginId);
                RaiseChanged();
                return Task.FromResult(0);
            }

            private void RaiseChanged()
            {
                EventHandler handler = Changed;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        private sealed class FakeFilePickerService : IFilePickerService
        {
            public string Path;
            public int Calls;

            public Task<string> PickFileAsync(string filters)
            {
                Calls++;
                return Task.FromResult(Path);
            }

            public Task<string> PickFolderAsync()
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> SaveFileAsync(string defaultName)
            {
                return Task.FromResult<string>(null);
            }
        }

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<string> Messages = new List<string>();
            public bool ConfirmResult;

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(message);
                return Task.FromResult(0);
            }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                return Task.FromResult(ConfirmResult);
            }

            public Task<bool> ShowRetryAsync(string title, string message, string retryText)
            {
                return Task.FromResult(false);
            }

            public Task ShowCrashAsync(CrashReport report)
            {
                return Task.FromResult(0);
            }
        }

        private sealed class FakeNotificationService : INotificationService
        {
            public readonly List<string> Messages = new List<string>();

            public void Show(string title, string message)
            {
                Messages.Add(message);
            }
        }

        private sealed class FakeNavigationService : INavigationService
        {
            public int BackCalls;

            public event Action CurrentPageChanged
            {
                add { }
                remove { }
            }

            public string CurrentPageKey
            {
                get { return null; }
            }

            public bool CanGoBack
            {
                get { return false; }
            }

            public void NavigateTo(string pageKey)
            {
            }

            public void Back()
            {
                BackCalls++;
            }
        }
    }
}
