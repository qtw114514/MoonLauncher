using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.ViewModels.Ui.Plugins
{
    public sealed class WidgetUiHostViewModel : ViewModelBase
    {
        private readonly IWidgetManager _widgetManager;
        private readonly IWidgetResourceService _resources;
        private readonly IShellService _shell;
        private readonly IUiDispatcher _dispatcher;
        private readonly object _sync = new object();
        private CancellationTokenSource _loadCts;
        private int _version;
        private IReadOnlyDictionary<string, string> _themeTokens = new Dictionary<string, string>();
        private byte[] _backgroundImageBytes;

        public WidgetUiHostViewModel(
            IWidgetManager widgetManager,
            IWidgetResourceService resources,
            IShellService shell,
            IUiDispatcher dispatcher)
        {
            if (widgetManager == null)
            {
                throw new ArgumentNullException("widgetManager");
            }

            _widgetManager = widgetManager;
            _resources = resources;
            _shell = shell;
            _dispatcher = dispatcher;
            HomeCards = new ObservableCollection<WidgetCardViewModel>();
            Pages = new ObservableCollection<WidgetPageViewModel>();
            NavPages = new ObservableCollection<WidgetPageViewModel>();
            SettingsSections = new ObservableCollection<WidgetSettingsSectionViewModel>();
            LastLoadTask = Task.FromResult(0);
            _widgetManager.Changed += OnWidgetManagerChanged;
        }

        public ObservableCollection<WidgetCardViewModel> HomeCards { get; private set; }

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
                string title = string.IsNullOrEmpty(widget.Title) ? FindFirstText(contribution.Layout, values) ?? widget.WidgetId : widget.Title;
                homeCards.Add(new WidgetCardViewModel
                {
                    PluginId = widget.PluginId,
                    WidgetId = widget.WidgetId,
                    Slot = slot,
                    Title = title,
                    Description = widget.Description,
                    Root = root,
                });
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
                string url = definition.Action != null && string.Equals(definition.Action.Type, "openUrl", StringComparison.OrdinalIgnoreCase)
                    ? ReplaceTokens(definition.Action.Url, values)
                    : null;
                var button = new WidgetButtonNodeViewModel
                {
                    Padding = definition.Padding,
                    Label = ReplaceTokens(definition.Label, values),
                    Style = definition.Style,
                };
                button.ClickCommand = new RelayCommand(() => OpenButtonUrl(url), null);
                return button;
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

        private void RaiseHostPropertiesChanged()
        {
            RaisePropertyChanged("ThemeTokens");
            RaisePropertyChanged("BackgroundImageBytes");
            RaisePropertyChanged("HasBackgroundImage");
            RaisePropertyChanged("HomeCards");
            RaisePropertyChanged("Pages");
            RaisePropertyChanged("NavPages");
            RaisePropertyChanged("SettingsSections");
        }
    }
}
