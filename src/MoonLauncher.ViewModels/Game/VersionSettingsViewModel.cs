using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Settings;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Game
{
    // 独立版本设置二级页：概览复用主页的导出/运行态能力，启动设置即时写入 InstanceSettingsStore
    public sealed class VersionSettingsViewModel : LocalizedViewModelBase, ISectionAwareViewModel, IPageLifecycle, IDisposable
    {
        public const string OverviewSection = "overview";
        public const string LoadersSection = "loaders";
        public const string LaunchSection = "launch";
        public const string ModsSection = "mods";
        public const string ResourcePacksSection = "resourcepacks";
        public const string WorldsSection = "worlds";
        public const string ServersSection = "servers";
        public const string AdvancedSection = "advanced";

        private const string JavaGlobalMode = "global";
        private const string JavaCustomMode = "custom";
        private const string MemoryGlobalMode = "global";
        private const string MemoryAutoMode = "auto";
        private const string MemoryManualMode = "manual";
        private const string WindowGlobalMode = "global";
        private const string WindowedMode = "windowed";
        private const string FullscreenMode = "fullscreen";

        private const int DefaultMemoryMb = 4096;
        private const int DefaultWindowWidth = 1280;
        private const int DefaultWindowHeight = 720;
        private const int MinMemoryMb = 512;
        private const int MaxMemoryMb = 1048576;
        private const int MaxWindowDimension = 16384;

        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;
        private readonly HomeViewModel _home;
        private readonly IInstallService _installService;
        private readonly IDialogService _dialogs;
        private readonly IFilePickerService _filePicker;
        private readonly IShellService _shell;
        private readonly INavigationService _navigation;
        private readonly InstanceIconStore _iconStore;
        private readonly IList<SettingOption> _sections;
        private readonly IList<SettingOption> _isolationOptions;
        private readonly IList<SettingOption> _javaModeOptions;
        private readonly IList<SettingOption> _memoryModeOptions;
        private readonly IList<SettingOption> _windowModeOptions;
        private readonly IList<SettingOption> _gcOptions;
        private readonly IList<SettingOption> _quickPlayModeOptions;
        private readonly VersionContentViewModel _content;
        private readonly VersionWorldsViewModel _worlds;
        private readonly VersionServersViewModel _servers;

        private InstanceSettingsStore _store;
        private string _versionId;
        private InstalledVersion _version;
        private byte[] _icon;
        private string _selectedSection = OverviewSection;
        private bool _isLoading;
        private bool _isConfirmingIsolation;
        private bool _suppressIsolationWrite;
        private IUiDispatcher _isolationDispatcher;
        private bool _isBusy;
        private string _operationText = string.Empty;

        private string _isolation;
        private string _javaPath;
        private bool? _memoryAuto;
        private int? _memoryMb;
        private string _windowMode;
        private int? _windowWidth;
        private int? _windowHeight;
        private string _windowTitle = string.Empty;
        private string _jvmArgs = string.Empty;
        private string _gameArgs = string.Empty;
        private string _gcMode = string.Empty;
        private string _quickPlayMode = string.Empty;
        private string _quickPlayTarget = string.Empty;

        private string _memoryMbText = string.Empty;
        private string _memoryError;
        private string _windowWidthText = string.Empty;
        private string _windowHeightText = string.Empty;
        private string _windowSizeError;

        public VersionSettingsViewModel(
            IUiDispatcher dispatcher,
            GameRepo repo,
            CoreSettings settings,
            HomeViewModel home,
            IInstallService installService,
            IDialogService dialogs,
            IFilePickerService filePicker,
            IShellService shell = null,
            INavigationService navigation = null)
            : base(dispatcher)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (home == null)
            {
                throw new ArgumentNullException("home");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            if (filePicker == null)
            {
                throw new ArgumentNullException("filePicker");
            }

            _isolationDispatcher = dispatcher;
            _repo = repo;
            _settings = settings;
            _home = home;
            _installService = installService;
            _dialogs = dialogs;
            _filePicker = filePicker;
            _shell = shell;
            _navigation = navigation;
            _iconStore = new InstanceIconStore(repo);

            _sections = new List<SettingOption>
            {
                new SettingOption(OverviewSection, () => L.VersionSettings.Overview),
                new SettingOption(LoadersSection, () => L.VersionSettings.Loaders),
                new SettingOption(LaunchSection, () => L.VersionSettings.LaunchSettings),
                new SettingOption(ModsSection, () => L.VersionSettings.Mods),
                new SettingOption(ResourcePacksSection, () => L.VersionSettings.ResourcePacks),
                new SettingOption(WorldsSection, () => L.VersionSettings.Worlds),
                new SettingOption(ServersSection, () => L.VersionSettings.Servers),
                new SettingOption(AdvancedSection, () => L.VersionSettings.Advanced),
            };
            _sections[0].IsSelected = true;

            _isolationOptions = new List<SettingOption>
            {
                new SettingOption(string.Empty, () => L.VersionSettings.FollowGlobal),
                new SettingOption("none", () => L.Ui.IsolationNone),
                new SettingOption("modded", () => L.Ui.IsolationModded),
                new SettingOption("all", () => L.Ui.IsolationAll),
            };
            _javaModeOptions = new List<SettingOption>
            {
                new SettingOption(JavaGlobalMode, () => L.VersionSettings.FollowGlobal),
                new SettingOption(JavaCustomMode, () => L.VersionSettings.JavaCustom),
            };
            _memoryModeOptions = new List<SettingOption>
            {
                new SettingOption(MemoryGlobalMode, () => L.VersionSettings.FollowGlobal),
                new SettingOption(MemoryAutoMode, () => L.VersionSettings.MemoryAuto),
                new SettingOption(MemoryManualMode, () => L.VersionSettings.MemoryManual),
            };
            _windowModeOptions = new List<SettingOption>
            {
                new SettingOption(WindowGlobalMode, () => L.VersionSettings.FollowGlobal),
                new SettingOption(WindowedMode, () => L.VersionSettings.Windowed),
                new SettingOption(FullscreenMode, () => L.VersionSettings.Fullscreen),
            };
            _gcOptions = new List<SettingOption>
            {
                new SettingOption(LaunchService.GcDefault, () => L.VersionSettings.GcFollowDefault),
                new SettingOption(LaunchService.GcG1, () => L.VersionSettings.GcG1),
                new SettingOption(LaunchService.GcZ, () => L.VersionSettings.GcZ),
                new SettingOption(LaunchService.GcShenandoah, () => L.VersionSettings.GcShenandoah),
            };
            _quickPlayModeOptions = new List<SettingOption>
            {
                new SettingOption(QuickPlayService.ModeNone, () => L.VersionSettings.QuickPlayNone),
                new SettingOption(QuickPlayService.ModeSingleplayer, () => L.VersionSettings.QuickPlaySingleplayer),
                new SettingOption(QuickPlayService.ModeMultiplayer, () => L.VersionSettings.QuickPlayMultiplayer),
            };

            SelectSectionCommand = new RelayCommand(parameter => SelectSection(parameter as string), null);
            BackCommand = new RelayCommand(NavigateBack, null);
            GoDownloadCommand = new RelayCommand(() => NavigateTo(PageKeys.Download), () => _navigation != null);
            OpenFolderCommand = new RelayCommand(
                () => { if (_shell != null && _version != null) { _shell.OpenFolder(_repo.VersionDir(_version.Id)); } },
                () => _shell != null && HasVersion);
            BrowseJavaCommand = new AsyncRelayCommand(BrowseJavaAsync, () => _store != null && !IsBusy);
            ClearJavaCommand = new RelayCommand(() => { JavaPath = string.Empty; }, () => HasCustomJava);
            ExportScriptCommand = new AsyncRelayCommand(ExportScriptAsync, () => HasVersion && !IsBusy);
            RepairCommand = new AsyncRelayCommand(RepairAsync, () => HasVersion && _installService != null && !IsBusy);
            DeleteCommand = new AsyncRelayCommand(DeleteAsync, () => HasVersion && _installService != null && !IsBusy);
            LoaderManager = installService != null ? new LoaderSelectionViewModel(installService) : null;
            if (LoaderManager != null)
            {
                LoaderManager.SelectionChanged += (sender, args) => RefreshLoaderChangeState();
            }

            ApplyLoaderChangesCommand = new AsyncRelayCommand(ApplyLoaderChangesAsync, () => HasVersion && _installService != null && !IsBusy && HasLoaderChanges);
            _content = new VersionContentViewModel(dispatcher, repo, settings, dialogs, shell);
            _content.ToastRequested = Notify;
            _worlds = new VersionWorldsViewModel(repo, settings, dialogs, shell);
            _worlds.ToastRequested = Notify;
            _servers = new VersionServersViewModel(repo, settings, dialogs);
            _servers.ToastRequested = Notify;
            if (_settings != null)
            {
                _settings.Changed += OnGlobalSettingsChanged;
            }

            SelectVersion(_home.SelectedVersion);
        }

        public VersionContentViewModel LocalContent { get { return _content; } }
        public VersionWorldsViewModel Worlds { get { return _worlds; } }
        public VersionServersViewModel Servers { get { return _servers; } }
        public IList<SettingOption> SectionOptions { get { return _sections; } }
        public IList<SettingOption> IsolationOptions { get { return _isolationOptions; } }
        public IList<SettingOption> JavaModeOptions { get { return _javaModeOptions; } }
        public IList<SettingOption> MemoryModeOptions { get { return _memoryModeOptions; } }
        public IList<SettingOption> WindowModeOptions { get { return _windowModeOptions; } }
        public IList<SettingOption> GcOptions { get { return _gcOptions; } }
        public IList<SettingOption> QuickPlayModeOptions { get { return _quickPlayModeOptions; } }

        public RelayCommand SelectSectionCommand { get; private set; }
        public RelayCommand BackCommand { get; private set; }
        public RelayCommand GoDownloadCommand { get; private set; }
        public RelayCommand OpenFolderCommand { get; private set; }
        public AsyncRelayCommand BrowseJavaCommand { get; private set; }
        public RelayCommand ClearJavaCommand { get; private set; }
        public AsyncRelayCommand ExportScriptCommand { get; private set; }
        public AsyncRelayCommand RepairCommand { get; private set; }
        public AsyncRelayCommand DeleteCommand { get; private set; }
        public AsyncRelayCommand ApplyLoaderChangesCommand { get; private set; }
        public LoaderSelectionViewModel LoaderManager { get; private set; }

        public bool HasLoaderChanges { get { return LoaderManager != null && LoaderManager.HasPendingChanges; } }

        public string PendingLoaderSummary
        {
            get
            {
                return LoaderManager != null && LoaderManager.HasPendingSummary
                    ? string.Format(L.Versions.PendingLoaderChangesFormat, LoaderManager.PendingSummaryText)
                    : string.Empty;
            }
        }

        public bool HasPendingLoaderSummary { get { return LoaderManager != null && LoaderManager.HasPendingSummary; } }

        private void RefreshLoaderChangeState()
        {
            RaisePropertyChanged("HasLoaderChanges");
            RaisePropertyChanged("PendingLoaderSummary");
            RaisePropertyChanged("HasPendingLoaderSummary");
            ApplyLoaderChangesCommand.RaiseCanExecuteChanged();
        }

        public Action<string> ToastRequested { get; set; }

        public string SelectedSection
        {
            get { return _selectedSection; }
            private set
            {
                if (_selectedSection == value)
                {
                    return;
                }

                _selectedSection = value;
                RaisePropertyChanged("SelectedSection");
                RaisePropertyChanged("SelectedSectionOption");
                RaisePropertyChanged("IsOverviewSection");
                RaisePropertyChanged("IsLoadersSection");
                RaisePropertyChanged("IsLaunchSection");
                RaisePropertyChanged("IsModsSection");
                RaisePropertyChanged("IsResourcePacksSection");
                RaisePropertyChanged("IsAdvancedSection");
                RaisePropertyChanged("IsWorldsSection");
                RaisePropertyChanged("IsServersSection");
                for (int i = 0; i < _sections.Count; i++)
                {
                    _sections[i].IsSelected = string.Equals(_sections[i].Value, value, StringComparison.Ordinal);
                }
            }
        }

        public SettingOption SelectedSectionOption
        {
            get { return FindSectionOption(SelectedSection); }
            set
            {
                if (value != null)
                {
                    SelectSection(value.Value);
                }
            }
        }

        public bool IsOverviewSection { get { return SelectedSection == OverviewSection; } }
        public bool IsLoadersSection { get { return SelectedSection == LoadersSection; } }
        public bool IsLaunchSection { get { return SelectedSection == LaunchSection; } }
        public bool IsModsSection { get { return SelectedSection == ModsSection; } }
        public bool IsResourcePacksSection { get { return SelectedSection == ResourcePacksSection; } }
        public bool IsAdvancedSection { get { return SelectedSection == AdvancedSection; } }
        public bool IsWorldsSection { get { return SelectedSection == WorldsSection; } }
        public bool IsServersSection { get { return SelectedSection == ServersSection; } }

        public string Title { get { return L.VersionSettings.Title; } }
        public string Subtitle { get { return L.VersionSettings.Subtitle; } }
        public string BackLabel { get { return L.VersionSettings.Back; } }
        public string SaveHint { get { return L.VersionSettings.SaveHint; } }
        public string NoVersionText { get { return L.VersionSettings.NoVersion; } }
        public string GoDownloadLabel { get { return L.VersionSettings.GoDownload; } }
        public string LaunchLead { get { return L.VersionSettings.LaunchLead; } }
        public string VersionInfoTitle { get { return L.VersionSettings.VersionInfoTitle; } }
        public string MaintenanceTitle { get { return L.VersionSettings.MaintenanceTitle; } }
        public string VersionNameLabel { get { return L.VersionSettings.VersionName; } }
        public string InstallFolderLabel { get { return L.VersionSettings.InstallFolder; } }
        public string LoaderLabel { get { return L.VersionSettings.Loader; } }
        public string StatusLabel { get { return L.VersionSettings.Status; } }
        public string OpenFolderLabel { get { return L.Versions.OpenFolder; } }
        public string ExportScriptLabel { get { return L.Ui.HomeExportScript; } }
        public string CheckAndRepairLabel { get { return L.VersionSettings.CheckAndRepair; } }
        public string ApplyLoaderChangesLabel { get { return L.Versions.ApplyLoaderChanges; } }
        public string DeleteLabel { get { return L.Versions.Delete; } }
        public string DeleteHint { get { return L.VersionSettings.DeleteHint; } }
        public string IsolationLabel { get { return L.Ui.SettingsIsolation; } }
        public string IsolationWarning { get { return L.VersionSettings.IsolationWarning; } }
        public string JavaRuntimeLabel { get { return L.VersionSettings.JavaRuntime; } }
        public string JavaPlaceholder { get { return L.VersionSettings.JavaPlaceholder; } }
        public string JavaBrowseLabel { get { return L.VersionSettings.JavaBrowse; } }
        public string FollowGlobalLabel { get { return L.VersionSettings.FollowGlobal; } }
        public string MemoryLabel { get { return L.VersionSettings.Memory; } }
        public string MemoryHint { get { return L.VersionSettings.MemoryHint; } }
        public string MemoryError { get { return _memoryError; } }
        public bool HasMemoryError { get { return !string.IsNullOrEmpty(_memoryError); } }
        public string WindowModeLabel { get { return L.VersionSettings.WindowMode; } }
        public string WindowWidthLabel { get { return L.Ui.SettingsWindowWidth; } }
        public string WindowHeightLabel { get { return L.Ui.SettingsWindowHeight; } }
        public string WindowSizeError { get { return _windowSizeError; } }
        public bool HasWindowSizeError { get { return !string.IsNullOrEmpty(_windowSizeError); } }
        public string WindowTitleLabel { get { return L.SettingsUi.WindowTitle; } }
        public string WindowTitleHint { get { return L.VersionSettings.WindowTitleHint; } }
        public string JvmArgsLabel { get { return L.SettingsUi.JvmArguments; } }
        public string GameArgsLabel { get { return L.SettingsUi.GameArguments; } }
        public string AppendArgsHint { get { return L.VersionSettings.AppendArgsHint; } }
        public string QuickPlayTitle { get { return L.VersionSettings.QuickPlayTitle; } }
        public string QuickPlayLead { get { return L.VersionSettings.QuickPlayLead; } }
        public string QuickPlayWorldLabel { get { return L.VersionSettings.QuickPlayWorldLabel; } }
        public string QuickPlayWorldPlaceholder { get { return L.VersionSettings.QuickPlayWorldPlaceholder; } }
        public string QuickPlayWorldHint { get { return L.VersionSettings.QuickPlayWorldHint; } }
        public string QuickPlayAddressLabel { get { return L.VersionSettings.QuickPlayAddressLabel; } }
        public string QuickPlayAddressPlaceholder { get { return L.VersionSettings.QuickPlayAddressPlaceholder; } }
        public string QuickPlayAddressHint { get { return L.VersionSettings.QuickPlayAddressHint; } }
        public bool IsQuickPlaySingleplayer { get { return string.Equals(_quickPlayMode, QuickPlayService.ModeSingleplayer, StringComparison.Ordinal); } }
        public bool IsQuickPlayMultiplayer { get { return string.Equals(_quickPlayMode, QuickPlayService.ModeMultiplayer, StringComparison.Ordinal); } }

        public string GcTitle { get { return L.VersionSettings.GcTitle; } }
        public string GcLead { get { return L.VersionSettings.GcLead; } }

        public string GcHint
        {
            get
            {
                switch (LaunchService.NormalizeGc(_gcMode))
                {
                    case LaunchService.GcZ:
                        return L.VersionSettings.GcHintZ;
                    case LaunchService.GcShenandoah:
                        return L.VersionSettings.GcHintShenandoah;
                    default:
                        return L.VersionSettings.GcHintG1;
                }
            }
        }

        public string GcMode
        {
            get { return _gcMode ?? string.Empty; }
            set
            {
                // ComboBox 初始化时会短暂回写 null，不应覆盖已保存的 GC
                if (value == null) return;
                string normalized = LaunchService.NormalizeGc(value);
                if (string.Equals(_gcMode, normalized, StringComparison.Ordinal)) return;

                _gcMode = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.Gc = normalized.Length == 0 ? null : normalized;
                }

                RaisePropertyChanged("GcMode");
                RaisePropertyChanged("GcHint");
            }
        }

        public string QuickPlayMode
        {
            get { return _quickPlayMode ?? string.Empty; }
            set
            {
                // ComboBox 初始化/刷新时会短暂回写 null，不能当作“无”清空已保存的目标
                if (value == null) return;
                string normalized = NormalizeQuickPlayMode(value);
                if (string.Equals(_quickPlayMode, normalized, StringComparison.Ordinal)) return;

                _quickPlayMode = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.QuickPlayMode = normalized.Length == 0 ? null : normalized;
                    if (normalized.Length == 0)
                    {
                        _quickPlayTarget = string.Empty;
                        _store.QuickPlayTarget = null;
                        RaisePropertyChanged("QuickPlayTarget");
                    }
                }

                RaisePropertyChanged("QuickPlayMode");
                RaisePropertyChanged("IsQuickPlaySingleplayer");
                RaisePropertyChanged("IsQuickPlayMultiplayer");
            }
        }

        public string QuickPlayTarget
        {
            get { return _quickPlayTarget ?? string.Empty; }
            set
            {
                // 未匹配任何世界的下拉框会回写 null；多人地址或已有目标不应被误清空
                if (value == null) return;
                string normalized = value.Trim();
                if (string.Equals(_quickPlayTarget, normalized, StringComparison.Ordinal)) return;

                _quickPlayTarget = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.QuickPlayTarget = normalized.Length == 0 ? null : normalized;
                }

                RaisePropertyChanged("QuickPlayTarget");
            }
        }

        public InstalledVersion Version { get { return _version; } }
        public bool HasVersion { get { return _version != null; } }
        public string VersionName { get { return _version == null ? string.Empty : _version.Id; } }
        public string VersionPath { get { return _version == null ? string.Empty : _repo.VersionDir(_version.Id); } }
        public string VersionLoaderLabel { get { return _version == null ? string.Empty : LoaderText(_version.Loader); } }
        public string VersionStateText { get { return _version == null ? string.Empty : (_version.IsComplete ? L.Versions.StateComplete : L.Versions.StateIncomplete); } }
        public bool IsVersionComplete { get { return _version != null && _version.IsComplete; } }
        public byte[] Icon { get { return _icon; } }
        public bool HasIcon { get { return _icon != null && _icon.Length > 0; } }
        public string IconAsset { get { return _version == null ? null : LoaderIcons.AssetFor(_version.Loader); } }
        public bool HasDefaultIcon { get { return !HasIcon && IconAsset != null; } }
        public bool HasVectorIcon { get { return !HasIcon && IconAsset == null; } }
        public VersionLoader Loader { get { return _version == null ? VersionLoader.Vanilla : _version.Loader; } }

        public bool IsBusy
        {
            get { return _isBusy; }
            private set
            {
                if (_isBusy == value)
                {
                    return;
                }

                _isBusy = value;
                RaisePropertyChanged("IsBusy");
                RaisePropertyChanged("CanEditLaunchSettings");
                BrowseJavaCommand.RaiseCanExecuteChanged();
                ExportScriptCommand.RaiseCanExecuteChanged();
                RepairCommand.RaiseCanExecuteChanged();
                DeleteCommand.RaiseCanExecuteChanged();
                RefreshLoaderChangeState();
            }
        }

        public bool CanEditLaunchSettings { get { return !IsBusy && !_isConfirmingIsolation && HasVersion; } }

        public string OperationText
        {
            get { return _operationText; }
            private set
            {
                if (_operationText == value)
                {
                    return;
                }

                _operationText = value ?? string.Empty;
                RaisePropertyChanged("OperationText");
                RaisePropertyChanged("HasOperationText");
            }
        }

        public bool HasOperationText { get { return !string.IsNullOrEmpty(_operationText); } }

        public string GlobalIsolationText
        {
            get { return string.Format(L.VersionSettings.GlobalIsolationFormat, DescribeIsolation(GlobalIsolation)); }
        }

        public string GlobalJavaText
        {
            get
            {
                string java = _settings == null ? string.Empty : _settings.GetString("launch.javaPath", string.Empty);
                return string.Format(L.VersionSettings.GlobalJavaFormat, string.IsNullOrWhiteSpace(java) ? L.SettingsUi.AutomaticJava : java);
            }
        }

        public string GlobalMemoryText
        {
            get
            {
                string value = GlobalMemoryAuto ? L.VersionSettings.MemoryAuto : GlobalMemoryMb.ToString(CultureInfo.InvariantCulture) + " MB";
                return string.Format(L.VersionSettings.GlobalWindowFormat, value);
            }
        }

        public string GlobalWindowText
        {
            get
            {
                bool fullscreen = _settings != null && _settings.GetBool("launch.fullscreen", false);
                string value = fullscreen
                    ? L.VersionSettings.Fullscreen
                    : string.Format("{0} {1}×{2}", L.VersionSettings.Windowed, GlobalWindowWidth, GlobalWindowHeight);
                return string.Format(L.VersionSettings.GlobalWindowFormat, value);
            }
        }

        public string GlobalWindowTitleText
        {
            get { return FormatOptionalGlobal(_settings == null ? string.Empty : _settings.GetString("launch.windowTitle", string.Empty)); }
        }

        public string GlobalJvmArgsText
        {
            get { return FormatOptionalGlobal(_settings == null ? string.Empty : _settings.GetString("launch.jvmArgs", string.Empty)); }
        }

        public string GlobalGameArgsText
        {
            get { return FormatOptionalGlobal(_settings == null ? string.Empty : _settings.GetString("launch.gameArgs", string.Empty)); }
        }

        public string Isolation
        {
            get { return _isolation ?? string.Empty; }
            set
            {
                if (_isLoading || _isConfirmingIsolation || _suppressIsolationWrite)
                {
                    return;
                }

                string normalized = string.IsNullOrEmpty(value) ? null : value;
                if (string.Equals(_isolation, normalized, StringComparison.Ordinal))
                {
                    return;
                }

                string previous = _isolation;
                _isolation = normalized;
                RaiseIsolationChanged();
                if (_store == null)
                {
                    return;
                }

                if (normalized == null)
                {
                    _store.Isolation = null;
                    RefreshLocalContentTarget(true);
                }
                else
                {
                    var ignored = ConfirmIsolationAsync(normalized, previous);
                }
            }
        }

        public bool IsIsolationWarningVisible { get { return !string.IsNullOrEmpty(_isolation); } }

        public string JavaMode
        {
            get { return string.IsNullOrEmpty(_javaPath) ? JavaGlobalMode : JavaCustomMode; }
            set
            {
                if (_isLoading || string.IsNullOrEmpty(value))
                {
                    return;
                }

                if (string.Equals(value, JavaGlobalMode, StringComparison.Ordinal))
                {
                    JavaPath = string.Empty;
                }
                else if (string.Equals(value, JavaCustomMode, StringComparison.Ordinal) && string.IsNullOrEmpty(_javaPath))
                {
                    RaisePropertyChanged("JavaMode");
                    var ignored = BrowseJavaAsync();
                }
            }
        }

        public string JavaPath
        {
            get { return _javaPath ?? string.Empty; }
            set
            {
                string normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                if (string.Equals(_javaPath, normalized, StringComparison.Ordinal))
                {
                    return;
                }

                _javaPath = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.JavaPath = normalized;
                }

                RaisePropertyChanged("JavaPath");
                RaisePropertyChanged("JavaMode");
                RaisePropertyChanged("HasCustomJava");
                ClearJavaCommand.RaiseCanExecuteChanged();
            }
        }

        public bool HasCustomJava { get { return !string.IsNullOrEmpty(_javaPath); } }

        public string MemoryMode
        {
            get
            {
                if (!_memoryAuto.HasValue)
                {
                    return MemoryGlobalMode;
                }

                return _memoryAuto.Value ? MemoryAutoMode : MemoryManualMode;
            }
            set
            {
                if (_isLoading || string.IsNullOrEmpty(value) || string.Equals(MemoryMode, value, StringComparison.Ordinal))
                {
                    return;
                }

                if (string.Equals(value, MemoryManualMode, StringComparison.Ordinal))
                {
                    int mb;
                    if (!TryParseMemoryMb(_memoryMbText, out mb))
                    {
                        mb = _memoryMb ?? GlobalMemoryMb;
                    }

                    _memoryAuto = false;
                    _memoryMb = mb;
                    _memoryMbText = mb.ToString(CultureInfo.InvariantCulture);
                    _memoryError = null;
                    if (_store != null)
                    {
                        _store.MemoryAuto = false;
                        _store.MemoryMb = mb;
                    }
                }
                else if (string.Equals(value, MemoryAutoMode, StringComparison.Ordinal))
                {
                    _memoryAuto = true;
                    _memoryMb = null;
                    _memoryMbText = GlobalMemoryMb.ToString(CultureInfo.InvariantCulture);
                    _memoryError = null;
                    if (_store != null)
                    {
                        _store.MemoryAuto = true;
                        _store.MemoryMb = null;
                    }
                }
                else if (string.Equals(value, MemoryGlobalMode, StringComparison.Ordinal))
                {
                    _memoryAuto = null;
                    _memoryMb = null;
                    _memoryMbText = GlobalMemoryMb.ToString(CultureInfo.InvariantCulture);
                    _memoryError = null;
                    if (_store != null)
                    {
                        _store.MemoryAuto = null;
                        _store.MemoryMb = null;
                    }
                }
                else
                {
                    return;
                }

                RaiseMemoryChanged();
            }
        }

        public bool IsMemoryManual { get { return string.Equals(MemoryMode, MemoryManualMode, StringComparison.Ordinal); } }

        public string MemoryMbText
        {
            get { return _memoryMbText; }
            set
            {
                _memoryMbText = value ?? string.Empty;
                RaisePropertyChanged("MemoryMbText");
                if (_isLoading)
                {
                    return;
                }

                int mb;
                if (!TryParseMemoryMb(_memoryMbText, out mb))
                {
                    _memoryError = L.VersionSettings.MemoryError;
                    RaisePropertyChanged("MemoryError");
                    RaisePropertyChanged("HasMemoryError");
                    return;
                }

                _memoryError = null;
                _memoryMb = mb;
                if (IsMemoryManual && _store != null)
                {
                    _store.MemoryMb = mb;
                }

                RaisePropertyChanged("MemoryError");
                RaisePropertyChanged("HasMemoryError");
            }
        }

        public string WindowMode
        {
            get { return _windowMode ?? WindowGlobalMode; }
            set
            {
                if (_isLoading || string.IsNullOrEmpty(value) || string.Equals(WindowMode, value, StringComparison.Ordinal))
                {
                    return;
                }

                if (string.Equals(value, WindowGlobalMode, StringComparison.Ordinal))
                {
                    _windowMode = null;
                    _windowWidth = null;
                    _windowHeight = null;
                    _windowWidthText = GlobalWindowWidth.ToString(CultureInfo.InvariantCulture);
                    _windowHeightText = GlobalWindowHeight.ToString(CultureInfo.InvariantCulture);
                    _windowSizeError = null;
                    if (_store != null)
                    {
                        _store.WindowMode = null;
                        _store.WindowWidth = null;
                        _store.WindowHeight = null;
                    }
                }
                else if (string.Equals(value, FullscreenMode, StringComparison.Ordinal))
                {
                    _windowMode = FullscreenMode;
                    if (_store != null)
                    {
                        _store.WindowMode = FullscreenMode;
                    }
                }
                else if (string.Equals(value, WindowedMode, StringComparison.Ordinal))
                {
                    int width;
                    int height;
                    if (!TryParseWindowDimension(_windowWidthText, out width))
                    {
                        width = _windowWidth ?? GlobalWindowWidth;
                    }

                    if (!TryParseWindowDimension(_windowHeightText, out height))
                    {
                        height = _windowHeight ?? GlobalWindowHeight;
                    }

                    _windowMode = WindowedMode;
                    _windowWidth = width;
                    _windowHeight = height;
                    _windowWidthText = width.ToString(CultureInfo.InvariantCulture);
                    _windowHeightText = height.ToString(CultureInfo.InvariantCulture);
                    _windowSizeError = null;
                    if (_store != null)
                    {
                        _store.WindowMode = WindowedMode;
                        _store.WindowWidth = width;
                        _store.WindowHeight = height;
                    }
                }
                else
                {
                    return;
                }

                RaiseWindowChanged();
            }
        }

        public bool IsWindowSizeEditable { get { return string.Equals(WindowMode, WindowedMode, StringComparison.Ordinal); } }

        public string WindowWidthText
        {
            get { return _windowWidthText; }
            set { SetWindowDimensionText(value, true); }
        }

        public string WindowHeightText
        {
            get { return _windowHeightText; }
            set { SetWindowDimensionText(value, false); }
        }

        public string WindowTitle
        {
            get { return _windowTitle; }
            set
            {
                string normalized = string.IsNullOrEmpty(value) ? string.Empty : value;
                if (_windowTitle == normalized)
                {
                    return;
                }

                _windowTitle = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.WindowTitle = normalized.Length == 0 ? null : normalized;
                }

                RaisePropertyChanged("WindowTitle");
            }
        }

        public string JvmArgs
        {
            get { return _jvmArgs; }
            set
            {
                string normalized = string.IsNullOrEmpty(value) ? string.Empty : value;
                if (_jvmArgs == normalized)
                {
                    return;
                }

                _jvmArgs = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.JvmArgs = normalized.Length == 0 ? null : normalized;
                }

                RaisePropertyChanged("JvmArgs");
            }
        }

        public string GameArgs
        {
            get { return _gameArgs; }
            set
            {
                string normalized = string.IsNullOrEmpty(value) ? string.Empty : value;
                if (_gameArgs == normalized)
                {
                    return;
                }

                _gameArgs = normalized;
                if (!_isLoading && _store != null)
                {
                    _store.GameArgs = normalized.Length == 0 ? null : normalized;
                }

                RaisePropertyChanged("GameArgs");
            }
        }

        public void OpenVersion(InstalledVersion version)
        {
            SelectVersion(version);
        }

        public void OnNavigatedTo()
        {
            if (_version == null || !_repo.IsInstalled(_version.Id))
            {
                SelectVersion(ResolveDefaultVersion());
            }
            else if (_store == null)
            {
                SelectVersion(_version);
            }
            else
            {
                RefreshVersionSummary();
                RefreshLocalContentTarget(true);
            }
        }

        public void OnNavigatedFrom()
        {
            CloseStore();
            _home.RefreshInstalledVersions();
        }

        public void Dispose()
        {
            if (_settings != null)
            {
                _settings.Changed -= OnGlobalSettingsChanged;
            }

            CloseStore();
        }

        private void OnGlobalSettingsChanged(string key)
        {
            if (key != null && !key.StartsWith("launch.", StringComparison.Ordinal))
            {
                return;
            }

            RunOnUi(delegate
            {
                RaisePropertyChanged("GlobalIsolationText");
                RaisePropertyChanged("GlobalJavaText");
                RaisePropertyChanged("GlobalMemoryText");
                RaisePropertyChanged("GlobalWindowText");
                RaisePropertyChanged("GlobalWindowTitleText");
                RaisePropertyChanged("GlobalJvmArgsText");
                RaisePropertyChanged("GlobalGameArgsText");
            });
        }

        public void SelectSection(string section)
        {
            string normalized = NormalizeSection(section);
            if (normalized != null)
            {
                SelectedSection = normalized;
            }
        }

        public async Task BrowseJavaAsync()
        {
            if (_filePicker == null || _store == null)
            {
                return;
            }

            string directory = await _filePicker.PickFolderAsync().ConfigureAwait(true);
            if (string.IsNullOrEmpty(directory))
            {
                RaisePropertyChanged("JavaMode");
                return;
            }

            MoonLauncher.Core.Game.JavaRuntimeOption option = await JavaManager.ResolveInstallDirectoryAsync(directory).ConfigureAwait(true);
            if (option == null)
            {
                RaisePropertyChanged("JavaMode");
                if (_dialogs != null)
                {
                    await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, string.Format(L.Game.JavaInstallInvalid, directory)).ConfigureAwait(true);
                }

                return;
            }

            JavaPath = option.Path;
        }

        private void SelectVersion(InstalledVersion version)
        {
            if (version != null && string.Equals(_versionId, version.Id, PlatformInfo.PathComparison) && _store != null)
            {
                _version = version;
                RefreshVersionSummary();
                return;
            }

            CloseStore();
            _version = version;
            _versionId = version == null ? null : version.Id;
            _icon = version == null ? null : _iconStore.ReadIcon(version.Id);
            LoadStore();
            RefreshVersionSummary();
            RaiseLaunchPropertiesChanged();
        }

        private InstalledVersion ResolveDefaultVersion()
        {
            List<InstalledVersion> installed = _repo.ListInstalled();
            if (_home.SelectedVersion != null)
            {
                for (int i = 0; i < installed.Count; i++)
                {
                    if (string.Equals(installed[i].Id, _home.SelectedVersion.Id, PlatformInfo.PathComparison))
                    {
                        return installed[i];
                    }
                }
            }

            return installed.Count > 0 ? installed[0] : null;
        }

        private void RefreshVersionSummary()
        {
            if (_version != null)
            {
                List<InstalledVersion> installed = _repo.ListInstalled();
                for (int i = 0; i < installed.Count; i++)
                {
                    if (string.Equals(installed[i].Id, _version.Id, PlatformInfo.PathComparison))
                    {
                        _version = installed[i];
                        break;
                    }
                }
            }

            RaisePropertyChanged("Version");
            RaisePropertyChanged("HasVersion");
            RaisePropertyChanged("VersionName");
            RaisePropertyChanged("VersionPath");
            RaisePropertyChanged("VersionLoaderLabel");
            RaisePropertyChanged("VersionStateText");
            RaisePropertyChanged("IsVersionComplete");
            RaisePropertyChanged("Icon");
            RaisePropertyChanged("HasIcon");
            RaisePropertyChanged("IconAsset");
            RaisePropertyChanged("HasDefaultIcon");
            RaisePropertyChanged("HasVectorIcon");
            RaisePropertyChanged("Loader");
            RaisePropertyChanged("CanEditLaunchSettings");
            BrowseJavaCommand.RaiseCanExecuteChanged();
            ExportScriptCommand.RaiseCanExecuteChanged();
            RepairCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
            RefreshLoaderChangeState();
            if (_version != null && LoaderManager != null)
            {
                string optiFineVersion;
                bool hasOptiFine = _repo.TryGetInstalledOptiFine(_version.Id, _version.McVersion, out optiFineVersion);
                var initialOptions = new LoaderInstallOptions { WithOptiFine = hasOptiFine, OptiFineVersion = optiFineVersion };
                Task load = LoaderManager.LoadAsync(_version.McVersion, _version.Loader, initialOptions, true, _repo.GetLoaderVersion(_version.Id));
            }

            RefreshLocalContentTarget(true);
        }

        private void RefreshLocalContentTarget(bool force)
        {
            string isolation = string.IsNullOrWhiteSpace(_isolation) ? GlobalIsolation : _isolation;
            string versionId = _version == null ? null : _version.Id;
            _content.SetTarget(versionId, isolation, Loader, force);
            _worlds.SetTarget(versionId, isolation, Loader, force);
            _servers.SetTarget(versionId, isolation, Loader, force);
        }

        private void LoadStore()
        {
            _isLoading = true;
            _suppressIsolationWrite = true;
            try
            {
                if (_version == null)
                {
                    ResetToDefaults();
                    return;
                }

                _store = new InstanceSettingsStore(_repo, _version.Id);
                InstanceSettings snapshot = _store.Read();
                _isolation = snapshot.Isolation;
                _javaPath = snapshot.JavaPath;
                _memoryAuto = snapshot.MemoryAuto;
                _memoryMb = snapshot.MemoryMb;
                _windowMode = snapshot.WindowMode;
                _windowWidth = snapshot.WindowWidth;
                _windowHeight = snapshot.WindowHeight;
                _windowTitle = snapshot.WindowTitle ?? string.Empty;
                _jvmArgs = snapshot.JvmArgs ?? string.Empty;
                _gameArgs = snapshot.GameArgs ?? string.Empty;
                _gcMode = LaunchService.NormalizeGc(snapshot.Gc);
                _quickPlayMode = NormalizeQuickPlayMode(snapshot.QuickPlayMode);
                _quickPlayTarget = snapshot.QuickPlayTarget ?? string.Empty;
                _memoryMbText = (_memoryMb ?? GlobalMemoryMb).ToString(CultureInfo.InvariantCulture);
                _windowWidthText = (_windowWidth ?? GlobalWindowWidth).ToString(CultureInfo.InvariantCulture);
                _windowHeightText = (_windowHeight ?? GlobalWindowHeight).ToString(CultureInfo.InvariantCulture);
                _memoryError = null;
                _windowSizeError = null;
            }
            finally
            {
                _isLoading = false;
                if (_isolationDispatcher != null)
                {
                    IUiDispatcher dispatcher = _isolationDispatcher;
                    dispatcher.Post(() =>
                    {
                        _suppressIsolationWrite = false;
                        if (_store != null) RaiseIsolationChanged();
                    });
                }
                else
                {
                    _suppressIsolationWrite = false;
                }
            }
        }

        private void ResetToDefaults()
        {
            _isolation = null;
            _javaPath = null;
            _memoryAuto = null;
            _memoryMb = null;
            _windowMode = null;
            _windowWidth = null;
            _windowHeight = null;
            _windowTitle = string.Empty;
            _jvmArgs = string.Empty;
            _gameArgs = string.Empty;
            _gcMode = string.Empty;
            _quickPlayMode = string.Empty;
            _quickPlayTarget = string.Empty;
            _memoryMbText = GlobalMemoryMb.ToString(CultureInfo.InvariantCulture);
            _windowWidthText = GlobalWindowWidth.ToString(CultureInfo.InvariantCulture);
            _windowHeightText = GlobalWindowHeight.ToString(CultureInfo.InvariantCulture);
            _memoryError = null;
            _windowSizeError = null;
        }

        private void CloseStore()
        {
            if (_store == null)
            {
                return;
            }

            _store.SaveNow();
            _store.Dispose();
            _store = null;
        }

        private async Task ConfirmIsolationAsync(string selected, string previous)
        {
            _isConfirmingIsolation = true;
            RaisePropertyChanged("CanEditLaunchSettings");
            try
            {
                bool confirmed = await _dialogs.ShowConfirmAsync(
                    L.VersionSettings.IsolationConfirmTitle,
                    L.VersionSettings.IsolationWarning).ConfigureAwait(true);
                if (confirmed)
                {
                    if (_store != null)
                    {
                        _store.Isolation = selected;
                        _store.SaveNow();
                    }

                    RefreshLocalContentTarget(true);
                }
                else
                {
                    _isolation = previous;
                    RaiseIsolationChanged();
                }
            }
            finally
            {
                _isConfirmingIsolation = false;
                RaisePropertyChanged("CanEditLaunchSettings");
            }
        }

        private async Task ExportScriptAsync()
        {
            InstalledVersion target = _version;
            if (target == null)
            {
                return;
            }

            IsBusy = true;
            OperationText = string.Empty;
            try
            {
                // 先落盘防抖窗口内的修改，确保导出的脚本使用当前界面的最新配置
                if (_store != null)
                {
                    _store.SaveNow();
                }

                bool exported = await _home.ExportVersionScriptAsync(target, stage => OperationText = stage).ConfigureAwait(true);
                OperationText = exported ? _home.StatusText : string.Empty;
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RepairAsync()
        {
            InstalledVersion target = _version;
            if (target == null || _installService == null)
            {
                return;
            }

            if (_home.IsVersionRunning(target.Id))
            {
                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, L.Launch.InstanceRunning).ConfigureAwait(true);
                return;
            }

            IsBusy = true;
            OperationText = L.VersionSettings.Repairing;
            try
            {
                var progress = new Progress<InstallProgressInfo>(p =>
                {
                    if (p != null && !string.IsNullOrEmpty(p.Stage))
                    {
                        OperationText = p.Stage;
                    }
                });
                await _installService.RepairVersionAsync(target.Id, progress, CancellationToken.None).ConfigureAwait(true);
                if (string.Equals(target.Id, _versionId, PlatformInfo.PathComparison))
                {
                    RefreshVersionSummary();
                    OperationText = L.VersionSettings.RepairDone;
                }

                _home.RefreshInstalledVersions();
                Notify(L.VersionSettings.RepairDone);
            }
            catch (Exception ex)
            {
                if (string.Equals(target.Id, _versionId, PlatformInfo.PathComparison))
                {
                    OperationText = string.Empty;
                }

                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(false);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task ApplyLoaderChangesAsync()
        {
            InstalledVersion target = _version;
            if (target == null || _installService == null || LoaderManager == null || LoaderManager.SelectedCard == null)
            {
                return;
            }

            if (_home.IsVersionRunning(target.Id))
            {
                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, L.Launch.InstanceRunning).ConfigureAwait(true);
                return;
            }

            VersionLoader newLoader = LoaderManager.SelectedMainLoader;
            if (newLoader != Loader)
            {
                bool confirmed = await _dialogs.ShowConfirmAsync(L.VersionSettings.Loaders, L.Versions.SwitchMainLoaderWarning).ConfigureAwait(true);
                if (!confirmed)
                {
                    return;
                }
            }

            IsBusy = true;
            OperationText = L.Game.StageManifest;
            try
            {
                var progress = new Progress<InstallProgressInfo>(p =>
                {
                    if (p != null && !string.IsNullOrEmpty(p.Stage))
                    {
                        OperationText = p.Stage;
                    }
                });
                LoaderInstallOptions options = LoaderManager.BuildOptions();
                string id = await _installService.InstallWithOptionsAsync(
                    newLoader,
                    target.McVersion,
                    LoaderManager.SelectedLoaderVersionValue,
                    target.Id,
                    progress,
                    CancellationToken.None,
                    allowExisting: true,
                    options: options).ConfigureAwait(true);
                if (!options.WithOptiFine)
                {
                    _installService.RemoveOptiFineMod(target.Id, newLoader);
                }

                for (int i = 0; i < LoaderManager.Cards.Count; i++)
                {
                    if (LoaderManager.Cards[i].Loader == VersionLoader.Fabric && LoaderManager.Cards[i].WithFabricApi && newLoader == VersionLoader.Fabric)
                    {
                        await _installService.InstallFabricApiAsync(target.McVersion, id, CancellationToken.None).ConfigureAwait(true);
                    }
                }

                if (string.Equals(target.Id, _versionId, PlatformInfo.PathComparison))
                {
                    RefreshVersionSummary();
                    OperationText = L.Versions.LoaderUpdateDone;
                }

                _home.RefreshInstalledVersions();
                Notify(L.Versions.LoaderUpdateDone);
            }
            catch (Exception ex)
            {
                if (string.Equals(target.Id, _versionId, PlatformInfo.PathComparison))
                {
                    OperationText = string.Empty;
                }

                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(false);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task DeleteAsync()
        {
            InstalledVersion target = _version;
            if (target == null || _installService == null)
            {
                return;
            }

            if (_home.IsVersionRunning(target.Id))
            {
                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, L.Launch.InstanceRunning).ConfigureAwait(true);
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(
                L.Versions.DeleteTitle,
                string.Format(L.Versions.DeleteConfirm, target.Id)).ConfigureAwait(true);
            if (!confirmed)
            {
                return;
            }

            IsBusy = true;
            try
            {
                await _installService.DeleteVersionAsync(target.Id).ConfigureAwait(true);
                CloseStore();
                _home.RefreshInstalledVersions();
                Notify(string.Format(L.Versions.Deleted, target.Id));
                NavigateBack();
            }
            catch (Exception ex)
            {
                await _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, ex.Message).ConfigureAwait(false);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void SetWindowDimensionText(string value, bool isWidth)
        {
            string text = value ?? string.Empty;
            if (isWidth)
            {
                _windowWidthText = text;
                RaisePropertyChanged("WindowWidthText");
            }
            else
            {
                _windowHeightText = text;
                RaisePropertyChanged("WindowHeightText");
            }

            if (_isLoading)
            {
                return;
            }

            int width;
            int height;
            if (!TryParseWindowDimension(_windowWidthText, out width)
                || !TryParseWindowDimension(_windowHeightText, out height))
            {
                _windowSizeError = L.VersionSettings.WindowSizeError;
                RaisePropertyChanged("WindowSizeError");
                RaisePropertyChanged("HasWindowSizeError");
                return;
            }

            _windowSizeError = null;
            _windowWidth = width;
            _windowHeight = height;
            if (IsWindowSizeEditable && _store != null)
            {
                _store.WindowWidth = width;
                _store.WindowHeight = height;
            }

            RaisePropertyChanged("WindowSizeError");
            RaisePropertyChanged("HasWindowSizeError");
        }

        private static bool TryParseMemoryMb(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                && value >= MinMemoryMb
                && value <= MaxMemoryMb;
        }

        private static bool TryParseWindowDimension(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                && value > 0
                && value <= MaxWindowDimension;
        }

        private string GlobalIsolation
        {
            get
            {
                string isolation = _settings == null
                    ? ContentDirs.DefaultIsolation
                    : _settings.GetString("launch.isolation", ContentDirs.DefaultIsolation);
                return string.IsNullOrWhiteSpace(isolation) ? ContentDirs.DefaultIsolation : isolation;
            }
        }

        private bool GlobalMemoryAuto
        {
            get { return _settings == null || _settings.GetBool("launch.memoryAuto", true); }
        }

        private int GlobalMemoryMb
        {
            get { return _settings == null ? DefaultMemoryMb : _settings.GetInt("launch.memoryMb", DefaultMemoryMb); }
        }

        private int GlobalWindowWidth
        {
            get { return _settings == null ? DefaultWindowWidth : _settings.GetInt("launch.windowWidth", DefaultWindowWidth); }
        }

        private int GlobalWindowHeight
        {
            get { return _settings == null ? DefaultWindowHeight : _settings.GetInt("launch.windowHeight", DefaultWindowHeight); }
        }

        private static string FormatOptionalGlobal(string value)
        {
            return string.Format(L.VersionSettings.GlobalWindowFormat, string.IsNullOrEmpty(value) ? L.VersionSettings.FollowGlobal : value);
        }

        private static string DescribeIsolation(string isolation)
        {
            switch ((isolation ?? string.Empty).ToLowerInvariant())
            {
                case "all":
                    return L.Ui.IsolationAll;
                case "modded":
                    return L.Ui.IsolationModded;
                default:
                    return L.Ui.IsolationNone;
            }
        }

        private static string LoaderText(VersionLoader loader)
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

        private SettingOption FindSectionOption(string value)
        {
            for (int i = 0; i < _sections.Count; i++)
            {
                if (string.Equals(_sections[i].Value, value, StringComparison.Ordinal))
                {
                    return _sections[i];
                }
            }

            return null;
        }

        private static string NormalizeSection(string section)
        {
            string key = (section ?? string.Empty).Trim().ToLowerInvariant();
            if (key.StartsWith("sec-", StringComparison.Ordinal))
            {
                key = key.Substring(4);
            }

            switch (key)
            {
                case OverviewSection:
                case LoadersSection:
                case LaunchSection:
                case ModsSection:
                case ResourcePacksSection:
                case WorldsSection:
                case ServersSection:
                case AdvancedSection:
                    return key;
                case "resource-packs":
                    return ResourcePacksSection;
                default:
                    return null;
            }
        }

        private void RaiseIsolationChanged()
        {
            RaisePropertyChanged("Isolation");
            RaisePropertyChanged("IsIsolationWarningVisible");
        }

        private void RaiseMemoryChanged()
        {
            RaisePropertyChanged("MemoryMode");
            RaisePropertyChanged("IsMemoryManual");
            RaisePropertyChanged("MemoryMbText");
            RaisePropertyChanged("MemoryError");
            RaisePropertyChanged("HasMemoryError");
        }

        private void RaiseWindowChanged()
        {
            RaisePropertyChanged("WindowMode");
            RaisePropertyChanged("IsWindowSizeEditable");
            RaisePropertyChanged("WindowWidthText");
            RaisePropertyChanged("WindowHeightText");
            RaisePropertyChanged("WindowSizeError");
            RaisePropertyChanged("HasWindowSizeError");
        }

        private void RaiseLaunchPropertiesChanged()
        {
            RaiseIsolationChanged();
            RaisePropertyChanged("JavaPath");
            RaisePropertyChanged("JavaMode");
            RaisePropertyChanged("HasCustomJava");
            RaiseMemoryChanged();
            RaiseWindowChanged();
            RaisePropertyChanged("WindowTitle");
            RaisePropertyChanged("JvmArgs");
            RaisePropertyChanged("GameArgs");
            RaisePropertyChanged("GcMode");
            RaisePropertyChanged("GcHint");
            RaisePropertyChanged("QuickPlayMode");
            RaisePropertyChanged("QuickPlayTarget");
            RaisePropertyChanged("IsQuickPlaySingleplayer");
            RaisePropertyChanged("IsQuickPlayMultiplayer");
            RaisePropertyChanged("CanEditLaunchSettings");
            ClearJavaCommand.RaiseCanExecuteChanged();
        }

        private static string NormalizeQuickPlayMode(string value)
        {
            if (string.Equals(value, QuickPlayService.ModeSingleplayer, StringComparison.Ordinal)
                || string.Equals(value, QuickPlayService.ModeMultiplayer, StringComparison.Ordinal))
            {
                return value;
            }

            return string.Empty;
        }

        private void NavigateBack()
        {
            if (_navigation == null)
            {
                return;
            }

            if (_navigation.CanGoBack)
            {
                _navigation.Back();
            }
            else
            {
                _navigation.NavigateTo(PageKeys.Home);
            }
        }

        private void NavigateTo(string pageKey)
        {
            if (_navigation != null)
            {
                _navigation.NavigateTo(pageKey);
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

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Subtitle");
            RaisePropertyChanged("BackLabel");
            RaisePropertyChanged("SaveHint");
            RaisePropertyChanged("NoVersionText");
            RaisePropertyChanged("GoDownloadLabel");
            RaisePropertyChanged("LaunchLead");
            RaisePropertyChanged("VersionInfoTitle");
            RaisePropertyChanged("MaintenanceTitle");
            RaisePropertyChanged("VersionNameLabel");
            RaisePropertyChanged("InstallFolderLabel");
            RaisePropertyChanged("LoaderLabel");
            RaisePropertyChanged("StatusLabel");
            RaisePropertyChanged("OpenFolderLabel");
            RaisePropertyChanged("ExportScriptLabel");
            RaisePropertyChanged("CheckAndRepairLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("DeleteHint");
            RaisePropertyChanged("IsolationLabel");
            RaisePropertyChanged("IsolationWarning");
            RaisePropertyChanged("JavaRuntimeLabel");
            RaisePropertyChanged("JavaPlaceholder");
            RaisePropertyChanged("JavaBrowseLabel");
            RaisePropertyChanged("FollowGlobalLabel");
            RaisePropertyChanged("MemoryLabel");
            RaisePropertyChanged("MemoryHint");
            RaisePropertyChanged("MemoryError");
            RaisePropertyChanged("WindowModeLabel");
            RaisePropertyChanged("WindowWidthLabel");
            RaisePropertyChanged("WindowHeightLabel");
            RaisePropertyChanged("WindowSizeError");
            RaisePropertyChanged("WindowTitleLabel");
            RaisePropertyChanged("WindowTitleHint");
            RaisePropertyChanged("JvmArgsLabel");
            RaisePropertyChanged("GameArgsLabel");
            RaisePropertyChanged("AppendArgsHint");
            RaisePropertyChanged("QuickPlayTitle");
            RaisePropertyChanged("QuickPlayLead");
            RaisePropertyChanged("QuickPlayWorldLabel");
            RaisePropertyChanged("QuickPlayWorldPlaceholder");
            RaisePropertyChanged("QuickPlayWorldHint");
            RaisePropertyChanged("QuickPlayAddressLabel");
            RaisePropertyChanged("QuickPlayAddressPlaceholder");
            RaisePropertyChanged("QuickPlayAddressHint");
            RaisePropertyChanged("GcTitle");
            RaisePropertyChanged("GcLead");
            RaisePropertyChanged("GcHint");
            RaisePropertyChanged("VersionLoaderLabel");
            RaisePropertyChanged("VersionStateText");
            RaisePropertyChanged("GlobalIsolationText");
            RaisePropertyChanged("GlobalJavaText");
            RaisePropertyChanged("GlobalMemoryText");
            RaisePropertyChanged("GlobalWindowText");
            RaisePropertyChanged("GlobalWindowTitleText");
            RaisePropertyChanged("GlobalJvmArgsText");
            RaisePropertyChanged("GlobalGameArgsText");
            RefreshOptionLabels(_sections);
            RefreshOptionLabels(_isolationOptions);
            RefreshOptionLabels(_javaModeOptions);
            RefreshOptionLabels(_memoryModeOptions);
            RefreshOptionLabels(_windowModeOptions);
            RefreshOptionLabels(_gcOptions);
            RefreshOptionLabels(_quickPlayModeOptions);
            _content.RefreshLocalized();
            _worlds.RefreshLocalized();
            _servers.RefreshLocalized();
            if (LoaderManager != null)
            {
                LoaderManager.RefreshLocalized();
            }
        }

        private static void RefreshOptionLabels(IList<SettingOption> options)
        {
            foreach (SettingOption option in options)
            {
                option.RefreshLabel();
            }
        }
    }
}
