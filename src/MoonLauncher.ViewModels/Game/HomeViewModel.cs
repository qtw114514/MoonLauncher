using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.Plugins;
using MoonLauncher.ViewModels.Ui.Widgets;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class HomeViewModel : LocalizedViewModelBase
    {
        private const string SelectedVersionKey = "game.selectedVersion";
        private const int DefaultMemoryMb = 4096;
        private const int DefaultWindowWidth = 1280;
        private const int DefaultWindowHeight = 720;
        private const int GameLogCharacterLimit = 131072;
        private const int PendingGameLogCharacterBudget = 131072;
        private const int InstanceIconMaxWidth = 128;

        private readonly GameRepo _repo;
        private readonly InstanceIconStore _iconStore;
        private readonly AccountService _accounts;
        private readonly MicrosoftAuth _microsoftAuth;
        private readonly LaunchService _launcher;
        private readonly JavaManager _java;
        private readonly ITaskService _tasks;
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
        private byte[] _selectedVersionIcon;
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
        private readonly TailTextBuffer _gameLogBuffer = new TailTextBuffer(GameLogCharacterLimit);
        private int _pendingLogCharacters;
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
            IImageDecoder imageDecoder = null,
            ITaskService tasks = null,
            IWidgetManager widgetManager = null,
            WidgetUiHostViewModel pluginUi = null)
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
            _tasks = tasks;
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
            _widgetManager = widgetManager;
            _pluginUi = pluginUi;
            PluginWidgets = new ObservableCollection<WidgetRowViewModel>();
            _hasPluginWidgets = _pluginUi != null && _pluginUi.HomeCards.Count > 0;
            if (_pluginUi != null)
            {
                _pluginUi.Changed += OnPluginUiChanged;
            }

            _statusText = string.Empty;

            LaunchCommand = new AsyncRelayCommand(LaunchAsync, null);
            ExportScriptCommand = new AsyncRelayCommand(ExportScriptAsync, null);
            CancelLaunchCommand = new RelayCommand(CancelLaunch, () => _isPreparing);
            KillGameCommand = new RelayCommand(KillGame, () => _isGameRunning);
            OpenGameFolderCommand = new RelayCommand(() => _shell?.OpenFolder(_launcher.GameDir), () => _shell != null);
            ManageAccountsCommand = new RelayCommand(() => NavigateTo(PageKeys.Accounts), () => _navigation != null);
            NewAccountCommand = new RelayCommand(() => NavigateTo(PageKeys.Accounts), () => _navigation != null);
            OpenVersionSettingsCommand = new RelayCommand(() => NavigateTo(PageKeys.Download), () => _navigation != null);
            OpenVersionSettingsPageCommand = new RelayCommand(parameter => OpenVersionSettingsPage(parameter), parameter => _navigation != null || OpenVersionSettingsRequested != null);
            OpenSettingsCommand = new RelayCommand(() => NavigateTo(PageKeys.Settings), () => _navigation != null);
            OpenMoreCommand = new RelayCommand(() => NavigateTo(PageKeys.More), () => _navigation != null);
            ToggleAccountMenuCommand = new RelayCommand(() => IsAccountMenuOpen = !IsAccountMenuOpen, null);
            ToggleVersionMenuCommand = new RelayCommand(() => IsVersionMenuOpen = !IsVersionMenuOpen, null);
            OpenCurrentVersionCommand = new RelayCommand(OpenCurrentVersion, null);
            OpenSelectedInstanceOrDownloadCommand = new RelayCommand(OpenSelectedInstanceOrDownload, null);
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
            if (_avatarService != null)
            {
                _avatarService.Changed += OnAvatarChanged;
            }

            if (_widgetManager != null)
            {
                _widgetManager.Changed += OnWidgetManagerChanged;
                Task ignored = ReloadPluginWidgetsAsync();
            }
        }

        private readonly IWidgetManager _widgetManager;
        private readonly WidgetUiHostViewModel _pluginUi;
        private bool _hasPluginWidgets;

        public WidgetUiHostViewModel PluginUi
        {
            get { return _pluginUi; }
        }

        public ObservableCollection<WidgetRowViewModel> PluginWidgets { get; private set; }

        public bool HasPluginWidgets
        {
            get { return _hasPluginWidgets; }
            private set
            {
                if (_hasPluginWidgets == value)
                {
                    return;
                }

                _hasPluginWidgets = value;
                RaisePropertyChanged("HasPluginWidgets");
            }
        }

        private void OnWidgetManagerChanged(object sender, EventArgs args)
        {
            RunOnUi(() => { Task ignored = ReloadPluginWidgetsAsync(); });
        }

        private void OnPluginUiChanged(object sender, EventArgs args)
        {
            RunOnUi(() =>
            {
                RaisePropertyChanged("PluginUi");
                UpdateHasPluginWidgets();
            });
        }

        public bool HasLegacyPluginWidgets
        {
            get { return PluginWidgets.Count > 0; }
        }

        private void UpdateHasPluginWidgets()
        {
            HasPluginWidgets = PluginWidgets.Count > 0 || (_pluginUi != null && _pluginUi.HomeCards.Count > 0);
            RaisePropertyChanged("HasLegacyPluginWidgets");
        }

        private async Task ReloadPluginWidgetsAsync()
        {
            IList<InstalledWidget> snapshot = await _widgetManager.GetWidgetsAsync(CancellationToken.None).ConfigureAwait(false);
            RunOnUi(() =>
            {
                PluginWidgets.Clear();
                foreach (InstalledWidget widget in snapshot)
                {
                    if (widget.IsEnabled && (widget.Contribution == null || widget.Contribution.Layout == null))
                    {
                        PluginWidgets.Add(new WidgetRowViewModel(widget, widget.HasExecutableEntry));
                    }
                }

                UpdateHasPluginWidgets();
            });
        }

        public AsyncRelayCommand LaunchCommand { get; private set; }

        public AsyncRelayCommand ExportScriptCommand { get; private set; }

        public RelayCommand CancelLaunchCommand { get; private set; }

        public RelayCommand KillGameCommand { get; private set; }

        public RelayCommand OpenGameFolderCommand { get; private set; }

        public RelayCommand ManageAccountsCommand { get; private set; }

        public Action<string> AfterLaunchRequested { get; set; }

        public event EventHandler GameExited;

        public Func<bool> IsInstallInProgress { get; set; }

        public RelayCommand NewAccountCommand { get; private set; }

        public RelayCommand OpenVersionSettingsCommand { get; private set; }

        public RelayCommand OpenVersionSettingsPageCommand { get; private set; }

        public RelayCommand OpenSettingsCommand { get; private set; }

        public RelayCommand OpenMoreCommand { get; private set; }

        public RelayCommand ToggleAccountMenuCommand { get; private set; }

        public RelayCommand ToggleVersionMenuCommand { get; private set; }

        public RelayCommand OpenCurrentVersionCommand { get; private set; }

        public RelayCommand OpenSelectedInstanceOrDownloadCommand { get; private set; }

        public RelayCommand SelectAccountCommand { get; private set; }

        public RelayCommand OpenAccountManagerCommand { get; private set; }

        public RelayCommand OpenNewAccountDialogCommand { get; private set; }

        public Action OpenAccountManagerRequested { get; set; }

        public Action OpenNewAccountRequested { get; set; }

        public Action<InstalledVersion> OpenVersionSettingsRequested { get; set; }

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
        public string SelectedVersionName { get { return SelectedVersion == null ? L.Ui.HomeDownloadVersion : SelectedVersion.Id; } }
        public VersionLoader SelectedVersionLoader { get { return SelectedVersion == null ? VersionLoader.Vanilla : SelectedVersion.Loader; } }
        public string SelectedVersionLoaderLabel { get { return SelectedVersion == null ? string.Empty : LoaderLabel(SelectedVersion.Loader); } }
        public byte[] SelectedVersionIcon { get { return _selectedVersionIcon; } }
        public bool HasSelectedVersionIcon { get { return _selectedVersionIcon != null && _selectedVersionIcon.Length > 0; } }
        public string SelectedVersionIconAsset { get { return SelectedVersionLoader != VersionLoader.Vanilla ? LoaderIcons.AssetFor(SelectedVersionLoader) : GameVersionIcons.AssetForInstalled(SelectedVersion, null); } }
        public bool HasSelectedDefaultVersionIcon { get { return !HasSelectedVersionIcon && SelectedVersionIconAsset != null; } }
        public bool HasSelectedVectorVersionIcon { get { return !HasSelectedVersionIcon && SelectedVersionIconAsset == null; } }

        public string VersionSearchHint
        {
            get { return L.Versions.Search; }
        }

        public string VersionSettingsLabel
        {
            get { return L.Ui.HomeVersionSettings; }
        }

        public string InstallNewVersionLabel
        {
            get { return L.Versions.AvailableSection; }
        }

        public string ManageAccountsLabel
        {
            get { return L.SettingsUi.AccountManage; }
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

        public string RunningVersionId
        {
            get { return _runningVersionId; }
        }

        public bool IsVersionRunning(string versionId)
        {
            return (IsGameRunning || IsPreparing) && string.Equals(RunningVersionId, versionId, MoonLauncher.Core.Platform.PlatformInfo.PathComparison);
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
                _selectedVersionIcon = value == null ? null : _iconStore.ReadIcon(value.Id);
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
            _runningVersionId = SelectedVersion.Id;
            IsLaunching = true;
            IsPreparing = true;
            ClearGameLog();
            _launchCts = new CancellationTokenSource();
            bool sessionStarted = false;
            try
            {
                LaunchPlan plan = await PrepareLaunchAsync(_launchCts.Token).ConfigureAwait(true);
                _launchCts.Token.ThrowIfCancellationRequested();
                _runningVersionId = plan.Info.Id;
                DateTime launchedUtc = DateTime.UtcNow;
                MoonLauncher.Core.Logging.Log.Info("launch: starting game process");
                RunningGame game = await _launcher.LaunchAsync(plan.Info, plan.Session, plan.Java, plan.Options, _launchCts.Token).ConfigureAwait(true);
                if (game == null)
                {
                    throw new InvalidOperationException(L.Launch.StartFailed);
                }

                MoonLauncher.Core.Logging.Log.Info("launch: game process started");
                _runningGame = game;
                sessionStarted = true;
                _runningVersionId = plan.Info.Id;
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
                    CrashReport report = _crashAnalyzer.AnalyzeLatest(_launcher.ResolveGameDirectory(plan.Info), launchedUtc);
                    if (!string.IsNullOrEmpty(game.LogPath))
                    {
                        CrashReport launchReport = _crashAnalyzer.AnalyzeLaunchFile(game.LogPath);
                        bool reportUnknown = report.Causes == null || report.Causes.Count == 0 || report.Causes[0].Kind == CrashCauseKind.Unknown;
                        bool launchKnown = launchReport.Causes != null && launchReport.Causes.Count > 0 && launchReport.Causes[0].Kind != CrashCauseKind.Unknown;
                        bool reportEmpty = string.IsNullOrWhiteSpace(report.LogText);
                        if ((reportUnknown && launchKnown) || (reportEmpty && !string.IsNullOrWhiteSpace(launchReport.LogText)))
                        {
                            report = launchReport;
                        }
                    }

                    string concise = _crashAnalyzer.BuildConciseReason(report, code);
                    StatusText = concise;
                    MoonLauncher.Core.Logging.Log.Warn("game crashed: " + concise);
                    Notify(concise);
                    if (_dialogs != null)
                    {
                        await _dialogs.ShowCrashAsync(report).ConfigureAwait(true);
                    }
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
                    if (sessionStarted && GameExited != null)
                    {
                        GameExited(this, EventArgs.Empty);
                    }
                });
            }
        }

        public Task ExportScriptAsync()
        {
            return ExportVersionScriptAsync(SelectedVersion, null);
        }

        public async Task<bool> ExportVersionScriptAsync(InstalledVersion version, Action<string> progress = null)
        {
            if (version == null)
            {
                await ShowError(L.Ui.HomeNoVersion).ConfigureAwait(false);
                return false;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(L.Ui.ScriptExportTitle, L.Ui.ScriptExportWarning).ConfigureAwait(true);
            if (!confirmed)
            {
                return false;
            }

            // Windows 批处理与 Unix shell 的转义规则不同，扩展名随脚本风格
            bool windowsStyle = PlatformInfo.IsWindows;
            string extension = windowsStyle ? ".bat" : ".sh";
            string path = await _filePicker.SaveFileAsync("launch-" + version.Id + extension).ConfigureAwait(true);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            try
            {
                if (progress != null)
                {
                    progress(L.VersionSettings.ExportingScript);
                }

                LaunchPlan plan = await PrepareVersionLaunchAsync(version, CancellationToken.None, false).ConfigureAwait(true);
                var startInfo = _launcher.BuildStartInfo(plan.Info, plan.Session, plan.Java, plan.Options);
                _launcher.ExportScript(startInfo, path, windowsStyle);
                string done = string.Format(L.Ui.HomeExportDone, path);
                StatusText = done;
                Notify(done);
                return true;
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
                return false;
            }
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("VersionLabel");
            RaisePropertyChanged("AccountLabel");
            RaisePropertyChanged("MemoryLabel");
            RaisePropertyChanged("HomeNoVersion");
            RaisePropertyChanged("SelectedAccountTypeLabel");
            RaisePropertyChanged("SelectedAccountName");
            RaisePropertyChanged("CurrentVersionLabel");
            RaisePropertyChanged("CurrentVersionMarkLabel");
            RaisePropertyChanged("SelectedVersionName");
            RaisePropertyChanged("SelectedVersionLoaderLabel");
            RaisePropertyChanged("VersionSearchHint");
            RaisePropertyChanged("VersionSettingsLabel");
            RaisePropertyChanged("InstallNewVersionLabel");
            RaisePropertyChanged("ManageAccountsLabel");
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
                if (_imageDecoder == null)
                {
                    _iconStore.SetIcon(version.Id, path);
                }
                else
                {
                    byte[] source = _iconStore.ReadSource(path);
                    byte[] png;
                    try
                    {
                        png = await _imageDecoder.DecodeAsync(source, InstanceIconMaxWidth).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        throw new System.IO.InvalidDataException("icon decode failed", ex);
                    }

                    if (png == null || png.Length == 0)
                    {
                        throw new System.IO.InvalidDataException("icon decode failed");
                    }

                    _iconStore.SetIcon(version.Id, png);
                }

                RunOnUi(() =>
                {
                    RefreshInstalledVersions();
                    Notify(L.Versions.IconUpdated);
                });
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
            if (IsVersionRunning(version.Id))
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
            InstalledVersion version = _instanceVersion ?? SelectedVersion;
            IsInstanceDialogOpen = false;
            OpenVersionSettings(version);
        }

        private void OpenVersionSettingsPage(object parameter)
        {
            OpenVersionSettings(ResolveVersion(parameter) ?? SelectedVersion);
        }

        private void OpenVersionSettings(InstalledVersion version)
        {
            if (version == null)
            {
                NavigateTo(PageKeys.Download);
                return;
            }

            var handler = OpenVersionSettingsRequested;
            if (handler != null)
            {
                handler(version);
            }
            else
            {
                NavigateTo(PageKeys.VersionSettings);
            }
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
                case VersionLoader.LiteLoader:
                    return L.Versions.LoaderLiteLoader;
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

            _selectedVersionIcon = _selectedVersion == null ? null : _iconStore.ReadIcon(_selectedVersion.Id);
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
            RaisePropertyChanged("SelectedVersionIconAsset");
            RaisePropertyChanged("HasSelectedDefaultVersionIcon");
            RaisePropertyChanged("HasSelectedVectorVersionIcon");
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
                    bool selected = SelectedVersion != null
                        && string.Equals(Versions[i].Id, SelectedVersion.Id, StringComparison.Ordinal);
                    byte[] icon = selected ? _selectedVersionIcon : _iconStore.ReadIcon(Versions[i].Id);
                    rows.Add(new HomeVersionItem(this, Versions[i], icon));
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

        private void OnAvatarChanged(IAccount account)
        {
            _dispatcher.Post(() =>
            {
                for (int i = 0; i < _accountsList.Count; i++)
                {
                    if (account != null && string.Equals(_accountsList[i].Account.Id, account.Id, StringComparison.Ordinal))
                    {
                        Task load = LoadAvatarAsync(_accountsList[i]);
                    }
                }
            });
        }

        private void OpenCurrentVersion()
        {
            if (SelectedVersion == null)
            {
                IsVersionMenuOpen = false;
                NavigateTo(PageKeys.Download);
                return;
            }

            IsVersionMenuOpen = !IsVersionMenuOpen;
        }

        private void OpenSelectedInstanceOrDownload()
        {
            if (SelectedVersion == null)
            {
                NavigateTo(PageKeys.Download);
                return;
            }

            OpenInstanceDialog(SelectedVersion);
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
                EnqueuePendingLogLine(line ?? string.Empty);
                if (_logFlushScheduled)
                {
                    return;
                }

                _logFlushScheduled = true;
            }

            Task.Delay(100).ContinueWith(_ => _dispatcher.Post(FlushGameLog));
        }

        private void EnqueuePendingLogLine(string line)
        {
            if (_pendingLogLines.Count > 0)
            {
                _pendingLogCharacters += Environment.NewLine.Length;
            }

            _pendingLogLines.Add(line);
            _pendingLogCharacters += line.Length;
            while (_pendingLogCharacters > PendingGameLogCharacterBudget && _pendingLogLines.Count > 1)
            {
                _pendingLogCharacters -= _pendingLogLines[0].Length + Environment.NewLine.Length;
                _pendingLogLines.RemoveAt(0);
            }

            if (_pendingLogCharacters > PendingGameLogCharacterBudget)
            {
                int excess = _pendingLogCharacters - PendingGameLogCharacterBudget;
                _pendingLogLines[0] = _pendingLogLines[0].Substring(excess);
                _pendingLogCharacters = PendingGameLogCharacterBudget;
            }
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
                _pendingLogCharacters = 0;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                _gameLogBuffer.AppendLine(lines[i]);
            }

            GameLog = _gameLogBuffer.Snapshot();
        }

        private void ClearGameLog()
        {
            lock (_logSync)
            {
                _pendingLogLines.Clear();
                _pendingLogCharacters = 0;
                _gameLogBuffer.Clear();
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

        private async Task<string> ResolveJavaAsync(VersionInfo info, string versionJavaPath, CancellationToken cancellationToken)
        {
            if (_tasks == null)
            {
                return await _java.ResolveAsync(info, new LaunchStageProgress(this), cancellationToken, forcedJavaPath: versionJavaPath).ConfigureAwait(false);
            }

            var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskWorkContext taskContext = null;
            var stageProgress = new Progress<string>(stage =>
            {
                if (taskContext != null)
                {
                    taskContext.ReportDetail(stage);
                }

                _dispatcher.Post(() => StatusText = stage);
            });
            var downloadProgress = new Progress<DownloadProgress>(p =>
            {
                if (taskContext != null)
                {
                    double percent = p.TotalBytes > 0 ? p.ReceivedBytes * 100.0 / p.TotalBytes : 0;
                    taskContext.ReportProgress(
                        percent,
                        p.SpeedBytesPerSecond,
                        L.Game.JavaStageDownload,
                        p.ReceivedBytes,
                        p.TotalBytes,
                        p.SourceName);
                }
            });
            string taskId = _tasks.Start(string.Format(L.Tasks.InstallJavaFormat, info.JavaMajor), async context =>
            {
                taskContext = context;
                try
                {
                    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, context.CancellationToken))
                    {
                        string java = await _java.ResolveAsync(info, stageProgress, linked.Token, downloadProgress, context.Checkpoint, forcedJavaPath: versionJavaPath).ConfigureAwait(false);
                        completion.TrySetResult(java);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || context.CancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled();
                    throw;
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                    throw;
                }
            }, L.Game.JavaStageIndex, false);
            EventHandler taskEnded = null;
            taskEnded = (sender, args) =>
            {
                TaskSnapshot snapshot = null;
                foreach (TaskSnapshot item in _tasks.GetTasks())
                {
                    if (item.Id == taskId)
                    {
                        snapshot = item;
                        break;
                    }
                }

                if (snapshot == null || !snapshot.IsActive)
                {
                    completion.TrySetCanceled();
                }
            };
            _tasks.Changed += taskEnded;
            try
            {
                using (cancellationToken.Register(() => _tasks.Cancel(taskId)))
                {
                    taskEnded(this, EventArgs.Empty);
                    return await completion.Task.ConfigureAwait(false);
                }
            }
            finally
            {
                _tasks.Changed -= taskEnded;
            }
        }

        private Task<LaunchPlan> PrepareLaunchAsync(CancellationToken cancellationToken, bool repair = true)
        {
            return PrepareVersionLaunchAsync(SelectedVersion, cancellationToken, repair);
        }

        private async Task<LaunchPlan> PrepareVersionLaunchAsync(InstalledVersion version, CancellationToken cancellationToken, bool repair = true)
        {
            if (repair && _installService != null && version != null)
            {
                var repairProgress = new Progress<InstallProgressInfo>(p =>
                    _dispatcher.Post(() => StatusText = p.Stage ?? string.Empty));
                await _installService.RepairVersionAsync(version.Id, repairProgress, cancellationToken).ConfigureAwait(false);
            }

            InstanceSettings instance = version == null
                ? null
                : new InstanceSettingsStore(_repo, version.Id).Read();
            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, version.Id);
            MoonLauncher.Core.Logging.Log.Info("launch: opening account session");
            IGameSession session = await _accounts.OpenSessionAsync(SelectedAccount, _microsoftAuth, cancellationToken).ConfigureAwait(false);
            MoonLauncher.Core.Logging.Log.Info("launch: account session opened");
            MoonLauncher.Core.Logging.Log.Info("launch: resolving Java");
            string java = await ResolveJavaAsync(info, instance == null ? null : instance.JavaPath, cancellationToken).ConfigureAwait(false);
            MoonLauncher.Core.Logging.Log.Info("launch: Java resolved");
            MoonLauncher.Core.Logging.Log.Info("launch: building launch options");
            IList<string> quickPlayArgs = version == null
                ? new List<string>()
                : QuickPlayService.ResolveArguments(_repo, _settings, version.Id, info, instance);
            var options = new LaunchOptions
            {
                MemoryMb = ResolveMemoryMb(instance),
                WindowWidth = instance != null && instance.WindowWidth.HasValue
                    ? instance.WindowWidth.Value
                    : (_settings == null ? DefaultWindowWidth : _settings.GetInt("launch.windowWidth", DefaultWindowWidth)),
                WindowHeight = instance != null && instance.WindowHeight.HasValue
                    ? instance.WindowHeight.Value
                    : (_settings == null ? DefaultWindowHeight : _settings.GetInt("launch.windowHeight", DefaultWindowHeight)),
                Fullscreen = ResolveFullscreen(instance),
                WindowTitle = ResolveWindowTitle(version == null ? null : version.Id, instance),
                ExtraJvmArgs = JoinArguments(
                    _settings == null ? string.Empty : _settings.GetString("launch.jvmArgs", string.Empty),
                    instance == null ? null : instance.JvmArgs),
                ExtraGameArgs = JoinArguments(
                    _settings == null ? string.Empty : _settings.GetString("launch.gameArgs", string.Empty),
                    instance == null ? null : instance.GameArgs),
                Gc = instance == null ? null : instance.Gc,
                QuickPlayMode = quickPlayArgs.Count == 2 ? instance.QuickPlayMode : null,
                QuickPlayTarget = quickPlayArgs.Count == 2 ? quickPlayArgs[1] : null,
            };
            MoonLauncher.Core.Logging.Log.Info("launch: launch options built");
            return new LaunchPlan { Info = info, Session = session, Java = java, Options = options };
        }

        private int ResolveMemoryMb(InstanceSettings instance)
        {
            int manual = instance != null && instance.MemoryMb.HasValue
                ? instance.MemoryMb.Value
                : (_settings == null ? DefaultMemoryMb : _settings.GetInt("launch.memoryMb", DefaultMemoryMb));
            bool automatic = instance != null && instance.MemoryAuto.HasValue
                ? instance.MemoryAuto.Value
                : (_settings == null || _settings.GetBool("launch.memoryAuto", true));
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

        private bool ResolveFullscreen(InstanceSettings instance)
        {
            bool? overridden = instance == null ? null : instance.FullscreenOverride;
            if (overridden.HasValue)
            {
                return overridden.Value;
            }

            return _settings != null && _settings.GetBool("launch.fullscreen", false);
        }

        private string ResolveWindowTitle(string versionId, InstanceSettings instance)
        {
            if (string.IsNullOrEmpty(versionId))
            {
                return string.Empty;
            }

            string title = instance == null ? null : instance.WindowTitle;
            if (string.IsNullOrEmpty(title) && _settings != null)
            {
                title = _settings.GetString("launch.windowTitle", string.Empty);
            }

            if (string.IsNullOrEmpty(title))
            {
                return string.Empty;
            }

            return title.Replace("{version}", versionId);
        }

        private static string JoinArguments(string globalArgs, string instanceArgs)
        {
            if (string.IsNullOrWhiteSpace(instanceArgs))
            {
                return globalArgs ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(globalArgs))
            {
                return instanceArgs;
            }

            return globalArgs.TrimEnd() + " " + instanceArgs;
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
