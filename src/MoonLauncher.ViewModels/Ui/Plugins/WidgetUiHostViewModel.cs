using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Plugins;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public sealed class WidgetUiHostViewModel : ViewModelBase
    {
        private const int MaxLayoutNodes = 32;
        private const int MaxLayoutDepth = 6;
        private const int MaxStartupActions = 4;
        private const int MaxListItems = 10;
        private const int MaxDecodedImageWidth = 512;
        private const double ImageHeightSmall = 80;
        private const double ImageHeightMedium = 140;
        private const double ImageHeightLarge = 220;

        private readonly IWidgetManager _widgetManager;
        private readonly IWidgetResourceService _resources;
        private readonly IShellService _shell;
        private readonly IUiDispatcher _dispatcher;
        private readonly IImageDecoder _imageDecoder;
        private readonly IWidgetCommandDispatcher _commandDispatcher;
        private readonly IWidgetHomeLayoutStore _layoutStore;
        private readonly IWidgetHostBridge _hostBridge;
        private readonly object _sync = new object();
        private CancellationTokenSource _loadCts;
        private int _version;

        public WidgetUiHostViewModel(
            IWidgetManager widgetManager,
            IWidgetResourceService resources,
            IShellService shell,
            IUiDispatcher dispatcher,
            IImageDecoder imageDecoder = null,
            IWidgetCommandDispatcher commandDispatcher = null,
            IWidgetHomeLayoutStore layoutStore = null,
            IWidgetHostBridge hostBridge = null)
        {
            if (widgetManager == null)
            {
                throw new ArgumentNullException("widgetManager");
            }

            _widgetManager = widgetManager;
            _resources = resources;
            _shell = shell;
            _dispatcher = dispatcher;
            _imageDecoder = imageDecoder;
            _commandDispatcher = commandDispatcher;
            _layoutStore = layoutStore;
            _hostBridge = hostBridge;
            HomeCards = new ObservableCollection<WidgetCardViewModel>();
            ReorderCommand = new RelayCommand(OnReorderCommand, null);
            ResetLayoutCommand = new RelayCommand(ResetLayout, null);
            LastLoadTask = Task.FromResult(0);
            _widgetManager.Changed += OnWidgetManagerChanged;
            if (_hostBridge != null)
            {
                _hostBridge.WidgetUiUpdated += OnHostWidgetUiUpdated;
                _hostBridge.WidgetEffectUpdated += OnHostWidgetEffectUpdated;
            }

            L.Changed += OnCultureChanged;
        }

        public ObservableCollection<WidgetCardViewModel> HomeCards { get; private set; }

        public RelayCommand ReorderCommand { get; private set; }

        public RelayCommand ResetLayoutCommand { get; private set; }

        public Task LastLoadTask { get; private set; }

        public event EventHandler Changed;

        public Task ReloadAsync()
        {
            CancellationTokenSource previous;
            CancellationTokenSource current;
            int version;
            lock (_sync)
            {
                version = ++_version;
                previous = _loadCts;
                current = new CancellationTokenSource();
                _loadCts = current;
            }

            if (previous != null)
            {
                try
                {
                    previous.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            Task task = LoadAsync(version, current.Token);
            lock (_sync)
            {
                if (version == _version)
                {
                    LastLoadTask = task;
                }
            }

            return task;
        }

        public async Task RefreshCardAsync(string pluginId, string widgetId, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrEmpty(pluginId) || string.IsNullOrEmpty(widgetId))
            {
                return;
            }

            WidgetCardViewModel existing = FindCard(pluginId, widgetId);
            if (existing != null)
            {
                ApplyOnUiImmediate(() => existing.IsRefreshing = true);
            }

            try
            {
                IList<InstalledWidget> snapshot = await _widgetManager.GetWidgetsAsync(cancellationToken).ConfigureAwait(false);
                InstalledWidget target = null;
                if (snapshot != null)
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        InstalledWidget candidate = snapshot[i];
                        if (candidate != null && candidate.IsEnabled
                            && string.Equals(candidate.PluginId, pluginId, StringComparison.Ordinal)
                            && string.Equals(candidate.WidgetId, widgetId, StringComparison.Ordinal))
                        {
                            target = candidate;
                            break;
                        }
                    }
                }

                if (target == null || target.Contribution == null || target.Contribution.Layout == null)
                {
                    return;
                }

                HomeWidgetLayoutSnapshot layoutSnapshot = LoadLayoutSnapshot();
                WidgetCardViewModel rebuilt = await BuildCardAsync(target, layoutSnapshot, true, cancellationToken).ConfigureAwait(false);
                if (rebuilt == null)
                {
                    return;
                }

                ApplyOnUiImmediate(() =>
                {
                    for (int i = 0; i < HomeCards.Count; i++)
                    {
                        if (string.Equals(HomeCards[i].PluginId, pluginId, StringComparison.Ordinal)
                            && string.Equals(HomeCards[i].WidgetId, widgetId, StringComparison.Ordinal))
                        {
                            HomeCards[i].Title = rebuilt.Title;
                            HomeCards[i].Description = rebuilt.Description;
                            HomeCards[i].SupportedSizes = rebuilt.SupportedSizes;
                            HomeCards[i].DefaultSize = rebuilt.DefaultSize;
                            HomeCards[i].ApplySize(rebuilt.Size);
                            HomeCards[i].Root = rebuilt.Root;
                            HomeCards[i].IsRefreshing = false;
                            break;
                        }
                    }

                    RaiseHostChanged();
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("widget card refresh failed: " + pluginId + "/" + widgetId + " (" + ex.Message + ")");
            }
            finally
            {
                if (existing != null)
                {
                    ApplyOnUiImmediate(() => existing.IsRefreshing = false);
                }
            }
        }

        public void MoveCard(int fromIndex, int toIndex)
        {
            ApplyOnUiImmediate(() =>
            {
                if (fromIndex < 0 || fromIndex >= HomeCards.Count
                    || toIndex < 0 || toIndex >= HomeCards.Count
                    || fromIndex == toIndex)
                {
                    return;
                }

                HomeCards.Move(fromIndex, toIndex);
                UpdateCardMoveStates();
                PersistLayout();
                RaiseHostChanged();
            });
        }

        public void MoveCard(string pluginId, string widgetId, int targetIndex)
        {
            ApplyOnUiImmediate(() =>
            {
                int currentIndex = FindCardIndex(pluginId, widgetId);
                if (currentIndex < 0)
                {
                    return;
                }

                int clamped = Math.Max(0, Math.Min(HomeCards.Count - 1, targetIndex));
                if (clamped == currentIndex)
                {
                    return;
                }

                HomeCards.Move(currentIndex, clamped);
                UpdateCardMoveStates();
                PersistLayout();
                RaiseHostChanged();
            });
        }

        public void MoveCardByOffset(string pluginId, string widgetId, int delta)
        {
            if (delta == 0)
            {
                return;
            }

            ApplyOnUiImmediate(() =>
            {
                int currentIndex = FindCardIndex(pluginId, widgetId);
                if (currentIndex < 0)
                {
                    return;
                }

                int targetIndex = currentIndex + delta;
                if (targetIndex < 0 || targetIndex >= HomeCards.Count)
                {
                    return;
                }

                HomeCards.Move(currentIndex, targetIndex);
                UpdateCardMoveStates();
                PersistLayout();
                RaiseHostChanged();
            });
        }

        public void SetCardSize(string pluginId, string widgetId, string size)
        {
            if (!HomeWidgetLayoutStore.IsValidSize(size))
            {
                return;
            }

            ApplyOnUiImmediate(() =>
            {
                WidgetCardViewModel card = FindCard(pluginId, widgetId);
                if (card == null || !card.SupportsSize(size) || string.Equals(card.Size, size, StringComparison.Ordinal))
                {
                    return;
                }

                card.ApplySize(size);
                PersistLayout();
                RaiseHostChanged();
            });
        }

        public void CycleCardSize(string pluginId, string widgetId)
        {
            ApplyOnUiImmediate(() =>
            {
                WidgetCardViewModel card = FindCard(pluginId, widgetId);
                if (card == null || card.SupportedSizes == null || card.SupportedSizes.Count <= 1)
                {
                    return;
                }

                int currentIndex = 0;
                for (int i = 0; i < card.SupportedSizes.Count; i++)
                {
                    if (string.Equals(card.SupportedSizes[i], card.Size, StringComparison.Ordinal))
                    {
                        currentIndex = i;
                        break;
                    }
                }

                string nextSize = card.SupportedSizes[(currentIndex + 1) % card.SupportedSizes.Count];
                if (!HomeWidgetLayoutStore.IsValidSize(nextSize))
                {
                    return;
                }

                card.ApplySize(nextSize);
                PersistLayout();
                RaiseHostChanged();
            });
        }

        public async Task HideCardAsync(string pluginId, string widgetId, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrEmpty(pluginId) || string.IsNullOrEmpty(widgetId))
            {
                return;
            }

            try
            {
                await _widgetManager.SetEnabledAsync(pluginId, widgetId, false, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("widget hide failed: " + pluginId + "/" + widgetId + " (" + ex.Message + ")");
            }
        }

        public void ResetLayout()
        {
            if (_layoutStore != null)
            {
                _layoutStore.Reset();
            }

            Task ignored = ReloadAsync();
        }

        private void OnReorderCommand(object parameter)
        {
            WidgetReorderRequest request = parameter as WidgetReorderRequest;
            if (request == null)
            {
                return;
            }

            MoveCard(request.FromIndex, request.ToIndex);
        }

        private void OnCultureChanged()
        {
            ApplyOnUiImmediate(() =>
            {
                for (int i = 0; i < HomeCards.Count; i++)
                {
                    HomeCards[i].NotifyLocalizedLabelsChanged();
                }
            });
        }

        private int FindCardIndex(string pluginId, string widgetId)
        {
            for (int i = 0; i < HomeCards.Count; i++)
            {
                if (string.Equals(HomeCards[i].PluginId, pluginId, StringComparison.Ordinal)
                    && string.Equals(HomeCards[i].WidgetId, widgetId, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private WidgetCardViewModel FindCard(string pluginId, string widgetId)
        {
            int index = FindCardIndex(pluginId, widgetId);
            return index >= 0 ? HomeCards[index] : null;
        }

        private HomeWidgetLayoutSnapshot LoadLayoutSnapshot()
        {
            if (_layoutStore == null)
            {
                return new HomeWidgetLayoutSnapshot();
            }

            try
            {
                return _layoutStore.Load() ?? new HomeWidgetLayoutSnapshot();
            }
            catch (Exception ex)
            {
                Log.Warn("widget layout load failed: " + ex.Message);
                return new HomeWidgetLayoutSnapshot();
            }
        }

        private void PersistLayout()
        {
            if (_layoutStore == null)
            {
                return;
            }

            try
            {
                HomeWidgetLayoutSnapshot existing = LoadLayoutSnapshot();
                var order = new List<string>(HomeCards.Count + existing.Order.Count);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var sizes = new Dictionary<string, string>(existing.Sizes, StringComparer.Ordinal);

                for (int i = 0; i < HomeCards.Count; i++)
                {
                    WidgetCardViewModel card = HomeCards[i];
                    string key = card.Key;
                    if (seen.Add(key))
                    {
                        order.Add(key);
                    }

                    if (!string.Equals(card.Size, card.DefaultSize, StringComparison.Ordinal)
                        && HomeWidgetLayoutStore.IsValidSize(card.Size))
                    {
                        sizes[key] = card.Size;
                    }
                    else
                    {
                        sizes.Remove(key);
                    }
                }

                for (int i = 0; i < existing.Order.Count; i++)
                {
                    string key = existing.Order[i];
                    if (seen.Add(key))
                    {
                        order.Add(key);
                    }
                }

                _layoutStore.Save(new HomeWidgetLayoutSnapshot(order, sizes));
            }
            catch (Exception ex)
            {
                Log.Warn("widget layout save failed: " + ex.Message);
            }
        }

        private void UpdateCardMoveStates()
        {
            for (int i = 0; i < HomeCards.Count; i++)
            {
                HomeCards[i].CanMoveEarlier = i > 0;
                HomeCards[i].CanMoveLater = i < HomeCards.Count - 1;
            }
        }

        private static List<WidgetCardViewModel> ApplySavedOrder(List<WidgetCardViewModel> cards, IList<string> savedOrder)
        {
            if (savedOrder == null || savedOrder.Count == 0 || cards.Count <= 1)
            {
                return cards;
            }

            var rank = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < savedOrder.Count; i++)
            {
                if (!rank.ContainsKey(savedOrder[i]))
                {
                    rank[savedOrder[i]] = i;
                }
            }

            var ordered = new List<WidgetCardViewModel>(cards.Count);
            var untracked = new List<WidgetCardViewModel>();
            var indexed = new List<KeyValuePair<int, WidgetCardViewModel>>();

            for (int i = 0; i < cards.Count; i++)
            {
                int position;
                if (rank.TryGetValue(cards[i].Key, out position))
                {
                    indexed.Add(new KeyValuePair<int, WidgetCardViewModel>(position, cards[i]));
                }
                else
                {
                    untracked.Add(cards[i]);
                }
            }

            indexed.Sort((left, right) => left.Key.CompareTo(right.Key));
            for (int i = 0; i < indexed.Count; i++)
            {
                ordered.Add(indexed[i].Value);
            }

            ordered.AddRange(untracked);
            return ordered;
        }

        private void OnWidgetManagerChanged(object sender, EventArgs args)
        {
            if (_dispatcher != null && !_dispatcher.IsUiThread)
            {
                _dispatcher.Post(() => { Task ignored = ReloadAsync(); });
            }
            else
            {
                Task ignored = ReloadAsync();
            }
        }

        private void OnHostWidgetUiUpdated(object sender, WidgetUiUpdatedEventArgs args)
        {
            if (args == null || args.Contribution == null || args.Contribution.Layout == null)
            {
                return;
            }

            Task ignored = ApplyDynamicContributionAsync(args.PluginId, args.WidgetId, args.Contribution, args.Assets);
        }

        private void OnHostWidgetEffectUpdated(object sender, WidgetEffectUpdatedEventArgs args)
        {
            if (args == null)
            {
                return;
            }

            IDictionary<string, WidgetNormalMapAsset> assetMap = ToAssetMap(args.Assets);
            WidgetEffectViewModel nextEffect = WidgetEffectViewModel.FromDefinition(args.Effect, assetMap);
            ApplyOnUiImmediate(() =>
            {
                WidgetCardViewModel card = FindCard(args.PluginId, args.WidgetId);
                if (card == null)
                {
                    return;
                }

                WidgetBoxNodeViewModel box = card.Root as WidgetBoxNodeViewModel;
                if (box != null)
                {
                    if (nextEffect != null)
                    {
                        nextEffect.Revision = box.Effect == null ? 1 : box.Effect.Revision + 1;
                    }

                    box.Effect = nextEffect;
                }
            });
        }

        private async Task ApplyDynamicContributionAsync(
            string pluginId,
            string widgetId,
            WidgetContributionDefinition contribution,
            IList<WidgetNormalMapAsset> assets)
        {
            var fake = new InstalledWidget(pluginId, widgetId, "1.0.0", widgetId, string.Empty, string.Empty, true, "l1", null, contribution);
            int nodeCount = 0;
            WidgetNodeViewModel root = await BuildNodeAsync(
                fake,
                contribution.Layout,
                new SlotContext(contribution.Slots),
                null,
                false,
                1,
                false,
                CancellationToken.None,
                () => ++nodeCount <= MaxLayoutNodes,
                ToAssetMap(assets)).ConfigureAwait(false);
            if (root == null)
            {
                return;
            }

            ApplyOnUiImmediate(() =>
            {
                WidgetCardViewModel existing = FindCard(pluginId, widgetId);
                if (existing != null)
                {
                    existing.Root = root;
                    RaiseHostChanged();
                }
            });
        }

        private async Task LoadAsync(int version, CancellationToken ct)
        {
            try
            {
                IList<InstalledWidget> snapshot = await _widgetManager.GetWidgetsAsync(ct).ConfigureAwait(false);
                HomeWidgetLayoutSnapshot layoutSnapshot = LoadLayoutSnapshot();
                IL1WidgetUiProvider l1Provider = _widgetManager as IL1WidgetUiProvider;
                var homeCards = new List<WidgetCardViewModel>();
                if (snapshot != null)
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        InstalledWidget widget = snapshot[i];
                        if (widget == null || !widget.IsEnabled)
                        {
                            continue;
                        }

                        if (string.Equals(widget.Kind, "l1", StringComparison.Ordinal) && widget.HasExecutableEntry && l1Provider != null)
                        {
                            try
                            {
                                string stateJson = _hostBridge == null ? "{}" : _hostBridge.GetLauncherStateJson();
                                L1WidgetRenderSnapshot rendered = await l1Provider.RenderWidgetAsync(widget.PluginId, widget.WidgetId, stateJson, ct).ConfigureAwait(false);
                                if (rendered != null && rendered.Contribution != null && rendered.Contribution.Layout != null)
                                {
                                    var dynamicWidget = new InstalledWidget(
                                        widget.PluginId,
                                        widget.WidgetId,
                                        widget.Version,
                                        widget.Title,
                                        widget.Description,
                                        widget.Icon,
                                        true,
                                        "l1",
                                        widget.Permissions,
                                        rendered.Contribution,
                                        widget.Author,
                                        widget.MinHostVersion,
                                        true);
                                    WidgetCardViewModel card = await BuildCardAsync(dynamicWidget, layoutSnapshot, false, ct, ToAssetMap(rendered.Assets)).ConfigureAwait(false);
                                    if (card != null)
                                    {
                                        homeCards.Add(card);
                                    }
                                }
                            }
                            catch (OperationCanceledException) when (ct.IsCancellationRequested)
                            {
                                throw;
                            }
                            catch (Exception ex)
                            {
                                Log.Warn("L1 widget render failed: " + widget.PluginId + "/" + widget.WidgetId + " (" + ex.Message + ")");
                            }

                            continue;
                        }

                        if (widget.Contribution == null)
                        {
                            continue;
                        }

                        if (!string.Equals(widget.Contribution.Slot, "home.right", StringComparison.Ordinal)
                            || widget.Contribution.Layout == null)
                        {
                            continue;
                        }

                        try
                        {
                            WidgetCardViewModel card = await BuildCardAsync(widget, layoutSnapshot, false, ct).ConfigureAwait(false);
                            if (card != null)
                            {
                                homeCards.Add(card);
                            }
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            Log.Warn("widget card build failed: " + widget.PluginId + "/" + widget.WidgetId + " (" + ex.Message + ")");
                        }
                    }
                }

                List<WidgetCardViewModel> orderedCards = ApplySavedOrder(homeCards, layoutSnapshot.Order);
                ApplyOnUi(version, () =>
                {
                    HomeCards.Clear();
                    for (int i = 0; i < orderedCards.Count; i++)
                    {
                        HomeCards.Add(orderedCards[i]);
                    }

                    UpdateCardMoveStates();
                    RaiseHostChanged();
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("widget UI host reload failed: " + ex.Message);
            }
        }

        private async Task<WidgetCardViewModel> BuildCardAsync(
            InstalledWidget widget,
            HomeWidgetLayoutSnapshot layoutSnapshot,
            bool bypassCache,
            CancellationToken ct,
            IDictionary<string, WidgetNormalMapAsset> assets = null)
        {
            WidgetContributionDefinition contribution = widget.Contribution;
            var context = new SlotContext(contribution.Slots);
            if (_resources != null && contribution.StartupActions != null)
            {
                int actionCount = Math.Min(contribution.StartupActions.Count, MaxStartupActions);
                for (int i = 0; i < actionCount; i++)
                {
                    WidgetFetchActionDefinition action = contribution.StartupActions[i];
                    if (action == null)
                    {
                        continue;
                    }

                    try
                    {
                        WidgetFetchResult result = null;
                        if (string.Equals(action.Type, "fetchJson", StringComparison.Ordinal))
                        {
                            result = await _resources.FetchJsonAsync(
                                action.Url,
                                action.Extract,
                                action.ListExtract,
                                widget.Hosts,
                                contribution.CacheSeconds,
                                bypassCache,
                                ct).ConfigureAwait(false);
                        }
                        else if (string.Equals(action.Type, "fetchText", StringComparison.Ordinal))
                        {
                            result = await _resources.FetchTextAsync(
                                action.Url,
                                action.RegexExtract,
                                widget.Hosts,
                                contribution.CacheSeconds,
                                bypassCache,
                                ct).ConfigureAwait(false);
                        }

                        context.Apply(result, action.Url);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("widget startup action failed: " + widget.PluginId + "/" + widget.WidgetId + " (" + ex.Message + ")");
                    }
                }
            }

            int nodeCount = 0;
            WidgetNodeViewModel root = await BuildNodeAsync(
                widget,
                contribution.Layout,
                context,
                null,
                bypassCache,
                1,
                false,
                ct,
                () => ++nodeCount <= MaxLayoutNodes,
                assets).ConfigureAwait(false);
            if (root == null)
            {
                return null;
            }

            string capturedPlugin = widget.PluginId;
            string capturedWidget = widget.WidgetId;
            string defaultSize = HomeWidgetLayoutStore.IsValidSize(contribution.Size) ? contribution.Size : "md";
            List<string> supportedSizes = ResolveSupportedSizes(contribution.SupportedSizes, defaultSize);
            string key = HomeWidgetLayoutStore.MakeKey(capturedPlugin, capturedWidget);
            string effectiveSize = defaultSize;
            string savedSize;
            if (layoutSnapshot != null
                && layoutSnapshot.Sizes != null
                && layoutSnapshot.Sizes.TryGetValue(key, out savedSize)
                && supportedSizes.Contains(savedSize))
            {
                effectiveSize = savedSize;
            }

            bool hasRefresh = contribution.StartupActions != null && contribution.StartupActions.Count > 0;
            var card = new WidgetCardViewModel
            {
                PluginId = capturedPlugin,
                WidgetId = capturedWidget,
                Slot = contribution.Slot,
                DefaultSize = defaultSize,
                SupportedSizes = supportedSizes,
                Title = string.IsNullOrEmpty(widget.Title) ? capturedWidget : widget.Title,
                Description = widget.Description,
                HasRefreshAction = hasRefresh,
                RefreshCommand = new AsyncRelayCommand(() => RefreshCardAsync(capturedPlugin, capturedWidget, CancellationToken.None), null),
                SetSmallCommand = new RelayCommand(() => SetCardSize(capturedPlugin, capturedWidget, "sm"), () => supportedSizes.Contains("sm")),
                SetMediumCommand = new RelayCommand(() => SetCardSize(capturedPlugin, capturedWidget, "md"), () => supportedSizes.Contains("md")),
                SetLargeCommand = new RelayCommand(() => SetCardSize(capturedPlugin, capturedWidget, "lg"), () => supportedSizes.Contains("lg")),
                CycleSizeCommand = new RelayCommand(() => CycleCardSize(capturedPlugin, capturedWidget), () => supportedSizes.Count > 1),
                HideCommand = new AsyncRelayCommand(() => HideCardAsync(capturedPlugin, capturedWidget, CancellationToken.None), null),
                ResetLayoutCommand = ResetLayoutCommand,
                Root = root,
            };
            card.MoveEarlierCommand = new RelayCommand(() => MoveCardByOffset(capturedPlugin, capturedWidget, -1), () => card.CanMoveEarlier);
            card.MoveLaterCommand = new RelayCommand(() => MoveCardByOffset(capturedPlugin, capturedWidget, 1), () => card.CanMoveLater);
            card.ApplySize(effectiveSize);
            return card;
        }

        private static List<string> ResolveSupportedSizes(IList<string> declared, string defaultSize)
        {
            var result = new List<string>();
            if (declared != null)
            {
                for (int i = 0; i < declared.Count; i++)
                {
                    string candidate = declared[i];
                    if (HomeWidgetLayoutStore.IsValidSize(candidate) && !result.Contains(candidate))
                    {
                        result.Add(candidate);
                    }
                }
            }

            if (result.Count == 0)
            {
                result.Add(defaultSize);
            }

            return result;
        }

        private async Task<WidgetNodeViewModel> BuildNodeAsync(
            InstalledWidget widget,
            WidgetLayoutNodeDefinition definition,
            SlotContext context,
            IDictionary<string, string> itemValues,
            bool bypassCache,
            int depth,
            bool onOverlay,
            CancellationToken ct,
            Func<bool> consumeNodeBudget,
            IDictionary<string, WidgetNormalMapAsset> assets = null)
        {
            if (definition == null || depth > MaxLayoutDepth || !consumeNodeBudget())
            {
                return null;
            }

            if (!string.IsNullOrEmpty(definition.VisibleWhen))
            {
                string check = context.ResolveSingle(definition.VisibleWhen, itemValues);
                if (string.IsNullOrEmpty(check))
                {
                    return null;
                }
            }

            string type = definition.Type ?? "text";
            switch (type)
            {
                case "box":
                {
                    bool showOverlay = string.Equals(definition.Overlay, "scrim", StringComparison.Ordinal);
                    bool childOnOverlay = onOverlay || showOverlay || !string.IsNullOrEmpty(definition.BackgroundImage);
                    var box = new WidgetBoxNodeViewModel
                    {
                        Padding = string.IsNullOrEmpty(definition.Padding) ? "none" : definition.Padding,
                        ShowOverlay = showOverlay,
                        Effect = WidgetEffectViewModel.FromDefinition(definition.Effect, assets),
                    };
                    if (!string.IsNullOrEmpty(definition.BackgroundImage))
                    {
                        string imageUrl = context.ResolveSingle(definition.BackgroundImage, itemValues);
                        if (IsHttpsUrl(imageUrl))
                        {
                            box.BackgroundImageBytes = await FetchAndDecodeImageSafeAsync(widget, imageUrl, widget.Contribution.CacheSeconds, bypassCache, ct).ConfigureAwait(false);
                        }
                    }

                    if (definition.Child != null)
                    {
                        box.Child = await BuildNodeAsync(widget, definition.Child, context, itemValues, bypassCache, depth + 1, childOnOverlay, ct, consumeNodeBudget, assets).ConfigureAwait(false);
                    }

                    return box;
                }
                case "stack":
                {
                    string spacing = string.IsNullOrEmpty(definition.Spacing) ? "sm" : definition.Spacing;
                    var stack = new WidgetStackNodeViewModel
                    {
                        Direction = string.IsNullOrEmpty(definition.Direction) ? "vertical" : definition.Direction,
                        Spacing = spacing,
                        SpacingValue = MapSpacing(spacing),
                    };
                    if (definition.Children != null)
                    {
                        for (int i = 0; i < definition.Children.Count; i++)
                        {
                            WidgetNodeViewModel child = await BuildNodeAsync(widget, definition.Children[i], context, itemValues, bypassCache, depth + 1, onOverlay, ct, consumeNodeBudget, assets).ConfigureAwait(false);
                            if (child != null)
                            {
                                stack.Children.Add(child);
                            }
                        }
                    }

                    return stack;
                }
                case "text":
                {
                    string role = string.IsNullOrEmpty(definition.Role) ? "body" : definition.Role;
                    return new WidgetTextNodeViewModel
                    {
                        Text = context.Format(definition.Content, itemValues),
                        Role = role,
                        MaxLines = definition.MaxLines > 0 ? Math.Min(definition.MaxLines, 10) : 4,
                        FontSize = MapFontSize(role),
                        IsBold = string.Equals(role, "title", StringComparison.Ordinal) || string.Equals(role, "subtitle", StringComparison.Ordinal),
                        UseLightText = onOverlay,
                    };
                }
                case "image":
                {
                    string heightKey = string.IsNullOrEmpty(definition.Height) ? "md" : definition.Height;
                    var image = new WidgetImageNodeViewModel
                    {
                        HeightKey = heightKey,
                        HeightValue = MapImageHeight(heightKey),
                        Alt = context.Format(definition.Alt, itemValues),
                    };
                    if (!string.IsNullOrEmpty(definition.Source))
                    {
                        string imageUrl = context.ResolveSingle(definition.Source, itemValues);
                        if (IsHttpsUrl(imageUrl))
                        {
                            image.ImageBytes = await FetchAndDecodeImageSafeAsync(widget, imageUrl, widget.Contribution.CacheSeconds, bypassCache, ct).ConfigureAwait(false);
                        }
                    }

                    return image;
                }
                case "button":
                {
                    WidgetActionDefinition action = definition.Action;
                    string url = null;
                    string commandId = null;
                    string eventId = null;
                    string payloadJson = null;
                    if (action != null)
                    {
                        if (string.Equals(action.Type, "openUrl", StringComparison.Ordinal))
                        {
                            url = action.Url != null && action.Url.StartsWith("%", StringComparison.Ordinal)
                                ? context.ResolveSingle(action.Url, itemValues)
                                : action.Url;
                        }
                        else if (string.Equals(action.Type, "runCommand", StringComparison.Ordinal))
                        {
                            commandId = action.Id;
                        }
                        else if (string.Equals(action.Type, "emitEvent", StringComparison.Ordinal))
                        {
                            eventId = action.EventId;
                            payloadJson = action.PayloadJson;
                        }
                    }

                    string capturedPlugin = widget.PluginId;
                    string capturedWidget = widget.WidgetId;
                    string style = string.IsNullOrEmpty(definition.Style) ? "ghost" : definition.Style;
                    var button = new WidgetButtonNodeViewModel
                    {
                        Label = context.Format(definition.Label, itemValues),
                        Style = style,
                        ClickCommand = new RelayCommand(() => ExecuteAction(capturedPlugin, capturedWidget, url, commandId, eventId, payloadJson), null),
                    };
                    return button;
                }
                case "badge":
                {
                    string tone = string.IsNullOrEmpty(definition.Tone) ? "neutral" : definition.Tone;
                    return new WidgetBadgeNodeViewModel
                    {
                        Content = context.Format(definition.Content, itemValues),
                        Tone = tone,
                    };
                }
                case "list":
                {
                    var listNode = new WidgetListNodeViewModel();
                    if (string.IsNullOrEmpty(definition.Source) || definition.ItemTemplate == null)
                    {
                        return listNode;
                    }

                    IList<IDictionary<string, string>> rows = context.GetList(definition.Source);
                    int limit = definition.MaxItems <= 0 ? MaxListItems : Math.Min(definition.MaxItems, MaxListItems);
                    int count = Math.Min(rows.Count, limit);
                    for (int i = 0; i < count; i++)
                    {
                        WidgetNodeViewModel rendered = await BuildNodeAsync(widget, definition.ItemTemplate, context, rows[i], bypassCache, depth + 1, onOverlay, ct, consumeNodeBudget).ConfigureAwait(false);
                        if (rendered != null)
                        {
                            listNode.Items.Add(rendered);
                        }
                    }

                    return listNode;
                }
                default:
                    return null;
            }
        }

        private async Task<byte[]> FetchAndDecodeImageSafeAsync(
            InstalledWidget widget,
            string url,
            int cacheSeconds,
            bool bypassCache,
            CancellationToken ct)
        {
            if (_resources == null)
            {
                return null;
            }

            try
            {
                byte[] raw = await _resources.FetchImageAsync(url, widget.Hosts, cacheSeconds, bypassCache, ct).ConfigureAwait(false);
                if (raw == null || raw.Length == 0)
                {
                    return null;
                }

                if (_imageDecoder != null)
                {
                    return await _imageDecoder.DecodeAsync(raw, MaxDecodedImageWidth).ConfigureAwait(false);
                }

                return raw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("widget image fetch failed: " + ex.Message);
                return null;
            }
        }

        private void ExecuteAction(string pluginId, string widgetId, string url, string commandId, string eventId, string payloadJson)
        {
            if (!string.IsNullOrEmpty(eventId))
            {
                IL1WidgetUiProvider l1Provider = _widgetManager as IL1WidgetUiProvider;
                if (l1Provider == null)
                {
                    return;
                }

                Task eventTask = DispatchEventSafeAsync(l1Provider, pluginId, widgetId, eventId, payloadJson);
                var ignoredEvent = eventTask.ContinueWith(
                    t => Log.Warn("widget emitEvent failed: " + t.Exception.GetBaseException().Message),
                    TaskContinuationOptions.OnlyOnFaulted);
                return;
            }

            if (!string.IsNullOrEmpty(commandId))
            {
                if (_commandDispatcher == null)
                {
                    return;
                }

                try
                {
                    Task task = _commandDispatcher.DispatchAsync(commandId);
                    if (task != null)
                    {
                        task.ContinueWith(
                            t => Log.Warn("widget runCommand failed: " + t.Exception.GetBaseException().Message),
                            TaskContinuationOptions.OnlyOnFaulted);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("widget runCommand failed: " + ex.Message);
                }

                return;
            }

            if (!IsHttpsUrl(url) || _shell == null)
            {
                return;
            }

            try
            {
                _shell.OpenUrl(url);
            }
            catch (Exception ex)
            {
                Log.Warn("widget openUrl failed: " + ex.Message);
            }
        }

        private async Task DispatchEventSafeAsync(
            IL1WidgetUiProvider l1Provider,
            string pluginId,
            string widgetId,
            string eventId,
            string payloadJson)
        {
            string stateJson = _hostBridge == null ? "{}" : _hostBridge.GetLauncherStateJson();
            L1WidgetRenderSnapshot snapshot = await l1Provider.DispatchWidgetEventAsync(
                pluginId,
                widgetId,
                eventId,
                payloadJson ?? "{}",
                stateJson,
                CancellationToken.None).ConfigureAwait(false);
            if (snapshot != null && snapshot.Contribution != null && snapshot.Contribution.Layout != null)
            {
                await ApplyDynamicContributionAsync(pluginId, widgetId, snapshot.Contribution, snapshot.Assets).ConfigureAwait(false);
            }
        }

        private static IDictionary<string, WidgetNormalMapAsset> ToAssetMap(IList<WidgetNormalMapAsset> assets)
        {
            var map = new Dictionary<string, WidgetNormalMapAsset>(StringComparer.Ordinal);
            if (assets != null)
            {
                for (int i = 0; i < assets.Count; i++)
                {
                    WidgetNormalMapAsset asset = assets[i];
                    if (asset != null && !string.IsNullOrEmpty(asset.Id))
                    {
                        map[asset.Id] = asset;
                    }
                }
            }

            return map;
        }

        private void ApplyOnUi(int version, Action apply)
        {
            Action guarded = () =>
            {
                if (version == Volatile.Read(ref _version))
                {
                    apply();
                }
            };
            if (_dispatcher != null && !_dispatcher.IsUiThread)
            {
                _dispatcher.Post(guarded);
            }
            else
            {
                guarded();
            }
        }

        private void ApplyOnUiImmediate(Action apply)
        {
            if (_dispatcher != null && !_dispatcher.IsUiThread)
            {
                _dispatcher.Post(apply);
            }
            else
            {
                apply();
            }
        }

        private void RaiseHostChanged()
        {
            RaisePropertyChanged("HomeCards");
            EventHandler handler = Changed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private static bool IsHttpsUrl(string url)
        {
            Uri uri;
            return !string.IsNullOrEmpty(url)
                && Uri.TryCreate(url, UriKind.Absolute, out uri)
                && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(uri.UserInfo);
        }

        private static double MapSpacing(string spacing)
        {
            switch (spacing)
            {
                case "xs": return ThemeTokens.SpacingCaption;
                case "sm": return ThemeTokens.SpacingItem;
                case "md": return ThemeTokens.SpacingNested;
                case "lg": return ThemeTokens.SpacingPage;
                default: return ThemeTokens.SpacingItem;
            }
        }

        private static double MapFontSize(string role)
        {
            switch (role)
            {
                case "title": return ThemeTokens.FontSizeTitle;
                case "subtitle": return ThemeTokens.FontSizeSectionTitle;
                case "caption": return ThemeTokens.FontSizeCaption;
                default: return ThemeTokens.FontSizeBody;
            }
        }

        private static double MapImageHeight(string height)
        {
            switch (height)
            {
                case "sm": return ImageHeightSmall;
                case "lg": return ImageHeightLarge;
                default: return ImageHeightMedium;
            }
        }

        private sealed class SlotContext
        {
            private readonly IDictionary<string, WidgetSlotDefinition> _definitions;
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
            private readonly Dictionary<string, IList<IDictionary<string, string>>> _lists = new Dictionary<string, IList<IDictionary<string, string>>>(StringComparer.Ordinal);

            public SlotContext(IDictionary<string, WidgetSlotDefinition> definitions)
            {
                _definitions = definitions ?? new Dictionary<string, WidgetSlotDefinition>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, WidgetSlotDefinition> pair in _definitions)
                {
                    if (pair.Value == null)
                    {
                        continue;
                    }

                    if (pair.Value.Type == "text")
                    {
                        _values[pair.Key] = pair.Value.DefaultValue ?? string.Empty;
                    }
                    else if (pair.Value.Type == "list")
                    {
                        _lists[pair.Key] = new List<IDictionary<string, string>>();
                    }
                    else
                    {
                        _values[pair.Key] = string.Empty;
                    }
                }
            }

            public void Apply(WidgetFetchResult result, string sourceUrl)
            {
                if (result == null)
                {
                    return;
                }

                if (result.Values != null)
                {
                    foreach (KeyValuePair<string, string> pair in result.Values)
                    {
                        WidgetSlotDefinition definition;
                        string value = pair.Value ?? string.Empty;
                        if (_definitions.TryGetValue(pair.Key, out definition)
                            && (definition.Type == "image" || definition.Type == "url"))
                        {
                            value = WidgetResourceService.ResolveRelativeUrl(sourceUrl, value);
                        }

                        _values[pair.Key] = value;
                    }
                }

                if (result.Lists != null)
                {
                    foreach (KeyValuePair<string, IList<IDictionary<string, string>>> pair in result.Lists)
                    {
                        _lists[pair.Key] = pair.Value ?? new List<IDictionary<string, string>>();
                    }
                }
            }

            public string ResolveSingle(string reference, IDictionary<string, string> itemValues)
            {
                if (string.IsNullOrEmpty(reference))
                {
                    return string.Empty;
                }

                if (reference[0] != '%')
                {
                    return reference;
                }

                return Lookup(reference.Substring(1), itemValues);
            }

            public IList<IDictionary<string, string>> GetList(string reference)
            {
                if (string.IsNullOrEmpty(reference))
                {
                    return new List<IDictionary<string, string>>();
                }

                string key = reference[0] == '%' ? reference.Substring(1) : reference;
                IList<IDictionary<string, string>> items;
                return _lists.TryGetValue(key, out items) ? items : new List<IDictionary<string, string>>();
            }

            public string Format(string template, IDictionary<string, string> itemValues)
            {
                if (string.IsNullOrEmpty(template))
                {
                    return string.Empty;
                }

                var builder = new StringBuilder(template.Length);
                int i = 0;
                while (i < template.Length)
                {
                    char c = template[i];
                    if (c == '{')
                    {
                        int close = template.IndexOf('}', i + 1);
                        if (close > i + 1)
                        {
                            string candidate = template.Substring(i + 1, close - i - 1);
                            if (IsSlotToken(candidate))
                            {
                                builder.Append(Lookup(candidate, itemValues));
                                i = close + 1;
                                continue;
                            }
                        }
                    }
                    else if (c == '%' && i + 1 < template.Length && IsKeyStart(template[i + 1]))
                    {
                        int end = i + 1;
                        while (end < template.Length && IsKeyChar(template[end]))
                        {
                            end++;
                        }

                        string candidate = template.Substring(i + 1, end - i - 1);
                        if (IsSlotToken(candidate))
                        {
                            builder.Append(Lookup(candidate, itemValues));
                            i = end;
                            continue;
                        }
                    }

                    builder.Append(c);
                    i++;
                }

                return builder.ToString();
            }

            private string Lookup(string key, IDictionary<string, string> itemValues)
            {
                if (itemValues != null && key.StartsWith("item.", StringComparison.Ordinal))
                {
                    string field = key.Substring(5);
                    string itemValue;
                    return itemValues.TryGetValue(field, out itemValue) ? (itemValue ?? string.Empty) : string.Empty;
                }

                string value;
                return _values.TryGetValue(key, out value) ? (value ?? string.Empty) : string.Empty;
            }

            private static bool IsSlotToken(string token)
            {
                if (string.IsNullOrEmpty(token) || !IsKeyStart(token[0]) || token[token.Length - 1] == '.')
                {
                    return false;
                }

                for (int i = 1; i < token.Length; i++)
                {
                    char c = token[i];
                    if (!IsKeyChar(c))
                    {
                        return false;
                    }

                    if (c == '.' && (i + 1 >= token.Length || !IsKeyStart(token[i + 1])))
                    {
                        return false;
                    }
                }

                return true;
            }

            private static bool IsKeyStart(char c)
            {
                return c >= 'a' && c <= 'z';
            }

            private static bool IsKeyChar(char c)
            {
                return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '.';
            }
        }
    }
}
