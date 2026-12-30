using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels.Ui;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Content
{
    public sealed partial class ContentViewModel : LocalizedViewModelBase, ISectionAwareViewModel, IPageLifecycle
    {
        private readonly List<IContentProvider> _providers;
        private readonly IContentQueryTranslator _translator;
        private readonly ITaskService _tasks;
        private readonly IContentTargetService _targetService;
        private readonly IContentInstaller _installer;
        private readonly IContentLocalService _localService;
        private readonly IModpackService _modpacks;
        private readonly IMcmodIntroService _mcmod;
        private readonly IFilePickerService _filePicker;
        private readonly IDialogService _dialogs;
        private readonly IShellService _shell;
        private readonly ContentIconService _iconService;
        private readonly IImageDecoder _imageDecoder;

        private const int SearchPageSize = 50;

        private readonly List<ContentFilterOption> _sections;
        private IList<ContentFilterOption> _resourceSections;
        private readonly List<ContentFilterOption> _sources;
        private readonly List<ContentFilterOption> _sorts;
        private readonly List<ContentLoaderOption> _loaders;
        private List<ContentFilterOption> _gameVersions;
        private readonly Func<CancellationToken, Task<List<VersionEntry>>> _gameVersionProvider;
        private int _gameVersionsRefreshRunning;
        private readonly Func<string, CancellationToken, Task<string>> _chineseNameProvider;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _chineseNameCache = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _chineseNameThrottle = new SemaphoreSlim(2, 2);
        private ContentFilterOption _selectedSource;
        private ContentFilterOption _selectedGameVersion;
        private ContentLoaderOption _selectedLoader;
        private ContentFilterOption _selectedSort;
        private string _selectedSection = ContentSection.Mod;
        private string _searchText = string.Empty;
        private IList<SearchResultRow> _results = new List<SearchResultRow>();
        private SearchResultRow _selectedResult;
        private ProjectDetails _details;
        private byte[] _detailsIcon;
        private IList<ProjectFileEntry> _files = new List<ProjectFileEntry>();
        private ProjectFileEntry _selectedFile;
        private IList<ContentTarget> _targets = new List<ContentTarget>();
        private ContentTarget _selectedTarget;
        private IList<ContentWorld> _worlds = new List<ContentWorld>();
        private ContentWorld _selectedWorld;
        private IList<LocalModItem> _localItems = new List<LocalModItem>();
        private McmodIntroText _mcmodIntro;
        private bool _isSearching;
        private bool _isLoadingDetails;
        private bool _isInstalling;
        private readonly object _installGate = new object();
        private readonly HashSet<string> _installTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _isDetailsOpen;
        private bool _isDetailsBodyExpanded;
        private bool _detailsLoadFailed;
        private string _detailErrorText = string.Empty;
        private IList<VersionGroup> _detailGroups = new List<VersionGroup>();
        private IList<DetailFileGroup> _detailFileGroups = new List<DetailFileGroup>();
        private bool _isLocalDialogOpen;
        private int _installPercent;
        private int _searchSequence;
        private int _searchOffset;
        private bool _isLoadingMore;
        private bool _canLoadMore;
        private readonly Dictionary<ContentSource, int> _providerNextOffsets = new Dictionary<ContentSource, int>();
        private readonly Dictionary<ContentSource, bool> _providerHasMore = new Dictionary<ContentSource, bool>();
        private readonly Dictionary<string, SearchCacheEntry> _searchCache = new Dictionary<string, SearchCacheEntry>(StringComparer.Ordinal);
        private readonly List<string> _searchCacheOrder = new List<string>();
        private readonly HashSet<SearchResultRow> _iconInFlight = new HashSet<SearchResultRow>();
        private readonly object _iconSync = new object();
        private readonly SemaphoreSlim _rowIconWorkSlots = new SemaphoreSlim(4, 4);
        private string _lastAutoSection;
        private List<ContentFilterOption> _worldSources = new List<ContentFilterOption>();
        private string _sourceErrorText = string.Empty;
        private int _detailsSequence;
        private int _introSequence;
        private CancellationTokenSource _searchCts;
        private CancellationTokenSource _searchIconCts;
        private CancellationTokenSource _detailsCts;
        private CancellationTokenSource _detailsIconCts;
        private CancellationTokenSource _introCts;
        private CancellationTokenSource _installCts;
        private StatusKind _statusKind;
        private object _statusArgument;
        private bool _ready;
        private List<ContentFilterOption> _categories = new List<ContentFilterOption>();
        private ContentFilterOption _selectedCategory;
        private IList<ContentCategoryBadge> _detailCategoryBadges = new List<ContentCategoryBadge>();

        public ContentViewModel(
            IUiDispatcher dispatcher,
            IEnumerable<IContentProvider> providers,
            IContentTargetService targets,
            IContentInstaller installer,
            IContentLocalService localService,
            IModpackService modpacks,
            IMcmodIntroService mcmod,
            IFilePickerService filePicker,
            IDialogService dialogs,
            IShellService shell = null,
            IContentQueryTranslator translator = null,
            ITaskService tasks = null,
            ContentIconService iconService = null,
            IImageDecoder imageDecoder = null,
            Func<CancellationToken, Task<List<VersionEntry>>> gameVersionProvider = null,
            Func<string, CancellationToken, Task<string>> chineseNameProvider = null,
            Func<string, ModpackInfo> localPackInfoReader = null)
            : base(dispatcher)
        {
            _gameVersionProvider = gameVersionProvider;
            _chineseNameProvider = chineseNameProvider;
            _localPackInfoReader = localPackInfoReader;
            _installModpackName = string.Empty;
            _importInstanceName = string.Empty;
            if (providers == null)
            {
                throw new ArgumentNullException("providers");
            }

            if (targets == null)
            {
                throw new ArgumentNullException("targets");
            }

            if (installer == null)
            {
                throw new ArgumentNullException("installer");
            }

            if (localService == null)
            {
                throw new ArgumentNullException("localService");
            }

            if (modpacks == null)
            {
                throw new ArgumentNullException("modpacks");
            }

            if (mcmod == null)
            {
                throw new ArgumentNullException("mcmod");
            }

            if (filePicker == null)
            {
                throw new ArgumentNullException("filePicker");
            }

            if (dialogs == null)
            {
                throw new ArgumentNullException("dialogs");
            }

            _providers = new List<IContentProvider>(providers);
            _targetService = targets;
            _installer = installer;
            _localService = localService;
            _modpacks = modpacks;
            _mcmod = mcmod;
            _filePicker = filePicker;
            _dialogs = dialogs;
            _shell = shell;
            _translator = translator ?? new ZhContentQueryTranslator();
            _tasks = tasks;
            _iconService = iconService;
            _imageDecoder = imageDecoder;

            _sections = new List<ContentFilterOption>
            {
                new ContentFilterOption(ContentSection.Game, () => L.ContentUi.SectionGame),
                new ContentFilterOption(ContentSection.Mod, () => L.ContentUi.SectionMod),
                new ContentFilterOption(ContentSection.Modpack, () => L.ContentUi.SectionModpack),
                new ContentFilterOption(ContentSection.ResourcePack, () => L.ContentUi.SectionResourcePack),
                new ContentFilterOption(ContentSection.Shader, () => L.ContentUi.SectionShader),
                new ContentFilterOption(ContentSection.DataPack, () => L.ContentUi.SectionDataPack),
                new ContentFilterOption(ContentSection.World, () => L.ContentUi.SectionWorld),
            };
            _resourceSections = new List<ContentFilterOption>();
            for (int i = 1; i < _sections.Count; i++)
            {
                _resourceSections.Add(_sections[i]);
            }

            _sources = new List<ContentFilterOption>
            {
                new ContentFilterOption(string.Empty, () => L.ContentUi.AllSources),
                new ContentFilterOption("curseforge", () => L.ContentUi.CurseForge),
                new ContentFilterOption("modrinth", () => L.ContentUi.Modrinth),
            };
            _selectedSource = _sources[2];
            _worldSources = new List<ContentFilterOption> { _sources[0], _sources[1] };
            _sorts = new List<ContentFilterOption>
            {
                new ContentFilterOption(ContentSort.Downloads, () => L.ContentUi.SortDownloads),
                new ContentFilterOption(ContentSort.Updated, () => L.ContentUi.SortUpdated),
                new ContentFilterOption(ContentSort.Newest, () => L.ContentUi.SortNewest),
                new ContentFilterOption(ContentSort.Relevance, () => L.ContentUi.SortRelevance),
            };
            _selectedSort = _sorts[0];
            _loaders = new List<ContentLoaderOption>
            {
                new ContentLoaderOption(VersionLoader.Vanilla, true, () => L.ContentUi.AllLoaders),
                new ContentLoaderOption(VersionLoader.Forge, false, () => L.ContentUi.LoaderForge),
                new ContentLoaderOption(VersionLoader.NeoForge, false, () => L.ContentUi.LoaderNeoForge),
                new ContentLoaderOption(VersionLoader.Fabric, false, () => L.ContentUi.LoaderFabric),
                new ContentLoaderOption(VersionLoader.Quilt, false, () => L.ContentUi.LoaderQuilt),
                new ContentLoaderOption(VersionLoader.OptiFine, false, () => L.ContentUi.LoaderOptiFine),
            };
            _selectedLoader = _loaders[0];
            _gameVersions = new List<ContentFilterOption>
            {
                new ContentFilterOption(string.Empty, () => L.ContentUi.AllVersions),
            };
            _selectedGameVersion = _gameVersions[0];
            _categories = BuildCategoryOptions(ContentProjectType.Mod);
            _selectedCategory = _categories[0];

            SelectSectionCommand = new RelayCommand(parameter => SelectSection(parameter as string), null);
            SearchCommand = new AsyncRelayCommand(SearchAsync, () => !IsGameSection);
            SearchCategoryCommand = new AsyncRelayCommand(
                parameter => SearchByCategoryAsync(parameter as ContentCategoryBadge),
                parameter => parameter is ContentCategoryBadge badge && badge.CanSearch);
            RequestMoreCommand = new AsyncRelayCommand(RequestMoreAsync, () => CanLoadMore && !IsSearching);
            OpenDetailsCommand = new AsyncRelayCommand(parameter => OpenDetailsAsync(ResolveHit(parameter)), parameter => ResolveHit(parameter) != null);
            CloseDetailsCommand = new RelayCommand(CloseDetails, null);
            InstallVersionItemCommand = new AsyncRelayCommand(
                InstallVersionItemAsync,
                parameter => CanInstallForSection && CanInstallTarget(ResolveInstallEntry(parameter)));
            RetryDetailsCommand = new AsyncRelayCommand(RetryDetailsAsync, () => SelectedResult != null && !IsLoadingDetails);
            InstallCommand = new AsyncRelayCommand(
                InstallSelectedAsync,
                () => SelectedFile != null && (IsModpackSection || SelectedTarget != null) && CanInstallForSection && CanInstallTarget(SelectedFile));
            CancelInstallCommand = new RelayCommand(CancelInstall, () => IsInstalling);
            LoadMcmodIntroCommand = new AsyncRelayCommand(LoadMcmodIntroAsync, () => Details != null);
            OpenProjectWebsiteCommand = new RelayCommand(OpenProjectWebsite, () => Details != null && !string.IsNullOrEmpty(Details.WebUrl) && _shell != null);
            ToggleDetailsBodyCommand = new RelayCommand(ToggleDetailsBody, null);
            OpenLinkCommand = new RelayCommand(parameter => OpenSafeLink(parameter as string), null);
            OpenMcmodWebsiteCommand = new RelayCommand(OpenMcmodWebsite, () => McmodIntro != null && !string.IsNullOrEmpty(McmodIntro.Url) && _shell != null);
            ImportModpackCommand = new AsyncRelayCommand(ImportModpackAsync, () => !IsImporting);
            OpenImportDialogCommand = new RelayCommand(OpenImportDialog, null);
            CloseImportDialogCommand = new RelayCommand(CloseImportDialog, null);
            BrowseImportPathCommand = new AsyncRelayCommand(BrowseImportPathAsync, null);
            ConfirmImportCommand = new AsyncRelayCommand(ConfirmImportAsync, null);
            ExportModpackCommand = new AsyncRelayCommand(ExportModpackAsync, () => SelectedTarget != null && !IsExporting);
            RefreshTargetsCommand = new AsyncRelayCommand(RefreshTargetsAsync, null);
            RefreshLocalCommand = new AsyncRelayCommand(RefreshLocalContentAsync, null);
            ToggleLocalCommand = new AsyncRelayCommand(ToggleLocalAsync, parameter => parameter is LocalModItem);
            DeleteLocalCommand = new AsyncRelayCommand(parameter => DeleteLocalAsync(parameter as LocalModItem), parameter => parameter is LocalModItem);
            OpenLocalDialogCommand = new AsyncRelayCommand(OpenLocalDialogAsync, null);
            OpenSavesFolderCommand = new AsyncRelayCommand(OpenSavesFolderAsync, null);
            CloseLocalDialogCommand = new RelayCommand(CloseLocalDialog, null);

            _ready = true;
            RefreshTargets();
        }

        public ContentViewModel(
            IUiDispatcher dispatcher,
            IEnumerable<IContentProvider> providers,
            GameRepo repo,
            CoreSettings settings,
            ContentDownloadService downloader,
            ModpackImporter importer,
            ModpackExporter exporter,
            McmodIntro mcmod,
            IFilePickerService filePicker,
            IDialogService dialogs,
            IShellService shell = null,
            ITaskService tasks = null,
            ContentIconService iconService = null,
            IImageDecoder imageDecoder = null,
            Func<CancellationToken, Task<List<VersionEntry>>> gameVersionProvider = null,
            Func<string, CancellationToken, Task<string>> chineseNameProvider = null,
            Func<string, ModpackInfo> localPackInfoReader = null)
            : this(
                dispatcher,
                providers,
                new CoreContentTargetService(repo, settings),
                new CoreContentInstaller(downloader),
                new CoreContentLocalService(),
                new CoreModpackService(importer, exporter, downloader),
                new CoreMcmodIntroService(mcmod),
                filePicker,
                dialogs,
                shell,
                null,
                tasks,
                iconService,
                imageDecoder,
                gameVersionProvider,
                chineseNameProvider,
                localPackInfoReader)
        {
        }

        public RelayCommand SelectSectionCommand { get; private set; }
        public AsyncRelayCommand SearchCommand { get; private set; }
        public AsyncRelayCommand SearchCategoryCommand { get; private set; }
        public AsyncRelayCommand RequestMoreCommand { get; private set; }
        public AsyncRelayCommand OpenDetailsCommand { get; private set; }
        public AsyncRelayCommand OpenSavesFolderCommand { get; private set; }
        public AsyncRelayCommand InstallVersionItemCommand { get; private set; }
        public AsyncRelayCommand RetryDetailsCommand { get; private set; }

        public IList<ContentFilterOption> Categories { get { return _categories; } }
        public string CategoryLabel { get { return L.ContentUi.CategoryLabel; } }
        public string DetailCategoriesLabel { get { return L.ContentUi.DetailCategoriesLabel; } }
        public IList<ContentCategoryBadge> DetailCategoryBadges { get { return _detailCategoryBadges; } private set { _detailCategoryBadges = value; RaisePropertyChanged("DetailCategoryBadges"); } }

        public ContentFilterOption SelectedCategory
        {
            get { return _selectedCategory; }
            set
            {
                if (ReferenceEquals(_selectedCategory, value) || value == null)
                {
                    return;
                }

                _selectedCategory = value;
                RaisePropertyChanged("SelectedCategory");
            }
        }

        public string DetailDownloadsLabel { get { return L.ContentUi.DetailDownloads; } }
        public string DetailVersionsLabel { get { return L.ContentUi.DetailVersions; } }
        public string DetailLoaderLabel { get { return L.ContentUi.DetailLoader; } }
        public string DetailUpdatedLabel { get { return L.ContentUi.DetailUpdated; } }
        public string DetailNoteFormat { get { return L.ContentUi.DetailNoteFormat; } }
        public string DetailBackLabel { get { return L.ContentUi.DetailBack; } }
        public string DetailVersionsTitleLabel { get { return L.ContentUi.DetailVersionsTitle; } }
        public string NoCompatibleFileTitleLabel { get { return L.ContentUi.NoCompatibleFileTitle; } }
        public string NoCompatibleFileLabel { get { return L.ContentUi.NoCompatibleFile; } }
        public string DetailsBodyToggleLabel
        {
            get { return _isDetailsBodyExpanded ? L.ContentUi.DetailBodyCollapse : L.ContentUi.DetailBodyExpand; }
        }

        public string DetailTargetSummary
        {
            get
            {
                ContentTarget target = SelectedTarget;
                if (target == null)
                {
                    return string.Empty;
                }

                string loader;
                switch (target.Loader)
                {
                    case VersionLoader.Fabric:
                        loader = L.Versions.LoaderFabric;
                        break;
                    case VersionLoader.Forge:
                        loader = L.Versions.LoaderForge;
                        break;
                    case VersionLoader.NeoForge:
                        loader = L.Versions.LoaderNeoForge;
                        break;
                    case VersionLoader.Quilt:
                        loader = L.Versions.LoaderQuilt;
                        break;
                    case VersionLoader.OptiFine:
                        loader = L.Versions.LoaderOptiFine;
                        break;
                    case VersionLoader.LiteLoader:
                        loader = L.Versions.LoaderLiteLoader;
                        break;
                    default:
                        loader = L.Versions.LoaderVanilla;
                        break;
                }

                return target.McVersion + " · " + loader;
            }
        }

        public string DetailNotePrefix { get { return L.ContentUi.DetailNotePrefix; } }

        public string DetailNoteSuffix { get { return L.ContentUi.DetailNoteSuffix; } }

        public string DetailNoteText
        {
            get { return string.Format(L.ContentUi.DetailNoteFormat, DetailTargetSummary); }
        }
        public RelayCommand CloseDetailsCommand { get; private set; }
        public AsyncRelayCommand InstallCommand { get; private set; }
        public RelayCommand CancelInstallCommand { get; private set; }
        public AsyncRelayCommand LoadMcmodIntroCommand { get; private set; }
        public RelayCommand OpenProjectWebsiteCommand { get; private set; }
        public RelayCommand ToggleDetailsBodyCommand { get; private set; }
        public RelayCommand OpenLinkCommand { get; private set; }
        public RelayCommand OpenMcmodWebsiteCommand { get; private set; }
        public AsyncRelayCommand ImportModpackCommand { get; private set; }
        public RelayCommand OpenImportDialogCommand { get; private set; }
        public RelayCommand CloseImportDialogCommand { get; private set; }
        public AsyncRelayCommand BrowseImportPathCommand { get; private set; }
        public AsyncRelayCommand ConfirmImportCommand { get; private set; }

        public Action<string> ToastRequested { get; set; }

        public Action OpenTaskDrawerRequested { get; set; }

        public Action<string> WarningToastRequested { get; set; }

        public bool IsImportDialogOpen
        {
            get { return _isImportDialogOpen; }
            private set
            {
                if (_isImportDialogOpen == value)
                {
                    return;
                }

                _isImportDialogOpen = value;
                RaisePropertyChanged("IsImportDialogOpen");
            }
        }

        public string ImportPackPath
        {
            get { return _importPackPath; }
            set
            {
                if (string.Equals(_importPackPath, value, StringComparison.Ordinal))
                {
                    return;
                }

                _importPackPath = value ?? string.Empty;
                HasImportPathError = false;
                HasImportNameConflict = false;
                ImportNameConflictText = string.Empty;
                _importNameEdited = false;
                RaisePropertyChanged("ImportPackPath");
                PreviewLocalPackForName(_importPackPath);
            }
        }

        public bool HasImportPathError
        {
            get { return _hasImportPathError; }
            private set
            {
                if (_hasImportPathError == value)
                {
                    return;
                }

                _hasImportPathError = value;
                RaisePropertyChanged("HasImportPathError");
            }
        }

        public bool ImportIntoSelectedInstance
        {
            get { return _importIntoSelectedInstance; }
            set
            {
                bool next = value && CanImportIntoSelectedInstance;
                if (_importIntoSelectedInstance == next)
                {
                    return;
                }

                _importIntoSelectedInstance = next;
                RaisePropertyChanged("ImportIntoSelectedInstance");
            }
        }

        public bool CanImportIntoSelectedInstance { get { return SelectedTarget != null; } }

        public string ImportDialogTitle { get { return L.ContentUi.ImportDialogTitle; } }
        public string ImportPathLabel { get { return L.ContentUi.ImportPathLabel; } }
        public string ImportPathHint { get { return L.ContentUi.ImportPathHint; } }
        public string ImportPathPlaceholder { get { return L.ContentUi.ImportPathPlaceholder; } }
        public string ImportPathRequired { get { return L.ContentUi.ImportPathRequired; } }
        public string ImportBrowseLabel { get { return L.ContentUi.ImportBrowse; } }
        public string ImportCancelLabel { get { return L.ContentUi.ImportCancel; } }
        public string ImportConfirmLabel { get { return L.ContentUi.ImportConfirm; } }
        public string UpdateModpackLabel { get { return L.ContentUi.UpdateModpack; } }
        public AsyncRelayCommand ExportModpackCommand { get; private set; }
        public AsyncRelayCommand RefreshTargetsCommand { get; private set; }
        public AsyncRelayCommand RefreshLocalCommand { get; private set; }
        public AsyncRelayCommand ToggleLocalCommand { get; private set; }
        public AsyncRelayCommand DeleteLocalCommand { get; private set; }

        public AsyncRelayCommand OpenLocalDialogCommand { get; private set; }

        public RelayCommand CloseLocalDialogCommand { get; private set; }

        public string Title { get { return L.ContentUi.Title; } }
        public string Subtitle { get { return L.ContentUi.Subtitle; } }
        public string SearchLabel { get { return L.ContentUi.Search; } }
        public string SearchHint { get { return L.ContentUi.SearchHint; } }
        public string SourceLabel { get { return L.ContentUi.Source; } }
        public string TargetLabel { get { return L.ContentUi.Target; } }
        public string TargetIndependentHint { get { return L.ContentUi.TargetIndependentHint; } }
        public string GameVersionLabel { get { return L.ContentUi.GameVersion; } }
        public string LoaderLabel { get { return L.ContentUi.Loader; } }
        public string SortLabel { get { return L.ContentUi.Sort; } }
        public string DetailsLabel { get { return L.ContentUi.Details; } }
        public string CloseLabel { get { return L.ContentUi.Close; } }
        public string InstallLabel { get { return IsInstalling ? L.ContentUi.Installing : L.ContentUi.Install; } }

        public string InstallActionLabel { get { return L.ContentUi.Install; } }
        public string LoadingLabel { get { return L.ContentUi.Loading; } }
        public string RetryLabel { get { return L.ContentUi.Retry; } }
        public string CancelLabel { get { return L.ContentUi.Cancel; } }
        public string OpenWebsiteLabel { get { return L.ContentUi.OpenWebsite; } }
        public string McmodIntroLabel { get { return L.ContentUi.McmodIntro; } }
        public string ImportModpackLabel { get { return L.ContentUi.ImportModpack; } }
        public string ImportModpackFileLabel { get { return L.ContentUi.ImportModpackFile; } }
        public string InstallToLabel { get { return L.ContentUi.InstallTo; } }
        public string TargetHint { get { return IsModpackSection ? L.ContentUi.TargetHintModpack : L.ContentUi.TargetHint; } }
        public string SearchPlaceholder { get { return L.ContentUi.SearchPlaceholder; } }
        public string EmptySearchLabel { get { return L.ContentUi.EmptySearch; } }
        public string EmptySearchHint { get { return L.ContentUi.EmptySearchHint; } }
        public string ExportModpackLabel { get { return L.ContentUi.ExportModpack; } }
        public string LocalContentLabel { get { return L.ContentUi.LocalContent; } }
        public string RefreshLocalLabel { get { return L.ContentUi.RefreshLocal; } }
        public string EnableLabel { get { return L.ContentUi.Enable; } }
        public string DisableLabel { get { return L.ContentUi.Disable; } }
        public string DeleteLabel { get { return L.ContentUi.Delete; } }
        public string ExportNameLabel { get { return L.ContentUi.ExportName; } }
        public string ExportVersionLabel { get { return L.ContentUi.ExportVersion; } }
        public string ExportSummaryLabel { get { return L.ContentUi.ExportSummary; } }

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
                RaiseSectionProperties();
            }
        }

        public string SectionTitle
        {
            get
            {
                switch (SelectedSection)
                {
                    case ContentSection.Game:
                        return L.ContentUi.SectionGame;
                    case ContentSection.Modpack:
                        return L.ContentUi.SectionModpack;
                    case ContentSection.ResourcePack:
                        return L.ContentUi.SectionResourcePack;
                    case ContentSection.Shader:
                        return L.ContentUi.SectionShader;
                    case ContentSection.DataPack:
                        return L.ContentUi.SectionDataPack;
                    case ContentSection.World:
                        return L.ContentUi.SectionWorld;
                    default:
                        return L.ContentUi.SectionMod;
                }
            }
        }

        public string SectionDescription
        {
            get
            {
                switch (SelectedSection)
                {
                    case ContentSection.Game:
                        return L.ContentUi.DescriptionGame;
                    case ContentSection.Modpack:
                        return L.ContentUi.DescriptionModpack;
                    case ContentSection.ResourcePack:
                        return L.ContentUi.DescriptionResourcePack;
                    case ContentSection.Shader:
                        return L.ContentUi.DescriptionShader;
                    case ContentSection.DataPack:
                        return L.ContentUi.DescriptionDataPack;
                    case ContentSection.World:
                        return L.ContentUi.DescriptionWorld;
                    default:
                        return L.ContentUi.DescriptionMod;
                }
            }
        }

        public bool IsGameSection { get { return SelectedSection == ContentSection.Game; } }
        public bool IsResourceSection { get { return !IsGameSection; } }
        public bool IsDataPackSection { get { return SelectedSection == ContentSection.DataPack; } }
        public bool IsModpackSection { get { return SelectedSection == ContentSection.Modpack; } }
        public bool ShowTargetPicker { get { return !IsModpackSection; } }
        public bool ShowLoaderFilter { get { return SelectedSection == ContentSection.Mod || SelectedSection == ContentSection.Modpack; } }
        public bool ShowGameVersionFilter { get { return true; } }
        public bool ShowCategoryFilter { get { return true; } }
        public bool IsWorldSection { get { return SelectedSection == ContentSection.World; } }

        public bool SupportsLocalContent
        {
            get
            {
                return SelectedSection == ContentSection.Mod
                    || SelectedSection == ContentSection.ResourcePack
                    || SelectedSection == ContentSection.Shader
                    || SelectedSection == ContentSection.DataPack;
            }
        }

        private void SyncSectionSelection()
        {
            for (int i = 0; i < _sections.Count; i++)
            {
                _sections[i].IsSelected = _sections[i].Value == SelectedSection;
            }

            for (int i = 0; i < _resourceSections.Count; i++)
            {
                _resourceSections[i].IsSelected = _resourceSections[i].Value == SelectedSection;
            }
        }

        public ContentProjectType ProjectType
        {
            get
            {
                switch (SelectedSection)
                {
                    case ContentSection.Modpack:
                        return ContentProjectType.Modpack;
                    case ContentSection.ResourcePack:
                        return ContentProjectType.ResourcePack;
                    case ContentSection.Shader:
                        return ContentProjectType.Shader;
                    case ContentSection.DataPack:
                        return ContentProjectType.DataPack;
                    case ContentSection.World:
                        return ContentProjectType.World;
                    default:
                        return ContentProjectType.Mod;
                }
            }
        }

        public void SelectSection(string section)
        {
            if (section != ContentSection.Game
                && section != ContentSection.Mod
                && section != ContentSection.Modpack
                && section != ContentSection.ResourcePack
                && section != ContentSection.Shader
                && section != ContentSection.DataPack
                && section != ContentSection.World)
            {
                return;
            }

            if (SelectedSection == section && string.Equals(_lastAutoSection, section, StringComparison.Ordinal))
            {
                return;
            }

            CloseDetails();
            _searchSequence++;
            CancelToken(_searchCts);
            CancelToken(_searchIconCts);
            IsSearching = false;
            CanLoadMore = false;
            SourceErrorText = string.Empty;
            if (section != ContentSection.Mod && section != ContentSection.Modpack && !_selectedLoader.IsAll)
            {
                _selectedLoader = _loaders[0];
                RaisePropertyChanged("SelectedLoader");
            }

            SelectedSection = section;
            _lastAutoSection = section;
            if (section == ContentSection.World && string.Equals(_selectedSource.Value, "modrinth", StringComparison.Ordinal))
            {
                if (!string.Equals(_selectedSource.Value, "curseforge", StringComparison.Ordinal))
                {
                    _selectedSource = _sources[1];
                    RaisePropertyChanged("SelectedSource");
                }
            }
            SyncSectionSelection();

            _categories = BuildCategoryOptions(ProjectType, _categories);
            _selectedCategory = _categories[0];
            RaisePropertyChanged("Categories");
            RaisePropertyChanged("SelectedCategory");
            RefreshWorlds();
            RefreshLocalContent();
            SearchCommand.RaiseCanExecuteChanged();
            if (_ready && IsResourceSection && !TryRestoreCachedSearch())
            {
                Task pending = SearchAsync();
            }
        }

        private string BuildSearchKey()
        {
            string mcVersion = _selectedGameVersion == null ? string.Empty : _selectedGameVersion.Value;
            string loader = _selectedLoader == null || _selectedLoader.IsAll ? "all" : _selectedLoader.Loader.ToString();
            string source = _selectedSource == null ? string.Empty : _selectedSource.Value;
            string sort = _selectedSort == null ? ContentSort.Downloads : _selectedSort.Value;
            string category = _selectedCategory == null || _selectedCategory.Value == null ? string.Empty : _selectedCategory.Value;
            return string.Join("\n", "java", SelectedSection, source, mcVersion, loader, sort, category, SearchText);
        }

        private bool TryRestoreCachedSearch()
        {
            SearchCacheEntry entry;
            if (!_searchCache.TryGetValue(BuildSearchKey(), out entry))
            {
                return false;
            }

            CancelToken(_searchCts);
            _searchCts = null;
            CancelToken(_searchIconCts);
            _searchIconCts = new CancellationTokenSource();
            _searchSequence++;
            CopyProviderState(entry.Offsets, _providerNextOffsets);
            CopyProviderState(entry.HasMore, _providerHasMore);
            SourceErrorText = string.Empty;
            Results = new List<SearchResultRow>(entry.Rows);
            CanLoadMore = entry.CanLoadMore;
            SetStatus(entry.Rows.Count > 0 ? StatusKind.Ready : StatusKind.NoResults);
            QueueRowIcons(entry.Rows, _searchIconCts.Token);
            return true;
        }

        private void StoreSearchCache(string key, List<SearchResultRow> rows, bool canLoadMore)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            if (!_searchCache.ContainsKey(key))
            {
                _searchCacheOrder.Add(key);
                if (_searchCacheOrder.Count > 24)
                {
                    string oldest = _searchCacheOrder[0];
                    _searchCacheOrder.RemoveAt(0);
                    _searchCache.Remove(oldest);
                }
            }

            _searchCache[key] = new SearchCacheEntry
            {
                Rows = new List<SearchResultRow>(rows),
                Offsets = new Dictionary<ContentSource, int>(_providerNextOffsets),
                HasMore = new Dictionary<ContentSource, bool>(_providerHasMore),
                CanLoadMore = canLoadMore,
            };
        }

        private static void CopyProviderState<T>(Dictionary<ContentSource, T> source, Dictionary<ContentSource, T> target)
        {
            target.Clear();
            foreach (KeyValuePair<ContentSource, T> pair in source)
            {
                target[pair.Key] = pair.Value;
            }
        }

        private static List<ContentFilterOption> BuildCategoryOptions(ContentProjectType type, IList<ContentFilterOption> previous = null)
        {
            ContentFilterOption first = previous != null && previous.Count > 0
                ? previous[0]
                : new ContentFilterOption(string.Empty, () => L.ContentUi.AllCategories);
            var options = new List<ContentFilterOption> { first };
            IReadOnlyList<string> keys = ContentCategories.ForType(type);
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                options.Add(new ContentFilterOption(key, () => L.ContentUi.Category(key)));
            }

            return options;
        }

        private async Task SearchByCategoryAsync(ContentCategoryBadge badge)
        {
            if (badge == null || !badge.CanSearch)
            {
                return;
            }

            CloseDetails();
            ContentFilterOption target = null;
            for (int i = 0; i < _categories.Count; i++)
            {
                if (string.Equals(_categories[i].Value, badge.Key, StringComparison.OrdinalIgnoreCase))
                {
                    target = _categories[i];
                    break;
                }
            }

            if (target == null)
            {
                var expanded = new List<ContentFilterOption>(_categories)
                {
                    new ContentFilterOption(badge.Key, () => ContentCategories.DisplayName(badge.Key)),
                };
                _categories = expanded;
                target = expanded[expanded.Count - 1];
                RaisePropertyChanged("Categories");
            }

            SelectedCategory = target;
            await SearchAsync().ConfigureAwait(false);
        }

        public string SearchText
        {
            get { return _searchText; }
            set
            {
                string next = value ?? string.Empty;
                if (_searchText == next)
                {
                    return;
                }

                _searchText = next;
                RaisePropertyChanged("SearchText");
            }
        }

        public IList<ContentFilterOption> Sections { get { return _sections; } }
        public IList<ContentFilterOption> ResourceSections { get { return _resourceSections; } }
        public ContentFilterOption GameSection { get { return _sections[0]; } }
        public IList<ContentFilterOption> Sources { get { return _sources; } }
        public IList<ContentFilterOption> VisibleSources { get { return IsWorldSection ? _worldSources : _sources; } }
        public IList<ContentFilterOption> Sorts { get { return _sorts; } }
        public IList<ContentLoaderOption> Loaders { get { return _loaders; } }
        public IList<ContentFilterOption> GameVersions { get { return _gameVersions; } }

        public ContentFilterOption SelectedSource
        {
            get { return _selectedSource; }
            set
            {
                if (ReferenceEquals(_selectedSource, value))
                {
                    return;
                }

                _selectedSource = value ?? _sources[0];
                if (IsWorldSection && string.Equals(_selectedSource.Value, "modrinth", StringComparison.Ordinal))
                {
                    _selectedSource = _worldSources[1];
                }

                RaisePropertyChanged("SelectedSource");
                RequestSearch();
            }
        }

        public ContentFilterOption SelectedGameVersion
        {
            get { return _selectedGameVersion; }
            set
            {
                if (ReferenceEquals(_selectedGameVersion, value))
                {
                    return;
                }

                _selectedGameVersion = value ?? _gameVersions[0];
                RaisePropertyChanged("SelectedGameVersion");
                RequestSearch();
            }
        }

        public ContentLoaderOption SelectedLoader
        {
            get { return _selectedLoader; }
            set
            {
                if (ReferenceEquals(_selectedLoader, value))
                {
                    return;
                }

                _selectedLoader = value ?? _loaders[0];
                RaisePropertyChanged("SelectedLoader");
                RequestSearch();
            }
        }

        public ContentFilterOption SelectedSort
        {
            get { return _selectedSort; }
            set
            {
                if (ReferenceEquals(_selectedSort, value))
                {
                    return;
                }

                _selectedSort = value ?? _sorts[0];
                RaisePropertyChanged("SelectedSort");
                Results = SortResults(_results);
                RequestSearch();
            }
        }

        public IList<ContentTarget> Targets
        {
            get { return _targets; }
            private set
            {
                _targets = value ?? new List<ContentTarget>();
                RaisePropertyChanged("Targets");
                RaisePropertyChanged("HasTargets");
                ImportModpackCommand.RaiseCanExecuteChanged();
                ExportModpackCommand.RaiseCanExecuteChanged();
            }
        }

        public bool HasTargets { get { return Targets.Count > 0; } }

        public ContentTarget SelectedTarget
        {
            get { return _selectedTarget; }
            set
            {
                if (ReferenceEquals(_selectedTarget, value))
                {
                    return;
                }

                _selectedTarget = value;
                if (value == null)
                {
                    ImportIntoSelectedInstance = false;
                }

                RaisePropertyChanged("SelectedTarget");
                RaisePropertyChanged("CanImportIntoSelectedInstance");
                InstallCommand.RaiseCanExecuteChanged();
                InstallVersionItemCommand.RaiseCanExecuteChanged();
                ImportModpackCommand.RaiseCanExecuteChanged();
                ExportModpackCommand.RaiseCanExecuteChanged();
                RefreshWorlds();
                RefreshLocalContent();
            }
        }

        public IList<ContentWorld> Worlds
        {
            get { return _worlds; }
            private set
            {
                _worlds = value ?? new List<ContentWorld>();
                RaisePropertyChanged("Worlds");
                RaisePropertyChanged("HasWorlds");
                RaisePropertyChanged("ShowNoWorldsHint");
                InstallCommand.RaiseCanExecuteChanged();
                InstallVersionItemCommand.RaiseCanExecuteChanged();
            }
        }

        public bool HasWorlds { get { return Worlds.Count > 0; } }

        private bool CanInstallForSection { get { return !IsDataPackSection || SelectedWorld != null; } }

        public bool ShowNoWorldsHint { get { return IsDataPackSection && SelectedTarget != null && !HasWorlds; } }

        public string SelectWorldLabel { get { return L.ContentUi.SelectWorld; } }

        public string NoWorldsHint { get { return L.ContentUi.NoWorldsHint; } }

        public ContentWorld SelectedWorld
        {
            get { return _selectedWorld; }
            set
            {
                if (ReferenceEquals(_selectedWorld, value))
                {
                    return;
                }

                _selectedWorld = value;
                RaisePropertyChanged("SelectedWorld");
                RaisePropertyChanged("ShowNoWorldsHint");
                InstallCommand.RaiseCanExecuteChanged();
                InstallVersionItemCommand.RaiseCanExecuteChanged();
                RefreshLocalContent();
            }
        }

        public IList<SearchResultRow> Results
        {
            get { return _results; }
            private set
            {
                _results = value is ObservableCollection<SearchResultRow>
                    ? value
                    : new ObservableCollection<SearchResultRow>(value ?? new List<SearchResultRow>());
                RaisePropertyChanged("Results");
                RaisePropertyChanged("HasResults");
                RaiseEmptyStateChanged();
            }
        }

        public bool HasResults { get { return Results.Count > 0; } }

        public bool IsResultEmpty { get { return IsResourceSection && !IsSearching && !HasResults && !HasSourceError; } }

        public bool ShowInitialLoading { get { return IsResourceSection && IsSearching && !HasResults; } }

        public bool ShowSearchFailure { get { return IsResourceSection && !IsSearching && !HasResults && HasSourceError; } }

        private void RaiseEmptyStateChanged()
        {
            RaisePropertyChanged("IsResultEmpty");
            RaisePropertyChanged("ShowInitialLoading");
            RaisePropertyChanged("ShowSearchFailure");
            RaisePropertyChanged("EndOfResultsVisible");
            RaisePropertyChanged("HasResults");
        }

        public SearchResultRow SelectedResult
        {
            get { return _selectedResult; }
            set
            {
                if (ReferenceEquals(_selectedResult, value))
                {
                    return;
                }

                _selectedResult = value;
                RaisePropertyChanged("SelectedResult");
            }
        }

        public ProjectDetails Details
        {
            get { return _details; }
            private set
            {
                _details = value;
                IsDetailsBodyExpanded = false;
                RaisePropertyChanged("Details");
                RaisePropertyChanged("HasDetailsBody");
                LoadMcmodIntroCommand.RaiseCanExecuteChanged();
                OpenProjectWebsiteCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsDetailsBodyExpanded
        {
            get { return _isDetailsBodyExpanded; }
            set
            {
                if (_isDetailsBodyExpanded == value)
                {
                    return;
                }

                _isDetailsBodyExpanded = value;
                RaisePropertyChanged("IsDetailsBodyExpanded");
                RaisePropertyChanged("DetailsBodyToggleLabel");
            }
        }

        public bool HasDetailsBody
        {
            get { return _details != null && !string.IsNullOrEmpty(_details.Body); }
        }

        public byte[] DetailsIcon
        {
            get { return _detailsIcon; }
            private set
            {
                _detailsIcon = value;
                RaisePropertyChanged("DetailsIcon");
                RaisePropertyChanged("HasDetailsIcon");
            }
        }

        public bool HasDetailsIcon { get { return _detailsIcon != null && _detailsIcon.Length > 0; } }

        public IList<ProjectFileEntry> Files
        {
            get { return _files; }
            private set
            {
                _files = value ?? new List<ProjectFileEntry>();
                RaisePropertyChanged("Files");
                RaisePropertyChanged("HasFiles");
                RaisePropertyChanged("ShowNoCompatibleFiles");
            }
        }

        public bool HasFiles { get { return Files.Count > 0; } }

        public bool ShowNoCompatibleFiles
        {
            get { return IsDetailsOpen && !IsLoadingDetails && !DetailsLoadFailed && SelectedFile == null; }
        }

        public ProjectFileEntry SelectedFile
        {
            get { return _selectedFile; }
            set
            {
                if (ReferenceEquals(_selectedFile, value))
                {
                    return;
                }

                _selectedFile = value;
                SyncSelectedFileRows();
                ResetInstallModpackNameForFile(value);
                RaisePropertyChanged("PackMcVersionDisplayText");
                RaisePropertyChanged("SelectedFile");
                RaisePropertyChanged("ShowNoCompatibleFiles");
                InstallCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsDetailsOpen
        {
            get { return _isDetailsOpen; }
            private set
            {
                if (_isDetailsOpen == value)
                {
                    return;
                }

                _isDetailsOpen = value;
                RaisePropertyChanged("IsDetailsOpen");
                RaisePropertyChanged("ShowNoCompatibleFiles");
            }
        }

        public IList<VersionGroup> DetailGroups
        {
            get { return _detailGroups; }
            private set
            {
                _detailGroups = value ?? new List<VersionGroup>();
                RaisePropertyChanged("DetailGroups");
                RaisePropertyChanged("HasDetailGroups");
            }
        }

        public bool HasDetailGroups { get { return DetailFileGroups.Count > 0; } }

        public IList<DetailFileGroup> DetailFileGroups
        {
            get { return _detailFileGroups; }
            private set
            {
                _detailFileGroups = value ?? new List<DetailFileGroup>();
                SyncSelectedFileRows();
                RaisePropertyChanged("DetailFileGroups");
                RaisePropertyChanged("HasDetailGroups");
            }
        }

        private void SelectDetailFile(ProjectFileEntry entry)
        {
            SelectedFile = entry;
        }

        private void SyncSelectedFileRows()
        {
            if (_detailFileGroups == null)
            {
                return;
            }

            for (int g = 0; g < _detailFileGroups.Count; g++)
            {
                IList<DetailFileRow> items = _detailFileGroups[g].Items;
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].SetSelected(ReferenceEquals(items[i].Entry, _selectedFile));
                }
            }
        }

        public bool DetailsLoadFailed
        {
            get { return _detailsLoadFailed; }
            private set
            {
                if (_detailsLoadFailed == value)
                {
                    return;
                }

                _detailsLoadFailed = value;
                RaisePropertyChanged("DetailsLoadFailed");
                RaisePropertyChanged("ShowNoCompatibleFiles");
            }
        }

        public string DetailErrorText
        {
            get { return _detailErrorText; }
            private set
            {
                string next = value ?? string.Empty;
                if (_detailErrorText == next)
                {
                    return;
                }

                _detailErrorText = next;
                RaisePropertyChanged("DetailErrorText");
            }
        }

        public McmodIntroText McmodIntro
        {
            get { return _mcmodIntro; }
            private set
            {
                _mcmodIntro = value;
                RaisePropertyChanged("McmodIntro");
                RaisePropertyChanged("HasMcmodIntro");
                OpenMcmodWebsiteCommand.RaiseCanExecuteChanged();
            }
        }

        public bool HasMcmodIntro { get { return McmodIntro != null && !string.IsNullOrEmpty(McmodIntro.Text); } }

        public IList<LocalModItem> LocalItems
        {
            get { return _localItems; }
            private set
            {
                _localItems = value ?? new List<LocalModItem>();
                RaisePropertyChanged("LocalItems");
                RaisePropertyChanged("HasLocalItems");
                RaisePropertyChanged("HasNoLocalItems");
            }
        }

        public bool HasLocalItems { get { return LocalItems.Count > 0; } }

        public bool IsLocalDialogOpen
        {
            get { return _isLocalDialogOpen; }
            private set
            {
                if (_isLocalDialogOpen == value)
                {
                    return;
                }

                _isLocalDialogOpen = value;
                RaisePropertyChanged("IsLocalDialogOpen");
            }
        }

        public bool HasNoLocalItems { get { return LocalItems.Count == 0; } }

        public string LocalDialogTitle { get { return L.ContentUi.LocalContent; } }
        public string LocalEmptyLabel { get { return L.ContentUi.NoLocalItems; } }
        public string LocalHintLabel { get { return L.ContentUi.LocalHint; } }
        public string LocalCloseLabel { get { return L.Ui.CommonDone; } }
        public string LocalRefreshLabel { get { return L.ContentUi.RefreshLocal; } }

        public bool IsSearching
        {
            get { return _isSearching; }
            private set
            {
                if (_isSearching == value)
                {
                    return;
                }

                _isSearching = value;
                RaisePropertyChanged("IsSearching");
                if (RequestMoreCommand != null)
                {
                    RequestMoreCommand.RaiseCanExecuteChanged();
                }
                RaiseEmptyStateChanged();
            }
        }

        public bool CanLoadMore
        {
            get { return _canLoadMore; }
            private set
            {
                if (_canLoadMore == value)
                {
                    return;
                }

                _canLoadMore = value;
                RaisePropertyChanged("CanLoadMore");
                RaisePropertyChanged("EndOfResultsVisible");
                if (RequestMoreCommand != null)
                {
                    RequestMoreCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public bool IsLoadingMore
        {
            get { return _isLoadingMore; }
            private set
            {
                if (_isLoadingMore == value)
                {
                    return;
                }

                _isLoadingMore = value;
                RaisePropertyChanged("IsLoadingMore");
            }
        }

        public string LoadMoreLabel { get { return L.ContentUi.LoadMore; } }
        public string EndOfResultsLabel { get { return L.ContentUi.EndOfResults; } }
        public string OpenSavesFolderLabel { get { return L.ContentUi.OpenSavesFolder; } }
        public bool EndOfResultsVisible { get { return IsResourceSection && HasResults && !CanLoadMore && !IsSearching; } }

        public async Task OpenSavesFolderAsync()
        {
            if (SelectedTarget == null)
            {
                await ShowError(L.ContentUi.SelectTarget).ConfigureAwait(false);
                return;
            }

            try
            {
                string dir = _targetService.GetLocalDirectory(
                    ContentProjectType.World,
                    SelectedTarget.Id,
                    SelectedTarget.Loader,
                    null);
                if (!string.IsNullOrEmpty(dir) && _shell != null)
                {
                    _shell.OpenFolder(dir);
                }
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
            }
        }

        public string SourceErrorText
        {
            get { return _sourceErrorText; }
            private set
            {
                string next = value ?? string.Empty;
                if (_sourceErrorText == next)
                {
                    return;
                }

                _sourceErrorText = next;
                RaisePropertyChanged("SourceErrorText");
                RaisePropertyChanged("HasSourceError");
                RaiseEmptyStateChanged();
            }
        }

        public bool HasSourceError { get { return _sourceErrorText.Length > 0; } }

        public bool IsLoadingDetails
        {
            get { return _isLoadingDetails; }
            private set
            {
                if (_isLoadingDetails == value)
                {
                    return;
                }

                _isLoadingDetails = value;
                RaisePropertyChanged("IsLoadingDetails");
                RaisePropertyChanged("ShowNoCompatibleFiles");
                RetryDetailsCommand.RaiseCanExecuteChanged();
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
                InstallCommand.RaiseCanExecuteChanged();
                InstallVersionItemCommand.RaiseCanExecuteChanged();
                CancelInstallCommand.RaiseCanExecuteChanged();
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
            get
            {
                switch (_statusKind)
                {
                    case StatusKind.NoResults:
                        return L.ContentUi.NoResults;
                    case StatusKind.SearchFailed:
                        return L.ContentUi.SearchFailed;
                    case StatusKind.SomeSourcesFailed:
                        return L.ContentUi.SomeSourcesFailed;
                    case StatusKind.DetailsFailed:
                        return L.ContentUi.DetailsFailed;
                    case StatusKind.InstallSucceeded:
                        return string.Format(L.ContentUi.InstallSucceeded, _statusArgument);
                    case StatusKind.WorldInstallSucceeded:
                        return _statusArgument as string ?? L.ContentUi.InstallSucceeded;
                    case StatusKind.InstallFailed:
                        return L.ContentUi.InstallFailed;
                    case StatusKind.ImportSucceeded:
                        return string.Format(L.ContentUi.ImportSucceeded, _statusArgument);
                    case StatusKind.ImportFailed:
                        return L.ContentUi.ImportFailed;
                    case StatusKind.ExportSucceeded:
                        return string.Format(L.ContentUi.ExportSucceeded, _statusArgument);
                    case StatusKind.ExportFailed:
                        return L.ContentUi.ExportFailed;
                    case StatusKind.LocalOperationFailed:
                        return L.ContentUi.LocalOperationFailed;
                    case StatusKind.McmodIntroUnavailable:
                        return L.ContentUi.McmodIntroUnavailable;
                    case StatusKind.Cancelled:
                        return L.ContentUi.OperationCancelled;
                    default:
                        return L.ContentUi.StatusReady;
                }
            }
        }

        public async Task SearchAsync()
        {
            if (IsGameSection)
            {
                return;
            }

            await RunSearchAsync(0, true).ConfigureAwait(false);
        }

        public async Task RequestMoreAsync()
        {
            if (IsGameSection || IsSearching || !CanLoadMore || _isLoadingMore)
            {
                return;
            }

            IsLoadingMore = true;
            try
            {
                await RunSearchAsync(_searchOffset, false).ConfigureAwait(false);
            }
            finally
            {
                IsLoadingMore = false;
            }
        }

        private async Task RunSearchAsync(int offset, bool reset)
        {
            int sequence = reset ? ++_searchSequence : _searchSequence;
            if (reset)
            {
                CancelToken(_searchIconCts);
                _searchIconCts = new CancellationTokenSource();
                SourceErrorText = string.Empty;
                Results = new List<SearchResultRow>();
            }

            string cacheKey = BuildSearchKey();
            CancellationToken iconToken = _searchIconCts.Token;
            CancelToken(_searchCts);
            var cts = new CancellationTokenSource();
            _searchCts = cts;
            IsSearching = true;
            ContentProjectType type = ProjectType;
            string mcVersion = _selectedGameVersion == null ? string.Empty : _selectedGameVersion.Value;
            VersionLoader loader = _selectedLoader == null || _selectedLoader.IsAll ? VersionLoader.Vanilla : _selectedLoader.Loader;
            string source = _selectedSource == null ? string.Empty : _selectedSource.Value;
            string sort = _selectedSort == null ? ContentSort.Downloads : _selectedSort.Value;
            string category = _selectedCategory == null || string.IsNullOrEmpty(_selectedCategory.Value) ? null : _selectedCategory.Value;
            string query;
            try
            {
                query = _translator.Translate(SearchText) ?? string.Empty;
            }
            catch (Exception)
            {
                query = SearchText ?? string.Empty;
            }

            var selectedProviders = new List<IContentProvider>();
            for (int i = 0; i < _providers.Count; i++)
            {
                IContentProvider provider = _providers[i];
                if (provider != null && MatchesSource(provider.Source, source)
                    && (type != ContentProjectType.World || provider.Source == ContentSource.CurseForge))
                {
                    selectedProviders.Add(provider);
                }
            }

            var baseRows = reset ? new List<SearchResultRow>() : new List<SearchResultRow>(_results);
            var accumulated = new List<SearchResultRow>(baseRows);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var byName = new Dictionary<string, SearchResultRow>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < baseRows.Count; i++)
            {
                SearchHit existingHit = baseRows[i].Hit;
                seen.Add(((int)existingHit.Source).ToString() + ":" + (existingHit.ProjectId ?? string.Empty));
                string existingNameKey = BuildNameDedupKey(existingHit);
                if (existingNameKey != null && !byName.ContainsKey(existingNameKey))
                {
                    byName[existingNameKey] = baseRows[i];
                }
            }
            var tasks = new List<Task<ProviderSearchResult>>(selectedProviders.Count);
            for (int i = 0; i < selectedProviders.Count; i++)
            {
                int providerOffset = 0;
                if (!reset && _providerNextOffsets.TryGetValue(selectedProviders[i].Source, out int nextOffset))
                {
                    providerOffset = nextOffset;
                }

                tasks.Add(SearchProviderAsync(
                    selectedProviders[i], query, mcVersion, type, loader, sort, category, providerOffset, cts.Token));
            }

            void ApplyResponses(List<ProviderSearchResult> responses, bool isFinal)
            {
                if (sequence != _searchSequence)
                {
                    return;
                }

                if (isFinal)
                {
                    for (int i = 0; i < responses.Count; i++)
                    {
                        ProviderSearchResult r = responses[i];
                        if (r.Error == null)
                        {
                            _providerNextOffsets[r.Source] = r.Offset + SearchPageSize;
                            _providerHasMore[r.Source] = r.HasMore;
                        }
                    }
                }

                var appended = new List<SearchResultRow>();
                int failures = 0;
                var failedSources = new List<ContentSource>();
                bool anyHasMore = false;
                for (int i = 0; i < responses.Count; i++)
                {
                    ProviderSearchResult response = responses[i];
                    if (response.Error != null)
                    {
                        failures++;
                        failedSources.Add(response.Source);
                        continue;
                    }

                    if (response.HasMore)
                    {
                        anyHasMore = true;
                    }

                    for (int j = 0; j < response.Hits.Count; j++)
                    {
                        SearchHit hit = response.Hits[j];
                        if (hit == null)
                        {
                            continue;
                        }

                        string key = ((int)hit.Source).ToString() + ":" + (hit.ProjectId ?? string.Empty);
                        if (!seen.Add(key))
                        {
                            continue;
                        }

                        string nameKey = BuildNameDedupKey(hit);
                        SearchResultRow existingRow;
                        if (nameKey != null && byName.TryGetValue(nameKey, out existingRow))
                        {
                            if (reset && hit.Downloads > existingRow.Downloads)
                            {
                                var replacement = new SearchResultRow(hit);
                                int replaceIndex = accumulated.IndexOf(existingRow);
                                if (replaceIndex >= 0)
                                {
                                    accumulated[replaceIndex] = replacement;
                                }
                                else
                                {
                                    accumulated.Add(replacement);
                                }
                                byName[nameKey] = replacement;
                                appended.Add(replacement);
                            }
                            continue;
                        }

                        var row = new SearchResultRow(hit);
                        if (nameKey != null)
                        {
                            byName[nameKey] = row;
                        }
                        accumulated.Add(row);
                        appended.Add(row);
                    }
                }

                IList<SearchResultRow> sortedNew = SortResults(appended);
                IList<SearchResultRow> displayOrder = reset ? SortResults(new List<SearchResultRow>(accumulated)) : sortedNew;
                var combined = reset ? new List<SearchResultRow>(displayOrder) : new List<SearchResultRow>(accumulated);

                bool canLoadMore = anyHasMore;
                if (isFinal)
                {
                    canLoadMore = false;
                    for (int i = 0; i < selectedProviders.Count; i++)
                    {
                        bool hm;
                        if (_providerHasMore.TryGetValue(selectedProviders[i].Source, out hm) && hm)
                        {
                            canLoadMore = true;
                            break;
                        }
                    }
                }

                string sourceError = null;
                if (isFinal && failedSources.Count > 0)
                {
                    var names = new List<string>(failedSources.Count);
                    for (int i = 0; i < failedSources.Count; i++)
                    {
                        names.Add(SourceName(failedSources[i]));
                    }

                    sourceError = string.Format(L.ContentUi.SourceUnavailableFormat, string.Join(", ", names));
                }

                StatusKind status;
                if (failures == responses.Count && responses.Count > 0 && isFinal)
                {
                    status = StatusKind.SearchFailed;
                }
                else if (failures > 0 && isFinal)
                {
                    status = StatusKind.SomeSourcesFailed;
                }
                else if (accumulated.Count == 0 && isFinal)
                {
                    status = StatusKind.NoResults;
                }
                else
                {
                    status = StatusKind.Ready;
                }

                RunOnUi(delegate
                {
                    if (sequence != _searchSequence)
                    {
                        return;
                    }

                    var observable = _results as ObservableCollection<SearchResultRow>;
                    if (observable != null)
                    {
                        if (reset)
                        {
                            SyncObservableItems(observable, displayOrder);
                        }
                        else
                        {
                            for (int i = 0; i < sortedNew.Count; i++)
                            {
                                if (!observable.Contains(sortedNew[i]))
                                {
                                    observable.Add(sortedNew[i]);
                                }
                            }
                        }
                        RaisePropertyChanged("HasResults");
                        RaiseEmptyStateChanged();
                    }
                    else
                    {
                        Results = reset ? displayOrder : combined;
                    }

                    CanLoadMore = canLoadMore;
                    if (isFinal)
                    {
                        _searchOffset = offset + SearchPageSize;
                        SourceErrorText = sourceError ?? string.Empty;
                        SetStatus(status);
                    }
                });

                if (isFinal)
                {
                    StoreSearchCache(cacheKey, combined, canLoadMore);
                }
                QueueRowIcons(sortedNew, iconToken);
                QueueChineseNames(sortedNew, sequence);
            }

            try
            {
                var responses = new List<ProviderSearchResult>(tasks.Count);
                var pending = new List<Task<ProviderSearchResult>>(tasks);
                while (pending.Count > 0)
                {
                    Task<ProviderSearchResult> done = await Task.WhenAny(pending).ConfigureAwait(false);
                    pending.Remove(done);
                    responses.Add(await done.ConfigureAwait(false));
                    if (sequence != _searchSequence)
                    {
                        return;
                    }

                    if (reset && pending.Count > 0 && responses.Count > 0)
                    {
                        ApplyResponses(responses, false);
                    }
                }

                ApplyResponses(responses, true);
            }
            catch (OperationCanceledException)
            {
                if (sequence == _searchSequence)
                {
                    RunOnUi(delegate { SetStatus(StatusKind.Cancelled); });
                }
            }
            catch (Exception)
            {
                if (sequence == _searchSequence && reset)
                {
                    RunOnUi(delegate
                    {
                        Results = new List<SearchResultRow>();
                        SetStatus(StatusKind.SearchFailed);
                    });
                }
            }
            finally
            {
                if (sequence == _searchSequence)
                {
                    RunOnUi(delegate { IsSearching = false; });
                    _searchCts = null;
                }

                cts.Dispose();
            }
        }

        private static string BuildNameDedupKey(SearchHit hit)
        {
            string name = hit == null ? string.Empty : (hit.Name ?? string.Empty).Trim();
            return name.Length == 0 ? null : name;
        }

        private static void SyncObservableItems(ObservableCollection<SearchResultRow> target, IList<SearchResultRow> source)
        {
            var wanted = new HashSet<SearchResultRow>(source);
            for (int i = target.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(target[i]))
                {
                    target.RemoveAt(i);
                }
            }

            for (int i = 0; i < source.Count; i++)
            {
                if (i < target.Count && ReferenceEquals(target[i], source[i]))
                {
                    continue;
                }

                int existingIndex = target.IndexOf(source[i]);
                if (existingIndex >= 0)
                {
                    target.Move(existingIndex, i);
                }
                else
                {
                    target.Insert(i, source[i]);
                }
            }
        }

        private void QueueRowIcons(IList<SearchResultRow> rows, CancellationToken token)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                SearchResultRow row = rows[i];
                bool queued = false;
                lock (_iconSync)
                {
                    if (!row.HasIcon && !_iconInFlight.Contains(row))
                    {
                        _iconInFlight.Add(row);
                        queued = true;
                    }
                }

                if (queued)
                {
                    Task pendingIcon = TrackRowIconAsync(row, token);
                }
            }
        }

        private async Task TrackRowIconAsync(SearchResultRow row, CancellationToken token)
        {
            bool entered = false;
            try
            {
                await _rowIconWorkSlots.WaitAsync(token).ConfigureAwait(false);
                entered = true;
                await LoadRowIconAsync(row, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (entered)
                {
                    _rowIconWorkSlots.Release();
                }

                lock (_iconSync)
                {
                    _iconInFlight.Remove(row);
                }
            }
        }

        private static ProjectFileEntry ResolveInstallEntry(object parameter)
        {
            var row = parameter as DetailFileRow;
            if (row != null)
            {
                return row.Entry;
            }

            var item = parameter as VersionPickerItem;
            return item == null ? null : item.Entry;
        }

        public async Task InstallVersionItemAsync(object parameter)
        {
            ProjectFileEntry entry = ResolveInstallEntry(parameter);
            if (entry == null)
            {
                return;
            }

            SearchHit hit = SelectedResult == null ? null : SelectedResult.Hit;
            if (hit != null && CanInstallForSection && CanInstallTarget(entry))
            {
                if (ToastRequested != null)
                {
                    ToastRequested(string.Format(L.ContentUi.InstallAddedToast, hit.Name));
                }

                if (OpenTaskDrawerRequested != null)
                {
                    OpenTaskDrawerRequested();
                }
            }

            await InstallAsync(entry).ConfigureAwait(false);
        }

        private Task RetryDetailsAsync()
        {
            SearchHit hit = SelectedResult == null ? null : SelectedResult.Hit;
            return hit == null ? Task.CompletedTask : OpenDetailsAsync(hit);
        }

        public async Task OpenDetailsAsync(SearchHit hit)
        {
            if (hit == null)
            {
                return;
            }

            IContentProvider provider = FindProvider(hit.Source);
            if (provider == null)
            {
                return;
            }

            int sequence = ++_detailsSequence;
            CancelToken(_detailsCts);
            CancelToken(_detailsIconCts);
            CancelToken(_introCts);
            var cts = new CancellationTokenSource();
            _detailsCts = cts;
            _detailsIconCts = new CancellationTokenSource();
            CancellationToken iconToken = _detailsIconCts.Token;
            SelectedResult = FindRow(hit);
            RaisePropertyChanged("DetailTargetSummary");
            RaisePropertyChanged("DetailNoteText");
            Details = null;
            DetailsIcon = null;
            Files = new List<ProjectFileEntry>();
            DetailGroups = new List<VersionGroup>();
            DetailFileGroups = new List<DetailFileGroup>();
            SelectedFile = null;
            McmodIntro = null;
            DetailsLoadFailed = false;
            DetailErrorText = string.Empty;
            DetailCategoryBadges = new List<ContentCategoryBadge>();
            IsDetailsOpen = true;
            IsLoadingDetails = true;
            VersionLoader loader = IsModpackSection
                ? VersionLoader.Vanilla
                : (_selectedLoader == null || _selectedLoader.IsAll
                    ? (ProjectType == ContentProjectType.Mod && SelectedTarget != null ? SelectedTarget.Loader : VersionLoader.Vanilla)
                    : _selectedLoader.Loader);
            string filterMcVersion = IsModpackSection || ProjectType == ContentProjectType.World
                ? string.Empty
                : (!string.IsNullOrWhiteSpace(_selectedGameVersion == null ? null : _selectedGameVersion.Value)
                    ? _selectedGameVersion.Value
                    : (ProjectType == ContentProjectType.Mod && SelectedTarget != null ? SelectedTarget.McVersion ?? string.Empty : string.Empty));
            try
            {
                Task<ProjectDetails> detailsTask = provider.GetDetailsAsync(hit.ProjectId, cts.Token);
                Task<List<ProjectFileEntry>> filesTask = provider.ListFilesAsync(hit.ProjectId, filterMcVersion, loader, cts.Token);
                await Task.WhenAll(detailsTask, filesTask).ConfigureAwait(false);
                if (sequence != _detailsSequence)
                {
                    return;
                }

                ProjectDetails details = detailsTask.Result;
                List<ProjectFileEntry> files = filesTask.Result;
                ContentTarget pinTarget = IsModpackSection ? null : SelectedTarget;
                IList<VersionGroup> groups = VersionGroup.Build(files, pinTarget);
                IList<DetailFileGroup> fileGroups = DetailFileGroup.Build(files, pinTarget == null ? null : pinTarget.McVersion, SelectDetailFile);
                ProjectFileEntry defaultFile = IsModpackSection || SelectedTarget == null
                    ? (files.Count > 0 ? files[0] : null)
                    : ContentCompatibility.SelectBestCompatible(files, ProjectType, SelectedTarget.McVersion, SelectedTarget.Loader);
                string iconUrl = details != null && !string.IsNullOrEmpty(details.IconUrl) ? details.IconUrl : hit.IconUrl;
                RunOnUi(delegate
                {
                    if (sequence != _detailsSequence)
                    {
                        return;
                    }

                    Details = details;
                    Files = files;
                    SelectedFile = defaultFile;
                    DetailGroups = groups;
                    DetailFileGroups = fileGroups;
                    DetailCategoryBadges = ContentCategoryBadge.Build(
                        details != null && details.Categories.Count > 0 ? details.Categories : hit.Categories);
                    SetStatus(StatusKind.Ready);
                });
                Task pendingIcon = LoadDetailsIconAsync(iconUrl, iconToken);
            }
            catch (OperationCanceledException)
            {
                if (sequence == _detailsSequence)
                {
                    RunOnUi(delegate { SetStatus(StatusKind.Cancelled); });
                }
            }
            catch (Exception ex)
            {
                if (sequence == _detailsSequence)
                {
                    RunOnUi(() =>
                    {
                        SetStatus(StatusKind.DetailsFailed);
                        DetailErrorText = ex.Message;
                        DetailsLoadFailed = true;
                    });
                }
            }
            finally
            {
                if (sequence == _detailsSequence)
                {
                    RunOnUi(delegate { IsLoadingDetails = false; });
                    _detailsCts = null;
                }

                cts.Dispose();
            }
        }

        public void CloseDetails()
        {
            _detailsSequence++;
            _introSequence++;
            CancelToken(_detailsCts);
            CancelToken(_detailsIconCts);
            CancelToken(_introCts);
            IsDetailsOpen = false;
            IsLoadingDetails = false;
            Details = null;
            DetailsIcon = null;
            Files = new List<ProjectFileEntry>();
            DetailGroups = new List<VersionGroup>();
            DetailFileGroups = new List<DetailFileGroup>();
            SelectedFile = null;
            McmodIntro = null;
            DetailsLoadFailed = false;
            DetailErrorText = string.Empty;
        }

        public async Task LoadMcmodIntroAsync()
        {
            ProjectDetails details = Details;
            if (details == null || string.IsNullOrWhiteSpace(details.Name))
            {
                return;
            }

            int sequence = ++_introSequence;
            CancelToken(_introCts);
            var cts = new CancellationTokenSource();
            _introCts = cts;
            McmodIntro = null;
            try
            {
                McmodIntroText intro = await _mcmod.FetchAsync(details.Name, cts.Token).ConfigureAwait(false);
                if (sequence != _introSequence)
                {
                    return;
                }

                RunOnUi(delegate
                {
                    if (sequence != _introSequence)
                    {
                        return;
                    }

                    McmodIntro = intro;
                    SetStatus(intro == null ? StatusKind.McmodIntroUnavailable : StatusKind.Ready);
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                if (sequence == _introSequence)
                {
                    RunOnUi(delegate { SetStatus(StatusKind.McmodIntroUnavailable); });
                }
            }
            finally
            {
                if (sequence == _introSequence)
                {
                    _introCts = null;
                }

                cts.Dispose();
            }
        }

        public string GetSourceLabel(ContentSource source)
        {
            return source == ContentSource.CurseForge ? L.ContentUi.CurseForge : L.ContentUi.Modrinth;
        }

        public void OnNavigatedTo()
        {
            RefreshTargets();
        }

        public void OnNavigatedFrom()
        {
        }

        public void RefreshTargets()
        {
            List<ContentTarget> targets = _targetService.ListTargets() ?? new List<ContentTarget>();
            string previousTarget = _selectedTarget == null ? null : _selectedTarget.Id;
            string previousVersion = _selectedGameVersion == null ? null : _selectedGameVersion.Value;
            Targets = targets;

            ContentTarget selected = null;
            for (int i = 0; i < targets.Count; i++)
            {
                if (string.Equals(targets[i].Id, previousTarget, StringComparison.Ordinal))
                {
                    selected = targets[i];
                    break;
                }
            }

            _selectedTarget = selected ?? (targets.Count > 0 ? targets[0] : null);
            RaisePropertyChanged("SelectedTarget");

            ContentFilterOption allVersion = _gameVersions != null && _gameVersions.Count > 0
                ? _gameVersions[0]
                : new ContentFilterOption(string.Empty, () => L.ContentUi.AllVersions);
            var versions = new List<ContentFilterOption> { allVersion };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ContentFilterOption selectedVersion = versions[0];
            for (int i = 0; i < targets.Count; i++)
            {
                string version = targets[i].McVersion;
                if (string.IsNullOrWhiteSpace(version) || !seen.Add(version))
                {
                    continue;
                }

                string captured = version;
                var option = new ContentFilterOption(version, () => captured);
                versions.Add(option);
                if (string.Equals(version, previousVersion, StringComparison.Ordinal))
                {
                    selectedVersion = option;
                }
            }

            _gameVersions = versions;
            _selectedGameVersion = selectedVersion;
            RaisePropertyChanged("GameVersions");
            RaisePropertyChanged("SelectedGameVersion");
            if (_gameVersionProvider != null)
            {
                Task ignored = RefreshGameVersionsAsync(CancellationToken.None);
            }
            InstallCommand.RaiseCanExecuteChanged();
            InstallVersionItemCommand.RaiseCanExecuteChanged();
            RefreshWorlds();
            RefreshLocalContent();
        }

        private void QueueChineseNames(IList<SearchResultRow> rows, int sequence)
        {
            if (_chineseNameProvider == null || rows == null || rows.Count == 0)
            {
                return;
            }
            var snapshot = new List<SearchResultRow>();
            for (int i = 0; i < rows.Count && i < 24; i++)
            {
                if (rows[i] != null)
                {
                    snapshot.Add(rows[i]);
                }
            }
            var ignored = EnrichChineseNamesSafeAsync(snapshot, sequence);
        }

        private async Task EnrichChineseNamesSafeAsync(List<SearchResultRow> rows, int sequence)
        {
            try
            {
                await Task.Run(async delegate
                {
                    var tasks = new List<Task>();
                    foreach (SearchResultRow row in rows)
                    {
                        if (sequence != _searchSequence)
                        {
                            return;
                        }
                        tasks.Add(EnrichOneChineseNameAsync(row, sequence));
                    }
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                MoonLauncher.Core.Logging.Log.Warn("fill chinese names failed: " + ex.Message);
            }
        }

        private async Task EnrichOneChineseNameAsync(SearchResultRow row, int sequence)
        {
            string key = string.IsNullOrEmpty(row.ProjectId) ? row.Hit.Name : row.ProjectId;
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(row.Hit.Name))
            {
                return;
            }

            string cached;
            if (_chineseNameCache.TryGetValue(key, out cached))
            {
                if (!string.IsNullOrEmpty(cached) && sequence == _searchSequence)
                {
                    string value = cached;
                    RunOnUi(() => row.SetChineseName(value));
                }
                return;
            }

            await _chineseNameThrottle.WaitAsync().ConfigureAwait(false);
            try
            {
                if (sequence != _searchSequence)
                {
                    return;
                }
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
                {
                    string chinese = await _chineseNameProvider(row.Hit.Name, timeout.Token).ConfigureAwait(false);
                    if (_chineseNameCache.Count > 500)
                    {
                        _chineseNameCache.Clear();
                    }
                    _chineseNameCache[key] = chinese ?? string.Empty;
                    if (!string.IsNullOrEmpty(chinese) && sequence == _searchSequence)
                    {
                        string value = chinese;
                        RunOnUi(() => row.SetChineseName(value));
                    }
                }
            }
            catch (Exception ex)
            {
                _chineseNameCache.TryAdd(key, string.Empty);
                if (!(ex is OperationCanceledException))
                {
                    MoonLauncher.Core.Logging.Log.Warn("chinese name lookup failed for " + row.Hit.Name + ": " + ex.Message);
                }
            }
            finally
            {
                _chineseNameThrottle.Release();
            }
        }

        public async Task RefreshGameVersionsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            if (_gameVersionProvider == null)
            {
                return;
            }
            if (System.Threading.Interlocked.CompareExchange(ref _gameVersionsRefreshRunning, 1, 0) != 0)
            {
                return;
            }

            List<VersionEntry> entries;
            try
            {
                entries = await _gameVersionProvider(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (!(ex is OperationCanceledException))
                {
                    MoonLauncher.Core.Logging.Log.Warn("load game versions for content filter failed: " + ex.Message);
                }
                return;
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _gameVersionsRefreshRunning, 0);
            }

            RunOnUi(delegate
            {
                if (entries == null || entries.Count == 0)
                {
                    return;
                }

                string previousValue = _selectedGameVersion == null ? null : _selectedGameVersion.Value;
                var allOption = new ContentFilterOption(string.Empty, () => L.ContentUi.AllVersions);
                var merged = new List<ContentFilterOption> { allOption };
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                ContentFilterOption selectedOption = allOption;
                for (int i = 0; i < entries.Count; i++)
                {
                    string id = entries[i] == null ? null : entries[i].Id;
                    if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                    {
                        continue;
                    }
                    string captured = id;
                    var option = new ContentFilterOption(captured, () => captured);
                    merged.Add(option);
                    if (string.Equals(captured, previousValue, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedOption = option;
                    }
                }
                foreach (ContentTarget target in Targets)
                {
                    string mc = target == null ? null : target.McVersion;
                    if (string.IsNullOrWhiteSpace(mc) || !seen.Add(mc))
                    {
                        continue;
                    }
                    string captured = mc;
                    var option = new ContentFilterOption(captured, () => captured);
                    merged.Add(option);
                    if (string.Equals(captured, previousValue, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedOption = option;
                    }
                }

                _gameVersions = merged;
                _selectedGameVersion = selectedOption;
                RaisePropertyChanged("GameVersions");
                RaisePropertyChanged("SelectedGameVersion");
            });
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Subtitle");
            RaisePropertyChanged("SectionTitle");
            RaisePropertyChanged("SectionDescription");
                RaisePropertyChanged("SearchPlaceholder");
            RaisePropertyChanged("SearchLabel");
            RaisePropertyChanged("SearchHint");
            RaisePropertyChanged("SourceLabel");
            RaisePropertyChanged("TargetLabel");
            RaisePropertyChanged("TargetIndependentHint");
            RaisePropertyChanged("GameVersionLabel");
            RaisePropertyChanged("LoaderLabel");
            RaisePropertyChanged("SortLabel");
            RaisePropertyChanged("DetailsLabel");
            RaisePropertyChanged("CloseLabel");
            RaisePropertyChanged("InstallLabel");
            RaisePropertyChanged("InstallActionLabel");
            RaisePropertyChanged("LoadingLabel");
            RaisePropertyChanged("RetryLabel");
            RaisePropertyChanged("DetailBackLabel");
            RaisePropertyChanged("DetailVersionsTitleLabel");
            RaisePropertyChanged("NoCompatibleFileTitleLabel");
            RaisePropertyChanged("NoCompatibleFileLabel");
            RaisePropertyChanged("DetailsBodyToggleLabel");
            RaisePropertyChanged("CancelLabel");
            RaisePropertyChanged("OpenWebsiteLabel");
            RaisePropertyChanged("McmodIntroLabel");
            RaisePropertyChanged("ImportModpackLabel");
            RaisePropertyChanged("ImportModpackFileLabel");
            RaisePropertyChanged("ImportBrowseLabel");
            RaisePropertyChanged("SelectWorldLabel");
            RaisePropertyChanged("NoWorldsHint");
            RaisePropertyChanged("InstallToLabel");
            RaisePropertyChanged("TargetHint");
            RaisePropertyChanged("SearchPlaceholder");
            RaisePropertyChanged("EmptySearchLabel");
            RaisePropertyChanged("EmptySearchHint");
            RaisePropertyChanged("ExportModpackLabel");
            RaisePropertyChanged("LocalContentLabel");
            RaisePropertyChanged("RefreshLocalLabel");
            RaisePropertyChanged("LocalDialogTitle");
            RaisePropertyChanged("LocalEmptyLabel");
            RaisePropertyChanged("LocalHintLabel");
            RaisePropertyChanged("LocalCloseLabel");
            RaisePropertyChanged("EnableLabel");
            RaisePropertyChanged("DisableLabel");
            RaisePropertyChanged("DeleteLabel");
            RaisePropertyChanged("ExportNameLabel");
            RaisePropertyChanged("ExportVersionLabel");
            RaisePropertyChanged("ExportSummaryLabel");
            RaisePropertyChanged("SourceErrorText");
            RaisePropertyChanged("HasSourceError");
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("Sections");
            RaisePropertyChanged("ResourceSections");
            RaisePropertyChanged("SectionDescription");
                RaisePropertyChanged("SearchPlaceholder");
            RaisePropertyChanged("Sources");
            RaisePropertyChanged("VisibleSources");
            RaisePropertyChanged("LoadMoreLabel");
            RaisePropertyChanged("EndOfResultsLabel");
            RaisePropertyChanged("OpenSavesFolderLabel");
            RaisePropertyChanged("Sorts");
            RaisePropertyChanged("Loaders");
            RaisePropertyChanged("GameVersions");
            RaisePropertyChanged("CategoryLabel");
            RaisePropertyChanged("DetailCategoriesLabel");
            RaisePropertyChanged("Categories");
            RaisePropertyChanged("DetailCategoryBadges");
            RaisePropertyChanged("DetailFileGroups");
            RaisePropertyChanged("PackMcVersionDisplayText");
            RaisePropertyChanged("PackVersionLabelText");
            RaisePropertyChanged("PackInstanceNameLabel");
            RaisePropertyChanged("PackInstanceNameHint");
            PackMcRefreshLabels();
        }

        private async Task<ProviderSearchResult> SearchProviderAsync(
            IContentProvider provider,
            string query,
            string mcVersion,
            ContentProjectType type,
            VersionLoader loader,
            string sort,
            string category,
            int offset,
            CancellationToken cancellationToken)
        {
            try
            {
                ContentSearchPage page = await provider.SearchPageAsync(query, mcVersion, type, loader, sort, category, offset, cancellationToken).ConfigureAwait(false);
                return new ProviderSearchResult
                {
                    Offset = offset,
                    Source = provider.Source,
                    Hits = page == null || page.Hits == null ? new List<SearchHit>() : page.Hits,
                    HasMore = page != null && page.HasMore,
                };
            }
            catch (Exception ex)
            {
                return new ProviderSearchResult { Source = provider.Source, Hits = new List<SearchHit>(), Error = ex };
            }
        }

        private static string SourceName(ContentSource source)
        {
            return source == ContentSource.CurseForge ? L.ContentUi.CurseForge : L.ContentUi.Modrinth;
        }

        private IList<SearchResultRow> SortResults(IList<SearchResultRow> source)
        {
            var sorted = new List<SearchResultRow>(source ?? new List<SearchResultRow>());
            string sort = _selectedSort == null ? ContentSort.Downloads : _selectedSort.Value;

            if (sort == ContentSort.Downloads)
            {
                sorted.Sort(delegate(SearchResultRow left, SearchResultRow right)
                {
                    int downloads = right.Downloads.CompareTo(left.Downloads);
                    return downloads != 0 ? downloads : string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            else if (sort == ContentSort.Updated)
            {
                sorted.Sort(delegate(SearchResultRow left, SearchResultRow right)
                {
                    return CompareByTime(left.Hit.UpdatedAtUtc, right.Hit.UpdatedAtUtc, left.Name, right.Name);
                });
            }
            else if (sort == ContentSort.Newest)
            {
                sorted.Sort(delegate(SearchResultRow left, SearchResultRow right)
                {
                    return CompareByTime(left.Hit.CreatedAtUtc, right.Hit.CreatedAtUtc, left.Name, right.Name);
                });
            }

            return sorted;
        }

        private static int CompareByTime(DateTime? left, DateTime? right, string leftName, string rightName)
        {
            DateTime leftValue = left ?? DateTime.MinValue;
            DateTime rightValue = right ?? DateTime.MinValue;
            int time = rightValue.CompareTo(leftValue);
            return time != 0 ? time : string.Compare(leftName, rightName, StringComparison.CurrentCultureIgnoreCase);
        }

        private static SearchHit ResolveHit(object parameter)
        {
            var row = parameter as SearchResultRow;
            return row != null ? row.Hit : parameter as SearchHit;
        }

        private SearchResultRow FindRow(SearchHit hit)
        {
            if (hit == null)
            {
                return null;
            }

            for (int i = 0; i < _results.Count; i++)
            {
                if (ReferenceEquals(_results[i].Hit, hit))
                {
                    return _results[i];
                }
            }

            return null;
        }

        private async Task LoadRowIconAsync(SearchResultRow row, CancellationToken ct)
        {
            if (row == null || row.HasIcon || _iconService == null || _imageDecoder == null || string.IsNullOrEmpty(row.IconUrl))
            {
                return;
            }

            try
            {
                byte[] source = await _iconService.FetchAsync(row.IconUrl, ct).ConfigureAwait(false);
                if (source == null || source.Length == 0)
                {
                    return;
                }

                byte[] png = await _imageDecoder.DecodeAsync(source, 128).ConfigureAwait(false);
                if (png != null && png.Length > 0 && !ct.IsCancellationRequested)
                {
                    RunOnUi(() =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            row.SetIcon(png);
                        }
                    });
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                MoonLauncher.Core.Logging.Log.Warn("row icon load failed: " + (row == null ? string.Empty : row.IconUrl) + " " + ex.Message);
            }
        }

        private async Task LoadDetailsIconAsync(string url, CancellationToken ct)
        {
            if (_iconService == null || _imageDecoder == null || string.IsNullOrEmpty(url))
            {
                return;
            }

            try
            {
                byte[] source = await _iconService.FetchAsync(url, ct).ConfigureAwait(false);
                if (source == null || source.Length == 0)
                {
                    return;
                }

                byte[] png = await _imageDecoder.DecodeAsync(source, 128).ConfigureAwait(false);
                if (png != null && png.Length > 0 && !ct.IsCancellationRequested)
                {
                    RunOnUi(() =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            DetailsIcon = png;
                        }
                    });
                }
            }
            catch (Exception)
            {
            }
        }

        private async Task<byte[]> ResolveInstallIconPngAsync()
        {
            if (_iconService == null || _imageDecoder == null)
            {
                return null;
            }

            string url = Details != null && !string.IsNullOrEmpty(Details.IconUrl)
                ? Details.IconUrl
                : SelectedResult == null ? null : SelectedResult.IconUrl;
            if (string.IsNullOrEmpty(url))
            {
                return null;
            }

            try
            {
                byte[] source = await _iconService.FetchAsync(url, CancellationToken.None).ConfigureAwait(false);
                if (source == null || source.Length == 0)
                {
                    return null;
                }

                byte[] png = await _imageDecoder.DecodeAsync(source, 128).ConfigureAwait(false);
                return png == null || png.Length == 0 ? null : png;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private IContentProvider FindProvider(ContentSource source)
        {
            for (int i = 0; i < _providers.Count; i++)
            {
                if (_providers[i] != null && _providers[i].Source == source)
                {
                    return _providers[i];
                }
            }

            return null;
        }

        private static bool MatchesSource(ContentSource providerSource, string selected)
        {
            if (string.IsNullOrEmpty(selected))
            {
                return true;
            }

            return selected == "modrinth" ? providerSource == ContentSource.Modrinth : providerSource == ContentSource.CurseForge;
        }

        private void RefreshWorlds()
        {
            if (_targetService == null || _selectedTarget == null)
            {
                Worlds = new List<ContentWorld>();
                SelectedWorld = null;
                return;
            }

            string previous = _selectedWorld == null ? null : _selectedWorld.DirectoryPath;
            List<ContentWorld> worlds = _targetService.ListWorlds(_selectedTarget.Id) ?? new List<ContentWorld>();
            Worlds = worlds;
            ContentWorld selected = null;
            for (int i = 0; i < worlds.Count; i++)
            {
                if (string.Equals(worlds[i].DirectoryPath, previous, StringComparison.Ordinal))
                {
                    selected = worlds[i];
                    break;
                }
            }

            _selectedWorld = selected ?? (worlds.Count > 0 ? worlds[0] : null);
            RaisePropertyChanged("SelectedWorld");
            RaisePropertyChanged("ShowNoWorldsHint");
            InstallCommand.RaiseCanExecuteChanged();
            InstallVersionItemCommand.RaiseCanExecuteChanged();
        }

        private void RequestSearch()
        {
            if (_ready && IsResourceSection && !TryRestoreCachedSearch())
            {
                Task pending = SearchAsync();
            }
        }

        private void RaiseSectionProperties()
        {
            RaisePropertyChanged("SectionTitle");
            RaisePropertyChanged("SectionDescription");
                RaisePropertyChanged("SearchPlaceholder");
            RaisePropertyChanged("IsGameSection");
            RaisePropertyChanged("IsResourceSection");
            RaisePropertyChanged("IsDataPackSection");
            RaisePropertyChanged("IsModpackSection");
            RaisePropertyChanged("ShowTargetPicker");
            RaisePropertyChanged("TargetHint");
            RaisePropertyChanged("ShowLoaderFilter");
            RaisePropertyChanged("ShowGameVersionFilter");
            RaisePropertyChanged("ShowCategoryFilter");
            RaisePropertyChanged("SupportsLocalContent");
            RaisePropertyChanged("IsWorldSection");
            RaisePropertyChanged("VisibleSources");
            RaisePropertyChanged("ProjectType");
            RaisePropertyChanged("ShowNoWorldsHint");
            RaiseEmptyStateChanged();
            InstallCommand.RaiseCanExecuteChanged();
            InstallVersionItemCommand.RaiseCanExecuteChanged();
        }

        private void SetStatus(StatusKind kind, object argument = null)
        {
            _statusKind = kind;
            _statusArgument = argument;
            RaisePropertyChanged("StatusText");
        }

        private static void CancelToken(CancellationTokenSource cts)
        {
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
            }
        }

        private Task ShowError(string message)
        {
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message ?? L.ContentUi.LocalOperationFailed);
        }

        private sealed class SearchCacheEntry
        {
            public List<SearchResultRow> Rows { get; set; }
            public Dictionary<ContentSource, int> Offsets { get; set; }
            public Dictionary<ContentSource, bool> HasMore { get; set; }
            public bool CanLoadMore { get; set; }
        }

        private sealed class ProviderSearchResult
        {
            public int Offset { get; set; }
            public ContentSource Source { get; set; }
            public List<SearchHit> Hits { get; set; }
            public bool HasMore { get; set; }
            public Exception Error { get; set; }
        }

        private enum StatusKind
        {
            Ready,
            NoResults,
            SearchFailed,
            SomeSourcesFailed,
            DetailsFailed,
            InstallSucceeded,
            WorldInstallSucceeded,
            InstallFailed,
            ImportSucceeded,
            ImportFailed,
            ExportSucceeded,
            ExportFailed,
            LocalOperationFailed,
            McmodIntroUnavailable,
            Cancelled,
        }
    }
}
