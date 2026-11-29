using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.ViewModels.Ui;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class HomeViewModel : LocalizedViewModelBase
    {
        private const string SelectedVersionKey = "game.selectedVersion";
        private const int DefaultMemoryMb = 4096;
        private const int DefaultWindowWidth = 1280;
        private const int DefaultWindowHeight = 720;

        private readonly GameRepo _repo;
        private readonly InstanceIconStore _iconStore;
        private readonly AccountService _accounts;
        private readonly MicrosoftAuth _microsoftAuth;
        private readonly LaunchService _launcher;
        private readonly JavaManager _java;
        private readonly CrashAnalyzer _crashAnalyzer;
        private readonly CoreSettings _settings;
        private readonly IDialogService _dialogs;
        private readonly IFilePickerService _filePicker;
        private readonly IUiDispatcher _dispatcher;
        private readonly IShellService _shell;
        private readonly INavigationService _navigation;
        private readonly IInstallService _installService;
        private readonly IAvatarService _avatarService;
        private readonly IImageDecoder _imageDecoder;

        private IList<InstalledVersion> _versions = new List<InstalledVersion>();
        private IList<HomeVersionItem> _filteredVersions = new List<HomeVersionItem>();
        private InstalledVersion _selectedVersion;
        private IList<HomeAccountItem> _accountsList = new List<HomeAccountItem>();
        private IAccount _selectedAccount;
        private bool _isLaunching;
        private bool _isPreparing;
        private bool _isGameRunning;
        private bool _isAccountMenuOpen;
        private bool _isVersionMenuOpen;
        private string _statusText;
        private string _versionSearchText = string.Empty;
        private string _gameLog = string.Empty;
        private RunningGame _runningGame;
        private string _runningVersionId;
        private CancellationTokenSource _launchCts;
        private bool _isInstanceDialogOpen;
        private InstalledVersion _instanceVersion;
        private readonly object _logSync = new object();
        private readonly List<string> _pendingLogLines = new List<string>();
        private bool _logFlushScheduled;

        public HomeViewModel(
            IUiDispatcher dispatcher,
            GameRepo repo,
            AccountService accounts,
            MicrosoftAuth microsoftAuth,
            LaunchService launcher,
            JavaManager java,
            CrashAnalyzer crashAnalyzer,
            CoreSettings settings,
            IDialogService dialogs,
            IFilePickerService filePicker,
            IShellService shell = null,
            INavigationService navigation = null,
            IInstallService installService = null,
            IAvatarService avatarService = null,
            IImageDecoder imageDecoder = null)
            : base(dispatcher)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (accounts == null)
            {
                throw new ArgumentNullException("accounts");
            }

            if (microsoftAuth == null)
            {
                throw new ArgumentNullException("microsoftAuth");
            }

            if (launcher == null)
            {
                throw new ArgumentNullException("launcher");
            }

            if (java == null)
            {
                throw new ArgumentNullException("java");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            if (filePicker == null)
            {
                throw new ArgumentNullException("filePicker");
            }

            _repo = repo;
            _iconStore = new InstanceIconStore(repo);
            _accounts = accounts;
            _microsoftAuth = microsoftAuth;
            _launcher = launcher;
            _java = java;
            _crashAnalyzer = crashAnalyzer ?? new CrashAnalyzer();
            _settings = settings;
            _dialogs = dialogs;
            _filePicker = filePicker;
            _dispatcher = dispatcher;
            _shell = shell;
            _navigation = navigation;
            _installService = installService;
            _avatarService = avatarService;
            _imageDecoder = imageDecoder;

            _statusText = string.Empty;

            LaunchCommand = new AsyncRelayCommand(LaunchAsync, null);
            ExportScriptCommand = new AsyncRelayCommand(ExportScriptAsync, null);
            CancelLaunchCommand = new RelayCommand(CancelLaunch, () => _isPreparing);
            KillGameCommand = new RelayCommand(KillGame, () => _isGameRunning);
            OpenGameFolderCommand = new RelayCommand(() => _shell?.OpenFolder(_launcher.GameDir), () => _shell != null);
            ManageAccountsCommand = new RelayCommand(() => NavigateTo(PageKeys.Accounts), () => _navigation != null);
            NewAccountCommand = new RelayCommand(() => NavigateTo(PageKeys.Accounts), () => _navigation != null);
            OpenVersionSettingsCommand = new RelayCommand(() => NavigateTo(PageKeys.Download), () => _navigation != null);
            OpenSettingsCommand = new RelayCommand(() => NavigateTo(PageKeys.Settings), () => _navigation != null);
            OpenMoreCommand = new RelayCommand(() => NavigateTo(PageKeys.More), () => _navigation != null);
            ToggleAccountMenuCommand = new RelayCommand(() => IsAccountMenuOpen = !IsAccountMenuOpen, null);
            ToggleVersionMenuCommand = new RelayCommand(() => IsVersionMenuOpen = !IsVersionMenuOpen, null);
            SelectAccountCommand = new RelayCommand(SelectAccount, null);
            OpenAccountManagerCommand = new RelayCommand(OpenAccountManager, null);
            OpenNewAccountDialogCommand = new RelayCommand(OpenNewAccountDialog, null);
            OpenInstanceDialogCommand = new RelayCommand(parameter => OpenInstanceDialog(ResolveVersion(parameter)), null);
            ChangeVersionIconCommand = new AsyncRelayCommand(ChangeVersionIconAsync, parameter => ResolveVersion(parameter) != null);
            ResetVersionIconCommand = new RelayCommand(ResetVersionIcon, parameter => parameter is HomeVersionItem && ((HomeVersionItem)parameter).HasIcon);
            CloseInstanceDialogCommand = new RelayCommand(CloseInstanceDialog, null);
            OpenInstanceFolderCommand = new RelayCommand(OpenInstanceFolder, () => _shell != null && _instanceVersion != null);
            DeleteInstanceCommand = new AsyncRelayCommand(DeleteInstanceAsync, () => _installService != null && _instanceVersion != null);
            OpenInstanceLaunchSettingsCommand = new RelayCommand(OpenInstanceLaunchSettings, () => _navigation != null);

            RefreshInstalledVersions();
            RefreshAccounts();
            _accounts.Store.Changed += OnAccountsChanged;
        }

        public AsyncRelayCommand LaunchCommand { get; private set; }

        public AsyncRelayCommand ExportScriptCommand { get; private set; }

        public RelayCommand CancelLaunchCommand { get; private set; }

        public RelayCommand KillGameCommand { get; private set; }

        public RelayCommand OpenGameFolderCommand { get; private set; }

        public RelayCommand ManageAccountsCommand { get; private set; }

        public Action<string> AfterLaunchRequested { get; set; }

        public Func<bool> IsInstallInProgress { get; set; }

        public RelayCommand NewAccountCommand { get; private set; }

        public RelayCommand OpenVersionSettingsCommand { get; private set; }

        public RelayCommand OpenSettingsCommand { get; private set; }

        public RelayCommand OpenMoreCommand { get; private set; }

        public RelayCommand ToggleAccountMenuCommand { get; private set; }

        public RelayCommand ToggleVersionMenuCommand { get; private set; }

        public RelayCommand SelectAccountCommand { get; private set; }

        public RelayCommand OpenAccountManagerCommand { get; private set; }

        public RelayCommand OpenNewAccountDialogCommand { get; private set; }

        public Action OpenAccountManagerRequested { get; set; }

        public Action OpenNewAccountRequested { get; set; }

        public RelayCommand OpenInstanceDialogCommand { get; private set; }
        public AsyncRelayCommand ChangeVersionIconCommand { get; private set; }
        public RelayCommand ResetVersionIconCommand { get; private set; }

        public RelayCommand CloseInstanceDialogCommand { get; private set; }

        public RelayCommand OpenInstanceFolderCommand { get; private set; }

        public AsyncRelayCommand DeleteInstanceCommand { get; private set; }

        public RelayCommand OpenInstanceLaunchSettingsCommand { get; private set; }

        public Action<string> ToastRequested { get; set; }

        public string Title
        {
            get { return L.Ui.HomeTitle; }
        }

        public string VersionLabel
        {
            get { return L.Ui.HomeVersion; }
        }

        public string AccountLabel
        {
            get { return L.Ui.HomeSwitchAccount; }
        }

        public string MemoryLabel
        {
            get { return L.Ui.HomeMemory; }
        }

        public string HomeNoVersion
        {
            get { return L.Ui.HomeNoVersion; }
        }

        public string SelectedAccountTypeLabel
        {
            get
            {
                if (SelectedAccount == null)
                {
                    return string.Empty;
                }

                switch (SelectedAccount.Kind)
                {
                    case AccountKind.Microsoft:
                        return L.AccountsUi.KindMicrosoft;
                    case AccountKind.Yggdrasil:
                        return L.AccountsUi.KindYggdrasil;
                    default:
                        return L.AccountsUi.KindOffline;
                }
            }
        }

        public string SelectedAccountName
        {
            get
            {
                if (SelectedAccount == null)
                {
                    return L.SettingsUi.AccountNone;
                }

                return SelectedAccount.UserName;
            }
        }

        public bool HasAccount
        {
            get { return SelectedAccount != null; }
        }

        public byte[] SelectedAccountAvatar
        {
            get
            {
                for (int i = 0; i < _accountsList.Count; i++)
                {
                    if (SelectedAccount != null && string.Equals(_accountsList[i].Account.Id, SelectedAccount.Id, StringComparison.Ordinal))
                    {
                        return _accountsList[i].Avatar;
                    }
                }

                return null;
            }
        }

        public bool HasSelectedAccountAvatar
        {
            get
            {
                byte[] avatar = SelectedAccountAvatar;
                return avatar != null && avatar.Length > 0;
            }
        }

        public string CurrentVersionLabel { get { return L.Ui.HomeCurrentVersion; } }
        public string CurrentVersionMarkLabel { get { return L.Ui.HomeCurrent; } }
        public bool HasSelectedVersion { get { return SelectedVersion != null; } }
        public string SelectedVersionName { get { return SelectedVersion == null ? HomeNoVersion : SelectedVersion.Id; } }
        public VersionLoader SelectedVersionLoader { get { return SelectedVersion == null ? VersionLoader.Vanilla : SelectedVersion.Loader; } }
        public string SelectedVersionLoaderLabel { get { return SelectedVersion == null ? string.Empty : LoaderLabel(SelectedVersion.Loader); } }
        public byte[] SelectedVersionIcon { get { return SelectedVersion == null ? null : _iconStore.ReadIcon(SelectedVersion.Id); } }
        public bool HasSelectedVersionIcon { get { return SelectedVersionIcon != null && SelectedVersionIcon.Length > 0; } }

        public string VersionSearchHint
        {
            get { return L.Versions.Search; }
        }

        public string VersionSettingsLabel
        {
            get { return L.Ui.HomeVersionSettings; }
        }

        public string NewAccountLabel
        {
            get { return L.Ui.HomeNewAccount; }
        }

        public string OpenGameFolderLabel
        {
            get { return L.Versions.OpenFolder; }
        }

        public string KillGameLabel
        {
            get { return L.Ui.HomeKillGame; }
        }

        public string CancelLaunchLabel
        {
            get { return L.Versions.Cancel; }
        }

        public string LaunchButtonText
        {
            get
            {
                if (IsGameRunning)
                {
                    return L.Ui.HomeRunning;
                }

                return IsPreparing ? L.Ui.HomeLaunching : L.Ui.HomeLaunch;
            }
        }

        public string ExportScriptLabel
        {
            get { return L.Ui.HomeExportScript; }
        }

        public string VersionSearchText
        {
            get { return _versionSearchText; }
            set
            {
                if (_versionSearchText == value)
                {
                    return;
                }

                _versionSearchText = value ?? string.Empty;
                RaisePropertyChanged("VersionSearchText");
                ApplyVersionFilter();
            }
        }

        public IList<HomeVersionItem> FilteredVersions
        {
            get { return _filteredVersions; }
            private set
            {
                _filteredVersions = value;
                RaisePropertyChanged("FilteredVersions");
                RaisePropertyChanged("HasFilteredVersions");
                RaisePropertyChanged("SelectedVersionItem");
            }
        }

        public bool HasFilteredVersions
        {
            get { return _filteredVersions.Count > 0; }
        }

        // ListBox 选中项与 SelectedVersion 的桥接：按 Id 对齐行模型
        public HomeVersionItem SelectedVersionItem
        {
            get
            {
                for (int i = 0; i < _filteredVersions.Count; i++)
                {
                    if (ReferenceEquals(_filteredVersions[i].Version, SelectedVersion))
                    {
                        return _filteredVersions[i];
                    }
                }

                return null;
            }
            set
            {
                if (value != null)
                {
                    SelectedVersion = value.Version;
                    IsVersionMenuOpen = false;
                }
            }
        }

        public bool IsPreparing
        {
            get { return _isPreparing; }
            private set
            {
                if (_isPreparing == value)
                {
                    return;
                }

                _isPreparing = value;
                RaisePropertyChanged("IsPreparing");
                RaisePropertyChanged("LaunchButtonText");
                CancelLaunchCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsGameRunning
        {
            get { return _isGameRunning; }
            private set
            {
                if (_isGameRunning == value)
                {
                    return;
                }

                _isGameRunning = value;
                RaisePropertyChanged("IsGameRunning");
                RaisePropertyChanged("LaunchButtonText");
                KillGameCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsAccountMenuOpen
        {
            get { return _isAccountMenuOpen; }
            set
            {
                if (_isAccountMenuOpen == value)
                {
                    return;
                }

                _isAccountMenuOpen = value;
                RaisePropertyChanged("IsAccountMenuOpen");
            }
        }

        public bool IsVersionMenuOpen
        {
            get { return _isVersionMenuOpen; }
            set
            {
                if (_isVersionMenuOpen == value)
                {
                    return;
                }

                _isVersionMenuOpen = value;
                RaisePropertyChanged("IsVersionMenuOpen");
            }
        }

        public string GameLog
        {
            get { return _gameLog; }
            private set
            {
                _gameLog = value;
                RaisePropertyChanged("GameLog");
                RaisePropertyChanged("HasGameLog");
            }
        }

        public bool HasGameLog
        {
            get { return !string.IsNullOrEmpty(GameLog); }
        }

        public IList<InstalledVersion> Versions
        {
            get { return _versions; }
            private set
            {
                _versions = value;
                RaisePropertyChanged("Versions");
            }
        }

        public InstalledVersion SelectedVersion
        {
            get { return _selectedVersion; }
            set
            {
                if (ReferenceEquals(_selectedVersion, value))
                {
                    return;
                }

                // 列表重建时控件会把 SelectedItem 回写为 null，保留已选版本
                if (value == null && _selectedVersion != null)
                {
                    return;
                }

                _selectedVersion = value;
                RaiseSelectedVersionChanged();
                UpdateVersionCurrentFlags();
                if (_settings != null)
                {
                    _settings.Set(SelectedVersionKey, value == null ? string.Empty : value.Id);
                }
            }
        }

        public IList<HomeAccountItem> Accounts
        {
            get { return _accountsList; }
            private set
            {
                _accountsList = value;
                RaisePropertyChanged("Accounts");
            }
        }

        public IAccount SelectedAccount
        {
            get { return _selectedAccount; }
            set
            {
                if (ReferenceEquals(_selectedAccount, value))
                {
                    return;
                }

                _selectedAccount = value;
                RaiseSelectedAccountChanged();
                UpdateAccountCurrentFlags();
                _accounts.SelectedAccount = value;
            }
        }

        public bool IsLaunching
        {
            get { return _isLaunching; }
            private set
            {
                if (_isLaunching == value)
                {
                    return;
                }

                _isLaunching = value;
                RaisePropertyChanged("IsLaunching");
                RaisePropertyChanged("LaunchButtonText");
            }
        }

        public string StatusText
        {
            get { return _statusText; }
            private set
            {
                if (_statusText == value)
                {
                    return;
                }

                _statusText = value;
                RaisePropertyChanged("StatusText");
                RaisePropertyChanged("HasStatusText");
            }
        }

        public bool HasStatusText { get { return !string.IsNullOrEmpty(_statusText); } }

        public bool IsInstanceDialogOpen
        {
            get { return _isInstanceDialogOpen; }
            private set
            {
                if (_isInstanceDialogOpen == value)
                {
                    return;
                }

                _isInstanceDialogOpen = value;
                RaisePropertyChanged("IsInstanceDialogOpen");
            }
        }

        public string InstanceDialogTitle { get { return L.Versions.InstanceTitle; } }
        public string InstanceOpenFolderLabel { get { return L.Versions.OpenFolder; } }
        public string InstanceDeleteLabel { get { return L.Versions.Delete; } }
        public string InstanceLaunchSettingsLabel { get { return L.Versions.LaunchSettings; } }
        public string InstanceCloseLabel { get { return L.Ui.CommonDone; } }

        public string InstanceName
        {
            get { return _instanceVersion == null ? string.Empty : _instanceVersion.Id; }
        }

        public string InstanceLoaderText
        {
            get { return _instanceVersion == null ? string.Empty : LoaderLabel(_instanceVersion.Loader); }
        }

        public string InstanceStateText
        {
            get
            {
                if (_instanceVersion == null)
                {
                    return string.Empty;
                }

                return _instanceVersion.IsComplete ? L.Versions.StateComplete : L.Versions.StateIncomplete;
            }
        }

        public string InstancePath
        {
            get { return _instanceVersion == null ? string.Empty : _repo.VersionDir(_instanceVersion.Id); }
        }

        public async Task LaunchAsync()
        {
            if (IsLaunching)
            {
                if (IsGameRunning)
                {
                    Notify(L.Launch.AlreadyRunning);
                }

                return;
            }

            if (IsInstallInProgress != null && IsInstallInProgress())
            {
                await ShowError(L.Versions.InstallBusy).ConfigureAwait(false);
                return;
            }

            if (SelectedVersion == null)
            {
                await ShowError(L.Ui.HomeNoVersion).ConfigureAwait(false);
                return;
            }

            if (SelectedAccount == null)
            {
                await ShowError(L.Ui.HomeNoAccount).ConfigureAwait(false);
                return;
            }

            StatusText = string.Empty;
            IsLaunching = true;
            IsPreparing = true;
            ClearGameLog();
            _launchCts = new CancellationTokenSource();
            try
            {
                LaunchPlan plan = await PrepareLaunchAsync(_launchCts.Token).ConfigureAwait(true);
                _launchCts.Token.ThrowIfCancellationRequested();
                DateTime launchedUtc = DateTime.UtcNow;
                MoonLauncher.Core.Logging.Log.Info("launch: starting game process");
                RunningGame game = await _launcher.LaunchAsync(plan.Info, plan.Session, plan.Java, plan.Options).ConfigureAwait(true);
                MoonLauncher.Core.Logging.Log.Info("launch: game process started");
                _runningGame = game;
                _runningVersionId = SelectedVersion == null ? null : SelectedVersion.Id;
                game.OutputLine += AppendGameLog;
                IsPreparing = false;
                IsGameRunning = true;
                if (AfterLaunchRequested != null)
                {
                    string afterLaunch = _settings == null ? "minimize" : _settings.GetString("launch.afterLaunch", "minimize");
                    AfterLaunchRequested(afterLaunch);
                }

                int code = await game.ExitCode.ConfigureAwait(true);
                game.OutputLine -= AppendGameLog;
                FlushGameLog();
                if (code != 0 && !game.UserKilled)
                {
                    CrashReport report = _crashAnalyzer.AnalyzeLatest(_launcher.GameDir, launchedUtc);
                    await _dialogs.ShowCrashAsync(report).ConfigureAwait(true);
                }
            }
            catch (OperationCanceledException)
            {
                StatusText = L.Ui.HomeLaunchCancelled;
            }
            catch (Exception ex)
            {
                MoonLauncher.Core.Logging.Log.Error("game launch failed: " + ex);
                // 不捕获同步上下文，finally 会落在线程池线程；属性与命令通知必须回 UI 线程
                await ShowError(DescribeLaunchError(ex)).ConfigureAwait(false);
            }
            finally
            {
                _runningGame = null;
                _runningVersionId = null;
                if (_launchCts != null)
                {
                    _launchCts.Dispose();
                    _launchCts = null;
                }

                _dispatcher.Post(() =>
                {
                    IsPreparing = false;
                    IsGameRunning = false;
                    IsLaunching = false;
                });
            }
        }

        public async Task ExportScriptAsync()
        {
            if (SelectedVersion == null)
            {
                await ShowError(L.Ui.HomeNoVersion).ConfigureAwait(false);
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(L.Ui.ScriptExportTitle, L.Ui.ScriptExportWarning).ConfigureAwait(true);
            if (!confirmed)
            {
                return;
            }

            // Windows 批处理与 Unix shell 的转义规则不同，扩展名随脚本风格
            bool windowsStyle = PlatformInfo.IsWindows;
            string extension = windowsStyle ? ".bat" : ".sh";
            string path = await _filePicker.SaveFileAsync("launch-" + SelectedVersion.Id + extension).ConfigureAwait(true);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                LaunchPlan plan = await PrepareLaunchAsync(CancellationToken.None).ConfigureAwait(true);
                var startInfo = _launcher.BuildStartInfo(plan.Info, plan.Session, plan.Java, plan.Options);
                _launcher.ExportScript(startInfo, path, windowsStyle);
                StatusText = string.Format(L.Ui.HomeExportDone, path);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("VersionLabel");
            RaisePropertyChanged("AccountLabel");
            RaisePropertyChanged("MemoryLabel");
            RaisePropertyChanged("SelectedAccountTypeLabel");
            RaisePropertyChanged("SelectedAccountName");
            RaisePropertyChanged("CurrentVersionLabel");
            RaisePropertyChanged("CurrentVersionMarkLabel");
            RaisePropertyChanged("SelectedVersionName");
            RaisePropertyChanged("SelectedVersionLoaderLabel");
            RaisePropertyChanged("VersionSearchHint");
            RaisePropertyChanged("VersionSettingsLabel");
            RaisePropertyChanged("NewAccountLabel");
            RaisePropertyChanged("OpenGameFolderLabel");
            RaisePropertyChanged("KillGameLabel");
            RaisePropertyChanged("CancelLaunchLabel");
            RaisePropertyChanged("LaunchButtonText");
            RaisePropertyChanged("ExportScriptLabel");
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("HasStatusText");
            RaisePropertyChanged("InstanceDialogTitle");
            RaisePropertyChanged("InstanceOpenFolderLabel");
            RaisePropertyChanged("InstanceDeleteLabel");
            RaisePropertyChanged("InstanceLaunchSettingsLabel");
            RaisePropertyChanged("InstanceCloseLabel");
            RaisePropertyChanged("InstanceLoaderText");
            RaisePropertyChanged("InstanceStateText");
            RaisePropertyChanged("InstanceName");
            RefreshAccounts();
        }

        public string ChangeVersionIconLabel { get { return L.Versions.ChangeIcon; } }
        public string ResetVersionIconLabel { get { return L.Versions.ResetIcon; } }

        private static InstalledVersion ResolveVersion(object parameter)
        {
            var item = parameter as HomeVersionItem;
            return item != null ? item.Version : parameter as InstalledVersion;
        }

        public async Task ChangeVersionIconAsync(object parameter)
        {
            InstalledVersion version = ResolveVersion(parameter);
            if (version == null)
            {
                return;
            }

            string path = await _filePicker.PickFileAsync(L.Versions.IconFileFilter).ConfigureAwait(true);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                _iconStore.SetIcon(version.Id, path);
                RefreshInstalledVersions();
                Notify(L.Versions.IconUpdated);
            }
            catch (System.IO.InvalidDataException)
            {
                await ShowError(L.Versions.IconInvalid).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        private void ResetVersionIcon(object parameter)
        {
            InstalledVersion version = ResolveVersion(parameter);
            if (version == null)
            {
                return;
            }

            try
            {
                _iconStore.ResetIcon(version.Id);
                RefreshInstalledVersions();
            }
            catch (Exception ex)
            {
                var ignored = ShowError(ex.Message);
            }
        }

        public void OpenInstanceDialog(InstalledVersion version)
        {
            _instanceVersion = version;
            RaisePropertyChanged("InstanceName");
            RaisePropertyChanged("InstanceLoaderText");
            RaisePropertyChanged("InstanceStateText");
            RaisePropertyChanged("InstancePath");
            OpenInstanceFolderCommand.RaiseCanExecuteChanged();
            DeleteInstanceCommand.RaiseCanExecuteChanged();
            IsInstanceDialogOpen = true;
        }

        public void CloseInstanceDialog()
        {
            IsInstanceDialogOpen = false;
        }

        private void OpenAccountManager()
        {
            IsAccountMenuOpen = false;
            var handler = OpenAccountManagerRequested;
            if (handler != null)
            {
                handler();
            }
        }

        private void OpenNewAccountDialog()
        {
            IsAccountMenuOpen = false;
            var handler = OpenNewAccountRequested;
            if (handler != null)
            {
                handler();
            }
        }

        private void OpenInstanceFolder()
        {
            if (_shell != null && _instanceVersion != null)
            {
                _shell.OpenFolder(_repo.VersionDir(_instanceVersion.Id));
            }
        }

        public async Task DeleteInstanceAsync()
        {
            InstalledVersion version = _instanceVersion;
            if (version == null || _installService == null)
            {
                return;
            }

            // 运行中的实例文件被进程占用，删除会抛 IOException
            if (IsGameRunning && string.Equals(_runningVersionId, version.Id, StringComparison.Ordinal))
            {
                await ShowError(L.Launch.InstanceRunning).ConfigureAwait(true);
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.Versions.DeleteTitle,
                string.Format(L.Versions.DeleteConfirm, version.Id)).ConfigureAwait(true);
            if (!confirmed)
            {
                return;
            }

            try
            {
                await _installService.DeleteVersionAsync(version.Id).ConfigureAwait(true);
                _instanceVersion = null;
                IsInstanceDialogOpen = false;
                StatusText = string.Format(L.Versions.Deleted, version.Id);
                RefreshInstalledVersions();
                Notify(StatusText);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        private void OpenInstanceLaunchSettings()
        {
            IsInstanceDialogOpen = false;
            NavigateTo(PageKeys.Settings);
        }

        private void Notify(string message)
        {
            var handler = ToastRequested;
            if (handler != null && !string.IsNullOrEmpty(message))
            {
                handler(message);
            }
        }

        private static string LoaderLabel(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return L.Versions.LoaderForge;
                case VersionLoader.NeoForge:
                    return L.Versions.LoaderNeoForge;
                case VersionLoader.Fabric:
                    return L.Versions.LoaderFabric;
                case VersionLoader.Quilt:
                    return L.Versions.LoaderQuilt;
                case VersionLoader.OptiFine:
                    return L.Versions.LoaderOptiFine;
                default:
                    return L.Versions.LoaderVanilla;
            }
        }

        public void RefreshInstalledVersions()
        {
            List<InstalledVersion> versions = _repo.ListInstalled();
            Versions = versions;
            string selectedId = _settings == null ? string.Empty : _settings.GetString(SelectedVersionKey, string.Empty);
            _selectedVersion = null;
            for (int i = 0; i < versions.Count; i++)
            {
                if (string.Equals(versions[i].Id, selectedId, StringComparison.Ordinal))
                {
                    _selectedVersion = versions[i];
                    break;
                }
            }

            if (_selectedVersion == null && versions.Count > 0)
            {
                _selectedVersion = versions[0];
            }

            RaiseSelectedVersionChanged();
            ApplyVersionFilter();
        }

        private void RaiseSelectedVersionChanged()
        {
            RaisePropertyChanged("SelectedVersion");
            RaisePropertyChanged("SelectedVersionItem");
            RaisePropertyChanged("HasSelectedVersion");
            RaisePropertyChanged("SelectedVersionName");
            RaisePropertyChanged("SelectedVersionLoader");
            RaisePropertyChanged("SelectedVersionLoaderLabel");
            RaisePropertyChanged("SelectedVersionIcon");
            RaisePropertyChanged("HasSelectedVersionIcon");
        }

        private void UpdateVersionCurrentFlags()
        {
            for (int i = 0; i < _filteredVersions.Count; i++)
            {
                _filteredVersions[i].SetCurrent(SelectedVersion != null
                    && string.Equals(_filteredVersions[i].Id, SelectedVersion.Id, StringComparison.Ordinal));
            }
        }

        private void ApplyVersionFilter()
        {
            string term = VersionSearchText.Trim();
            var rows = new List<HomeVersionItem>();
            for (int i = 0; i < Versions.Count; i++)
            {
                if (term.Length == 0 || Versions[i].Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    rows.Add(new HomeVersionItem(this, Versions[i], _iconStore.ReadIcon(Versions[i].Id)));
                }
            }

            FilteredVersions = rows;
            UpdateVersionCurrentFlags();
        }

        private void RefreshAccounts()
        {
            IList<IAccount> stored = _accounts.Store.List();
            var rows = new List<HomeAccountItem>(stored.Count);
            for (int i = 0; i < stored.Count; i++)
            {
                rows.Add(new HomeAccountItem(this, stored[i]));
            }

            Accounts = rows;
            _selectedAccount = _accounts.SelectedAccount;
            RaiseSelectedAccountChanged();
            UpdateAccountCurrentFlags();
            if (_avatarService == null || _imageDecoder == null)
            {
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                Task load = LoadAvatarAsync(rows[i]);
            }
        }

        private void RaiseSelectedAccountChanged()
        {
            RaisePropertyChanged("SelectedAccount");
            RaisePropertyChanged("SelectedAccountTypeLabel");
            RaisePropertyChanged("SelectedAccountName");
            RaisePropertyChanged("HasAccount");
            RaisePropertyChanged("SelectedAccountAvatar");
            RaisePropertyChanged("HasSelectedAccountAvatar");
        }

        private void UpdateAccountCurrentFlags()
        {
            for (int i = 0; i < _accountsList.Count; i++)
            {
                _accountsList[i].SetCurrent(SelectedAccount != null
                    && string.Equals(_accountsList[i].Account.Id, SelectedAccount.Id, StringComparison.Ordinal));
            }
        }

        private async Task LoadAvatarAsync(HomeAccountItem row)
        {
            try
            {
                byte[] avatar = await ViewModels.Accounts.AccountAvatarLoader.LoadAsync(
                    _avatarService, _imageDecoder, row.Account).ConfigureAwait(false);
                if (avatar == null || avatar.Length == 0)
                {
                    return;
                }

                _dispatcher.Post(() =>
                {
                    row.SetAvatar(avatar);
                    RaisePropertyChanged("SelectedAccountAvatar");
                    RaisePropertyChanged("HasSelectedAccountAvatar");
                });
            }
            catch (Exception)
            {
            }
        }

        internal void SelectAccount(object parameter)
        {
            var row = parameter as HomeAccountItem;
            IAccount account = row == null ? parameter as IAccount : row.Account;
            if (account == null)
            {
                return;
            }

            IsAccountMenuOpen = false;
            SelectedAccount = account;
            Notify(string.Format(L.AccountsUi.Switched, account.UserName));
        }

        internal void SetOfflineSkin(HomeAccountItem row, string skin)
        {
            var offline = row == null ? null : row.Account as OfflineAccount;
            if (offline == null)
            {
                return;
            }

            try
            {
                offline.Skin = skin;
                _accounts.Store.Update(offline);
                IsAccountMenuOpen = false;
                Notify(L.AccountsUi.SkinUpdated);
            }
            catch (Exception ex)
            {
                var ignored = ShowError(ex.Message);
            }
        }

        internal void OpenSkinSite(HomeAccountItem row)
        {
            var yggdrasil = row == null ? null : row.Account as YggdrasilAccount;
            string url = SkinService.GetSkinSiteUrl(yggdrasil);
            if (_shell != null && !string.IsNullOrEmpty(url))
            {
                _shell.OpenUrl(url);
            }
        }

        private void OnAccountsChanged()
        {
            _dispatcher.Post(RefreshAccounts);
        }

        private void NavigateTo(string pageKey)
        {
            IsAccountMenuOpen = false;
            if (_navigation != null)
            {
                _navigation.NavigateTo(pageKey);
            }
        }

        private void CancelLaunch()
        {
            CancellationTokenSource cts = _launchCts;
            if (cts == null)
            {
                return;
            }

            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // LaunchAsync 的 finally 可能已释放；启动已结束，取消是 no-op
            }
        }

        private void KillGame()
        {
            if (_runningGame != null)
            {
                _runningGame.Kill();
            }
        }

        // 日志爆发时逐行 Post 会刷爆 UI 线程，100ms 合批一次
        private void AppendGameLog(string line)
        {
            lock (_logSync)
            {
                _pendingLogLines.Add(line);
                if (_logFlushScheduled)
                {
                    return;
                }

                _logFlushScheduled = true;
            }

            Task.Delay(100).ContinueWith(_ => _dispatcher.Post(FlushGameLog));
        }

        private void FlushGameLog()
        {
            string[] lines;
            lock (_logSync)
            {
                _logFlushScheduled = false;
                if (_pendingLogLines.Count == 0)
                {
                    return;
                }

                lines = _pendingLogLines.ToArray();
                _pendingLogLines.Clear();
            }

            var builder = new StringBuilder(GameLog);
            for (int i = 0; i < lines.Length; i++)
            {
                if (builder.Length > 0)
                {
                    builder.Append(Environment.NewLine);
                }

                builder.Append(lines[i]);
            }

            string next = builder.ToString();
            if (next.Length > 262144)
            {
                next = next.Substring(next.Length - 131072);
            }

            GameLog = next;
        }

        private void ClearGameLog()
        {
            lock (_logSync)
            {
                _pendingLogLines.Clear();
            }

            GameLog = string.Empty;
        }

        // Core 抛出的这些异常文案已本地化；未知异常的 Message 是英文，只进日志不上界面
        private static string DescribeLaunchError(Exception ex)
        {
            if (ex is AccountAuthException || ex is InvalidOperationException
                || ex is System.IO.IOException || ex is FormatException)
            {
                if (string.IsNullOrEmpty(ex.Message) || ex.Message == L.Launch.StartFailed)
                {
                    return L.Launch.StartFailed;
                }

                return string.Format(L.Launch.StartFailedDetail, ex.Message);
            }

            return L.Launch.StartFailed;
        }

        private async Task<LaunchPlan> PrepareLaunchAsync(CancellationToken cancellationToken)
        {
            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, SelectedVersion.Id);
            MoonLauncher.Core.Logging.Log.Info("launch: opening account session");
            IGameSession session = await _accounts.OpenSessionAsync(SelectedAccount, _microsoftAuth, cancellationToken).ConfigureAwait(false);
            MoonLauncher.Core.Logging.Log.Info("launch: account session opened");
            MoonLauncher.Core.Logging.Log.Info("launch: resolving Java");
            string java = await _java.ResolveAsync(info, new LaunchStageProgress(this), cancellationToken).ConfigureAwait(false);
            MoonLauncher.Core.Logging.Log.Info("launch: Java resolved");
            MoonLauncher.Core.Logging.Log.Info("launch: building launch options");
            var options = new LaunchOptions
            {
                MemoryMb = ResolveMemoryMb(),
                WindowWidth = _settings == null ? DefaultWindowWidth : _settings.GetInt("launch.windowWidth", DefaultWindowWidth),
                WindowHeight = _settings == null ? DefaultWindowHeight : _settings.GetInt("launch.windowHeight", DefaultWindowHeight),
                Fullscreen = _settings != null && _settings.GetBool("launch.fullscreen", false),
                WindowTitle = ResolveWindowTitle(),
                ExtraJvmArgs = _settings == null ? string.Empty : _settings.GetString("launch.jvmArgs", string.Empty),
                ExtraGameArgs = _settings == null ? string.Empty : _settings.GetString("launch.gameArgs", string.Empty),
            };
            MoonLauncher.Core.Logging.Log.Info("launch: launch options built");
            return new LaunchPlan { Info = info, Session = session, Java = java, Options = options };
        }

        private int ResolveMemoryMb()
        {
            int manual = _settings == null ? DefaultMemoryMb : _settings.GetInt("launch.memoryMb", DefaultMemoryMb);
            bool automatic = _settings == null || _settings.GetBool("launch.memoryAuto", true);
            if (!automatic)
            {
                return manual;
            }

            long available = MoonLauncher.Core.Platform.MemoryInfo.AvailablePhysicalBytes;
            if (available <= 0)
            {
                return manual;
            }

            long availableMb = available / (1024 * 1024);
            int estimate = (int)(availableMb * 2 / 5);
            if (estimate < 2048)
            {
                estimate = 2048;
            }
            else if (estimate > 8192)
            {
                estimate = 8192;
            }

            return estimate;
        }

        private string ResolveWindowTitle()
        {
            if (_settings == null || SelectedVersion == null)
            {
                return string.Empty;
            }

            string title = _settings.GetString("launch.windowTitle", string.Empty);
            if (string.IsNullOrEmpty(title))
            {
                return string.Empty;
            }

            return title.Replace("{version}", SelectedVersion.Id);
        }

        private Task ShowError(string message)
        {
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message);
        }

        private sealed class LaunchPlan
        {
            public VersionInfo Info { get; set; }

            public IGameSession Session { get; set; }

            public string Java { get; set; }

            public LaunchOptions Options { get; set; }
        }

        // JavaManager 在线程池上报阶段文本，StatusText 必须回 UI 线程赋值
        private sealed class LaunchStageProgress : IProgress<string>
        {
            private readonly HomeViewModel _owner;

            public LaunchStageProgress(HomeViewModel owner)
            {
                _owner = owner;
            }

            public void Report(string value)
            {
                _owner._dispatcher.Post(() => _owner.StatusText = value);
            }
        }
    }
}
