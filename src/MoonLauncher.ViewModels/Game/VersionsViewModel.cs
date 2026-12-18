using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class VersionsViewModel : LocalizedViewModelBase, ISectionAwareViewModel, IPageLifecycle
    {
        private const string FilterAll = "all";
        private const string FilterRelease = "release";
        private const string FilterSnapshot = "snapshot";
        private const string FilterOld = "old";
        private const string FilterFools = "fools";
        private static readonly TimeSpan ManifestCacheLifetime = TimeSpan.FromMinutes(10);
        private const int AvailablePageSize = 20;

        private readonly GameRepo _repo;
        private readonly VersionList _versionList;
        private readonly IInstallService _installService;
        private readonly IDialogService _dialogs;
        private readonly ITaskService _tasks;

        private List<InstalledVersionRow> _installed = new List<InstalledVersionRow>();
        private InstalledVersionRow _selectedVersion;
        private List<VersionEntry> _availableVersions = new List<VersionEntry>();
        private List<AvailableVersionRow> _availableRows = new List<AvailableVersionRow>();
        private List<AvailableVersionRow> _pagedRows = new List<AvailableVersionRow>();
        private AvailableVersionRow _selectedAvailableVersion;
        private int _pageIndex;
        private string _filter = FilterAll;
        private string _searchText = string.Empty;
        private readonly List<FilterOption> _typeFilters;
        private FilterOption _selectedFilter;
        private readonly List<LoaderOption> _loaderChoices;
        private List<LoaderOption> _installLoaderChoices = new List<LoaderOption>();
        private readonly Dictionary<VersionLoader, List<string>> _installLoaderVersions = new Dictionary<VersionLoader, List<string>>();
        private int _installLoaderChoicesSeq;
        private LoaderOption _selectedLoader;
        private bool _isInstallDialogOpen;
        private bool _isInstallConfiguring;
        private string _installDialogVersionName = string.Empty;
        private bool _installDialogVersionNameCustomized;
        private bool _withFabricApi = true;
        private bool _withOptiFine;
        private List<LoaderVersionOption> _loaderVersions = new List<LoaderVersionOption>();
        private LoaderVersionOption _selectedLoaderVersion;
        private bool _isInstalling;
        private readonly object _installGate = new object();
        private readonly HashSet<string> _installTargets = new HashSet<string>(MoonLauncher.Core.Platform.PlatformInfo.PathComparer);
        private bool _isLoadingManifest;
        private bool _isLoadingLoaderVersions;
        private bool _syncingLoaderSelection;
        private bool _loaderCardsLoaded;
        private Task _loaderSelectionTask;
        private bool _manifestFailed;
        private string _installStage = string.Empty;
        private int _installPercent;
        private string _statusText;
        private List<VersionEntry> _manifest;
        private DateTime _manifestFetchedAtUtc;
        private int _loaderVersionsSeq;
        private CancellationTokenSource _installCts;
        private readonly HashSet<string> _installTaskIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _installTaskProgress = new Dictionary<string, int>(StringComparer.Ordinal);
        private string _downloadSection = "game";
        private ContentViewModel _content;

        public VersionsViewModel(
            IUiDispatcher dispatcher,
            GameRepo repo,
            VersionList versionList,
            IInstallService installService,
            IShellService shell,
            IDialogService dialogs,
            ITaskService tasks = null)
            : base(dispatcher)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (versionList == null)
            {
                throw new ArgumentNullException("versionList");
            }

            if (installService == null)
            {
                throw new ArgumentNullException("installService");
            }

            if (shell == null)
            {
                throw new ArgumentNullException("shell");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            _repo = repo;
            _versionList = versionList;
            _installService = installService;
            _dialogs = dialogs;
            _tasks = tasks;

            _typeFilters = new List<FilterOption>
            {
                new FilterOption(FilterRelease, () => L.Versions.TypeRelease),
                new FilterOption(FilterSnapshot, () => L.Versions.TypeSnapshot),
                new FilterOption(FilterOld, () => L.Versions.TypeLegacy),
                new FilterOption(FilterFools, () => L.Versions.TypeFools),
                new FilterOption(FilterAll, () => L.Versions.FilterAllLabel),
            };
            _selectedFilter = _typeFilters[0];
            _selectedFilter.IsSelected = true;
            _filter = _selectedFilter.Value;

            _loaderChoices = new List<LoaderOption>
            {
                new LoaderOption(VersionLoader.Vanilla, () => L.Versions.LoaderVanilla),
                new LoaderOption(VersionLoader.Forge, () => L.Versions.LoaderForge),
                new LoaderOption(VersionLoader.NeoForge, () => L.Versions.LoaderNeoForge),
                new LoaderOption(VersionLoader.Fabric, () => L.Versions.LoaderFabric),
                new LoaderOption(VersionLoader.Quilt, () => L.Versions.LoaderQuilt),
                new LoaderOption(VersionLoader.OptiFine, () => L.Versions.LoaderOptiFine),
                new LoaderOption(VersionLoader.LiteLoader, () => L.Versions.LoaderLiteLoader),
            };
            SetInstallLoaderChoices(_loaderChoices);
            _selectedLoader = _loaderChoices[0];
            _selectedLoader.IsSelected = true;
            LoaderSelection = new LoaderSelectionViewModel(installService);
            LoaderSelection.SelectionChanged += (sender, args) => OnLoaderSelectionChanged();

            OpenFolderCommand = new RelayCommand(
                () =>
                {
                    if (SelectedVersion != null)
                    {
                        shell.OpenFolder(_repo.VersionDir(SelectedVersion.Id));
                    }
                },
                null);
            DeleteVersionCommand = new AsyncRelayCommand(DeleteVersionAsync, () => SelectedVersion != null);
            RefreshManifestCommand = new AsyncRelayCommand(() => LoadManifestAsync(true), () => !_isLoadingManifest);
            InstallCommand = new AsyncRelayCommand(InstallAsync, () => SelectedAvailableVersion != null);
            OpenInstallDialogCommand = new RelayCommand(parameter => OpenInstallDialog(parameter as AvailableVersionRow), null);
            SelectLoaderCommand = new RelayCommand(parameter => SelectedLoader = parameter as LoaderOption, null);
            CloseInstallDialogCommand = new RelayCommand(CloseInstallDialog, null);
            StartInstallCommand = new AsyncRelayCommand(StartInstallFromDialogAsync, () => SelectedAvailableVersion != null);
            CancelInstallCommand = new RelayCommand(CancelInstall, () => _isInstalling);
            SelectDownloadSectionCommand = new RelayCommand(parameter => SelectSection(parameter as string), null);
            NextPageCommand = new RelayCommand(() => SetAvailablePage(_pageIndex + 1), () => HasNextPage);
            PrevPageCommand = new RelayCommand(() => SetAvailablePage(_pageIndex - 1), () => HasPrevPage);

            _statusText = L.App.StatusReady;
            RefreshInstalled();
        }

        public RelayCommand OpenFolderCommand { get; private set; }

        public AsyncRelayCommand DeleteVersionCommand { get; private set; }

        public AsyncRelayCommand RefreshManifestCommand { get; private set; }

        public AsyncRelayCommand InstallCommand { get; private set; }

        public RelayCommand CancelInstallCommand { get; private set; }

        public RelayCommand SelectDownloadSectionCommand { get; private set; }

        public RelayCommand NextPageCommand { get; private set; }

        public RelayCommand PrevPageCommand { get; private set; }

        public RelayCommand OpenInstallDialogCommand { get; private set; }

        public RelayCommand CloseInstallDialogCommand { get; private set; }

        public RelayCommand SelectLoaderCommand { get; private set; }

        public LoaderSelectionViewModel LoaderSelection { get; private set; }

        public Action<string> ToastRequested { get; set; }

        public Action OpenTaskDrawerRequested { get; set; }

        public AsyncRelayCommand StartInstallCommand { get; private set; }

        public bool IsInstallDialogOpen
        {
            get { return _isInstallDialogOpen; }
            private set
            {
                if (_isInstallDialogOpen == value)
                {
                    return;
                }

                _isInstallDialogOpen = value;
                RaisePropertyChanged("IsInstallDialogOpen");
            }
        }

        public string InstallDialogTitle
        {
            get
            {
                string version = _selectedAvailableVersion == null ? string.Empty : _selectedAvailableVersion.Id;
                return string.Format(L.Versions.DialogTitleFormat, version);
            }
        }

        public string InstallDialogVersionName
        {
            get { return _installDialogVersionName; }
            set
            {
                if (_isInstallDialogOpen || _isInstallConfiguring)
                {
                    _installDialogVersionNameCustomized = true;
                }

                SetInstallDialogVersionName(value);
            }
        }

        private void SetAutomaticInstallDialogVersionName()
        {
            SetInstallDialogVersionName(BuildInstallDialogName());
        }

        private void SetInstallDialogVersionName(string value)
        {
            if (string.Equals(_installDialogVersionName, value, StringComparison.Ordinal))
            {
                return;
            }

            _installDialogVersionName = value ?? string.Empty;
            RaisePropertyChanged("InstallDialogVersionName");
            RaisePropertyChanged("InstallDialogTarget");
        }

        public string InstallDialogTarget
        {
            get
            {
                string root = Path.GetFileName(_repo.GameDir);
                if (string.IsNullOrEmpty(root))
                {
                    root = _repo.GameDir;
                }

                return root + "/versions/" + _installDialogVersionName;
            }
        }

        public string InstallDialogLoaderLabel
        {
            get { return L.Versions.DialogLoader; }
        }

        public string InstallDialogLoaderVersionLabel
        {
            get { return L.Versions.DialogLoaderVersion; }
        }

        public string InstallDialogFabricApiLabel
        {
            get { return L.Versions.DialogFabricApi; }
        }

        public string InstallDialogFabricApiHint
        {
            get { return L.Versions.DialogFabricApiHint; }
        }

        public string InstallDialogOptiFineLabel
        {
            get { return L.Versions.DialogOptiFineLabel; }
        }

        public string InstallDialogOptiFineHint
        {
            get { return L.Versions.DialogOptiFineHint; }
        }

        public string InstallDialogSummaryLabel
        {
            get { return L.Versions.SelectionSummary; }
        }

        public string InstallDialogVersionNameLabel
        {
            get { return L.Versions.DialogVersionName; }
        }

        public string InstallDialogVersionNameHint
        {
            get { return L.Versions.DialogVersionNameHint; }
        }

        public string InstallDialogTargetLabel
        {
            get { return L.Versions.DialogTarget; }
        }

        public string InstallDialogCancelLabel
        {
            get { return L.Versions.Cancel; }
        }

        public string InstallDialogStartLabel
        {
            get { return L.Versions.DialogStart; }
        }

        public bool ShowLoaderVersion
        {
            get { return _selectedLoader != null && _selectedLoader.Loader != VersionLoader.Vanilla && _selectedLoader.Loader != VersionLoader.OptiFine; }
        }

        public bool ShowFabricApi
        {
            get { return _selectedLoader != null && _selectedLoader.Loader == VersionLoader.Fabric; }
        }

        public bool ShowOptifine
        {
            get { return _selectedLoader != null && (_selectedLoader.Loader == VersionLoader.Vanilla || _selectedLoader.Loader == VersionLoader.Forge); }
        }

        public bool WithFabricApi
        {
            get { return _withFabricApi; }
            set
            {
                if (_withFabricApi == value)
                {
                    return;
                }

                _withFabricApi = value;
                if (!_syncingLoaderSelection && LoaderSelection != null)
                {
                    for (int i = 0; i < LoaderSelection.Cards.Count; i++)
                    {
                        if (LoaderSelection.Cards[i].Loader == VersionLoader.Fabric)
                        {
                            LoaderSelection.Cards[i].WithFabricApi = value;
                            break;
                        }
                    }
                }

                RaisePropertyChanged("WithFabricApi");
            }
        }

        public bool WithOptiFine
        {
            get { return _withOptiFine; }
            set
            {
                if (_withOptiFine == value)
                {
                    return;
                }

                _withOptiFine = value;
                if (!_syncingLoaderSelection && LoaderSelection != null && LoaderSelection.SelectedCard != null)
                {
                    LoaderSelection.SelectedCard.WithOptiFine = value;
                    LoaderSelection.NotifyAddOnChanged();
                }

                if (_isInstallDialogOpen && !_installDialogVersionNameCustomized)
                {
                    SetAutomaticInstallDialogVersionName();
                }

                RaisePropertyChanged("WithOptiFine");
            }
        }

        public string Title
        {
            get { return L.Versions.Title; }
        }

        public ContentViewModel Content
        {
            get { return _content; }
            private set
            {
                _content = value;
                RaisePropertyChanged("Content");
            }
        }

        public void AttachContent(ContentViewModel content)
        {
            if (_content != null)
            {
                _content.PropertyChanged -= OnContentPropertyChanged;
            }

            Content = content;
            if (_content != null)
            {
                _content.PropertyChanged += OnContentPropertyChanged;
            }
        }

        public void OnNavigatedTo()
        {
            if (Content != null)
            {
                Content.OnNavigatedTo();
            }
        }

        public void OnNavigatedFrom()
        {
            if (Content != null)
            {
                Content.OnNavigatedFrom();
            }
        }

        public string DownloadSection
        {
            get { return _downloadSection; }
            private set
            {
                if (_downloadSection == value)
                {
                    return;
                }

                _downloadSection = value;
                RaisePropertyChanged("DownloadSection");
                RaisePropertyChanged("IsGameDownload");
                RaisePropertyChanged("IsResourceDownload");
                RaisePropertyChanged("IsGameEmpty");
                RaisePropertyChanged("ShowManifestFailure");
                RaisePropertyChanged("DownloadTitle");
                RaisePropertyChanged("DownloadSubtitle");
            }
        }

        public bool IsGameDownload
        {
            get { return DownloadSection == "game"; }
        }

        public bool IsResourceDownload
        {
            get { return !IsGameDownload; }
        }

        public string DownloadTitle
        {
            get
            {
                if (IsGameDownload)
                {
                    return L.Versions.InstallTitle;
                }

                return Content == null ? L.Versions.Title : Content.SectionTitle;
            }
        }

        public string DownloadSubtitle
        {
            get
            {
                if (IsGameDownload)
                {
                    return L.ContentUi.DescriptionGame;
                }

                return Content == null ? L.ContentUi.Subtitle : Content.SectionDescription;
            }
        }

        public string DownloadPageTitle
        {
            get { return L.Ui.NavDownload; }
        }

        public string DownloadGroupGame
        {
            get { return L.ContentUi.SectionGame; }
        }

        public string DownloadGroupResources
        {
            get { return L.Ui.NavContent; }
        }

        public string DownloadMinecraftLabel
        {
            get { return L.ContentUi.Minecraft; }
        }
        public string DownloadSearchHint
        {
            get { return L.Versions.SearchHint; }
        }

        public string NoSearchResultsText
        {
            get { return L.Versions.NoSearchResults; }
        }

        public string NoSearchResultsHint
        {
            get { return L.Versions.NoSearchResultsHint; }
        }


        public string GameCountText
        {
            get
            {
                int count = _availableVersions == null ? 0 : _availableVersions.Count;
                return string.Format(L.Versions.CountFormat, count);
            }
        }

        public string ResourceCountText
        {
            get
            {
                int count = Content == null || Content.Results == null ? 0 : Content.Results.Count;
                return string.Format(L.ContentUi.ResultCountFormat, count);
            }
        }

        public bool HasGameVersions
        {
            get { return _availableVersions != null && _availableVersions.Count > 0; }
        }

        public bool IsGameEmpty
        {
            get { return IsGameDownload && !HasGameVersions && !IsLoadingManifest && !IsManifestFailed; }
        }

        public bool ShowManifestFailure
        {
            get { return IsGameDownload && IsManifestFailed && !HasGameVersions; }
        }

        public bool IsManifestFailed
        {
            get { return _manifestFailed; }
            private set
            {
                if (_manifestFailed == value)
                {
                    return;
                }

                _manifestFailed = value;
                RaisePropertyChanged("IsManifestFailed");
                RaisePropertyChanged("ShowManifestFailure");
                RaisePropertyChanged("IsGameEmpty");
            }
        }

        public void SelectSection(string section)
        {
            if (section == "game" || section == "mod" || section == "pack" ||
                section == "resource" || section == "shader" || section == "data")
            {
                DownloadSection = section;
                if (Content != null)
                {
                    Content.SelectSection(section);
                }
            }
        }

        public string InstalledSectionLabel
        {
            get { return L.Versions.InstalledSection; }
        }

        public string AvailableSectionLabel
        {
            get { return L.Versions.AvailableSection; }
        }

        public string OpenFolderLabel
        {
            get { return L.Versions.OpenFolder; }
        }

        public string DeleteLabel
        {
            get { return L.Versions.Delete; }
        }

        public string SearchLabel
        {
            get { return L.Versions.Search; }
        }

        public string RefreshManifestLabel
        {
            get { return L.Versions.RefreshManifest; }
        }

        public string ManifestLoadingLabel
        {
            get { return L.Versions.ManifestLoading; }
        }

        public string LoaderLabelText
        {
            get { return L.Versions.Loader; }
        }

        public string LoaderVersionLabel
        {
            get { return L.Versions.LoaderVersion; }
        }

        public string InstallLabel
        {
            get { return IsInstalling ? L.Versions.Installing : L.Versions.Install; }
        }

        public string InstallActionLabel { get { return L.Versions.Install; } }

        public string CancelLabel
        {
            get { return L.Versions.Cancel; }
        }

        public IList<InstalledVersionRow> Installed
        {
            get { return _installed; }
        }

        public InstalledVersionRow SelectedVersion
        {
            get { return _selectedVersion; }
            set
            {
                if (ReferenceEquals(_selectedVersion, value))
                {
                    return;
                }

                _selectedVersion = value;
                RaisePropertyChanged("SelectedVersion");
                DeleteVersionCommand.RaiseCanExecuteChanged();
            }
        }

        public IList<AvailableVersionRow> AvailableVersions
        {
            get { return _pagedRows; }
        }

        public int PageIndex
        {
            get { return _pageIndex; }
        }

        public int PageCount
        {
            get { return (_availableRows.Count + AvailablePageSize - 1) / AvailablePageSize; }
        }

        public bool HasPrevPage
        {
            get { return _pageIndex > 0; }
        }

        public bool HasNextPage
        {
            get { return _pageIndex + 1 < PageCount; }
        }

        public string PageText
        {
            get { return string.Format(L.Versions.PagerFormat, _pageIndex + 1, PageCount); }
        }

        public string PagerPrevLabel
        {
            get { return L.Versions.PagerPrev; }
        }

        public string PagerNextLabel
        {
            get { return L.Versions.PagerNext; }
        }

        public AvailableVersionRow SelectedAvailableVersion
        {
            get { return _selectedAvailableVersion; }
            set
            {
                if (ReferenceEquals(_selectedAvailableVersion, value))
                {
                    return;
                }

                _selectedAvailableVersion = value;
                RaisePropertyChanged("SelectedAvailableVersion");
                RaisePropertyChanged("InstallDialogTitle");
                InstallCommand.RaiseCanExecuteChanged();
                StartInstallCommand.RaiseCanExecuteChanged();
                Task load = ReloadLoaderVersions();
                if (_isInstallDialogOpen)
                {
                    Task choices = ReloadInstallLoaderChoices(value);
                }
            }
        }

        public IList<FilterOption> TypeFilters
        {
            get { return _typeFilters; }
        }

        public FilterOption SelectedFilter
        {
            get { return _selectedFilter; }
            set
            {
                if (ReferenceEquals(_selectedFilter, value))
                {
                    return;
                }

                _selectedFilter = value;
                _filter = value == null ? FilterAll : value.Value;
                for (int i = 0; i < _typeFilters.Count; i++)
                {
                    _typeFilters[i].IsSelected = ReferenceEquals(_typeFilters[i], value);
                }

                RaisePropertyChanged("SelectedFilter");
                ApplyManifestFilter();
            }
        }

        public string SearchText
        {
            get { return _searchText; }
            set
            {
                if (_searchText == value)
                {
                    return;
                }

                _searchText = value;
                RaisePropertyChanged("SearchText");
                if (_manifest != null)
                {
                    ApplyManifestFilter();
                }
            }
        }

        public IList<LoaderOption> LoaderChoices
        {
            get { return _loaderChoices; }
        }

        public IList<LoaderOption> InstallLoaderChoices
        {
            get { return _installLoaderChoices; }
        }

        private void SetInstallLoaderChoices(IList<LoaderOption> choices)
        {
            _installLoaderChoices = new List<LoaderOption>(choices);
            _installLoaderChoices.Sort((left, right) => InstallLoaderOrder(left.Loader).CompareTo(InstallLoaderOrder(right.Loader)));
            RaisePropertyChanged("InstallLoaderChoices");
        }

        private static int InstallLoaderOrder(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Vanilla:
                    return 0;
                case VersionLoader.Fabric:
                    return 1;
                case VersionLoader.Forge:
                    return 2;
                case VersionLoader.NeoForge:
                    return 3;
                case VersionLoader.Quilt:
                    return 4;
                default:
                    return 5;
            }
        }

        public LoaderOption SelectedLoader
        {
            get { return _selectedLoader; }
            set
            {
                if (ReferenceEquals(_selectedLoader, value))
                {
                    return;
                }

                if (_selectedLoader != null)
                {
                    _selectedLoader.IsSelected = false;
                }

                _selectedLoader = value;
                if (_selectedLoader != null)
                {
                    _selectedLoader.IsSelected = true;
                }

                RaisePropertyChanged("SelectedLoader");
                RaisePropertyChanged("HasLoaderSelected");
                RaisePropertyChanged("ShowLoaderVersion");
                RaisePropertyChanged("ShowFabricApi");
                RaisePropertyChanged("ShowOptifine");
                if (!ShowOptifine && _withOptiFine)
                {
                    _withOptiFine = false;
                    RaisePropertyChanged("WithOptiFine");
                }

                if (_isInstallDialogOpen && !_installDialogVersionNameCustomized && _selectedAvailableVersion != null)
                {
                    SetAutomaticInstallDialogVersionName();
                }

                if (!_syncingLoaderSelection && _selectedLoader != null && LoaderSelection != null)
                {
                    LoaderSelection.SelectProgrammatically(_selectedLoader.Loader);
                }

                RefreshLoaderBadges();
            }
        }

        public bool HasLoaderSelected
        {
            get { return _selectedLoader != null && _selectedLoader.Loader != VersionLoader.Vanilla; }
        }

        public IList<LoaderVersionOption> LoaderVersions
        {
            get { return _loaderVersions; }
        }

        public LoaderVersionOption SelectedLoaderVersion
        {
            get { return _selectedLoaderVersion; }
            set
            {
                if (ReferenceEquals(_selectedLoaderVersion, value))
                {
                    return;
                }

                _selectedLoaderVersion = value;
                RaisePropertyChanged("SelectedLoaderVersion");
            }
        }

        public bool IsLoadingManifest
        {
            get { return _isLoadingManifest; }
            private set
            {
                if (_isLoadingManifest == value)
                {
                    return;
                }

                _isLoadingManifest = value;
                RaisePropertyChanged("IsLoadingManifest");
                RaisePropertyChanged("IsGameEmpty");
                RefreshManifestCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsLoadingLoaderVersions
        {
            get { return _isLoadingLoaderVersions; }
            private set
            {
                if (_isLoadingLoaderVersions == value)
                {
                    return;
                }

                _isLoadingLoaderVersions = value;
                RaisePropertyChanged("IsLoadingLoaderVersions");
            }
        }

        public bool IsInstalling
        {
            get { return _isInstalling; }
            private set
            {
                if (_isInstalling == value)
                {
                    return;
                }

                _isInstalling = value;
                RaisePropertyChanged("IsInstalling");
                RaisePropertyChanged("InstallLabel");
            RaisePropertyChanged("InstallActionLabel");
                CancelInstallCommand.RaiseCanExecuteChanged();
            }
        }

        public string InstallStage
        {
            get { return _installStage; }
            private set
            {
                if (_installStage == value)
                {
                    return;
                }

                _installStage = value;
                RaisePropertyChanged("InstallStage");
            }
        }

        public int InstallPercent
        {
            get { return _installPercent; }
            private set
            {
                if (_installPercent == value)
                {
                    return;
                }

                _installPercent = value;
                RaisePropertyChanged("InstallPercent");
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
            }
        }

        public static List<VersionEntry> ApplyFilter(IList<VersionEntry> source, string typeFilter, string search)
        {
            var result = new List<VersionEntry>();
            if (source == null)
            {
                return result;
            }

            string term = (search ?? string.Empty).Trim();
            for (int i = 0; i < source.Count; i++)
            {
                VersionEntry entry = source[i];
                if (!MatchesTypeFilter(entry, typeFilter))
                {
                    continue;
                }

                if (term.Length > 0 && (entry.Id == null || entry.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0))
                {
                    continue;
                }

                result.Add(entry);
            }

            return result;
        }

        private static bool MatchesTypeFilter(VersionEntry entry, string filter)
        {
            if (filter == FilterOld)
            {
                return entry.Type != null && entry.Type.StartsWith("old_", StringComparison.Ordinal);
            }

            bool aprilFools = IsAprilFools(entry.Id);
            if (filter == FilterFools)
            {
                return aprilFools;
            }

            if (filter == FilterRelease)
            {
                return entry.Type == FilterRelease && !aprilFools;
            }

            if (filter == FilterSnapshot)
            {
                return entry.Type == FilterSnapshot && !aprilFools;
            }

            return true;
        }

        private static bool IsAprilFools(string id)
        {
            if (id == null)
            {
                return false;
            }

            string[] known =
            {
                "15w14a", "1.RV-Pre1", "2.0", "20w14infinite",
                "22w13oneblockatatime", "23w13a_or_b", "24w14potato", "25w14craftmine"
            };
            for (int i = 0; i < known.Length; i++)
            {
                if (string.Equals(id, known[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return id.IndexOf("3D Shareware", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public Task EnsureManifestLoaded()
        {
            return LoadManifestAsync(false);
        }

        public async Task LoadManifestAsync(bool forceRefresh)
        {
            if (_isLoadingManifest)
            {
                return;
            }

            if (!forceRefresh && _manifest != null && DateTime.UtcNow - _manifestFetchedAtUtc < ManifestCacheLifetime)
            {
                return;
            }

            await RunOnUiAsync(() =>
            {
                IsLoadingManifest = true;
                IsManifestFailed = false;
            }).ConfigureAwait(false);
            try
            {
                List<VersionEntry> entries = await _versionList.FetchAsync(forceRefresh, CancellationToken.None).ConfigureAwait(false);
                await RunOnUiAsync(() =>
                {
                    _manifest = entries;
                    _manifestFetchedAtUtc = DateTime.UtcNow;
                    ApplyManifestFilter();
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await RunOnUiAsync(() =>
                {
                    string message = string.Format(L.Versions.ManifestFailed, ex.Message);
                    StatusText = message;
                    IsManifestFailed = true;
                    if (HasGameVersions && ToastRequested != null)
                    {
                        ToastRequested(message);
                    }
                }).ConfigureAwait(false);
            }
            finally
            {
                await RunOnUiAsync(() => IsLoadingManifest = false).ConfigureAwait(false);
            }
        }

        public Action<AvailableVersionRow> OpenInstallPageRequested { get; set; }

        public void OpenInstallDialog(AvailableVersionRow version)
        {
            if (version == null)
            {
                return;
            }

            PrepareInstall(version);
            if (OpenInstallPageRequested != null)
            {
                OpenInstallPageRequested(version);
            }
            else
            {
                IsInstallDialogOpen = true;
            }
        }

        public void PrepareInstall(AvailableVersionRow version)
        {
            if (version == null)
            {
                return;
            }

            _installDialogVersionNameCustomized = false;
            _isInstallConfiguring = true;
            SelectedAvailableVersion = version;
            SelectedLoader = _loaderChoices[0];
            WithFabricApi = true;
            WithOptiFine = false;
            SetAutomaticInstallDialogVersionName();
            IsInstallDialogOpen = false;
            _loaderCardsLoaded = true;
            Task load = ReloadInstallLoaderChoices(version);
            _loaderSelectionTask = LoaderSelection.LoadAsync(version.Id, VersionLoader.Vanilla, null, false, null, version.Entry);
        }

        public Task StartInstallAsync()
        {
            return StartInstallFromDialogAsync();
        }

        private void OnLoaderSelectionChanged()
        {
            LoaderCardViewModel card = LoaderSelection.SelectedCard;
            if (card == null)
            {
                return;
            }

            _syncingLoaderSelection = true;
            try
            {
                LoaderOption choice = FindLoaderChoice(card.Loader);
                if (!ReferenceEquals(choice, _selectedLoader))
                {
                    SelectedLoader = choice;
                }

                for (int i = 0; i < LoaderSelection.Cards.Count; i++)
                {
                    if (LoaderSelection.Cards[i].Loader == VersionLoader.Fabric)
                    {
                        WithFabricApi = LoaderSelection.Cards[i].WithFabricApi;
                        break;
                    }
                }

                WithOptiFine = card.WithOptiFine;
            }
            finally
            {
                _syncingLoaderSelection = false;
            }

            if ((_isInstallDialogOpen || _isInstallConfiguring) && !_installDialogVersionNameCustomized && _selectedAvailableVersion != null)
            {
                SetAutomaticInstallDialogVersionName();
            }
        }

        private string BuildInstallDialogName()
        {
            if (_loaderCardsLoaded && LoaderSelection != null && LoaderSelection.SelectedCard != null)
            {
                return LoaderSelection.BuildInstanceName();
            }

            string version = _selectedAvailableVersion == null ? string.Empty : _selectedAvailableVersion.Id;
            if (_selectedLoader == null || _selectedLoader.Loader == VersionLoader.Vanilla)
            {
                return _withOptiFine ? version + " " + L.Versions.LoaderOptiFine : version;
            }

            return _withOptiFine && _selectedLoader.Loader == VersionLoader.Forge
                ? version + " " + _selectedLoader.Label + " " + L.Versions.LoaderOptiFine
                : version + " " + _selectedLoader.Label;
        }

        public void CloseInstallDialog()
        {
            _isInstallConfiguring = false;
            IsInstallDialogOpen = false;
        }

        private async Task StartInstallFromDialogAsync()
        {
            if (LoaderSelection != null && LoaderSelection.IsLoading && _loaderSelectionTask != null)
            {
                try
                {
                    await _loaderSelectionTask.ConfigureAwait(false);
                }
                catch (Exception)
                {
                }
            }

            string name = string.IsNullOrEmpty(_installDialogVersionName)
                ? (_selectedAvailableVersion == null ? string.Empty : _selectedAvailableVersion.Id)
                : _installDialogVersionName;
            bool allowExisting = !_installDialogVersionNameCustomized;
            _isInstallConfiguring = false;
            IsInstallDialogOpen = false;
            if (ToastRequested != null)
            {
                ToastRequested(string.Format(L.Versions.InstallStarted, name));
            }

            if (OpenTaskDrawerRequested != null)
            {
                OpenTaskDrawerRequested();
            }

            await InstallAsync(name, allowExisting).ConfigureAwait(false);
        }

        public Task InstallAsync()
        {
            return InstallAsync(BuildInstallDialogName(), true);
        }

        private async Task InstallAsync(string customVersionId, bool allowExisting)
        {
            if (_selectedAvailableVersion == null || _selectedLoader == null)
            {
                await ShowError(L.Versions.SelectVersionFirst).ConfigureAwait(false);
                return;
            }

            bool useCards = _loaderCardsLoaded && LoaderSelection != null && LoaderSelection.SelectedCard != null;
            VersionLoader loader = useCards ? LoaderSelection.SelectedMainLoader : EffectiveLoader();
            LoaderInstallOptions options = useCards ? LoaderSelection.BuildOptions() : null;
            string mcVersion = _selectedAvailableVersion.Id;
            string targetKey = InstallService.SanitizeCustomVersionId(customVersionId) ?? mcVersion;
            if (!TryBeginInstall(targetKey))
            {
                await ShowError(L.Tasks.DuplicateTarget).ConfigureAwait(false);
                return;
            }

            if (_tasks != null)
            {
                StartInstallTask(targetKey, customVersionId, allowExisting);
                return;
            }

            InstallStage = L.Game.StageManifest;
            InstallPercent = 0;
            _installCts = new CancellationTokenSource();
            var progress = new Progress<InstallProgressInfo>(OnInstallProgress);
            try
            {
                string loaderVersion = useCards
                    ? LoaderSelection.SelectedLoaderVersionValue
                    : (_selectedLoaderVersion == null ? null : _selectedLoaderVersion.Value);
                string installedId = useCards
                    ? await _installService.InstallWithOptionsAsync(loader, mcVersion, loaderVersion, customVersionId, progress, _installCts.Token, allowExisting: allowExisting, options: options).ConfigureAwait(false)
                    : await _installService.InstallAsync(loader, mcVersion, loaderVersion, customVersionId, progress, _installCts.Token, allowExisting: allowExisting, withOptiFine: EffectiveWithOptiFine()).ConfigureAwait(false);
                await RunOnUiAsync(() =>
                {
                    StatusText = string.Format(L.Versions.InstallDone, installedId);
                    RefreshInstalled();
                }).ConfigureAwait(false);
                await InstallFabricApiIfRequested(loader, mcVersion, installedId, _installCts.Token, progress).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_installCts.IsCancellationRequested)
            {
                await RunOnUiAsync(() => StatusText = L.Versions.InstallCancelled).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
            finally
            {
                await RunOnUiAsync(() =>
                {
                    _installCts = null;
                    EndInstall(targetKey);
                }).ConfigureAwait(false);
            }
        }

        private VersionLoader EffectiveLoader()
        {
            return _selectedLoader.Loader == VersionLoader.Vanilla && _withOptiFine
                ? VersionLoader.OptiFine
                : _selectedLoader.Loader;
        }

        private bool EffectiveWithOptiFine()
        {
            return _selectedLoader != null && _selectedLoader.Loader == VersionLoader.Forge && _withOptiFine;
        }

        private async Task InstallFabricApiIfRequested(VersionLoader loader, string mcVersion, string installedId, CancellationToken cancellationToken, IProgress<InstallProgressInfo> progress)
        {
            if (loader != VersionLoader.Fabric || !_withFabricApi)
            {
                return;
            }

            try
            {
                if (progress != null)
                {
                    progress.Report(new InstallProgressInfo { Stage = L.Loaders.StageFabricApi, Ratio = 1 });
                }

                await _installService.InstallFabricApiAsync(mcVersion, installedId, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 游戏本体已装好，Fabric API 失败不拖垮整个安装
                await ShowError(string.Format(L.Loaders.FabricApiFailed, ex.Message)).ConfigureAwait(false);
            }
        }

        private void StartInstallTask(string targetKey, string customVersionId, bool allowExisting)
        {
            AvailableVersionRow version = _selectedAvailableVersion;
            bool useCards = _loaderCardsLoaded && LoaderSelection != null && LoaderSelection.SelectedCard != null;
            VersionLoader loader = useCards ? LoaderSelection.SelectedMainLoader : EffectiveLoader();
            bool withFabricApi = _withFabricApi;
            LoaderInstallOptions options = useCards ? LoaderSelection.BuildOptions() : null;
            string loaderVersion = useCards
                ? LoaderSelection.SelectedLoaderVersionValue
                : (_selectedLoaderVersion == null ? null : _selectedLoaderVersion.Value);
            InstallStage = L.Game.StageManifest;
            TaskWorkContext taskContext = null;
            IProgress<InstallProgressInfo> progress = new InlineProgress<InstallProgressInfo>(p =>
            {
                if (taskContext != null)
                {
                    string taskId = taskContext.TaskId;
                    taskContext.ReportProgress(
                        p.Ratio * 100,
                        p.SpeedBytesPerSecond,
                        p.Stage,
                        p.ReceivedBytes,
                        p.TotalBytes,
                        p.SourceName);
                    RunOnUi(() => OnInstallTaskProgress(taskId, p));
                }
            });
            string displayName = string.IsNullOrWhiteSpace(customVersionId) ? version.Id : customVersionId;
            string title = string.Format(L.Tasks.InstallGameFormat, displayName);
            int targetOwned = 1;
            try
            {
                string taskId = _tasks.Start(title, async context =>
                {
                    taskContext = context;
                    if (Interlocked.CompareExchange(ref targetOwned, 1, 0) == 0 && !TryBeginInstall(targetKey))
                    {
                        Interlocked.Exchange(ref targetOwned, 0);
                        throw new InvalidOperationException(L.Tasks.DuplicateTarget);
                    }

                    try
                    {
                        string installedId = options != null
                            ? await _installService.InstallWithOptionsAsync(loader, version.Id, loaderVersion, customVersionId, progress, context.CancellationToken, context.Checkpoint, allowExisting, options).ConfigureAwait(false)
                            : await _installService.InstallAsync(loader, version.Id, loaderVersion, customVersionId, progress, context.CancellationToken, context.Checkpoint, allowExisting, false).ConfigureAwait(false);
                        RunOnUi(() =>
                        {
                            OnInstallTaskProgress(context.TaskId, new InstallProgressInfo { Stage = InstallStage, Ratio = 1 });
                            StatusText = string.Format(L.Versions.InstallDone, installedId);
                            RefreshInstalled();
                        });
                        if (loader == VersionLoader.Fabric && withFabricApi)
                        {
                            try
                            {
                                ((IProgress<InstallProgressInfo>)progress).Report(new InstallProgressInfo { Stage = L.Loaders.StageFabricApi, Ratio = 1 });
                                await _installService.InstallFabricApiAsync(version.Id, installedId, context.CancellationToken).ConfigureAwait(false);
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch (Exception ex)
                            {
                                // 游戏本体已装好，Fabric API 失败不拖垮整个安装
                                RunOnUi(() =>
                                {
                                    var ignored = ShowError(string.Format(L.Loaders.FabricApiFailed, ex.Message));
                                });
                            }
                        }
                    }
                    catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                    {
                        RunOnUi(() => StatusText = L.Versions.InstallCancelled);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        RunOnUi(() =>
                        {
                            var ignored = ShowError(ex.Message);
                        });
                        throw;
                    }
                }, L.Game.StageManifest, true);
                TrackInstallTask(taskId, targetKey, () =>
                {
                    if (Interlocked.Exchange(ref targetOwned, 0) == 1)
                    {
                        EndInstall(targetKey);
                    }
                });
            }
            catch
            {
                EndInstall(targetKey);
                throw;
            }
        }

        private bool TryBeginInstall(string targetKey)
        {
            bool first;
            lock (_installGate)
            {
                if (!_installTargets.Add(targetKey))
                {
                    return false;
                }

                first = _installTargets.Count == 1;
                if (first)
                {
                    _installTaskProgress.Clear();
                }
            }

            if (first)
            {
                InstallPercent = 0;
            }

            IsInstalling = true;
            return true;
        }

        private void OnInstallTaskProgress(string taskId, InstallProgressInfo progress)
        {
            if (progress == null)
            {
                return;
            }

            InstallStage = progress.Stage ?? string.Empty;
            double clamped = progress.Ratio < 0 ? 0 : (progress.Ratio > 1 ? 1 : progress.Ratio);
            int percent = (int)Math.Round(clamped * 100);
            int aggregate;
            lock (_installGate)
            {
                _installTaskProgress[taskId] = percent;
                int total = 0;
                foreach (int value in _installTaskProgress.Values)
                {
                    total += value;
                }

                aggregate = total / _installTaskProgress.Count;
            }

            InstallPercent = aggregate;
        }

        private void EndInstall(string targetKey)
        {
            bool removed;
            bool active;
            lock (_installGate)
            {
                removed = _installTargets.Remove(targetKey);
                active = _installTargets.Count > 0;
            }

            if (removed)
            {
                IsInstalling = active;
            }
        }

        private void TrackInstallTask(string taskId, string targetKey, Action release)
        {
            EventHandler handler = null;
            handler = (sender, args) => RunOnUi(() =>
            {
                TaskSnapshot snapshot = null;
                foreach (TaskSnapshot task in _tasks.GetTasks())
                {
                    if (task.Id == taskId)
                    {
                        snapshot = task;
                        break;
                    }
                }

                lock (_installGate)
                {
                    if (snapshot != null && snapshot.IsActive)
                    {
                        _installTaskIds.Add(taskId);
                        return;
                    }

                    _installTaskIds.Remove(taskId);
                }

                release();
                if (snapshot == null || snapshot.State == TaskState.Completed)
                {
                    _tasks.Changed -= handler;
                }
            });
            _tasks.Changed += handler;
            handler(this, EventArgs.Empty);
        }

        public async Task DeleteVersionAsync()
        {
            InstalledVersionRow row = _selectedVersion;
            if (row == null)
            {
                return;
            }

            InstallService installService = _installService as InstallService;
            if (installService != null && installService.IsVersionOrAncestorRunning(row.Id))
            {
                await ShowError(L.Launch.InstanceRunning).ConfigureAwait(false);
                return;
            }

            bool confirmed = await _dialogs.ShowConfirmAsync(L.Versions.DeleteTitle, string.Format(L.Versions.DeleteConfirm, row.Id)).ConfigureAwait(false);
            if (!confirmed)
            {
                return;
            }

            try
            {
                await _installService.DeleteVersionAsync(row.Id).ConfigureAwait(false);
                await RunOnUiAsync(() =>
                {
                    StatusText = string.Format(L.Versions.Deleted, row.Id);
                    RefreshInstalled();
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        private void OnContentPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "Results")
            {
                RaisePropertyChanged("ResourceCountText");
            }
            else if (args.PropertyName == "SelectedSection")
            {
                RaisePropertyChanged("DownloadTitle");
                RaisePropertyChanged("DownloadSubtitle");
                RaisePropertyChanged("ResourceCountText");
            }
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("DownloadTitle");
            RaisePropertyChanged("DownloadSubtitle");
            RaisePropertyChanged("DownloadPageTitle");
            RaisePropertyChanged("DownloadGroupGame");
            RaisePropertyChanged("DownloadGroupResources");
            RaisePropertyChanged("DownloadMinecraftLabel");
            RaisePropertyChanged("DownloadSearchHint");
            RaisePropertyChanged("NoSearchResultsText");
            RaisePropertyChanged("NoSearchResultsHint");
            RaisePropertyChanged("GameCountText");
            RaisePropertyChanged("ResourceCountText");
            RaisePropertyChanged("HasGameVersions");
            RaisePropertyChanged("IsGameEmpty");
            RaisePropertyChanged("InstalledSectionLabel");
            RaisePropertyChanged("AvailableSectionLabel");
            RaisePropertyChanged("OpenFolderLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("SearchLabel");
            RaisePropertyChanged("RefreshManifestLabel");
            RaisePropertyChanged("ManifestLoadingLabel");
            RaisePropertyChanged("LoaderLabelText");
            RaisePropertyChanged("LoaderVersionLabel");
            RaisePropertyChanged("InstallLabel");
            RaisePropertyChanged("InstallActionLabel");
            RaisePropertyChanged("CancelLabel");
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("InstallStage");
            RaisePropertyChanged("PageText");
            RaisePropertyChanged("PagerPrevLabel");
            RaisePropertyChanged("PagerNextLabel");
        }

        internal static string LoaderLabelOf(VersionLoader loader)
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
                    return L.Versions.LoaderNone;
            }
        }

        internal static string TypeLabelOf(string type)
        {
            if (type == FilterRelease)
            {
                return L.Versions.TypeRelease;
            }

            if (type == FilterSnapshot)
            {
                return L.Versions.TypeSnapshot;
            }

            return L.Versions.TypeLegacy;
        }

        private void ApplyManifestFilter()
        {
            List<VersionEntry> filtered = ApplyFilter(_manifest, _filter, _searchText);
            string previousId = _selectedAvailableVersion == null ? null : _selectedAvailableVersion.Id;
            _availableVersions = filtered;
            var rows = new List<AvailableVersionRow>(filtered.Count);
            for (int i = 0; i < filtered.Count; i++)
            {
                rows.Add(new AvailableVersionRow(filtered[i], LoaderIcons.KeyFor(VersionLoader.Vanilla), GameVersionIcons.AssetForEntry(filtered[i])));
            }

            _availableRows = rows;
            _pageIndex = 0;
            UpdateAvailablePage(previousId);
            RaisePropertyChanged("GameCountText");
            RaisePropertyChanged("HasGameVersions");
            RaisePropertyChanged("IsGameEmpty");
            RaisePropertyChanged("ShowManifestFailure");
            Task load = ReloadLoaderVersions();
        }

        private void RefreshLoaderBadges()
        {
            for (int i = 0; i < _availableRows.Count; i++)
            {
                _availableRows[i].IconKey = LoaderIcons.KeyFor(VersionLoader.Vanilla);
                _availableRows[i].IconAsset = GameVersionIcons.AssetForEntry(_availableRows[i].Entry);
            }

            Task load = ReloadLoaderVersions();
        }

        private void SetAvailablePage(int index)
        {
            string previousId = _selectedAvailableVersion == null ? null : _selectedAvailableVersion.Id;
            _pageIndex = index;
            UpdateAvailablePage(previousId);
        }

        // 只保留当前页内的选中项；翻页或筛选后不在页内的选中项清空
        private void UpdateAvailablePage(string preferredId)
        {
            int pageCount = PageCount;
            if (_pageIndex >= pageCount)
            {
                _pageIndex = pageCount > 0 ? pageCount - 1 : 0;
            }

            int start = _pageIndex * AvailablePageSize;
            int count = Math.Min(AvailablePageSize, _availableRows.Count - start);
            if (count < 0)
            {
                count = 0;
            }

            var page = new List<AvailableVersionRow>(count);
            for (int i = 0; i < count; i++)
            {
                page.Add(_availableRows[start + i]);
            }

            _pagedRows = page;
            RaisePropertyChanged("AvailableVersions");

            _selectedAvailableVersion = null;
            for (int i = 0; i < page.Count; i++)
            {
                if (string.Equals(page[i].Id, preferredId, StringComparison.Ordinal))
                {
                    _selectedAvailableVersion = page[i];
                    break;
                }
            }

            RaisePropertyChanged("SelectedAvailableVersion");
            RaisePropertyChanged("PageIndex");
            RaisePropertyChanged("PageCount");
            RaisePropertyChanged("HasPrevPage");
            RaisePropertyChanged("HasNextPage");
            RaisePropertyChanged("PageText");
            InstallCommand.RaiseCanExecuteChanged();
            StartInstallCommand.RaiseCanExecuteChanged();
            NextPageCommand.RaiseCanExecuteChanged();
            PrevPageCommand.RaiseCanExecuteChanged();
        }

        private async Task ReloadInstallLoaderChoices(AvailableVersionRow version)
        {
            int seq = ++_installLoaderChoicesSeq;
            _installLoaderVersions.Clear();
            SetInstallLoaderChoices(_loaderChoices);
            if (version == null)
            {
                return;
            }

            var queries = new List<Task<Tuple<VersionLoader, List<string>>>>();
            for (int i = 1; i < _loaderChoices.Count; i++)
            {
                queries.Add(QueryInstallLoaderVersionsAsync(_loaderChoices[i].Loader, version.Id));
            }

            await Task.WhenAll(queries).ConfigureAwait(false);
            await RunOnUiAsync(() =>
            {
                if (seq != _installLoaderChoicesSeq)
                {
                    return;
                }

                var choices = new List<LoaderOption> { _loaderChoices[0] };
                foreach (Task<Tuple<VersionLoader, List<string>>> query in queries)
                {
                    VersionLoader loader = query.Result.Item1;
                    List<string> versions = query.Result.Item2;
                    if (versions == null)
                    {
                        choices.Add(FindLoaderChoice(loader));
                        continue;
                    }

                    _installLoaderVersions[loader] = versions;
                    if (versions.Count > 0)
                    {
                        choices.Add(FindLoaderChoice(loader));
                    }
                }

                SetInstallLoaderChoices(choices);
                List<string> selectedVersions;
                if (_selectedLoader != null && _installLoaderVersions.TryGetValue(_selectedLoader.Loader, out selectedVersions))
                {
                    SetLoaderVersions(BuildLoaderVersionOptions(_selectedLoader.Loader, selectedVersions));
                }
            }).ConfigureAwait(false);
        }

        private async Task<Tuple<VersionLoader, List<string>>> QueryInstallLoaderVersionsAsync(VersionLoader loader, string mcVersion)
        {
            try
            {
                List<string> versions = await _installService.ListLoaderVersionsAsync(loader, mcVersion, CancellationToken.None).ConfigureAwait(false);
                return Tuple.Create(loader, versions);
            }
            catch (Exception ex) when (IsLoaderUnavailable(loader, ex))
            {
                return Tuple.Create(loader, new List<string>());
            }
            catch (Exception)
            {
                return Tuple.Create(loader, (List<string>)null);
            }
        }

        private static bool IsLoaderUnavailable(VersionLoader loader, Exception ex)
        {
            if (loader == VersionLoader.OptiFine)
            {
                return ex is InvalidOperationException;
            }

            return loader == VersionLoader.Quilt && ex is IOException && ex.InnerException is FormatException;
        }

        private LoaderOption FindLoaderChoice(VersionLoader loader)
        {
            for (int i = 0; i < _loaderChoices.Count; i++)
            {
                if (_loaderChoices[i].Loader == loader)
                {
                    return _loaderChoices[i];
                }
            }

            return null;
        }

        private async Task ReloadLoaderVersions()
        {
            int seq = ++_loaderVersionsSeq;
            LoaderOption loader = _selectedLoader;
            AvailableVersionRow version = _selectedAvailableVersion;
            if (loader == null || loader.Loader == VersionLoader.Vanilla || version == null)
            {
                SetLoaderVersions(new List<LoaderVersionOption>());
                return;
            }

            List<string> cached;
            if (_isInstallDialogOpen && _installLoaderVersions.TryGetValue(loader.Loader, out cached))
            {
                IsLoadingLoaderVersions = false;
                SetLoaderVersions(BuildLoaderVersionOptions(loader.Loader, cached));
                return;
            }

            await RunOnUiAsync(() => IsLoadingLoaderVersions = true).ConfigureAwait(false);
            try
            {
                List<string> versions = await _installService.ListLoaderVersionsAsync(loader.Loader, version.Id, CancellationToken.None).ConfigureAwait(false);
                await RunOnUiAsync(() =>
                {
                    if (seq != _loaderVersionsSeq)
                    {
                        return;
                    }

                    SetLoaderVersions(BuildLoaderVersionOptions(loader.Loader, versions));
                }).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsLoaderUnavailable(loader.Loader, ex))
            {
                await RunOnUiAsync(() =>
                {
                    if (seq == _loaderVersionsSeq)
                    {
                        SetLoaderVersions(new List<LoaderVersionOption>());
                    }
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await RunOnUiAsync(() =>
                {
                    if (seq != _loaderVersionsSeq)
                    {
                        return;
                    }

                    SetLoaderVersions(new List<LoaderVersionOption>());
                    StatusText = string.Format(L.Versions.LoaderVersionsFailed, ex.Message);
                }).ConfigureAwait(false);
            }
            finally
            {
                await RunOnUiAsync(() =>
                {
                    if (seq == _loaderVersionsSeq)
                    {
                        IsLoadingLoaderVersions = false;
                    }
                }).ConfigureAwait(false);
            }
        }

        private static List<LoaderVersionOption> BuildLoaderVersionOptions(VersionLoader loader, List<string> versions)
        {
            var options = new List<LoaderVersionOption>(versions.Count + 1);
            if (versions.Count == 0)
            {
                return options;
            }

            string latest = loader == VersionLoader.Forge || loader == VersionLoader.NeoForge
                ? versions[versions.Count - 1]
                : versions[0];
            options.Add(new LoaderVersionOption(null, () => string.Format(L.Versions.LoaderLatest, latest)));
            for (int i = 0; i < versions.Count; i++)
            {
                string value = versions[i];
                options.Add(new LoaderVersionOption(value, () => value));
            }

            return options;
        }

        private void SetLoaderVersions(List<LoaderVersionOption> options)
        {
            _loaderVersions = options;
            RaisePropertyChanged("LoaderVersions");
            _selectedLoaderVersion = options.Count > 0 ? options[0] : null;
            RaisePropertyChanged("SelectedLoaderVersion");
        }

        private void OnInstallProgress(InstallProgressInfo progress)
        {
            if (progress == null)
            {
                return;
            }

            InstallStage = progress.Stage ?? string.Empty;
            double clamped = progress.Ratio < 0 ? 0 : (progress.Ratio > 1 ? 1 : progress.Ratio);
            InstallPercent = (int)Math.Round(clamped * 100);
        }

        private void CancelInstall()
        {
            if (_tasks != null)
            {
                var taskIds = new List<string>();
                lock (_installGate)
                {
                    taskIds.AddRange(_installTaskIds);
                }

                foreach (string taskId in taskIds)
                {
                    _tasks.Cancel(taskId);
                }

                if (taskIds.Count > 0)
                {
                    return;
                }
            }

            CancellationTokenSource cts = _installCts;
            if (cts != null)
            {
                cts.Cancel();
            }
        }

        private void RefreshInstalled()
        {
            List<InstalledVersion> versions = _repo.ListInstalled();
            var iconStore = new InstanceIconStore(_repo);
            var rows = new List<InstalledVersionRow>(versions.Count);
            for (int i = 0; i < versions.Count; i++)
            {
                rows.Add(new InstalledVersionRow(versions[i], iconStore.ReadIcon(versions[i].Id)));
            }

            string selectedId = _selectedVersion == null ? null : _selectedVersion.Id;
            _installed = rows;
            RaisePropertyChanged("Installed");
            _selectedVersion = null;
            for (int i = 0; i < rows.Count; i++)
            {
                if (string.Equals(rows[i].Id, selectedId, StringComparison.Ordinal))
                {
                    _selectedVersion = rows[i];
                    break;
                }
            }

            if (_selectedVersion == null && rows.Count > 0)
            {
                _selectedVersion = rows[0];
            }

            RaisePropertyChanged("SelectedVersion");
            DeleteVersionCommand.RaiseCanExecuteChanged();
        }

        private Task ShowError(string message)
        {
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message);
        }

        public sealed class InstalledVersionRow
        {
            internal InstalledVersionRow(InstalledVersion version, byte[] icon)
            {
                Version = version;
                Icon = icon;
            }

            public InstalledVersion Version { get; private set; }

            public string Id
            {
                get { return Version.Id; }
            }

            public string TypeLabel
            {
                get { return TypeLabelOf(Version.Type); }
            }

            public string LoaderLabel
            {
                get { return LoaderLabelOf(Version.Loader); }
            }

            public string IconKey
            {
                get { return LoaderIcons.KeyFor(Version.Loader); }
            }

            public string IconAsset
            {
                get { return LoaderIcons.AssetFor(Version.Loader); }
            }

            public byte[] Icon { get; private set; }

            public bool HasIcon
            {
                get { return Icon != null && Icon.Length > 0; }
            }

            public bool HasDefaultIcon
            {
                get { return !HasIcon && !string.IsNullOrEmpty(IconAsset); }
            }

            public bool HasVectorIcon
            {
                get { return !HasIcon && string.IsNullOrEmpty(IconAsset); }
            }

            public bool IsComplete
            {
                get { return Version.IsComplete; }
            }

            public string StateLabel
            {
                get { return Version.IsComplete ? L.Versions.StateComplete : L.Versions.StateIncomplete; }
            }
        }

        public sealed class AvailableVersionRow : INotifyPropertyChanged
        {
            private string _iconKey;
            private string _iconAsset;

            public AvailableVersionRow(VersionEntry entry, string iconKey)
                : this(entry, iconKey, null)
            {
            }

            public AvailableVersionRow(VersionEntry entry, string iconKey, string iconAsset)
            {
                Entry = entry;
                _iconKey = iconKey ?? string.Empty;
                _iconAsset = string.IsNullOrEmpty(iconAsset) ? GameVersionIcons.AssetForEntry(entry) : iconAsset;
            }

            public event PropertyChangedEventHandler PropertyChanged;

            public VersionEntry Entry { get; private set; }

            public string IconKey
            {
                get { return _iconKey; }
                internal set
                {
                    if (string.Equals(_iconKey, value, StringComparison.Ordinal))
                    {
                        return;
                    }

                    _iconKey = value ?? string.Empty;
                    PropertyChangedEventHandler handler = PropertyChanged;
                    if (handler != null)
                    {
                        handler(this, new PropertyChangedEventArgs("IconKey"));
                    }
                }
            }

            public string IconAsset
            {
                get { return _iconAsset; }
                internal set
                {
                    string asset = value ?? string.Empty;
                    if (string.Equals(_iconAsset, asset, StringComparison.Ordinal))
                    {
                        return;
                    }

                    _iconAsset = asset;
                    PropertyChangedEventHandler handler = PropertyChanged;
                    if (handler != null)
                    {
                        handler(this, new PropertyChangedEventArgs("IconAsset"));
                        handler(this, new PropertyChangedEventArgs("HasDefaultIcon"));
                        handler(this, new PropertyChangedEventArgs("HasVectorIcon"));
                    }
                }
            }

            public byte[] Icon
            {
                get { return null; }
            }

            public bool HasIcon
            {
                get { return false; }
            }

            public bool HasDefaultIcon
            {
                get { return !string.IsNullOrEmpty(IconAsset); }
            }

            public bool HasVectorIcon
            {
                get { return string.IsNullOrEmpty(IconAsset); }
            }

            public string Id
            {
                get { return Entry.Id; }
            }

            public string Type
            {
                get { return Entry.Type; }
            }

            public DateTime ReleaseTime
            {
                get { return Entry.ReleaseTime; }
            }
        }

        public sealed class FilterOption : ViewModelBase
        {
            private readonly Func<string> _label;
            private bool _isSelected;

            internal FilterOption(string value, Func<string> label)
            {
                Value = value;
                _label = label;
            }

            public string Value { get; private set; }

            public string Label
            {
                get { return _label(); }
            }

            public bool IsSelected
            {
                get { return _isSelected; }
                set
                {
                    if (_isSelected == value)
                    {
                        return;
                    }

                    _isSelected = value;
                    RaisePropertyChanged("IsSelected");
                }
            }
        }

        public sealed class LoaderOption : INotifyPropertyChanged
        {
            private readonly Func<string> _label;
            private bool _isSelected;

            internal LoaderOption(VersionLoader loader, Func<string> label)
            {
                Loader = loader;
                _label = label;
            }

            public event PropertyChangedEventHandler PropertyChanged;

            public VersionLoader Loader { get; private set; }

            public string Label
            {
                get { return _label(); }
            }

            public bool IsSelected
            {
                get { return _isSelected; }
                set
                {
                    if (_isSelected == value)
                    {
                        return;
                    }

                    _isSelected = value;
                    PropertyChangedEventHandler handler = PropertyChanged;
                    if (handler != null)
                    {
                        handler(this, new PropertyChangedEventArgs("IsSelected"));
                    }
                }
            }
        }

        public sealed class LoaderVersionOption
        {
            private readonly Func<string> _label;

            internal LoaderVersionOption(string value, Func<string> label)
            {
                Value = value;
                _label = label;
            }

            // null 表示最新
            public string Value { get; private set; }

            public string Label
            {
                get { return _label(); }
            }
        }

        private sealed class InlineProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public InlineProgress(Action<T> handler)
            {
                _handler = handler;
            }

            public void Report(T value)
            {
                _handler(value);
            }
        }
    }
}
