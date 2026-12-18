using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class LoaderSelectionViewModel : ViewModelBase
    {
        private const int CollapsedVersionCount = 8;

        private readonly IInstallService _installService;
        private readonly List<LoaderCardViewModel> _allCards;
        private string _mcVersion = string.Empty;
        private VersionLoader _currentInstalledLoader = VersionLoader.Vanilla;
        private string _currentLoaderVersion;
        private LoaderCardViewModel _selectedCard;
        private LoaderCardViewModel _expandedCard;
        private string _versionSearchText = string.Empty;
        private bool _showAllVersions;
        private bool _isLoading;
        private bool _selectionTouched;
        private int _loadSeq;
        private List<LoaderVersionItemViewModel> _optiFineVersions = new List<LoaderVersionItemViewModel>();
        private LoaderVersionItemViewModel _selectedOptiFineVersion;
        private LoaderVersionItemViewModel _selectedVersion;
        private bool _isExistingInstance;
        private VersionLoader _initialMainLoader = VersionLoader.Vanilla;
        private string _initialMainVersion;
        private bool _initialWithOptiFine;
        private string _initialOptiFineVersion;
        private string _initialOptiFineLabel;
        private bool _initialWithFabricApi = true;
        private bool _initialWithQsl = true;
        private bool _initialWithLiteLoader;

        public LoaderSelectionViewModel(IInstallService installService)
        {
            _installService = installService ?? throw new ArgumentNullException("installService");
            _allCards = new List<LoaderCardViewModel>
            {
                new LoaderCardViewModel(VersionLoader.Vanilla, () => L.Versions.LoaderVanilla, () => L.Versions.LoaderDescVanilla),
                new LoaderCardViewModel(VersionLoader.Forge, () => L.Versions.LoaderForge, () => L.Versions.LoaderDescForge),
                new LoaderCardViewModel(VersionLoader.NeoForge, () => L.Versions.LoaderNeoForge, () => L.Versions.LoaderDescNeoForge),
                new LoaderCardViewModel(VersionLoader.Fabric, () => L.Versions.LoaderFabric, () => L.Versions.LoaderDescFabric),
                new LoaderCardViewModel(VersionLoader.Quilt, () => L.Versions.LoaderQuilt, () => L.Versions.LoaderDescQuilt),
                new LoaderCardViewModel(VersionLoader.LiteLoader, () => L.Versions.LoaderLiteLoader, () => L.Versions.LoaderDescLiteLoader),
                new LoaderCardViewModel(VersionLoader.OptiFine, () => L.Versions.LoaderOptiFine, () => L.Versions.LoaderDescOptiFine),
            };
            foreach (LoaderCardViewModel card in _allCards)
            {
                card.AddOnChanged += (sender, args) => NotifyAddOnChanged();
            }

            SelectLoaderCommand = new RelayCommand(parameter => SelectMainLoader(parameter as LoaderCardViewModel), null);
            ToggleCardCommand = new RelayCommand(parameter => ToggleCard(parameter as LoaderCardViewModel), null);
            ToggleShowAllCommand = new RelayCommand(() => { ShowAllVersions = !ShowAllVersions; }, null);
            ToggleShowAllOptiFineCommand = new RelayCommand(() => { ShowAllOptiFineVersions = !ShowAllOptiFineVersions; }, null);
            RetryCommand = new AsyncRelayCommand(() => LoadAsync(_mcVersion, SelectedMainLoader, BuildOptions(), _currentInstalledLoader != VersionLoader.Vanilla, _currentLoaderVersion), null);
            ClearCardCommand = new RelayCommand(parameter => ClearCard(parameter as LoaderCardViewModel), null);
            UndoCardCommand = new RelayCommand(parameter => UndoCard(parameter as LoaderCardViewModel), null);
            UndoAllChangesCommand = new RelayCommand(UndoAllChanges, () => HasPendingChanges);
        }

        public event EventHandler SelectionChanged;

        public RelayCommand SelectLoaderCommand { get; private set; }

        public RelayCommand ToggleCardCommand { get; private set; }

        public RelayCommand ToggleShowAllCommand { get; private set; }

        public RelayCommand ToggleShowAllOptiFineCommand { get; private set; }

        public AsyncRelayCommand RetryCommand { get; private set; }

        public RelayCommand ClearCardCommand { get; private set; }

        public RelayCommand UndoCardCommand { get; private set; }

        public RelayCommand UndoAllChangesCommand { get; private set; }

        public string CardRemoveText { get { return L.Versions.CardRemove; } }

        public string CardUndoText { get { return L.Versions.CardUndo; } }

        public string UndoAllChangesText { get { return L.Versions.UndoAllLoaderChanges; } }

        public bool IsEditMode { get { return _isExistingInstance; } }

        public bool HasPendingChanges { get; private set; }

        public string PendingSummaryText { get; private set; } = string.Empty;

        public bool HasPendingSummary { get { return !string.IsNullOrEmpty(PendingSummaryText); } }

        public IList<LoaderCardViewModel> Cards { get { return _allCards; } }

        public string McVersion
        {
            get { return _mcVersion; }
        }

        public string GameIconAsset { get; private set; } = GameVersionIcons.ReleaseAsset;

        public string RowCanAddText { get { return L.Versions.RowCanAdd; } }

        public string LoadingText { get { return L.Versions.VersionsLoading; } }

        public string LoadFailedText { get { return L.Versions.VersionsLoadFailed; } }

        public string SearchHintText { get { return L.Versions.SearchLoaderVersions; } }

        public string FabricApiLabel { get { return L.Versions.DialogFabricApi; } }

        public string FabricApiHint { get { return L.Versions.DialogFabricApiHint; } }

        public string QslLabel { get { return L.Versions.DialogQslLabel; } }

        public string QslHint { get { return L.Versions.DialogQslHint; } }

        public string OptiFineLabel { get { return L.Versions.DialogOptiFineLabel; } }

        public string LiteLoaderLabel { get { return L.Versions.DialogLiteLoaderLabel; } }

        public string LiteLoaderHint { get { return L.Versions.DialogLiteLoaderHint; } }

        public string RetryLabel { get { return L.Versions.Retry; } }

        public string SelectedBadgeText { get { return L.Versions.BadgeSelected; } }

        public bool IsLoading
        {
            get { return _isLoading; }
            private set { if (_isLoading != value) { _isLoading = value; RaisePropertyChanged("IsLoading"); } }
        }

        public LoaderCardViewModel SelectedCard
        {
            get { return _selectedCard; }
            private set { if (!ReferenceEquals(_selectedCard, value)) { _selectedCard = value; RaisePropertyChanged("SelectedCard"); } }
        }

        public LoaderCardViewModel ExpandedCard
        {
            get { return _expandedCard; }
            private set
            {
                if (ReferenceEquals(_expandedCard, value))
                {
                    return;
                }

                _expandedCard = value;
                for (int i = 0; i < _allCards.Count; i++)
                {
                    _allCards[i].IsExpanded = ReferenceEquals(_allCards[i], value);
                }

                RaisePropertyChanged("ExpandedCard");
                RaisePropertyChanged("HasExpandedCard");
                ShowAllVersions = false;
                VersionSearchText = string.Empty;
            }
        }

        public bool HasExpandedCard
        {
            get { return _expandedCard != null; }
        }

        public bool ShowAllVersions
        {
            get { return _showAllVersions; }
            set
            {
                if (_showAllVersions == value)
                {
                    return;
                }

                _showAllVersions = value;
                RaisePropertyChanged("ShowAllVersions");
                RaisePropertyChanged("ToggleShowAllText");
                RefreshVisibleVersions();
            }
        }

        public string ToggleShowAllText
        {
            get { return ShowAllVersions ? L.Versions.CollapseVersions : string.Format(L.Versions.ShowAllVersions, FilteredVersions().Count); }
        }

        public string VersionSearchText
        {
            get { return _versionSearchText; }
            set
            {
                if (string.Equals(_versionSearchText, value, StringComparison.Ordinal))
                {
                    return;
                }

                _versionSearchText = value ?? string.Empty;
                RaisePropertyChanged("VersionSearchText");
                RefreshVisibleVersions();
            }
        }

        public List<LoaderVersionItemViewModel> VisibleVersions { get; private set; } = new List<LoaderVersionItemViewModel>();

        public LoaderVersionItemViewModel SelectedVersion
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
                RefreshOptiFineOrdering();
                RaiseSelectionChanged();
            }
        }

        public bool HasMainVersions
        {
            get { return _selectedCard != null && _selectedCard.Loader != VersionLoader.Vanilla; }
        }

        public List<LoaderVersionItemViewModel> OptiFineVersions
        {
            get { return _optiFineVersions; }
            private set { _optiFineVersions = value; RaisePropertyChanged("OptiFineVersions"); }
        }

        public LoaderVersionItemViewModel SelectedOptiFineVersion
        {
            get { return _selectedOptiFineVersion; }
            set
            {
                if (ReferenceEquals(_selectedOptiFineVersion, value))
                {
                    return;
                }

                _selectedOptiFineVersion = value;
                RaisePropertyChanged("SelectedOptiFineVersion");
                if (value != null && _selectedCard != null && _selectedCard.Loader == VersionLoader.Forge)
                {
                    LoaderVersionItemViewModel match = _selectedCard.Versions.FirstOrDefault(v =>
                        v.Value != null && LoaderVersionInfo.IsForgeCompatible(v.Value, value.CompatibleForgeVersion));
                    if (match != null && !ReferenceEquals(match, _selectedVersion))
                    {
                        _selectedVersion = match;
                        RaisePropertyChanged("SelectedVersion");
                        RefreshOptiFineOrdering();
                    }
                }

                RefreshRowStatuses();
                RaiseSelectionChanged();
            }
        }

        public bool ShowOptiFineVersionPicker
        {
            get { return _selectedCard != null && _selectedCard.WithOptiFine && _selectedCard.CanOptiFine && OptiFineVersions.Count > 0; }
        }

        private string _optiFineSearchText = string.Empty;
        private bool _showAllOptiFineVersions;

        public List<LoaderVersionItemViewModel> VisibleOptiFineVersions { get; private set; } = new List<LoaderVersionItemViewModel>();

        public string OptiFineSearchText
        {
            get { return _optiFineSearchText; }
            set
            {
                if (string.Equals(_optiFineSearchText, value, StringComparison.Ordinal))
                {
                    return;
                }

                _optiFineSearchText = value ?? string.Empty;
                RaisePropertyChanged("OptiFineSearchText");
                RefreshVisibleOptiFineVersions();
            }
        }

        public bool ShowAllOptiFineVersions
        {
            get { return _showAllOptiFineVersions; }
            set
            {
                if (_showAllOptiFineVersions == value)
                {
                    return;
                }

                _showAllOptiFineVersions = value;
                RaisePropertyChanged("ShowAllOptiFineVersions");
                RaisePropertyChanged("ToggleAllOptiFineText");
                RefreshVisibleOptiFineVersions();
            }
        }

        public string ToggleAllOptiFineText
        {
            get
            {
                int count = FilterOptiFineVersions().Count;
                return ShowAllOptiFineVersions ? L.Versions.CollapseVersions : string.Format(L.Versions.ShowAllVersions, count);
            }
        }

        public bool HasMultipleOptiFineVersions
        {
            get { return OptiFineVersions.Count > 1; }
        }

        public string SelectionSummary
        {
            get
            {
                if (_selectedCard == null)
                {
                    return _mcVersion;
                }

                string text = _selectedCard.Loader == VersionLoader.Vanilla
                    ? _mcVersion
                    : _mcVersion + " " + _selectedCard.Label;
                if (_selectedCard.WithOptiFine && _selectedCard.CanOptiFine)
                {
                    text += " + OptiFine";
                }

                if (_selectedCard.WithLiteLoader && _selectedCard.ShowLiteLoader)
                {
                    text += " + LiteLoader";
                }

                return text;
            }
        }

        public bool HasWarning
        {
            get { return !string.IsNullOrEmpty(WarningText); }
        }

        public bool HasLoadFailure
        {
            get { return _allCards.Any(c => c.IsFailed); }
        }

        public string WarningText
        {
            get
            {
                if (_selectedCard == null)
                {
                    return string.Empty;
                }

                if (_selectedCard.WithOptiFine && _selectedCard.CanOptiFine
                    && (_selectedCard.Loader == VersionLoader.Fabric || _selectedCard.Loader == VersionLoader.Quilt))
                {
                    return L.Versions.WarningNotRecommendedCombo;
                }

                if (_selectedCard.Loader == VersionLoader.Forge && _selectedCard.WithLiteLoader)
                {
                    return L.Versions.WarningNotRecommendedCombo;
                }

                return string.Empty;
            }
        }

        public VersionLoader SelectedMainLoader
        {
            get { return _selectedCard == null ? VersionLoader.Vanilla : _selectedCard.Loader; }
        }

        public async Task LoadAsync(
            string mcVersion,
            VersionLoader initialLoader,
            LoaderInstallOptions initialOptions,
            bool isExistingInstance,
            string currentLoaderVersion,
            VersionEntry gameEntry = null)
        {
            int seq = ++_loadSeq;
            string nextMcVersion = mcVersion ?? string.Empty;
            if (!string.Equals(_mcVersion, nextMcVersion, StringComparison.Ordinal))
            {
                _mcVersion = nextMcVersion;
                RaisePropertyChanged("McVersion");
            }

            _currentInstalledLoader = initialLoader;
            _currentLoaderVersion = currentLoaderVersion;
            _isExistingInstance = isExistingInstance;
            RaisePropertyChanged("IsEditMode");
            _selectionTouched = false;
            bool modernRuntime = IsModern(mcVersion);
            string gameIcon = GameVersionIcons.AssetForEntry(gameEntry);
            if (!string.Equals(GameIconAsset, gameIcon, StringComparison.Ordinal))
            {
                GameIconAsset = gameIcon;
                RaisePropertyChanged("GameIconAsset");
            }

            IsLoading = true;
            foreach (LoaderCardViewModel card in _allCards)
            {
                card.Versions = new List<LoaderVersionItemViewModel>();
                card.IsFailed = false;
                card.FailureMessage = null;
                card.IsAvailable = card.Loader != VersionLoader.LiteLoader || !modernRuntime;
                card.WithOptiFine = false;
                card.WithLiteLoader = false;
                card.IsExpanded = false;
                card.RowValueText = string.Empty;
                card.HasRowValue = false;
                card.CanClear = false;
                card.CanUndo = false;
            }

            var queries = new Dictionary<VersionLoader, Task<List<LoaderVersionInfo>>>();
            foreach (LoaderCardViewModel card in _allCards)
            {
                if (!card.IsAvailable || !card.IsMainLoader || card.Loader == VersionLoader.Vanilla)
                {
                    continue;
                }

                queries[card.Loader] = SafeListAsync(card, mcVersion);
            }

            Task<List<LoaderVersionInfo>> optiFineTask = SafeListAsync(_allCards.First(c => c.Loader == VersionLoader.OptiFine), mcVersion);

            await Task.WhenAll(queries.Values.Concat(new[] { optiFineTask })).ConfigureAwait(false);
            List<LoaderVersionInfo> optiFineList = optiFineTask.Result;
            if (seq != _loadSeq)
            {
                return;
            }

            foreach (var pair in queries)
            {
                LoaderCardViewModel card = _allCards.First(c => c.Loader == pair.Key);
                List<LoaderVersionInfo> list = pair.Value.Result;
                card.IsFailed = list == null;
                card.IsAvailable = list == null || list.Count > 0;
                if (list != null)
                {
                    card.Versions = BuildVersionItems(card.Loader, list, isExistingInstance && card.Loader == initialLoader ? currentLoaderVersion : null);
                }
            }
            RaisePropertyChanged("HasLoadFailure");

            ConfigureAddOns(modernRuntime);
            OptiFineVersions = BuildOptiFineItems(optiFineList, null);

            LoaderCardViewModel initial = _selectionTouched && _selectedCard != null && _selectedCard.IsMainLoader
                ? _selectedCard
                : (_allCards.FirstOrDefault(c => c.Loader == initialLoader && c.IsMainLoader && c.IsAvailable) ?? _allCards[0]);
            if (initial.Loader == VersionLoader.Vanilla && initialOptions != null && initialOptions.WithOptiFine && !modernRuntime)
            {
                initial = _allCards[0];
                initial.WithOptiFine = true;
                initial.WithLiteLoader = false;
            }

            ApplyInitialOptions(initial, initialOptions);
            foreach (LoaderCardViewModel card in _allCards)
            {
                card.IsSelected = ReferenceEquals(card, initial);
            }

            SelectedCard = initial;
            ExpandedCard = initial;
            RefreshVisibleVersions();
            RefreshOptiFineOrdering();
            OptiFineCard.IsSelected = initial.WithOptiFine && initial.CanOptiFine;
            IsLoading = false;
            CaptureBaseline();
            RefreshRowStatuses();
            RaiseSelectionChanged();
        }

        private void CaptureBaseline()
        {
            _initialMainLoader = SelectedMainLoader;
            _initialMainVersion = _initialMainLoader == VersionLoader.Vanilla ? null : SelectedLoaderVersionValue;
            _initialWithOptiFine = OptiFineCard.IsSelected;
            _initialOptiFineVersion = _initialWithOptiFine && _selectedOptiFineVersion != null ? _selectedOptiFineVersion.Value : null;
            _initialOptiFineLabel = _initialWithOptiFine && _selectedOptiFineVersion != null ? _selectedOptiFineVersion.Label : null;
            _initialWithFabricApi = _allCards.First(c => c.Loader == VersionLoader.Fabric).WithFabricApi;
            _initialWithQsl = _allCards.First(c => c.Loader == VersionLoader.Quilt).WithQsl;
            _initialWithLiteLoader = _allCards.First(c => c.Loader == VersionLoader.Forge).WithLiteLoader;
        }

        private LoaderCardViewModel OptiFineCard
        {
            get { return _allCards[_allCards.Count - 1]; }
        }

        public LoaderInstallOptions BuildOptions()
        {
            var options = new LoaderInstallOptions();
            if (_selectedCard == null)
            {
                return options;
            }

            options.WithOptiFine = _selectedCard.WithOptiFine && _selectedCard.CanOptiFine;
            options.OptiFineVersion = options.WithOptiFine && _selectedOptiFineVersion != null ? _selectedOptiFineVersion.Value : null;
            options.WithLiteLoader = _selectedCard.Loader == VersionLoader.Forge && _selectedCard.WithLiteLoader && _selectedCard.ShowLiteLoader;
            options.WithQuiltStandardLibraries = _selectedCard.Loader == VersionLoader.Quilt && _selectedCard.WithQsl;
            return options;
        }

        public string BuildInstanceName()
        {
            if (_selectedCard == null || _selectedCard.Loader == VersionLoader.Vanilla)
            {
                return _selectedCard != null && _selectedCard.WithOptiFine
                    ? _mcVersion + " " + L.Versions.LoaderOptiFine
                    : _mcVersion;
            }

            return _selectedCard.WithOptiFine && _selectedCard.CanOptiFine
                ? _mcVersion + " " + _selectedCard.Label + " " + L.Versions.LoaderOptiFine
                : _mcVersion + " " + _selectedCard.Label;
        }

        public string SelectedLoaderVersionValue
        {
            get { return _selectedVersion == null ? null : _selectedVersion.Value; }
        }

        public void NotifyAddOnChanged()
        {
            if (_selectedCard != null)
            {
                OptiFineCard.IsSelected = _selectedCard.WithOptiFine && _selectedCard.CanOptiFine;
            }

            RaisePropertyChanged("SelectionSummary");
            RaisePropertyChanged("HasWarning");
            RaisePropertyChanged("WarningText");
            RaisePropertyChanged("ShowOptiFineVersionPicker");
            RefreshVisibleOptiFineVersions();
            RefreshRowStatuses();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshRowStatuses()
        {
            bool modernRuntime = IsModern(_mcVersion);
            for (int i = 0; i < _allCards.Count; i++)
            {
                LoaderCardViewModel card = _allCards[i];
                if (card.Loader == VersionLoader.Vanilla)
                {
                    card.HasRowValue = _isExistingInstance && SelectedMainLoader != _initialMainLoader;
                    card.RowValueText = card.HasRowValue ? LoaderDisplayName(_initialMainLoader) + " → " + L.Versions.LoaderVanilla : string.Empty;
                    card.CanClear = false;
                    card.CanUndo = _isExistingInstance && SelectedMainLoader != _initialMainLoader;
                    continue;
                }

                if (card.IsAddOnRow)
                {
                    bool blocked = _selectedCard != null && !_selectedCard.CanOptiFine;
                    if (blocked)
                    {
                        card.CanOptiFine = false;
                        card.OptiFineHint = _selectedCard.Loader == VersionLoader.NeoForge
                            ? L.Versions.DialogOptiFineUnavailableNeoForge
                            : L.Versions.DialogOptiFineUnavailableVanilla;
                        card.IsSelected = false;
                    }
                    else
                    {
                        card.CanOptiFine = OptiFineVersions.Count > 0;
                        card.OptiFineHint = modernRuntime
                            ? L.Versions.DialogOptiFineModHint
                            : (_selectedCard != null && _selectedCard.Loader == VersionLoader.Forge
                                ? L.Versions.DialogOptiFineForgeFilteredHint
                                : L.Versions.DialogOptiFineHint);
                        card.IsSelected = _selectedCard != null && _selectedCard.WithOptiFine && _selectedCard.CanOptiFine;
                    }

                    bool enabled = card.IsSelected && _selectedOptiFineVersion != null;
                    string current = enabled ? _selectedOptiFineVersion.Label : L.Versions.RowCanAdd;
                    card.HasRowValue = true;
                    card.RowValueText = current;
                    bool optiDirty = false;
                    if (_isExistingInstance)
                    {
                        string initialLabel = _initialOptiFineLabel ?? _initialOptiFineVersion ?? L.Versions.LoaderOptiFine;
                        if (_initialWithOptiFine && !enabled)
                        {
                            card.RowValueText = initialLabel + " → " + L.Versions.RowRemoved;
                            optiDirty = true;
                        }
                        else if (!_initialWithOptiFine && enabled)
                        {
                            optiDirty = true;
                        }
                        else if (enabled && !string.Equals(_selectedOptiFineVersion.Value, _initialOptiFineVersion, StringComparison.OrdinalIgnoreCase))
                        {
                            card.RowValueText = initialLabel + " → " + current;
                            optiDirty = true;
                        }
                    }

                    card.CanClear = enabled;
                    card.CanUndo = optiDirty;
                    continue;
                }

                bool isInitial = card.Loader == _initialMainLoader;
                bool isCurrent = ReferenceEquals(card, _selectedCard);
                string label = isCurrent && _selectedVersion != null ? _selectedVersion.Label : L.Versions.RowCanAdd;
                card.HasRowValue = true;
                card.RowValueText = label;
                bool versionDirty = false;
                if (_isExistingInstance && isInitial)
                {
                    string initialLabel = FindVersionLabel(card, _initialMainVersion);
                    if (!isCurrent)
                    {
                        card.RowValueText = initialLabel + " → " + L.Versions.RowRemoved;
                        versionDirty = true;
                    }
                    else if (!string.Equals(SelectedLoaderVersionValue, _initialMainVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        card.RowValueText = initialLabel + " → " + label;
                        versionDirty = true;
                    }
                }
                else if (_isExistingInstance && !isInitial && isCurrent)
                {
                    card.RowValueText = LoaderDisplayName(_initialMainLoader) + " → " + label;
                }

                card.CanClear = isCurrent;
                card.CanUndo = _isExistingInstance && (versionDirty || (!isInitial && isCurrent));
            }

            RefreshChangeState();
        }

        private void RefreshChangeState()
        {
            var parts = new List<string>();
            if (_isExistingInstance && _selectedCard != null)
            {
                if (SelectedMainLoader != _initialMainLoader)
                {
                    parts.Add(LoaderDisplayName(_initialMainLoader) + " → " + _selectedCard.Label);
                }
                else if (SelectedMainLoader != VersionLoader.Vanilla
                    && !string.Equals(SelectedLoaderVersionValue, _initialMainVersion, StringComparison.OrdinalIgnoreCase))
                {
                    parts.Add(_selectedCard.Label + " " + FindVersionLabel(_selectedCard, _initialMainVersion) + " → " + (_selectedVersion == null ? string.Empty : _selectedVersion.Label));
                }

                bool withOptiFine = OptiFineCard.IsSelected && _selectedOptiFineVersion != null;
                string optiInitial = _initialOptiFineLabel ?? _initialOptiFineVersion ?? L.Versions.LoaderOptiFine;
                if (_initialWithOptiFine && !withOptiFine)
                {
                    parts.Add(L.Versions.LoaderOptiFine + " " + optiInitial + " → " + L.Versions.RowRemoved);
                }
                else if (!_initialWithOptiFine && withOptiFine)
                {
                    parts.Add(L.Versions.LoaderOptiFine + " " + _selectedOptiFineVersion.Label);
                }
                else if (withOptiFine && !string.Equals(_selectedOptiFineVersion.Value, _initialOptiFineVersion, StringComparison.OrdinalIgnoreCase))
                {
                    parts.Add(L.Versions.LoaderOptiFine + " " + optiInitial + " → " + _selectedOptiFineVersion.Label);
                }

                if (SelectedMainLoader == VersionLoader.Fabric
                    && _allCards.First(c => c.Loader == VersionLoader.Fabric).WithFabricApi != _initialWithFabricApi)
                {
                    parts.Add(FabricApiLabel);
                }

                if (SelectedMainLoader == VersionLoader.Quilt
                    && _allCards.First(c => c.Loader == VersionLoader.Quilt).WithQsl != _initialWithQsl)
                {
                    parts.Add(QslLabel);
                }

                if (SelectedMainLoader == VersionLoader.Forge && _selectedCard.ShowLiteLoader
                    && _selectedCard.WithLiteLoader != _initialWithLiteLoader)
                {
                    parts.Add(LiteLoaderLabel);
                }
            }

            string summary = string.Join("；", parts);
            bool changed = parts.Count > 0;
            if (!string.Equals(PendingSummaryText, summary, StringComparison.Ordinal))
            {
                PendingSummaryText = summary;
                RaisePropertyChanged("PendingSummaryText");
                RaisePropertyChanged("HasPendingSummary");
            }

            if (HasPendingChanges != changed)
            {
                HasPendingChanges = changed;
                RaisePropertyChanged("HasPendingChanges");
                UndoAllChangesCommand.RaiseCanExecuteChanged();
            }
        }

        private static string LoaderDisplayName(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge: return L.Versions.LoaderForge;
                case VersionLoader.NeoForge: return L.Versions.LoaderNeoForge;
                case VersionLoader.Fabric: return L.Versions.LoaderFabric;
                case VersionLoader.Quilt: return L.Versions.LoaderQuilt;
                case VersionLoader.LiteLoader: return L.Versions.LoaderLiteLoader;
                case VersionLoader.OptiFine: return L.Versions.LoaderOptiFine;
                default: return L.Versions.LoaderVanilla;
            }
        }

        private static string FindVersionLabel(LoaderCardViewModel card, string version)
        {
            if (card == null || string.IsNullOrEmpty(version))
            {
                return version ?? string.Empty;
            }

            LoaderVersionItemViewModel match = card.Versions.FirstOrDefault(v => string.Equals(v.Value, version, StringComparison.OrdinalIgnoreCase) && string.Equals(v.Label, v.Version, StringComparison.Ordinal))
                ?? card.Versions.FirstOrDefault(v => string.Equals(v.Value, version, StringComparison.OrdinalIgnoreCase));
            return match != null ? match.Label : version;
        }

        private void ClearCard(LoaderCardViewModel card)
        {
            if (card == null || !card.CanClear)
            {
                return;
            }

            if (card.IsAddOnRow)
            {
                if (_selectedCard != null)
                {
                    _selectedCard.WithOptiFine = false;
                }

                NotifyAddOnChanged();
                return;
            }

            if (_isExistingInstance && card.Loader != _initialMainLoader)
            {
                SelectMainCard(_allCards.First(c => c.Loader == _initialMainLoader));
            }
            else
            {
                SelectMainCard(_allCards[0]);
            }
        }

        private void UndoCard(LoaderCardViewModel card)
        {
            if (card == null || !card.CanUndo)
            {
                return;
            }

            if (card.IsAddOnRow)
            {
                if (_selectedCard != null)
                {
                    _selectedCard.WithOptiFine = _initialWithOptiFine && _selectedCard.CanOptiFine;
                }

                if (_initialWithOptiFine && _initialOptiFineVersion != null)
                {
                    LoaderVersionItemViewModel match = OptiFineVersions.FirstOrDefault(v => string.Equals(v.Value, _initialOptiFineVersion, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                    {
                        _selectedOptiFineVersion = match;
                        RaisePropertyChanged("SelectedOptiFineVersion");
                        RefreshVisibleOptiFineVersions();
                    }
                }

                NotifyAddOnChanged();
                return;
            }

            RestoreInitialMainCard();
        }

        private void UndoAllChanges()
        {
            if (!HasPendingChanges)
            {
                return;
            }

            RestoreInitialMainCard();
            if (_selectedCard != null)
            {
                _selectedCard.WithOptiFine = _initialWithOptiFine && _selectedCard.CanOptiFine;
            }

            _allCards.First(c => c.Loader == VersionLoader.Fabric).WithFabricApi = _initialWithFabricApi;
            _allCards.First(c => c.Loader == VersionLoader.Quilt).WithQsl = _initialWithQsl;
            _allCards.First(c => c.Loader == VersionLoader.Forge).WithLiteLoader = _initialWithLiteLoader;
            if (_initialWithOptiFine && _initialOptiFineVersion != null)
            {
                LoaderVersionItemViewModel match = OptiFineVersions.FirstOrDefault(v => string.Equals(v.Value, _initialOptiFineVersion, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    _selectedOptiFineVersion = match;
                    RaisePropertyChanged("SelectedOptiFineVersion");
                }
            }

            NotifyAddOnChanged();
        }

        private void RestoreInitialMainCard()
        {
            LoaderCardViewModel initial = _allCards.First(c => c.Loader == _initialMainLoader);
            SelectMainCard(initial);
            if (_initialMainVersion != null)
            {
                LoaderVersionItemViewModel match = VisibleVersions.FirstOrDefault(v => string.Equals(v.Value, _initialMainVersion, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    SelectedVersion = match;
                }
            }
        }

        private void ConfigureAddOns(bool modernRuntime)
        {
            foreach (LoaderCardViewModel card in _allCards)
            {
                card.CanOptiFine = card.Loader != VersionLoader.NeoForge && !(card.Loader == VersionLoader.Vanilla && modernRuntime);
                card.OptiFineHint = card.Loader == VersionLoader.NeoForge
                    ? L.Versions.DialogOptiFineUnavailableNeoForge
                    : (card.Loader == VersionLoader.Vanilla && modernRuntime
                        ? L.Versions.DialogOptiFineUnavailableVanilla
                        : (modernRuntime ? L.Versions.DialogOptiFineModHint : L.Versions.DialogOptiFineHint));
                card.ShowLiteLoader = card.Loader == VersionLoader.Forge
                    && !modernRuntime
                    && _allCards.First(c => c.Loader == VersionLoader.LiteLoader).Versions.Count > 0;
            }
        }

        private void ApplyInitialOptions(LoaderCardViewModel card, LoaderInstallOptions options)
        {
            if (options == null)
            {
                return;
            }

            if (options.WithOptiFine && card.CanOptiFine)
            {
                card.WithOptiFine = true;
                if (!string.IsNullOrEmpty(options.OptiFineVersion))
                {
                    LoaderVersionItemViewModel match = OptiFineVersions.FirstOrDefault(v => string.Equals(v.Value, options.OptiFineVersion, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                    {
                        _selectedOptiFineVersion = match;
                        RaisePropertyChanged("SelectedOptiFineVersion");
                    }
                }
            }

            if (options.WithLiteLoader && card.ShowLiteLoader)
            {
                card.WithLiteLoader = true;
            }

            if (options.WithQuiltStandardLibraries == false && card.ShowQsl)
            {
                card.WithQsl = false;
            }
        }

        public void SelectProgrammatically(VersionLoader loader)
        {
            LoaderCardViewModel card = _allCards.FirstOrDefault(c => c.Loader == loader);
            if (card == null || !card.IsMainLoader)
            {
                return;
            }

            _selectionTouched = true;
            SelectMainCard(card);
        }

        private void SelectMainCard(LoaderCardViewModel card)
        {
            SelectedCard = card;
            foreach (LoaderCardViewModel item in _allCards)
            {
                item.IsSelected = ReferenceEquals(item, card);
            }

            OptiFineCard.IsSelected = card.WithOptiFine && card.CanOptiFine;
            ExpandedCard = card.Loader == VersionLoader.Vanilla ? null : card;
            RefreshVisibleVersions();
            RefreshOptiFineOrdering();
            RefreshRowStatuses();
            RaiseSelectionChanged();
        }

        private void SelectMainLoader(LoaderCardViewModel card)
        {
            if (card == null || !card.IsAvailable)
            {
                return;
            }

            _selectionTouched = true;
            if (card.IsAddOnRow)
            {
                bool canEnable = _selectedCard != null && _selectedCard.CanOptiFine;
                if (canEnable && !_selectedCard.WithOptiFine)
                {
                    _selectedCard.WithOptiFine = true;
                }

                OptiFineCard.IsSelected = canEnable;
                ExpandedCard = card;
                RefreshRowStatuses();
                NotifyAddOnChanged();
                return;
            }

            SelectMainCard(card);
        }

        private void ToggleCard(LoaderCardViewModel card)
        {
            if (card == null || !card.IsAvailable)
            {
                return;
            }

            if (ReferenceEquals(ExpandedCard, card))
            {
                ExpandedCard = null;
                return;
            }

            SelectMainLoader(card);
        }

        private List<LoaderVersionItemViewModel> FilteredVersions()
        {
            if (_selectedCard == null || _selectedCard.Loader == VersionLoader.Vanilla)
            {
                return new List<LoaderVersionItemViewModel>();
            }

            IEnumerable<LoaderVersionItemViewModel> source = _selectedCard.Versions;
            if (!string.IsNullOrWhiteSpace(_versionSearchText))
            {
                source = source.Where(v => v.Label.IndexOf(_versionSearchText.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
            }

            return source.ToList();
        }

        public void RefreshLocalized()
        {
            foreach (LoaderCardViewModel card in _allCards)
            {
                card.RefreshLocalized();
                RefreshVersionItemLocalization(card.Versions);
            }

            RefreshVersionItemLocalization(_optiFineVersions);
            RefreshVisibleVersions();
            RefreshVisibleOptiFineVersions();
            RefreshRowStatuses();
            RaisePropertyChanged(string.Empty);
        }

        private static void RefreshVersionItemLocalization(List<LoaderVersionItemViewModel> items)
        {
            if (items == null)
            {
                return;
            }

            foreach (LoaderVersionItemViewModel item in items)
            {
                if (item.Value == null)
                {
                    item.Label = string.Format(L.Versions.LoaderLatest, item.Version ?? string.Empty);
                    item.BadgeText = L.Versions.BadgeRecommended;
                }
                else if (item.IsCompatibleWithForge)
                {
                    item.BadgeText = L.Versions.BadgeCompatibleForge;
                }
                else if (item.IsLatest)
                {
                    item.BadgeText = L.Versions.BadgeLatest;
                }
                else if (item.IsPreview)
                {
                    item.BadgeText = L.Versions.BadgePreview;
                }
                else if (item.IsStable)
                {
                    item.BadgeText = L.Versions.BadgeStable;
                }
            }
        }

        private void RefreshVisibleVersions()
        {
            List<LoaderVersionItemViewModel> filtered = FilteredVersions();
            LoaderVersionItemViewModel match = (_selectedVersion != null ? filtered.FirstOrDefault(v => v.Value == _selectedVersion.Value) : null)
                ?? filtered.FirstOrDefault(v => v.IsInstalled && v.Value != null)
                ?? filtered.FirstOrDefault(v => v.IsInstalled)
                ?? filtered.FirstOrDefault();

            List<LoaderVersionItemViewModel> visible;
            if (ShowAllVersions || !string.IsNullOrWhiteSpace(_versionSearchText))
            {
                visible = filtered;
            }
            else
            {
                visible = filtered.Take(CollapsedVersionCount).ToList();
                if (match != null && !visible.Contains(match))
                {
                    visible.Add(match);
                }
            }

            VisibleVersions = visible;
            RaisePropertyChanged("VisibleVersions");
            RaisePropertyChanged("ToggleShowAllText");

            if (!ReferenceEquals(match, _selectedVersion))
            {
                _selectedVersion = match;
                RaisePropertyChanged("SelectedVersion");
            }

            RaisePropertyChanged("HasMainVersions");
            RefreshRowStatuses();
        }

        private void RefreshOptiFineOrdering()
        {
            if (OptiFineVersions.Count == 0)
            {
                RefreshVisibleOptiFineVersions();
                ShowOptiFineVersionPickerChanged();
                return;
            }

            string forgeVersion = _selectedCard != null && _selectedCard.Loader == VersionLoader.Forge
                ? SelectedLoaderVersionValue
                : null;
            List<LoaderVersionItemViewModel> reordered = OrderOptiFineVersions(OptiFineVersions, forgeVersion);
            for (int i = 0; i < reordered.Count; i++)
            {
                bool latest = i == 0;
                if (reordered[i].IsLatest != latest)
                {
                    reordered[i].IsLatest = latest;
                }
            }

            if (reordered[0].IsLatest && !reordered[0].IsPreview && !reordered[0].IsCompatibleWithForge)
            {
                reordered[0].BadgeText = L.Versions.BadgeLatest;
            }

            LoaderVersionItemViewModel keep = _selectedOptiFineVersion != null
                ? reordered.FirstOrDefault(v => v.Value == _selectedOptiFineVersion.Value)
                : null;
            if (keep != null && !string.IsNullOrEmpty(forgeVersion) && !keep.IsCompatibleWithForge && reordered[0].IsCompatibleWithForge)
            {
                keep = null;
            }

            OptiFineVersions = reordered;
            SelectedOptiFineVersion = keep ?? reordered.FirstOrDefault();
            RefreshVisibleOptiFineVersions();
            ShowOptiFineVersionPickerChanged();
        }

        private List<LoaderVersionItemViewModel> FilterOptiFineVersions()
        {
            IEnumerable<LoaderVersionItemViewModel> source = OptiFineVersions;
            if (_selectedCard != null && _selectedCard.Loader == VersionLoader.Forge)
            {
                var compatible = OptiFineVersions.Where(v => v.IsCompatibleWithForge).ToList();
                if (compatible.Count > 0)
                {
                    source = compatible;
                }
            }

            if (!string.IsNullOrWhiteSpace(_optiFineSearchText))
            {
                string term = _optiFineSearchText.Trim();
                source = source.Where(v => v.Label.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            return source.ToList();
        }

        private void RefreshVisibleOptiFineVersions()
        {
            List<LoaderVersionItemViewModel> filtered = FilterOptiFineVersions();
            List<LoaderVersionItemViewModel> visible;
            if (ShowAllOptiFineVersions || !string.IsNullOrWhiteSpace(_optiFineSearchText))
            {
                visible = filtered;
            }
            else
            {
                visible = filtered.Take(CollapsedVersionCount).ToList();
                if (_selectedOptiFineVersion != null)
                {
                    LoaderVersionItemViewModel match = filtered.FirstOrDefault(v => v.Value == _selectedOptiFineVersion.Value);
                    if (match != null && !visible.Contains(match))
                    {
                        visible.Add(match);
                    }
                }
            }

            VisibleOptiFineVersions = visible;
            RaisePropertyChanged("VisibleOptiFineVersions");
            RaisePropertyChanged("ToggleAllOptiFineText");
            RaisePropertyChanged("HasMultipleOptiFineVersions");
        }

        private void ShowOptiFineVersionPickerChanged()
        {
            RaisePropertyChanged("ShowOptiFineVersionPicker");
        }

        private List<LoaderVersionItemViewModel> BuildOptiFineItems(List<LoaderVersionInfo> list, string selectedForgeVersion)
        {
            if (list == null || list.Count == 0)
            {
                return new List<LoaderVersionItemViewModel>();
            }

            var items = new List<LoaderVersionItemViewModel>();
            for (int i = 0; i < list.Count; i++)
            {
                LoaderVersionInfo info = list[i];
                bool compatible = LoaderVersionInfo.IsForgeCompatible(selectedForgeVersion, info.CompatibleForgeVersion);
                bool incompatible = !compatible
                    && !string.IsNullOrWhiteSpace(info.CompatibleForgeVersion)
                    && !info.CompatibleForgeVersion.EndsWith("N/A", StringComparison.OrdinalIgnoreCase);
                string badge = info.IsPreview
                    ? L.Versions.BadgePreview
                    : (compatible ? L.Versions.BadgeCompatibleForge : (info.IsStable ? L.Versions.BadgeStable : string.Empty));
                items.Add(new LoaderVersionItemViewModel
                {
                    Value = info.Version,
                    Version = info.Version,
                    Label = info.Label,
                    IsStable = info.IsStable,
                    IsPreview = info.IsPreview,
                    IsCompatibleWithForge = compatible,
                    IsIncompatibleWithForge = incompatible,
                    BadgeText = badge,
                    CompatibleForgeVersion = info.CompatibleForgeVersion,
                });
            }

            return items;
        }

        private List<LoaderVersionItemViewModel> OrderOptiFineVersions(List<LoaderVersionItemViewModel> items, string forgeVersion)
        {
            for (int i = 0; i < items.Count; i++)
            {
                LoaderVersionItemViewModel item = items[i];
                string compat = item.CompatibleForgeVersion;
                bool compatible = LoaderVersionInfo.IsForgeCompatible(forgeVersion, compat);
                bool incompatible = !compatible
                    && !string.IsNullOrWhiteSpace(compat)
                    && !compat.EndsWith("N/A", StringComparison.OrdinalIgnoreCase);
                item.IsCompatibleWithForge = compatible;
                item.IsIncompatibleWithForge = incompatible;
                item.BadgeText = item.IsPreview
                    ? L.Versions.BadgePreview
                    : (compatible ? L.Versions.BadgeCompatibleForge : (item.IsStable ? L.Versions.BadgeStable : string.Empty));
            }

            return items
                .OrderByDescending(v => v.IsCompatibleWithForge)
                .ThenByDescending(v => v.IsStable)
                .ToList();
        }

        private List<LoaderVersionItemViewModel> BuildVersionItems(VersionLoader loader, List<LoaderVersionInfo> list, string installedVersion)
        {
            var items = new List<LoaderVersionItemViewModel>();
            for (int i = 0; i < list.Count; i++)
            {
                LoaderVersionInfo info = list[i];
                string badge = info.IsPreview ? L.Versions.BadgePreview : (info.IsStable ? L.Versions.BadgeStable : string.Empty);
                items.Add(new LoaderVersionItemViewModel
                {
                    Value = info.Version,
                    Version = info.Version,
                    Label = info.Label,
                    IsStable = info.IsStable,
                    IsPreview = info.IsPreview,
                    IsInstalled = string.Equals(info.Version, installedVersion, StringComparison.OrdinalIgnoreCase),
                    BadgeText = badge,
                });
            }

            if (items.Count > 0)
            {
                items[0].IsLatest = true;
                items[0].BadgeText = L.Versions.BadgeLatest;
                items.Insert(0, new LoaderVersionItemViewModel
                {
                    Value = null,
                    Version = items[0].Version,
                    Label = string.Format(L.Versions.LoaderLatest, items[0].Label),
                    IsLatest = true,
                    IsStable = items[0].IsStable,
                    IsInstalled = items[0].IsInstalled,
                    BadgeText = L.Versions.BadgeRecommended,
                });
            }

            return items;
        }

        private async Task<List<LoaderVersionInfo>> SafeListAsync(LoaderCardViewModel card, string mcVersion)
        {
            try
            {
                return await _installService.ListLoaderVersionDetailsAsync(card.Loader, mcVersion, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                card.FailureMessage = ex.Message;
                return null;
            }
        }

        private static bool IsModern(string mcVersion)
        {
            return LoaderVersionInfo.IsModernRuntime(mcVersion);
        }

        private void RaiseSelectionChanged()
        {
            RefreshRowStatuses();
            RaisePropertyChanged("SelectionSummary");
            RaisePropertyChanged("HasWarning");
            RaisePropertyChanged("WarningText");
            RaisePropertyChanged("ShowOptiFineVersionPicker");
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
