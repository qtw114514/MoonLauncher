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
        }

        public event EventHandler SelectionChanged;

        public RelayCommand SelectLoaderCommand { get; private set; }

        public RelayCommand ToggleCardCommand { get; private set; }

        public RelayCommand ToggleShowAllCommand { get; private set; }

        public RelayCommand ToggleShowAllOptiFineCommand { get; private set; }

        public AsyncRelayCommand RetryCommand { get; private set; }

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
            RefreshRowStatuses();
            RaiseSelectionChanged();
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
                    card.RowValueText = string.Empty;
                    card.HasRowValue = false;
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

                    card.HasRowValue = true;
                    card.RowValueText = card.IsSelected && _selectedOptiFineVersion != null
                        ? _selectedOptiFineVersion.Label
                        : L.Versions.RowCanAdd;
                    continue;
                }

                card.HasRowValue = true;
                card.RowValueText = ReferenceEquals(card, _selectedCard) && _selectedVersion != null
                    ? _selectedVersion.Label
                    : L.Versions.RowCanAdd;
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

        private void RefreshVisibleVersions()
        {
            List<LoaderVersionItemViewModel> filtered = FilteredVersions();
            VisibleVersions = ShowAllVersions || !string.IsNullOrWhiteSpace(_versionSearchText)
                ? filtered
                : filtered.Take(CollapsedVersionCount).ToList();
            RaisePropertyChanged("VisibleVersions");
            RaisePropertyChanged("ToggleShowAllText");

            LoaderVersionItemViewModel match = filtered.FirstOrDefault(v => v.IsInstalled)
                ?? (_selectedVersion != null ? filtered.FirstOrDefault(v => v.Value == _selectedVersion.Value) : null)
                ?? filtered.FirstOrDefault();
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
            VisibleOptiFineVersions = ShowAllOptiFineVersions || !string.IsNullOrWhiteSpace(_optiFineSearchText)
                ? filtered
                : filtered.Take(CollapsedVersionCount).ToList();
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
            RaisePropertyChanged("SelectionSummary");
            RaisePropertyChanged("HasWarning");
            RaisePropertyChanged("WarningText");
            RaisePropertyChanged("ShowOptiFineVersionPicker");
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
