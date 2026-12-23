using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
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

        public static string SelectPreferredInstallFile(IEnumerable<string> paths)
        {
            string fallback = null;
            if (paths == null)
            {
                return null;
            }
            foreach (string path in paths)
            {
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }
                if (path.EndsWith(".mlp", StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
                if (fallback == null)
                {
                    fallback = path;
                }
            }
            return fallback;
        }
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
            AddTrustedKeyCommand = new RelayCommand(AddTrustedKey, null);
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

        public RelayCommand AddTrustedKeyCommand { get; private set; }

        public string TrustedKeyId { get; set; }

        public string TrustedKeySource { get; set; }

        public string TrustedKeysTitle { get { return L.Widgets.TrustedKeysTitle; } }

        public string TrustedKeyIdHint { get { return L.Widgets.TrustedKeyIdHint; } }

        public string TrustedKeySourceHint { get { return L.Widgets.TrustedKeySourceHint; } }

        public string AddTrustedKeyButtonText { get { return L.Widgets.AddTrustedKey; } }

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
                await InstallWithPermissionsAsync(path).ConfigureAwait(false);
            }
            catch (WidgetPackageException ex)
            {
                string message;
                switch (ex.Code)
                {
                    case "signature": message = L.Widgets.ErrorSignature; break;
                    case "hash":
                    case "size": message = L.Widgets.ErrorHashMismatch; break;
                    case "permission": message = L.Widgets.ErrorPermission; break;
                    default: message = L.Widgets.ErrorInvalid; break;
                }

                await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, message).ConfigureAwait(false);
            }
            catch (FormatException)
            {
                await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorInvalid).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                string message = ex.Message != null && ex.Message.IndexOf("version is already installed", StringComparison.Ordinal) >= 0
                    ? L.Widgets.ErrorVersionInstalled
                    : L.Widgets.ErrorDuplicate;
                await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, message).ConfigureAwait(false);
            }
            catch (Exception)
            {
                RunOnUi(() => _notifications.Show(L.Widgets.ErrorTitle, L.Widgets.ErrorFailed));
            }
        }

        private async Task InstallWithPermissionsAsync(string path)
        {
            IWidgetPackageManager packages = _manager as IWidgetPackageManager;
            var granted = new List<string>();
            bool initial = true;
            bool allowUnsigned = false;

            for (int round = 0; round < 5; round++)
            {
                try
                {
                    WidgetInstallResult result;
                    if (allowUnsigned)
                    {
                        result = await InstallAllowUnsignedAsync(path, granted).ConfigureAwait(false);
                    }
                    else
                    {
                        result = initial || packages == null
                            ? await _manager.InstallAsync(path, CancellationToken.None).ConfigureAwait(false)
                            : await packages.InstallAsync(path, new List<string>(granted), CancellationToken.None).ConfigureAwait(false);
                    }

                    RunOnUi(() => _notifications.Show(L.Widgets.Title, string.Format(L.Widgets.InstallSuccessFormat, result.PluginId)));
                    return;
                }
                catch (WidgetPackageException ex) when (ex.Code == "signature" && !allowUnsigned)
                {
                    bool confirmed = await _dialogs.ShowConfirmAsync(L.Widgets.ConfirmTitle, L.Widgets.ConfirmUnsignedRisk).ConfigureAwait(false);
                    if (!confirmed)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorSignature).ConfigureAwait(false);
                        return;
                    }

                    allowUnsigned = true;
                    round--;
                }
                catch (WidgetPackageException ex) when (ex.Code == "permission")
                {
                    initial = false;
                    if (packages == null || round == 4)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
                        return;
                    }

                    var missing = new List<string>();
                    if (ex.MissingPermissions != null)
                    {
                        for (int i = 0; i < ex.MissingPermissions.Count; i++)
                        {
                            string item = ex.MissingPermissions[i];
                            if (!string.IsNullOrWhiteSpace(item) && !missing.Contains(item))
                            {
                                missing.Add(item);
                            }
                        }
                    }

                    if (missing.Count == 0 && !string.IsNullOrEmpty(ex.Message))
                    {
                        string fallback = ex.Message;
                        int colon = fallback.LastIndexOf(':');
                        if (colon >= 0)
                        {
                            fallback = fallback.Substring(colon + 1).Trim();
                        }

                        if (!string.IsNullOrWhiteSpace(fallback))
                        {
                            missing.Add(fallback);
                        }
                    }

                    var pending = new List<string>();
                    for (int i = 0; i < missing.Count; i++)
                    {
                        if (!granted.Contains(missing[i]) && !pending.Contains(missing[i]))
                        {
                            pending.Add(missing[i]);
                        }
                    }

                    if (pending.Count == 0)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
                        return;
                    }

                    var domains = new List<string>();
                    var scopes = new List<string>();
                    for (int i = 0; i < pending.Count; i++)
                    {
                        if (pending[i].StartsWith("ui-scope:", StringComparison.Ordinal))
                        {
                            scopes.Add(pending[i]);
                        }
                        else
                        {
                            domains.Add(pending[i]);
                        }
                    }

                    string message;
                    if (domains.Count > 0)
                    {
                        message = string.Format(L.Widgets.ConfirmPermissionsFormat, Path.GetFileNameWithoutExtension(path), string.Join(", ", domains));
                        if (scopes.Count > 0)
                        {
                            message += "\n" + L.Widgets.ConfirmScopePermissions;
                        }
                    }
                    else
                    {
                        message = L.Widgets.ConfirmScopePermissions;
                    }

                    bool confirmed = await _dialogs.ShowConfirmAsync(L.Widgets.ConfirmTitle, message).ConfigureAwait(false);
                    if (!confirmed)
                    {
                        await _dialogs.ShowMessageAsync(L.Widgets.ErrorTitle, L.Widgets.ErrorPermission).ConfigureAwait(false);
                        return;
                    }

                    for (int i = 0; i < missing.Count; i++)
                    {
                        if (!granted.Contains(missing[i]))
                        {
                            granted.Add(missing[i]);
                        }
                    }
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
                string result = await packages.InvokeL1Async(row.PluginId, row.WidgetId, "get", "{}", CancellationToken.None).ConfigureAwait(false);
                RunOnUi(() =>
                {
                    row.StateText = result;
                    _notifications.Show(row.Title, result);
                });
            }
            catch (Exception ex)
            {
                string message = IsPluginRemoteException(ex)
                    ? L.Widgets.ErrorPluginExec
                    : ex is System.IO.IOException || ex is TimeoutException ? L.Widgets.ErrorNetwork : L.Widgets.ErrorFailed;
                RunOnUi(() =>
                {
                    row.StateText = message;
                    _notifications.Show(L.Widgets.ErrorTitle, message);
                });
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
                    Widgets.Add(new WidgetRowViewModel(widget, widget.HasExecutableEntry));
                }

                RaisePropertyChanged("HasWidgets");
                RaisePropertyChanged("IsEmpty");
            });
        }

        private async Task<WidgetInstallResult> InstallAllowUnsignedAsync(string path, List<string> granted)
        {
            MethodInfo method = _manager.GetType().GetMethod("InstallAsync", new[]
            {
                typeof(string), typeof(IEnumerable<string>), typeof(bool), typeof(CancellationToken)
            });
            if (method == null)
            {
                throw new InvalidOperationException("widget manager does not support confirmed L1 installation");
            }

            try
            {
                var task = method.Invoke(_manager, new object[]
                {
                    path, new List<string>(granted), true, CancellationToken.None
                }) as Task<WidgetInstallResult>;
                return task == null ? null : await task.ConfigureAwait(false);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        private void AddTrustedKey()
        {
            try
            {
                MethodInfo method = _manager.GetType().GetMethod("AddTrustedKeySource", new[] { typeof(string), typeof(string) });
                if (method == null)
                {
                    throw new InvalidOperationException("widget manager does not support trusted keys");
                }

                string keyId = (string)method.Invoke(_manager, new object[] { TrustedKeyId, TrustedKeySource });
                RunOnUi(() => _notifications.Show(TrustedKeysTitle, string.Format(L.Widgets.TrustedKeyAddedFormat, keyId)));
            }
            catch (Exception)
            {
                RunOnUi(() => _notifications.Show(L.Widgets.ErrorTitle, L.Widgets.ErrorTrustedKeyInvalid));
            }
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
            RaisePropertyChanged("TrustedKeysTitle");
            RaisePropertyChanged("TrustedKeyIdHint");
            RaisePropertyChanged("TrustedKeySourceHint");
            RaisePropertyChanged("AddTrustedKeyButtonText");
        }

        private static bool IsPluginRemoteException(Exception ex)
        {
            for (Type type = ex.GetType(); type != null; type = type.BaseType)
            {
                if (string.Equals(type.Name, "PluginRemoteException", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
