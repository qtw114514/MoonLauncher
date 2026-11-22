using System;
using System.Collections.Generic;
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
    public sealed partial class ContentViewModel : LocalizedViewModelBase, ISectionAwareViewModel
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

        private readonly List<ContentFilterOption> _sections;
        private readonly IList<ContentFilterOption> _resourceSections;
        private readonly List<ContentFilterOption> _sources;
        private readonly List<ContentFilterOption> _sorts;
        private readonly List<ContentLoaderOption> _loaders;
        private List<ContentFilterOption> _gameVersions;
        private ContentFilterOption _selectedSource;
        private ContentFilterOption _selectedGameVersion;
        private ContentLoaderOption _selectedLoader;
        private ContentFilterOption _selectedSort;
        private string _selectedSection = ContentSection.Mod;
        private string _searchText = string.Empty;
        private IList<SearchHit> _results = new List<SearchHit>();
        private SearchHit _selectedResult;
        private ProjectDetails _details;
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
        private bool _isDetailsOpen;
        private bool _isDetailDialogOpen;
        private bool _isLocalDialogOpen;
        private int _installPercent;
        private int _searchSequence;
        private int _detailsSequence;
        private int _introSequence;
        private CancellationTokenSource _searchCts;
        private CancellationTokenSource _detailsCts;
        private CancellationTokenSource _introCts;
        private CancellationTokenSource _installCts;
        private StatusKind _statusKind;
        private object _statusArgument;
        private bool _ready;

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
            ITaskService tasks = null)
            : base(dispatcher)
        {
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

            _sections = new List<ContentFilterOption>
            {
                new ContentFilterOption(ContentSection.Game, () => L.ContentUi.SectionGame),
                new ContentFilterOption(ContentSection.Mod, () => L.ContentUi.SectionMod),
                new ContentFilterOption(ContentSection.Modpack, () => L.ContentUi.SectionModpack),
                new ContentFilterOption(ContentSection.ResourcePack, () => L.ContentUi.SectionResourcePack),
                new ContentFilterOption(ContentSection.Shader, () => L.ContentUi.SectionShader),
                new ContentFilterOption(ContentSection.DataPack, () => L.ContentUi.SectionDataPack),
            };
            _resourceSections = new List<ContentFilterOption>();
            for (int i = 1; i < _sections.Count; i++)
            {
                _resourceSections.Add(_sections[i]);
            }

            _sources = new List<ContentFilterOption>
            {
                new ContentFilterOption(string.Empty, () => L.ContentUi.AllSources),
                new ContentFilterOption("modrinth", () => L.ContentUi.Modrinth),
                new ContentFilterOption("curseforge", () => L.ContentUi.CurseForge),
            };
            _selectedSource = _sources[0];
            _sorts = new List<ContentFilterOption>
            {
                new ContentFilterOption(ContentSort.Relevance, () => L.ContentUi.SortRelevance),
                new ContentFilterOption(ContentSort.Downloads, () => L.ContentUi.SortDownloads),
                new ContentFilterOption(ContentSort.Updated, () => L.ContentUi.SortUpdated),
                new ContentFilterOption(ContentSort.Newest, () => L.ContentUi.SortNewest),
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

            SelectSectionCommand = new RelayCommand(parameter => SelectSection(parameter as string), null);
            SearchCommand = new AsyncRelayCommand(SearchAsync, () => !IsGameSection);
            OpenDetailsCommand = new AsyncRelayCommand(parameter => OpenDetailsAsync(parameter as SearchHit), parameter => parameter is SearchHit);
            OpenDetailDialogCommand = new RelayCommand(parameter => OpenDetailDialog(parameter as SearchHit), parameter => parameter is SearchHit);
            CloseDetailDialogCommand = new RelayCommand(CloseDetailDialog, null);
            InstallDetailCommand = new AsyncRelayCommand(InstallFromDetailAsync, null);
            InstallHitCommand = new AsyncRelayCommand(parameter => InstallHitAsync(parameter as SearchHit),
                parameter => parameter is SearchHit && SelectedTarget != null && !IsInstalling);
            CloseDetailsCommand = new RelayCommand(CloseDetails, null);
            InstallCommand = new AsyncRelayCommand(InstallSelectedAsync, () => SelectedFile != null && SelectedTarget != null && !IsInstalling);
            CancelInstallCommand = new RelayCommand(CancelInstall, () => IsInstalling);
            LoadMcmodIntroCommand = new AsyncRelayCommand(LoadMcmodIntroAsync, () => Details != null);
            OpenProjectWebsiteCommand = new RelayCommand(OpenProjectWebsite, () => Details != null && !string.IsNullOrEmpty(Details.WebUrl) && _shell != null);
            OpenMcmodWebsiteCommand = new RelayCommand(OpenMcmodWebsite, () => McmodIntro != null && !string.IsNullOrEmpty(McmodIntro.Url) && _shell != null);
            ImportModpackCommand = new AsyncRelayCommand(ImportModpackAsync, () => SelectedTarget != null && !IsImporting);
            OpenImportDialogCommand = new RelayCommand(OpenImportDialog, null);
            CloseImportDialogCommand = new RelayCommand(CloseImportDialog, null);
            ConfirmImportCommand = new AsyncRelayCommand(ConfirmImportAsync, null);
            ExportModpackCommand = new AsyncRelayCommand(ExportModpackAsync, () => SelectedTarget != null && !IsExporting);
            RefreshTargetsCommand = new AsyncRelayCommand(RefreshTargetsAsync, null);
            RefreshLocalCommand = new AsyncRelayCommand(RefreshLocalContentAsync, null);
            ToggleLocalCommand = new AsyncRelayCommand(ToggleLocalAsync, parameter => parameter is LocalModItem);
            DeleteLocalCommand = new AsyncRelayCommand(parameter => DeleteLocalAsync(parameter as LocalModItem), parameter => parameter is LocalModItem);
            OpenLocalDialogCommand = new AsyncRelayCommand(OpenLocalDialogAsync, null);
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
            ITaskService tasks = null)
            : this(
                dispatcher,
                providers,
                new CoreContentTargetService(repo, settings),
                new CoreContentInstaller(downloader),
                new CoreContentLocalService(),
                new CoreModpackService(importer, exporter),
                new CoreMcmodIntroService(mcmod),
                filePicker,
                dialogs,
                shell,
                null,
                tasks)
        {
        }

        public RelayCommand SelectSectionCommand { get; private set; }
        public AsyncRelayCommand SearchCommand { get; private set; }
        public AsyncRelayCommand OpenDetailsCommand { get; private set; }
        public RelayCommand OpenDetailDialogCommand { get; private set; }
        public RelayCommand CloseDetailDialogCommand { get; private set; }
        public AsyncRelayCommand InstallDetailCommand { get; private set; }

        public AsyncRelayCommand InstallHitCommand { get; private set; }

        public bool IsDetailDialogOpen
        {
            get { return _isDetailDialogOpen; }
            private set
            {
                if (_isDetailDialogOpen == value)
                {
                    return;
                }

                _isDetailDialogOpen = value;
                RaisePropertyChanged("IsDetailDialogOpen");
            }
        }

        public string DetailDialogTitle { get { return L.ContentUi.DetailTitle; } }
        public string DetailDownloadsLabel { get { return L.ContentUi.DetailDownloads; } }
        public string DetailVersionsLabel { get { return L.ContentUi.DetailVersions; } }
        public string DetailLoaderLabel { get { return L.ContentUi.DetailLoader; } }
        public string DetailUpdatedLabel { get { return L.ContentUi.DetailUpdated; } }
        public string DetailNoteFormat { get { return L.ContentUi.DetailNoteFormat; } }
        public string DetailCloseLabel { get { return L.ContentUi.Close; } }
        public string DetailInstallLabel { get { return L.ContentUi.Install; } }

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
        public RelayCommand OpenMcmodWebsiteCommand { get; private set; }
        public AsyncRelayCommand ImportModpackCommand { get; private set; }
        public RelayCommand OpenImportDialogCommand { get; private set; }
        public RelayCommand CloseImportDialogCommand { get; private set; }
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
                RaisePropertyChanged("ImportPackPath");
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

        public string ImportDialogTitle { get { return L.ContentUi.ImportDialogTitle; } }
        public string ImportPathLabel { get { return L.ContentUi.ImportPathLabel; } }
        public string ImportPathHint { get { return L.ContentUi.ImportPathHint; } }
        public string ImportPathPlaceholder { get { return L.ContentUi.ImportPathPlaceholder; } }
        public string ImportPathRequired { get { return L.ContentUi.ImportPathRequired; } }
        public string ImportCancelLabel { get { return L.ContentUi.ImportCancel; } }
        public string ImportConfirmLabel { get { return L.ContentUi.ImportConfirm; } }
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
        public string CancelLabel { get { return L.ContentUi.Cancel; } }
        public string OpenWebsiteLabel { get { return L.ContentUi.OpenWebsite; } }
        public string McmodIntroLabel { get { return L.ContentUi.McmodIntro; } }
        public string ImportModpackLabel { get { return L.ContentUi.ImportModpack; } }
        public string ImportModpackFileLabel { get { return L.ContentUi.ImportModpackFile; } }
        public string InstallToLabel { get { return L.ContentUi.InstallTo; } }
        public string TargetHint { get { return L.ContentUi.TargetHint; } }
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
                    default:
                        return L.ContentUi.DescriptionMod;
                }
            }
        }

        public bool IsGameSection { get { return SelectedSection == ContentSection.Game; } }
        public bool IsResourceSection { get { return !IsGameSection; } }
        public bool IsDataPackSection { get { return SelectedSection == ContentSection.DataPack; } }
        public bool ShowLoaderFilter { get { return SelectedSection == ContentSection.Mod || SelectedSection == ContentSection.Modpack; } }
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
                && section != ContentSection.DataPack)
            {
                return;
            }

            if (SelectedSection == section)
            {
                return;
            }

            CloseDetails();
            _searchSequence++;
            CancelToken(_searchCts);
            IsSearching = false;
            SelectedSection = section;
            for (int i = 0; i < _sections.Count; i++)
            {
                _sections[i].IsSelected = _sections[i].Value == section;
            }

            RefreshWorlds();
            RefreshLocalContent();
            SearchCommand.RaiseCanExecuteChanged();
            if (_ready && IsResourceSection)
            {
                Task pending = SearchAsync();
            }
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
                RaisePropertyChanged("SelectedTarget");
                InstallCommand.RaiseCanExecuteChanged();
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
            }
        }

        public bool HasWorlds { get { return Worlds.Count > 0; } }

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
                RefreshLocalContent();
            }
        }

        public IList<SearchHit> Results
        {
            get { return _results; }
            private set
            {
                _results = value ?? new List<SearchHit>();
                RaisePropertyChanged("Results");
                RaisePropertyChanged("HasResults");
                RaisePropertyChanged("IsResultEmpty");
            }
        }

        public bool HasResults { get { return Results.Count > 0; } }
        public bool IsResultEmpty { get { return IsResourceSection && !IsSearching && !HasResults; } }

        public SearchHit SelectedResult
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
                RaisePropertyChanged("Details");
                LoadMcmodIntroCommand.RaiseCanExecuteChanged();
                OpenProjectWebsiteCommand.RaiseCanExecuteChanged();
            }
        }

        public IList<ProjectFileEntry> Files
        {
            get { return _files; }
            private set
            {
                _files = value ?? new List<ProjectFileEntry>();
                RaisePropertyChanged("Files");
                RaisePropertyChanged("HasFiles");
            }
        }

        public bool HasFiles { get { return Files.Count > 0; } }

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
                RaisePropertyChanged("SelectedFile");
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
                RaisePropertyChanged("IsResultEmpty");
            }
        }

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

            int sequence = ++_searchSequence;
            CancelToken(_searchCts);
            var cts = new CancellationTokenSource();
            _searchCts = cts;
            IsSearching = true;
            ContentProjectType type = ProjectType;
            string mcVersion = _selectedGameVersion == null ? string.Empty : _selectedGameVersion.Value;
            VersionLoader loader = _selectedLoader == null || _selectedLoader.IsAll ? VersionLoader.Vanilla : _selectedLoader.Loader;
            string source = _selectedSource == null ? string.Empty : _selectedSource.Value;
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
                if (provider != null && MatchesSource(provider.Source, source))
                {
                    selectedProviders.Add(provider);
                }
            }

            var tasks = new List<Task<ProviderSearchResult>>(selectedProviders.Count);
            for (int i = 0; i < selectedProviders.Count; i++)
            {
                tasks.Add(SearchProviderAsync(selectedProviders[i], query, mcVersion, type, loader, cts.Token));
            }

            try
            {
                ProviderSearchResult[] responses = await Task.WhenAll(tasks).ConfigureAwait(false);
                if (sequence != _searchSequence)
                {
                    return;
                }

                var merged = new List<SearchHit>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                int failures = 0;
                for (int i = 0; i < responses.Length; i++)
                {
                    ProviderSearchResult response = responses[i];
                    if (response.Error != null)
                    {
                        failures++;
                        continue;
                    }

                    for (int j = 0; j < response.Hits.Count; j++)
                    {
                        SearchHit hit = response.Hits[j];
                        if (hit == null)
                        {
                            continue;
                        }

                        string key = ((int)hit.Source).ToString() + ":" + (hit.ProjectId ?? string.Empty);
                        if (seen.Add(key))
                        {
                            merged.Add(hit);
                        }
                    }
                }

                Results = SortResults(merged);
                if (failures == responses.Length && responses.Length > 0)
                {
                    SetStatus(StatusKind.SearchFailed);
                }
                else if (failures > 0)
                {
                    SetStatus(StatusKind.SomeSourcesFailed);
                }
                else if (Results.Count == 0)
                {
                    SetStatus(StatusKind.NoResults);
                }
                else
                {
                    SetStatus(StatusKind.Ready);
                }
            }
            catch (OperationCanceledException)
            {
                if (sequence == _searchSequence)
                {
                    SetStatus(StatusKind.Cancelled);
                }
            }
            catch (Exception)
            {
                if (sequence == _searchSequence)
                {
                    Results = new List<SearchHit>();
                    SetStatus(StatusKind.SearchFailed);
                }
            }
            finally
            {
                if (sequence == _searchSequence)
                {
                    IsSearching = false;
                    _searchCts = null;
                }

                cts.Dispose();
            }
        }

        public void OpenDetailDialog(SearchHit hit)
        {
            if (hit == null)
            {
                return;
            }

            SelectedResult = hit;
            IsDetailDialogOpen = true;
            RaisePropertyChanged("DetailTargetSummary");
            RaisePropertyChanged("DetailNoteText");
            Task prefetch = OpenDetailsAsync(hit);
        }

        public void CloseDetailDialog()
        {
            IsDetailDialogOpen = false;
        }

        private async Task InstallFromDetailAsync()
        {
            SearchHit hit = SelectedResult;
            if (hit == null)
            {
                return;
            }

            IsDetailDialogOpen = false;
            if (ToastRequested != null)
            {
                ToastRequested(string.Format(L.ContentUi.InstallAddedToast, hit.Name));
            }

            if (OpenTaskDrawerRequested != null)
            {
                OpenTaskDrawerRequested();
            }

            if (SelectedFile == null)
            {
                await OpenDetailsAsync(hit).ConfigureAwait(false);
            }

            if (SelectedFile != null)
            {
                await InstallSelectedAsync().ConfigureAwait(false);
            }
        }

        public async Task InstallHitAsync(SearchHit hit)
        {
            if (hit == null || SelectedTarget == null || IsInstalling)
            {
                return;
            }

            IContentProvider provider = FindProvider(hit.Source);
            if (provider == null)
            {
                return;
            }

            SelectedResult = hit;
            if (ToastRequested != null)
            {
                ToastRequested(string.Format(L.ContentUi.InstallAddedToast, hit.Name));
            }

            if (OpenTaskDrawerRequested != null)
            {
                OpenTaskDrawerRequested();
            }

            ContentTarget target = SelectedTarget;
            ProjectFileEntry file = null;
            try
            {
                List<ProjectFileEntry> files = await provider.ListFilesAsync(
                    hit.ProjectId,
                    target.McVersion ?? string.Empty,
                    target.Loader,
                    CancellationToken.None).ConfigureAwait(false);
                if (files != null && files.Count > 0)
                {
                    file = files[0];
                }
            }
            catch (Exception ex)
            {
                await ShowError(ex.Message).ConfigureAwait(false);
                return;
            }

            if (file == null)
            {
                await ShowError(L.ContentUi.NoCompatibleFile).ConfigureAwait(false);
                return;
            }

            await InstallAsync(file).ConfigureAwait(false);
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
            CancelToken(_introCts);
            var cts = new CancellationTokenSource();
            _detailsCts = cts;
            SelectedResult = hit;
            Details = null;
            Files = new List<ProjectFileEntry>();
            SelectedFile = null;
            McmodIntro = null;
            IsDetailsOpen = true;
            IsLoadingDetails = true;
            string mcVersion = _selectedGameVersion == null ? string.Empty : _selectedGameVersion.Value;
            VersionLoader loader = _selectedLoader == null || _selectedLoader.IsAll ? VersionLoader.Vanilla : _selectedLoader.Loader;

            try
            {
                Task<ProjectDetails> detailsTask = provider.GetDetailsAsync(hit.ProjectId, cts.Token);
                Task<List<ProjectFileEntry>> filesTask = provider.ListFilesAsync(hit.ProjectId, mcVersion, loader, cts.Token);
                await Task.WhenAll(detailsTask, filesTask).ConfigureAwait(false);
                if (sequence != _detailsSequence)
                {
                    return;
                }

                Details = await detailsTask.ConfigureAwait(false);
                Files = await filesTask.ConfigureAwait(false);
                SelectedFile = Files.Count > 0 ? Files[0] : null;
                SetStatus(StatusKind.Ready);
            }
            catch (OperationCanceledException)
            {
                if (sequence == _detailsSequence)
                {
                    SetStatus(StatusKind.Cancelled);
                }
            }
            catch (Exception ex)
            {
                if (sequence == _detailsSequence)
                {
                    SetStatus(StatusKind.DetailsFailed);
                    await ShowError(ex.Message).ConfigureAwait(false);
                }
            }
            finally
            {
                if (sequence == _detailsSequence)
                {
                    IsLoadingDetails = false;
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
            CancelToken(_introCts);
            IsDetailsOpen = false;
            IsLoadingDetails = false;
            Details = null;
            Files = new List<ProjectFileEntry>();
            SelectedFile = null;
            McmodIntro = null;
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

                McmodIntro = intro;
                SetStatus(intro == null ? StatusKind.McmodIntroUnavailable : StatusKind.Ready);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                if (sequence == _introSequence)
                {
                    SetStatus(StatusKind.McmodIntroUnavailable);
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

            var versions = new List<ContentFilterOption>
            {
                new ContentFilterOption(string.Empty, () => L.ContentUi.AllVersions),
            };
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
            InstallCommand.RaiseCanExecuteChanged();
            RefreshWorlds();
            RefreshLocalContent();
        }

        protected override void RefreshLocalized()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Subtitle");
            RaisePropertyChanged("SectionTitle");
            RaisePropertyChanged("SectionDescription");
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
            RaisePropertyChanged("CancelLabel");
            RaisePropertyChanged("OpenWebsiteLabel");
            RaisePropertyChanged("McmodIntroLabel");
            RaisePropertyChanged("ImportModpackLabel");
            RaisePropertyChanged("ImportModpackFileLabel");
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
            RaisePropertyChanged("StatusText");
            RaisePropertyChanged("Sections");
            RaisePropertyChanged("SectionDescription");
            RaisePropertyChanged("Sources");
            RaisePropertyChanged("Sorts");
            RaisePropertyChanged("Loaders");
            RaisePropertyChanged("GameVersions");
        }

        private async Task<ProviderSearchResult> SearchProviderAsync(
            IContentProvider provider,
            string query,
            string mcVersion,
            ContentProjectType type,
            VersionLoader loader,
            CancellationToken cancellationToken)
        {
            try
            {
                List<SearchHit> hits = await provider.SearchAsync(query, mcVersion, type, loader, cancellationToken).ConfigureAwait(false);
                return new ProviderSearchResult { Hits = hits ?? new List<SearchHit>() };
            }
            catch (Exception ex)
            {
                return new ProviderSearchResult { Hits = new List<SearchHit>(), Error = ex };
            }
        }

        private IList<SearchHit> SortResults(IList<SearchHit> source)
        {
            var sorted = new List<SearchHit>(source ?? new List<SearchHit>());
            if (_selectedSort != null && _selectedSort.Value == ContentSort.Downloads)
            {
                sorted.Sort(delegate(SearchHit left, SearchHit right)
                {
                    int downloads = right.Downloads.CompareTo(left.Downloads);
                    return downloads != 0 ? downloads : string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }

            return sorted;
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
        }

        private void RequestSearch()
        {
            if (_ready && IsResourceSection)
            {
                Task pending = SearchAsync();
            }
        }

        private void RaiseSectionProperties()
        {
            RaisePropertyChanged("SectionTitle");
            RaisePropertyChanged("SectionDescription");
            RaisePropertyChanged("IsGameSection");
            RaisePropertyChanged("IsResourceSection");
            RaisePropertyChanged("IsDataPackSection");
            RaisePropertyChanged("ShowLoaderFilter");
            RaisePropertyChanged("SupportsLocalContent");
            RaisePropertyChanged("ProjectType");
            RaisePropertyChanged("IsResultEmpty");
        }

        private void SetStatus(StatusKind kind, object argument = null)
        {
            _statusKind = kind;
            _statusArgument = argument;
            RaisePropertyChanged("StatusText");
        }

        private static void CancelToken(CancellationTokenSource cts)
        {
            if (cts != null)
            {
                cts.Cancel();
            }
        }

        private Task ShowError(string message)
        {
            return _dialogs.ShowMessageAsync(L.Ui.ErrorTitle, message ?? L.ContentUi.LocalOperationFailed);
        }

        private sealed class ProviderSearchResult
        {
            public List<SearchHit> Hits { get; set; }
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
