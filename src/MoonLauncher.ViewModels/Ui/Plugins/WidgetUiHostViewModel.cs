using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public sealed class WidgetUiHostViewModel : ViewModelBase
    {
        private const string LayoutSettingsKey = "widgetHomeLayouts";
        private readonly IWidgetManager _widgetManager;
        private readonly IWidgetResourceService _resources;
        private readonly IShellService _shell;
        private readonly IUiDispatcher _dispatcher;
        private readonly CoreSettings _settings;
        private readonly object _sync = new object();
        private readonly Dictionary<string, CardLayoutValues> _defaultLayouts = new Dictionary<string, CardLayoutValues>(StringComparer.Ordinal);
        private CancellationTokenSource _loadCts;
        private int _version;
        private IReadOnlyDictionary<string, string> _themeTokens = new Dictionary<string, string>();
        private byte[] _backgroundImageBytes;
        private string _lastActionError;

        public WidgetUiHostViewModel(
            IWidgetManager widgetManager,
            IWidgetResourceService resources,
            IShellService shell,
            IUiDispatcher dispatcher,
            CoreSettings settings = null)
        {
            if (widgetManager == null)
            {
                throw new ArgumentNullException("widgetManager");
            }

            _widgetManager = widgetManager;
            _resources = resources;
            _shell = shell;
            _dispatcher = dispatcher;
            _settings = settings;
            HomeCards = new ObservableCollection<WidgetCardViewModel>();
            HomeCardsTopLeft = new ObservableCollection<WidgetCardViewModel>();
            HomeCardsTopRight = new ObservableCollection<WidgetCardViewModel>();
            HomeCardsBottomLeft = new ObservableCollection<WidgetCardViewModel>();
            HomeCardsBottomRight = new ObservableCollection<WidgetCardViewModel>();
            Pages = new ObservableCollection<WidgetPageViewModel>();
            NavPages = new ObservableCollection<WidgetPageViewModel>();
            SettingsSections = new ObservableCollection<WidgetSettingsSectionViewModel>();
            LastLoadTask = Task.FromResult(0);
            _widgetManager.Changed += OnWidgetManagerChanged;
        }

        public ObservableCollection<WidgetCardViewModel> HomeCards { get; private set; }

        public ObservableCollection<WidgetCardViewModel> HomeCardsTopLeft { get; private set; }

        public ObservableCollection<WidgetCardViewModel> HomeCardsTopRight { get; private set; }

        public ObservableCollection<WidgetCardViewModel> HomeCardsBottomLeft { get; private set; }

        public ObservableCollection<WidgetCardViewModel> HomeCardsBottomRight { get; private set; }

        public bool HasHomeCards { get { return HomeCards.Count > 0; } }

        public ObservableCollection<WidgetPageViewModel> Pages { get; private set; }

        public ObservableCollection<WidgetPageViewModel> NavPages { get; private set; }

        public ObservableCollection<WidgetSettingsSectionViewModel> SettingsSections { get; private set; }

        public IReadOnlyDictionary<string, string> ThemeTokens
        {
            get { return _themeTokens; }
            private set { _themeTokens = value; }
        }

        public byte[] BackgroundImageBytes
        {
            get { return _backgroundImageBytes; }
            private set
            {
                _backgroundImageBytes = value;
                HasBackgroundImage = value != null && value.Length > 0;
            }
        }

        public bool HasBackgroundImage { get; private set; }

        public Task LastLoadTask { get; private set; }

        public bool HasLastActionError
        {
            get { return !string.IsNullOrEmpty(LastActionError); }
        }

        public string LastActionError
        {
            get { return _lastActionError; }
            private set
            {
                if (_lastActionError == value)
                {
                    return;
                }

                _lastActionError = value;
                RaisePropertyChanged("LastActionError");
                RaisePropertyChanged("HasLastActionError");
            }
        }

        public event Action<string> ActionFailed;

        public string MoveHint { get { return L.Widgets.MoveHint; } }

        public string ResizeHint { get { return L.Widgets.ResizeHint; } }

        public string ResetLayoutHint { get { return L.Widgets.ResetLayoutHint; } }

        public event EventHandler Changed;

        public void MoveHomeCard(string pluginId, string widgetId, string position)
        {
            if (!IsQuadrant(position))
            {
                return;
            }

            WidgetCardViewModel card = FindHomeCard(pluginId, widgetId);
            if (card == null)
            {
                return;
            }

            if (string.Equals(card.Position, position, StringComparison.Ordinal) && IsInQuadrantCollection(card, position))
            {
                SaveCardLayout(card, position);
                return;
            }

            card.Position = position;
            RebucketHomeCards();
            SaveCardLayout(card, position);
            RaiseHostPropertiesChanged();
        }

        public void ResizeHomeCard(string pluginId, string widgetId, double width, double height)
        {
            WidgetCardViewModel card = FindHomeCard(pluginId, widgetId);
            if (card == null)
            {
                return;
            }

            if (!double.IsNaN(width))
            {
                if (width <= 0 || double.IsNegativeInfinity(width))
                {
                    card.Width = double.NaN;
                }
                else
                {
                    card.Width = Clamp(Math.Round(width), 180, 1200);
                }
            }

            if (!double.IsNaN(height) && !double.IsInfinity(height))
            {
                card.Height = Clamp(Math.Round(height), 100, 900);
            }

            JNode existing = GetSavedEntry(GetCardKey(pluginId, widgetId));
            string position = card.Position;
            if (existing != null)
            {
                JNode savedPosition = existing["position"];
                if (savedPosition != null && savedPosition.Type == JNodeType.String && IsQuadrant(savedPosition.AsString()))
                {
                    position = savedPosition.AsString();
                }
            }

            SaveCardLayout(card, position);
        }

        public void ResetHomeCardLayout(string pluginId, string widgetId)
        {
            WidgetCardViewModel card = FindHomeCard(pluginId, widgetId);
            if (card == null)
            {
                return;
            }

            CardLayoutValues defaults;
            if (_defaultLayouts.TryGetValue(GetCardKey(pluginId, widgetId), out defaults))
            {
                card.Position = defaults.Position;
                card.Width = defaults.Width;
                card.Height = defaults.Height;
            }

            RemoveSavedLayout(GetCardKey(pluginId, widgetId));
            RebucketHomeCards();
            RaiseHostPropertiesChanged();
        }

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

        private async Task LoadAsync(int version, CancellationToken ct)
        {
            try
            {
                IList<InstalledWidget> snapshot = await _widgetManager.GetWidgetsAsync(ct).ConfigureAwait(false);
                var homeCards = new List<WidgetCardViewModel>();
                var defaultLayouts = new Dictionary<string, CardLayoutValues>(StringComparer.Ordinal);
                var explicitPages = new List<WidgetPageViewModel>();
                var explicitPageKeys = new HashSet<string>(StringComparer.Ordinal);
                var navPages = new List<WidgetPageViewModel>();
                var navOnlyPages = new List<WidgetPageViewModel>();
                var navOnlyKeys = new HashSet<string>(StringComparer.Ordinal);
                var settingsSections = new List<WidgetSettingsSectionViewModel>();
                var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
                byte[] backgroundBytes = null;

                var widgets = new List<InstalledWidget>();
                if (snapshot != null)
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        InstalledWidget widget = snapshot[i];
                        if (widget != null && widget.IsEnabled && widget.Contribution != null)
                        {
                            widgets.Add(widget);
                        }
                    }

                    PruneOrphanedHomeLayouts(snapshot);
                }

                for (int i = 0; i < widgets.Count; i++)
                {
                    InstalledWidget widget = widgets[i];
                    if (!string.Equals(widget.Contribution.Slot, "app.page", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    try
                    {
                        string pageKey = ResolvePageKey(widget);
                        if (explicitPageKeys.Contains(pageKey))
                        {
                            continue;
                        }

                        WidgetNodeViewModel root = widget.Contribution.Layout != null
                            ? await BuildNodeAsync(widget, widget.Contribution.Layout, ct).ConfigureAwait(false)
                            : new WidgetTextNodeViewModel();
                        explicitPageKeys.Add(pageKey);
                        explicitPages.Add(new WidgetPageViewModel
                        {
                            Key = pageKey,
                            Title = string.IsNullOrEmpty(widget.Title) ? pageKey : widget.Title,
                            Root = root,
                        });
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("widget app.page build failed: " + ex.Message);
                    }
                }

                for (int i = 0; i < widgets.Count; i++)
                {
                    InstalledWidget widget = widgets[i];
                    try
                    {
                        await ProcessContributionAsync(
                            widget,
                            homeCards,
                            defaultLayouts,
                            navPages,
                            navOnlyPages,
                            navOnlyKeys,
                            explicitPageKeys,
                            settingsSections,
                            tokens,
                            bytes => backgroundBytes = bytes,
                            ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("widget contribution build failed: " + ex.Message);
                    }
                }

                var pages = new List<WidgetPageViewModel>(explicitPages);
                pages.AddRange(navOnlyPages);
                ApplyOnUi(version, () =>
                {
                    HomeCards.Clear();
                    for (int i = 0; i < homeCards.Count; i++)
                    {
                        HomeCards.Add(homeCards[i]);
                    }

                    _defaultLayouts.Clear();
                    foreach (KeyValuePair<string, CardLayoutValues> pair in defaultLayouts)
                    {
                        _defaultLayouts[pair.Key] = pair.Value;
                    }

                    RebucketHomeCards();

                    Pages.Clear();
                    for (int i = 0; i < pages.Count; i++)
                    {
                        Pages.Add(pages[i]);
                    }

                    NavPages.Clear();
                    for (int i = 0; i < navPages.Count; i++)
                    {
                        NavPages.Add(navPages[i]);
                    }

                    SettingsSections.Clear();
                    for (int i = 0; i < settingsSections.Count; i++)
                    {
                        SettingsSections.Add(settingsSections[i]);
                    }

                    ThemeTokens = new Dictionary<string, string>(tokens, StringComparer.Ordinal);
                    BackgroundImageBytes = backgroundBytes;
                    RaiseHostPropertiesChanged();
                    EventHandler handler = Changed;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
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

        private async Task ProcessContributionAsync(
            InstalledWidget widget,
            List<WidgetCardViewModel> homeCards,
            Dictionary<string, CardLayoutValues> defaultLayouts,
            List<WidgetPageViewModel> navPages,
            List<WidgetPageViewModel> navOnlyPages,
            HashSet<string> navOnlyKeys,
            HashSet<string> explicitPageKeys,
            List<WidgetSettingsSectionViewModel> settingsSections,
            Dictionary<string, string> tokens,
            Action<byte[]> setBackground,
            CancellationToken ct)
        {
            WidgetContributionDefinition contribution = widget.Contribution;
            string slot = contribution.Slot ?? string.Empty;
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (contribution.Defaults != null)
            {
                foreach (KeyValuePair<string, string> pair in contribution.Defaults)
                {
                    values[pair.Key] = pair.Value;
                }
            }

            if (contribution.StartupActions != null)
            {
                for (int i = 0; i < contribution.StartupActions.Count; i++)
                {
                    WidgetFetchActionDefinition action = contribution.StartupActions[i];
                    if (action == null || (!string.IsNullOrEmpty(action.Type) && !string.Equals(action.Type, "fetchJson", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    try
                    {
                        IDictionary<string, string> fields = await _resources.FetchFieldsAsync(
                            action.Url,
                            action.Extract,
                            widget.Permissions,
                            contribution.CacheSeconds,
                            ct).ConfigureAwait(false);
                        if (fields != null)
                        {
                            foreach (KeyValuePair<string, string> pair in fields)
                            {
                                values[pair.Key] = pair.Value;
                            }
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("widget startup fetch failed: " + ex.Message);
                    }
                }
            }

            if (string.Equals(slot, "home.right", StringComparison.Ordinal) && contribution.Layout != null)
            {
                WidgetNodeViewModel root = await BuildNodeAsync(widget, contribution.Layout, values, ct).ConfigureAwait(false);
                var box = root as WidgetBoxNodeViewModel;
                if (box != null)
                {
                    box.MinHeight = 0;
                    box.MaxHeight = 10000;
                }

                string title = string.IsNullOrEmpty(widget.Title) ? FindFirstText(contribution.Layout, values) ?? widget.WidgetId : widget.Title;
                CardLayoutValues defaults = CreateDefaultLayout(contribution);
                var card = new WidgetCardViewModel
                {
                    PluginId = widget.PluginId,
                    WidgetId = widget.WidgetId,
                    Slot = slot,
                    Title = title,
                    Description = widget.Description,
                    Root = root,
                    Host = this,
                    Position = defaults.Position,
                    Width = defaults.Width,
                    Height = defaults.Height,
                };
                ApplySavedLayout(card);
                defaultLayouts[GetCardKey(widget.PluginId, widget.WidgetId)] = defaults;
                homeCards.Add(card);
            }
            else if (string.Equals(slot, "nav.items", StringComparison.Ordinal))
            {
                string pageKey = ResolvePageKey(widget);
                WidgetNodeViewModel root = contribution.Layout != null
                    ? await BuildNodeAsync(widget, contribution.Layout, values, ct).ConfigureAwait(false)
                    : new WidgetTextNodeViewModel();
                var page = new WidgetPageViewModel
                {
                    Key = pageKey,
                    Title = string.IsNullOrEmpty(widget.Title) ? pageKey : widget.Title,
                    Root = root,
                };
                navPages.Add(page);
                if (!explicitPageKeys.Contains(pageKey) && navOnlyKeys.Add(pageKey))
                {
                    navOnlyPages.Add(page);
                }
            }
            else if (string.Equals(slot, "theme.tokens", StringComparison.Ordinal) && contribution.Tokens != null)
            {
                foreach (KeyValuePair<string, string> pair in contribution.Tokens)
                {
                    tokens[pair.Key] = pair.Value;
                }
            }
            else if (string.Equals(slot, "app.background", StringComparison.Ordinal) && contribution.Layout != null)
            {
                WidgetNodeViewModel built = await BuildNodeAsync(widget, contribution.Layout, values, ct).ConfigureAwait(false);
                var box = built as WidgetBoxNodeViewModel;
                if (box != null && box.HasBackgroundImage)
                {
                    setBackground(box.BackgroundImageBytes);
                }
                else
                {
                    string url = FindBackgroundUrl(contribution.Layout, values);
                    if (url != null)
                    {
                        setBackground(await FetchImageSafeAsync(widget, url, contribution.CacheSeconds, ct).ConfigureAwait(false));
                    }
                }
            }
            else if (string.Equals(slot, "settings.section", StringComparison.Ordinal) && contribution.Layout != null)
            {
                settingsSections.Add(new WidgetSettingsSectionViewModel
                {
                    Key = "sec-plugin-" + widget.WidgetId,
                    Title = widget.Title,
                    Root = await BuildNodeAsync(widget, contribution.Layout, values, ct).ConfigureAwait(false),
                });
            }
        }

        private async Task<WidgetNodeViewModel> BuildNodeAsync(InstalledWidget widget, WidgetLayoutNodeDefinition definition, CancellationToken ct)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (widget.Contribution.Defaults != null)
            {
                foreach (KeyValuePair<string, string> pair in widget.Contribution.Defaults)
                {
                    values[pair.Key] = pair.Value;
                }
            }

            if (widget.Contribution.StartupActions != null)
            {
                for (int i = 0; i < widget.Contribution.StartupActions.Count; i++)
                {
                    WidgetFetchActionDefinition action = widget.Contribution.StartupActions[i];
                    if (action == null || (!string.IsNullOrEmpty(action.Type) && !string.Equals(action.Type, "fetchJson", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    try
                    {
                        IDictionary<string, string> fields = await _resources.FetchFieldsAsync(action.Url, action.Extract, widget.Permissions, widget.Contribution.CacheSeconds, ct).ConfigureAwait(false);
                        if (fields != null)
                        {
                            foreach (KeyValuePair<string, string> pair in fields)
                            {
                                values[pair.Key] = pair.Value;
                            }
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("widget startup fetch failed: " + ex.Message);
                    }
                }
            }

            return await BuildNodeAsync(widget, definition, values, ct).ConfigureAwait(false);
        }

        private async Task<WidgetNodeViewModel> BuildNodeAsync(
            InstalledWidget widget,
            WidgetLayoutNodeDefinition definition,
            IDictionary<string, string> values,
            CancellationToken ct,
            bool onOverlay = false)
        {
            if (definition == null)
            {
                return null;
            }

            string type = (definition.Type ?? "text").ToLowerInvariant();
            if (type == "box")
            {
                bool showOverlay = IsOverlayEnabled(definition.Overlay);
                bool childOnOverlay = onOverlay || showOverlay || !string.IsNullOrEmpty(definition.BackgroundImage);
                var box = new WidgetBoxNodeViewModel
                {
                    Padding = definition.Padding,
                    ShowOverlay = showOverlay,
                    Child = await BuildNodeAsync(widget, definition.Child, values, ct, childOnOverlay).ConfigureAwait(false),
                };
                string imageUrl = ReplaceTokens(definition.BackgroundImage, values);
                if (IsHttpUrl(imageUrl))
                {
                    box.BackgroundImageBytes = await FetchImageSafeAsync(widget, imageUrl, widget.Contribution.CacheSeconds, ct).ConfigureAwait(false);
                }

                return box;
            }

            if (type == "stack")
            {
                var stack = new WidgetStackNodeViewModel
                {
                    Padding = definition.Padding,
                    Direction = string.IsNullOrEmpty(definition.Direction) ? "vertical" : definition.Direction,
                    SpacingValue = ParseSpacing(definition.Spacing),
                };
                if (definition.Children != null)
                {
                    for (int i = 0; i < definition.Children.Count; i++)
                    {
                        WidgetNodeViewModel child = await BuildNodeAsync(widget, definition.Children[i], values, ct, onOverlay).ConfigureAwait(false);
                        if (child != null)
                        {
                            stack.Children.Add(child);
                        }
                    }
                }

                return stack;
            }

            if (type == "button")
            {
                if (definition.Action == null)
                {
                    return null;
                }

                var button = new WidgetButtonNodeViewModel
                {
                    Padding = definition.Padding,
                    Label = ReplaceTokens(definition.Label, values),
                    Style = definition.Style,
                };
                if (string.Equals(definition.Action.Type, "openUrl", StringComparison.OrdinalIgnoreCase))
                {
                    string url = ReplaceTokens(definition.Action.Url, values);
                    button.ClickCommand = new RelayCommand(() => OpenButtonUrl(url), null);
                    return button;
                }

                if (string.Equals(definition.Action.Type, "invokeWidget", StringComparison.OrdinalIgnoreCase))
                {
                    WidgetActionDefinition action = definition.Action;
                    var busy = new int[1];
                    button.ClickCommand = new RelayCommand(() =>
                    {
                        if (Interlocked.CompareExchange(ref busy[0], 1, 0) != 0)
                        {
                            return;
                        }

                        Task ignored = ExecuteInvokeSafeAsync(widget, values, action, () => Interlocked.Exchange(ref busy[0], 0));
                    }, null);
                    return button;
                }

                return null;
            }

            string role = definition.Role ?? string.Empty;
            string normalizedRole = role.ToLowerInvariant();
            return new WidgetTextNodeViewModel
            {
                Padding = definition.Padding,
                Text = ReplaceTokens(definition.Content, values),
                Role = role,
                MaxLines = definition.MaxLines > 0 ? definition.MaxLines : 4,
                FontSize = normalizedRole == "title" ? 20 : normalizedRole == "subtitle" ? 16 : 14,
                IsBold = normalizedRole == "title",
                UseLightText = onOverlay,
            };
        }

        private async Task<byte[]> FetchImageSafeAsync(InstalledWidget widget, string url, int cacheSeconds, CancellationToken ct)
        {
            try
            {
                return await _resources.FetchImageAsync(url, widget.Permissions, cacheSeconds, ct).ConfigureAwait(false);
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

        private void OpenButtonUrl(string url)
        {
            if (!IsHttpUrl(url) || _shell == null)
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

        private async Task ExecuteInvokeSafeAsync(InstalledWidget widget, IDictionary<string, string> values, WidgetActionDefinition action, Action done)
        {
            try
            {
                await ExecuteInvokeAsync(widget, values, action).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Warn("widget invokeWidget failed: " + ex.Message);
                ReportActionError(L.Widgets.ErrorPluginExec);
            }
            finally
            {
                done();
            }
        }

        private async Task ExecuteInvokeAsync(InstalledWidget widget, IDictionary<string, string> values, WidgetActionDefinition action)
        {
            IList<InstalledWidget> snapshot = await _widgetManager.GetWidgetsAsync(CancellationToken.None).ConfigureAwait(false);
            bool enabled = false;
            if (snapshot != null)
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    InstalledWidget item = snapshot[i];
                    if (item != null && string.Equals(item.PluginId, widget.PluginId, StringComparison.Ordinal)
                        && string.Equals(item.WidgetId, widget.WidgetId, StringComparison.Ordinal) && item.IsEnabled)
                    {
                        enabled = true;
                        break;
                    }
                }
            }

            if (!enabled)
            {
                ReportActionError(L.Widgets.ErrorPluginDisabled);
                return;
            }

            IWidgetPackageManager packages = _widgetManager as IWidgetPackageManager;
            if (packages == null)
            {
                ReportActionError(L.Widgets.ErrorPluginExec);
                return;
            }

            string json = await packages.InvokeL1Async(
                widget.PluginId,
                widget.WidgetId,
                action.Method,
                string.IsNullOrEmpty(action.Args) ? "{}" : action.Args,
                CancellationToken.None).ConfigureAwait(false);

            JNode root = string.IsNullOrWhiteSpace(json) ? JNode.CreateObject() : JNode.Parse(json);
            if (action.Extract != null && action.Extract.Count > 0)
            {
                foreach (KeyValuePair<string, string> pair in action.Extract)
                {
                    string extracted;
                    if (TryExtractValue(root, pair.Value, out extracted))
                    {
                        values[pair.Key] = extracted;
                    }
                }
            }
            else if (root.Type == JNodeType.Object)
            {
                foreach (KeyValuePair<string, JNode> pair in root.Properties())
                {
                    string scalar = ScalarText(pair.Value);
                    if (scalar != null)
                    {
                        values[pair.Key] = scalar;
                    }
                }
            }

            WidgetNodeViewModel newRoot = widget.Contribution.Layout != null
                ? await BuildNodeAsync(widget, widget.Contribution.Layout, values, CancellationToken.None).ConfigureAwait(false)
                : new WidgetTextNodeViewModel();
            var box = newRoot as WidgetBoxNodeViewModel;
            if (box != null)
            {
                box.MinHeight = 0;
                box.MaxHeight = 10000;
            }

            RunOnUi(() =>
            {
                WidgetCardViewModel card = FindHomeCard(widget.PluginId, widget.WidgetId);
                if (card != null)
                {
                    card.Root = newRoot;
                }

                string pageKey = ResolvePageKey(widget);
                UpdatePageRoots(Pages, pageKey, newRoot);
                UpdatePageRoots(NavPages, pageKey, newRoot);

                bool settingsUpdated = false;
                string sectionKey = "sec-plugin-" + widget.WidgetId;
                for (int i = 0; i < SettingsSections.Count; i++)
                {
                    if (string.Equals(SettingsSections[i].Key, sectionKey, StringComparison.Ordinal))
                    {
                        SettingsSections[i].Root = newRoot;
                        settingsUpdated = true;
                    }
                }

                RaisePropertyChanged("HomeCards");
                RaisePropertyChanged("Pages");
                RaisePropertyChanged("NavPages");
                if (settingsUpdated)
                {
                    RaisePropertyChanged("SettingsSections");
                }

                LastActionError = null;
            });
        }

        private static bool TryExtractValue(JNode root, string expression, out string value)
        {
            value = null;
            if (root == null || string.IsNullOrWhiteSpace(expression))
            {
                return false;
            }

            JNode current = root;
            int pos = 0;
            while (pos < expression.Length)
            {
                if (expression[pos] == '.')
                {
                    pos++;
                    continue;
                }

                if (expression[pos] == '[')
                {
                    int close = expression.IndexOf(']', pos + 1);
                    if (close < 0 || current == null || current.Type != JNodeType.Array)
                    {
                        return false;
                    }

                    int index;
                    if (!int.TryParse(expression.Substring(pos + 1, close - pos - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out index)
                        || index < 0 || index >= current.Count)
                    {
                        return false;
                    }

                    current = current.Get(index);
                    pos = close + 1;
                }
                else
                {
                    int end = pos;
                    while (end < expression.Length && expression[end] != '.' && expression[end] != '[')
                    {
                        end++;
                    }

                    if (current == null || current.Type != JNodeType.Object)
                    {
                        return false;
                    }

                    current = current[expression.Substring(pos, end - pos)];
                    if (current == null)
                    {
                        return false;
                    }

                    pos = end;
                }
            }

            value = ScalarText(current);
            return value != null;
        }

        private static string ScalarText(JNode node)
        {
            if (node == null)
            {
                return null;
            }

            switch (node.Type)
            {
                case JNodeType.String:
                    return node.AsString() ?? string.Empty;
                case JNodeType.Number:
                    return node.AsNumber().ToString("R", CultureInfo.InvariantCulture);
                case JNodeType.Bool:
                    return node.AsBool().ToString();
                default:
                    return null;
            }
        }

        private void ReportActionError(string message)
        {
            RunOnUi(() =>
            {
                LastActionError = message;
                Action<string> handler = ActionFailed;
                if (handler != null)
                {
                    handler(message);
                }
            });
        }

        private void RunOnUi(Action action)
        {
            if (_dispatcher != null && !_dispatcher.IsUiThread)
            {
                _dispatcher.Post(action);
            }
            else
            {
                action();
            }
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

        private static string ResolvePageKey(InstalledWidget widget)
        {
            string pageKey = widget.Contribution.PageKey;
            return string.IsNullOrEmpty(pageKey) ? "plugin-" + widget.PluginId + "-" + widget.WidgetId : pageKey;
        }

        private static bool IsHttpUrl(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri)
                && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsOverlayEnabled(string overlay)
        {
            return !string.IsNullOrWhiteSpace(overlay)
                && !string.Equals(overlay, "false", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(overlay, "none", StringComparison.OrdinalIgnoreCase);
        }

        private static double ParseSpacing(string spacing)
        {
            switch ((spacing ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "xs": return 4;
                case "sm": return 8;
                case "md": return 12;
                case "lg": return 20;
            }

            double value;
            return double.TryParse(spacing, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0 ? value : 8;
        }

        private static string ReplaceTokens(string text, IDictionary<string, string> values)
        {
            if (string.IsNullOrEmpty(text) || values == null)
            {
                return text;
            }

            foreach (KeyValuePair<string, string> pair in values.OrderByDescending(item => item.Key == null ? 0 : item.Key.Length))
            {
                if (string.IsNullOrEmpty(pair.Key))
                {
                    continue;
                }

                string token = pair.Key[0] == '%' ? pair.Key : "%" + pair.Key;
                text = text.Replace(token, pair.Value ?? string.Empty);
            }

            return text;
        }

        private static string FindFirstText(WidgetLayoutNodeDefinition node, IDictionary<string, string> values)
        {
            if (node == null)
            {
                return null;
            }

            string text = ReplaceTokens(node.Content, values);
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }

            if (node.Children != null)
            {
                for (int i = 0; i < node.Children.Count; i++)
                {
                    string found = FindFirstText(node.Children[i], values);
                    if (!string.IsNullOrEmpty(found))
                    {
                        return found;
                    }
                }
            }

            return FindFirstText(node.Child, values);
        }

        private static string FindBackgroundUrl(WidgetLayoutNodeDefinition node, IDictionary<string, string> values)
        {
            if (node == null)
            {
                return null;
            }

            string url = ReplaceTokens(node.BackgroundImage, values);
            if (IsHttpUrl(url))
            {
                return url;
            }

            if (node.Children != null)
            {
                for (int i = 0; i < node.Children.Count; i++)
                {
                    string found = FindBackgroundUrl(node.Children[i], values);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }

            return FindBackgroundUrl(node.Child, values);
        }

        private sealed class CardLayoutValues
        {
            public string Position { get; set; }
            public double Width { get; set; }
            public double Height { get; set; }
        }

        private static CardLayoutValues CreateDefaultLayout(WidgetContributionDefinition contribution)
        {
            double height = contribution.Height >= 100 && contribution.Height <= 900
                ? contribution.Height
                : contribution.Height >= 1 && contribution.Height <= 99 ? 100 : 220;
            return new CardLayoutValues
            {
                Position = IsQuadrant(contribution.Position) ? contribution.Position : "auto",
                Width = contribution.Width > 0 ? Math.Min(Math.Max(contribution.Width, 180), 1200) : double.NaN,
                Height = height,
            };
        }

        private static bool IsQuadrant(string position)
        {
            return string.Equals(position, "top-left", StringComparison.Ordinal)
                || string.Equals(position, "top-right", StringComparison.Ordinal)
                || string.Equals(position, "bottom-left", StringComparison.Ordinal)
                || string.Equals(position, "bottom-right", StringComparison.Ordinal);
        }

        private static double Clamp(double value, double min, double max)
        {
            return value < min ? min : value > max ? max : value;
        }

        private static string GetCardKey(string pluginId, string widgetId)
        {
            return (pluginId ?? string.Empty) + "|" + (widgetId ?? string.Empty);
        }

        private static void UpdatePageRoots(IList<WidgetPageViewModel> pages, string pageKey, WidgetNodeViewModel newRoot)
        {
            for (int i = 0; i < pages.Count; i++)
            {
                if (pages[i] != null && string.Equals(pages[i].Key, pageKey, StringComparison.Ordinal))
                {
                    pages[i].Root = newRoot;
                }
            }
        }

        private WidgetCardViewModel FindHomeCard(string pluginId, string widgetId)
        {
            for (int i = 0; i < HomeCards.Count; i++)
            {
                WidgetCardViewModel card = HomeCards[i];
                if (string.Equals(card.PluginId, pluginId, StringComparison.Ordinal)
                    && string.Equals(card.WidgetId, widgetId, StringComparison.Ordinal))
                {
                    return card;
                }
            }

            return null;
        }

        private void RebucketHomeCards()
        {
            HomeCardsTopLeft.Clear();
            HomeCardsTopRight.Clear();
            HomeCardsBottomLeft.Clear();
            HomeCardsBottomRight.Clear();

            for (int i = 0; i < HomeCards.Count; i++)
            {
                AddToQuadrant(HomeCards[i], HomeCards[i].Position);
            }

            for (int i = 0; i < HomeCards.Count; i++)
            {
                WidgetCardViewModel card = HomeCards[i];
                if (IsQuadrant(card.Position))
                {
                    continue;
                }

                ObservableCollection<WidgetCardViewModel> target = HomeCardsTopLeft;
                int minCount = target.Count;
                if (HomeCardsTopRight.Count < minCount)
                {
                    target = HomeCardsTopRight;
                    minCount = target.Count;
                }

                if (HomeCardsBottomLeft.Count < minCount)
                {
                    target = HomeCardsBottomLeft;
                    minCount = target.Count;
                }

                if (HomeCardsBottomRight.Count < minCount)
                {
                    target = HomeCardsBottomRight;
                }

                target.Add(card);
            }

            RaisePropertyChanged("HasHomeCards");
        }

        private void AddToQuadrant(WidgetCardViewModel card, string position)
        {
            if (string.Equals(position, "top-left", StringComparison.Ordinal)) HomeCardsTopLeft.Add(card);
            else if (string.Equals(position, "top-right", StringComparison.Ordinal)) HomeCardsTopRight.Add(card);
            else if (string.Equals(position, "bottom-left", StringComparison.Ordinal)) HomeCardsBottomLeft.Add(card);
            else if (string.Equals(position, "bottom-right", StringComparison.Ordinal)) HomeCardsBottomRight.Add(card);
        }

        private void ApplySavedLayout(WidgetCardViewModel card)
        {
            JNode entry = GetSavedEntry(GetCardKey(card.PluginId, card.WidgetId));
            if (entry == null)
            {
                return;
            }

            JNode position = entry["position"];
            if (position != null && position.Type == JNodeType.String && IsQuadrant(position.AsString()))
            {
                card.Position = position.AsString();
            }

            JNode width = entry["width"];
            if (width != null && width.Type == JNodeType.Number && !double.IsNaN(width.AsNumber()) && !double.IsInfinity(width.AsNumber()))
            {
                card.Width = width.AsNumber() == 0 ? double.NaN : Clamp(width.AsNumber(), 180, 1200);
            }

            JNode height = entry["height"];
            if (height != null && height.Type == JNodeType.Number && !double.IsNaN(height.AsNumber()) && !double.IsInfinity(height.AsNumber()) && height.AsNumber() > 0)
            {
                card.Height = Clamp(height.AsNumber(), 100, 900);
            }
        }

        private JNode GetSavedEntry(string key)
        {
            if (_settings == null)
            {
                return null;
            }

            JNode root = _settings.GetNode(LayoutSettingsKey);
            if (root == null || root.Type != JNodeType.Object)
            {
                return null;
            }

            JNode entry = root[key];
            return entry != null && entry.Type == JNodeType.Object ? entry : null;
        }

        private void SaveCardLayout(WidgetCardViewModel card, string position)
        {
            if (_settings == null)
            {
                return;
            }

            JNode root = _settings.GetNode(LayoutSettingsKey);
            if (root == null || root.Type != JNodeType.Object)
            {
                root = JNode.CreateObject();
            }

            var entry = JNode.CreateObject();
            entry["position"] = JNode.CreateString(position ?? card.Position);
            entry["width"] = JNode.CreateNumber(double.IsNaN(card.Width) || card.Width <= 0 ? 0 : card.Width);
            entry["height"] = JNode.CreateNumber(card.Height);
            root[GetCardKey(card.PluginId, card.WidgetId)] = entry;
            _settings.SetNode(LayoutSettingsKey, root);
        }

        private void PruneOrphanedHomeLayouts(IList<InstalledWidget> snapshot)
        {
            if (_settings == null || snapshot == null)
            {
                return;
            }

            var installedPluginIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (snapshot[i] != null && !string.IsNullOrEmpty(snapshot[i].PluginId))
                {
                    installedPluginIds.Add(snapshot[i].PluginId);
                }
            }

            JNode root = _settings.GetNode(LayoutSettingsKey);
            if (root == null || root.Type != JNodeType.Object)
            {
                return;
            }

            var staleKeys = new List<string>();
            foreach (KeyValuePair<string, JNode> pair in root.Properties())
            {
                int separator = pair.Key.IndexOf('|');
                if (separator <= 0)
                {
                    continue;
                }

                string pluginId = pair.Key.Substring(0, separator);
                if (!installedPluginIds.Contains(pluginId))
                {
                    staleKeys.Add(pair.Key);
                }
            }

            if (staleKeys.Count == 0)
            {
                return;
            }

            for (int i = 0; i < staleKeys.Count; i++)
            {
                root.Remove(staleKeys[i]);
            }

            _settings.SetNode(LayoutSettingsKey, root);
        }

        private bool IsInQuadrantCollection(WidgetCardViewModel card, string position)
        {
            if (string.Equals(position, "top-left", StringComparison.Ordinal)) return HomeCardsTopLeft.Contains(card);
            if (string.Equals(position, "top-right", StringComparison.Ordinal)) return HomeCardsTopRight.Contains(card);
            if (string.Equals(position, "bottom-left", StringComparison.Ordinal)) return HomeCardsBottomLeft.Contains(card);
            if (string.Equals(position, "bottom-right", StringComparison.Ordinal)) return HomeCardsBottomRight.Contains(card);
            return false;
        }

        private void RemoveSavedLayout(string key)
        {
            if (_settings == null)
            {
                return;
            }

            JNode root = _settings.GetNode(LayoutSettingsKey);
            if (root == null || root.Type != JNodeType.Object)
            {
                return;
            }

            root.Remove(key);
            _settings.SetNode(LayoutSettingsKey, root);
        }

        private void RaiseHostPropertiesChanged()
        {
            RaisePropertyChanged("ThemeTokens");
            RaisePropertyChanged("BackgroundImageBytes");
            RaisePropertyChanged("HasBackgroundImage");
            RaisePropertyChanged("HomeCards");
            RaisePropertyChanged("HomeCardsTopLeft");
            RaisePropertyChanged("HomeCardsTopRight");
            RaisePropertyChanged("HomeCardsBottomLeft");
            RaisePropertyChanged("HomeCardsBottomRight");
            RaisePropertyChanged("HasHomeCards");
            RaisePropertyChanged("Pages");
            RaisePropertyChanged("NavPages");
            RaisePropertyChanged("SettingsSections");
        }
    }
}
