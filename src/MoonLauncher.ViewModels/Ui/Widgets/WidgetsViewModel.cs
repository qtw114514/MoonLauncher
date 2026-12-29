using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class WidgetsViewModel : LocalizedViewModelBase
    {
        private readonly IWidgetManager _manager;
        private readonly IFilePickerService _filePicker;
        private readonly IDialogService _dialogs;
        private readonly INotificationService _notifications;
        private readonly INavigationService _navigation;

        public WidgetsViewModel(
            IUiDispatcher dispatcher,
            IWidgetManager manager,
            IFilePickerService filePicker,
            IDialogService dialogs,
            INotificationService notifications,
            INavigationService navigation)
            : base(dispatcher)
        {
            if (manager == null)
            {
                throw new ArgumentNullException("manager");
            }

            if (filePicker == null)
            {
                throw new ArgumentNullException("filePicker");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            if (notifications == null)
            {
                throw new ArgumentNullException("notifications");
            }

            if (navigation == null)
            {
                throw new ArgumentNullException("navigation");
            }

            _manager = manager;
            _filePicker = filePicker;
            _dialogs = dialogs;
            _notifications = notifications;
            _navigation = navigation;

            Widgets = new ObservableCollection<WidgetRowViewModel>();
            InstallCommand = new AsyncRelayCommand(InstallAsync, null);
            InstallFileCommand = new AsyncRelayCommand(parameter => InstallFromPathAsync(parameter as string), null);
            ToggleCommand = new AsyncRelayCommand(parameter => ToggleAsync((WidgetRowViewModel)parameter), null);
            UninstallCommand = new AsyncRelayCommand(parameter => UninstallAsync((WidgetRowViewModel)parameter), null);
            RunCommand = new AsyncRelayCommand(parameter => RunAsync((WidgetRowViewModel)parameter), null);
            BackCommand = new RelayCommand(() => _navigation.Back(), null);
            _manager.Changed += OnManagerChanged;
            Task ignored = ReloadAsync();
        }

        public ObservableCollection<WidgetRowViewModel> Widgets { get; private set; }

        public AsyncRelayCommand InstallCommand { get; private set; }

        public AsyncRelayCommand InstallFileCommand { get; private set; }

        public AsyncRelayCommand ToggleCommand { get; private set; }

        public AsyncRelayCommand UninstallCommand { get; private set; }

        public AsyncRelayCommand RunCommand { get; private set; }

        public RelayCommand BackCommand { get; private set; }

        public bool HasWidgets
        {
            get { return Widgets.Count > 0; }
        }

        public bool IsEmpty
        {
            get { return Widgets.Count == 0; }
        }

        public string Title { get { return L.Widgets.Title; } }

        public string Subtitle { get { return L.Widgets.Subtitle; } }

        public string InstallButtonText { get { return L.Widgets.Install; } }

        public string EmptyText { get { return L.Widgets.Empty; } }

        public string BackButtonText { get { return L.Widgets.Back; } }

        public string UninstallButtonText { get { return L.Widgets.Uninstall; } }

        public string RunButtonText { get { return L.Widgets.Run; } }

        public string PermissionsLabel { get { return L.Widgets.PermissionsLabel; } }

        private async Task InstallAsync()
        {
            string path = await _filePicker.PickFileAsync(L.Widgets.PickerFilter).ConfigureAwait(false);
            await InstallFromPathAsync(path).ConfigureAwait(false);
        }

        private async Task InstallFromPathAsync(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                await InstallWithHostsAsync(path).ConfigureAwait(false);
            }
            catch (WidgetPackageException)
            {
                await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorInvalid).ConfigureAwait(false);
            }
            catch (FormatException)
            {
                await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorInvalid).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorDuplicate).ConfigureAwait(false);
            }
            catch (Exception)
            {
                RunOnUi(() => _notifications.Show(L.Widgets.ErrorTitle, L.Widgets.ErrorFailed));
            }
        }

        private async Task InstallWithHostsAsync(string path)
        {
            IWidgetPackageManager packages = _manager as IWidgetPackageManager;
            var granted = new List<string>();
            bool initial = true;

            for (int round = 0; round < 5; round++)
            {
                try
                {
                    WidgetInstallResult result = initial
                        ? await _manager.InstallAsync(path, CancellationToken.None).ConfigureAwait(false)
                        : await packages.InstallAsync(path, new List<string>(granted), CancellationToken.None).ConfigureAwait(false);
                    RunOnUi(() => _notifications.Show(L.Widgets.Title, string.Format(L.Widgets.InstallSuccessFormat, result.PluginId)));
                    return;
                }
                catch (WidgetPackageException ex) when (ex.Code == "permission")
                {
                    initial = false;
                    if (packages == null || round == 4 || ex.MissingPermissions == null || ex.MissingPermissions.Count == 0)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
                        return;
                    }

                    var pending = new List<string>();
                    for (int i = 0; i < ex.MissingPermissions.Count; i++)
                    {
                        string host = ex.MissingPermissions[i];
                        if (!string.IsNullOrWhiteSpace(host) && !granted.Contains(host) && !pending.Contains(host))
                        {
                            pending.Add(host);
                        }
                    }

                    if (pending.Count == 0)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
                        return;
                    }

                    string message = string.Format(L.Widgets.ConfirmPermissionsFormat, Path.GetFileNameWithoutExtension(path), string.Join(", ", pending));
                    bool confirmed = await _dialogs.ShowConfirmAsync(L.Widgets.ConfirmTitle, message).ConfigureAwait(false);
                    if (!confirmed)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
                        return;
                    }

                    granted.AddRange(pending);
                }
            }

            await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
        }

        private async Task RunAsync(WidgetRowViewModel row)
        {
            if (row == null || !row.CanRun || !(_manager is IWidgetPackageManager packages))
            {
                return;
            }

            try
            {
                string result = await packages.InvokeL1Async(row.PluginId, row.WidgetId, "increment", "null", CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    row.StateText = result;
                    _notifications.Show(row.Title, result);
                });
            }
            catch (Exception ex)
            {
                string message = ex.GetType().Name == "PluginRemoteException" ? L.Widgets.ErrorNetwork : L.Widgets.ErrorFailed;
                RunOnUi(() => _notifications.Show(L.Widgets.ErrorTitle, message));
            }
        }

        private async Task ToggleAsync(WidgetRowViewModel row)
        {
            if (row == null)
            {
                return;
            }

            try
            {
                await _manager.SetEnabledAsync(row.PluginId, row.WidgetId, !row.IsEnabled, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                RunOnUi(() => _notifications.Show(L.Widgets.ErrorTitle, L.Widgets.ErrorFailed));
            }
        }

        private async Task UninstallAsync(WidgetRowViewModel row)
        {
            if (row == null)
            {
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.Widgets.ConfirmTitle,
                string.Format(L.Widgets.ConfirmMessageFormat, row.PluginId)).ConfigureAwait(false);
            if (!confirmed)
            {
                return;
            }

            try
            {
                await _manager.UninstallAsync(row.PluginId, CancellationToken.None).ConfigureAwait(false);
            }
            catch (KeyNotFoundException)
            {
                await ReloadAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                RunOnUi(() => _notifications.Show(L.Widgets.ErrorTitle, L.Widgets.ErrorFailed));
            }
        }

        private void OnManagerChanged(object sender, EventArgs args)
        {
            RunOnUi(() => { Task ignored = ReloadAsync(); });
        }

        private async Task ReloadAsync()
        {
            IList<InstalledWidget> snapshot = await _manager.GetWidgetsAsync(CancellationToken.None).ConfigureAwait(false);
            RunOnUi(() =>
            {
                Widgets.Clear();
                foreach (InstalledWidget widget in snapshot)
                {
                    Widgets.Add(new WidgetRowViewModel(widget));
                }

                RaisePropertyChanged("HasWidgets");
                RaisePropertyChanged("IsEmpty");
            });
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Subtitle");
            RaisePropertyChanged("InstallButtonText");
            RaisePropertyChanged("EmptyText");
            RaisePropertyChanged("BackButtonText");
            RaisePropertyChanged("UninstallButtonText");
            RaisePropertyChanged("RunButtonText");
            RaisePropertyChanged("PermissionsLabel");
        }
    }
}
