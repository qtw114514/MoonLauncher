using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Plugins;
using MoonLauncher.ViewModels.Ui.Tasks;

namespace MoonLauncher.ViewModels.Ui
{
    public class MainViewModel : ViewModelBase, IDisposable
    {
        private readonly IUiDispatcher _dispatcher;
        private readonly INavigationService _navigation;
        private readonly Dictionary<string, Func<ViewModelBase>> _pageFactories =
            new Dictionary<string, Func<ViewModelBase>>(StringComparer.Ordinal);
        private readonly Dictionary<string, ViewModelBase> _pages =
            new Dictionary<string, ViewModelBase>(StringComparer.Ordinal);
        private readonly List<GlobalSearchEntry> _searchEntries;
        private ViewModelBase _currentView;
        private IPageLifecycle _activeLifecycle;
        private string _globalSearchText = string.Empty;
        private List<GlobalSearchEntry> _searchResults = new List<GlobalSearchEntry>();
        private GlobalSearchEntry _selectedSearchResult;
        private bool _isSearchOpen;
        private bool _isTaskDrawerOpen;
        private bool _hasActiveTasks;
        private TasksViewModel _tasks;
        private VersionsViewModel _download;
        private ContentViewModel _content;
        private MoreViewModel _more;
        private SettingsViewModel _settings;
        private HomeViewModel _home;
        private AccountsViewModel _accounts;
        private bool _isToastWarning;

        private string _toastText = string.Empty;
        private bool _isToastVisible;
        private int _toastSequence;

        public MainViewModel(IUiDispatcher dispatcher, INavigationService navigation)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException("dispatcher");
            }

            if (navigation == null)
            {
                throw new ArgumentNullException("navigation");
            }

            _dispatcher = dispatcher;
            _navigation = navigation;
            _navigation.CurrentPageChanged += OnNavigationChanged;

            NavigateCommand = new RelayCommand(parameter => NavigateFromEntry((string)parameter), null);
            BackCommand = new RelayCommand(() => _navigation.Back(), () => _navigation.CanGoBack);
            OpenSearchCommand = new RelayCommand(OpenSearch, null);
            ToggleSearchCommand = new RelayCommand(ToggleSearch, null);
            CloseSearchCommand = new RelayCommand(CloseSearch, null);
            ExecuteSearchResultCommand = new RelayCommand(parameter => ExecuteSearchResult(parameter as GlobalSearchEntry), null);
            ConfirmSearchCommand = new RelayCommand(ConfirmSearchSelection, null);
            ShowTasksCommand = new RelayCommand(() => IsTaskDrawerOpen = true, null);
            ToggleTasksCommand = new RelayCommand(() => IsTaskDrawerOpen = !IsTaskDrawerOpen, null);
            ViewAllTasksCommand = new RelayCommand(ShowAllTasks, null);
            CloseTasksCommand = new RelayCommand(() => IsTaskDrawerOpen = false, null);
            CloseOverlaysCommand = new RelayCommand(CloseOverlays, null);
            OpenAccountDialogCommand = new RelayCommand(OpenAccountDialog, null);
            ToggleThemeCommand = new RelayCommand(() => { if (Settings != null) { Settings.ToggleTheme(); } }, null);

            NavItems = new List<NavigationEntry>
            {
                new NavigationEntry(PageKeys.Home, () => L.Ui.NavHome, NavigateFromEntry),
                new NavigationEntry(PageKeys.Download, () => L.Ui.NavDownload, NavigateFromEntry),
                new NavigationEntry(PageKeys.Multiplayer, () => L.Ui.NavMultiplayer, NavigateFromEntry),
                new NavigationEntry(PageKeys.Settings, () => L.Ui.NavSettings, NavigateFromEntry),
                new NavigationEntry(PageKeys.More, () => L.Ui.NavMore, NavigateFromEntry),
            };
            _builtinPageKeys = new HashSet<string>(new[]
            {
                PageKeys.Home,
                PageKeys.Download,
                PageKeys.Multiplayer,
                PageKeys.More,
                PageKeys.Versions,
                PageKeys.Install,
                PageKeys.Accounts,
                PageKeys.Content,
                PageKeys.Settings,
                PageKeys.VersionSettings,
                PageKeys.Tasks,
                PageKeys.Widgets,
            }, StringComparer.Ordinal);
            _builtinNavKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < NavItems.Count; i++)
            {
                _builtinNavKeys.Add(NavItems[i].Key);
            }

            _searchEntries = BuildSearchEntries();
            L.Changed += OnCultureChanged;
            ThemeTokens.ThemeChanged += OnThemeTokensChanged;
        }

        public IList<NavigationEntry> NavItems { get; private set; }

        public RelayCommand NavigateCommand { get; private set; }

        public RelayCommand BackCommand { get; private set; }

        public RelayCommand OpenSearchCommand { get; private set; }

        public RelayCommand ToggleSearchCommand { get; private set; }

        public RelayCommand CloseSearchCommand { get; private set; }

        public RelayCommand ExecuteSearchResultCommand { get; private set; }

        public RelayCommand ConfirmSearchCommand { get; private set; }

        public RelayCommand ShowTasksCommand { get; private set; }

        public RelayCommand ToggleTasksCommand { get; private set; }

        public RelayCommand ViewAllTasksCommand { get; private set; }

        public RelayCommand CloseTasksCommand { get; private set; }

        public RelayCommand CloseOverlaysCommand { get; private set; }

        public RelayCommand OpenAccountDialogCommand { get; private set; }

        public RelayCommand ToggleThemeCommand { get; private set; }

        public string Title
        {
            get { return L.App.Title; }
        }

        public string VersionText
        {
            get
            {
                Version version = typeof(MainViewModel).GetTypeInfo().Assembly.GetName().Version;
                return string.Format("v{0}.{1}.{2}", version.Major, version.Minor, version.Build);
            }
        }

        public string SearchHint
        {
            get { return L.Ui.GlobalSearchHint; }
        }

        public string SearchTriggerLabel
        {
            get { return L.Ui.SearchTrigger; }
        }

        public string SearchPlaceholder
        {
            get { return L.Ui.SearchPlaceholder; }
        }

        public string SearchEmptyText
        {
            get { return L.Ui.GlobalSearchEmpty; }
        }

        public string TasksTitle
        {
            get { return L.Ui.TasksTitle; }
        }

        public string ViewAllTasksText
        {
            get { return L.Tasks.FilterAll; }
        }

        public string SearchTooltip
        {
            get { return L.Ui.TopbarSearch; }
        }

        public string TasksTooltip
        {
            get { return L.Ui.TopbarTasks; }
        }

        public string ToggleThemeTooltip
        {
            get { return L.Ui.TopbarToggleTheme; }
        }

        public string MinimizeTooltip
        {
            get { return L.Ui.TopbarMinimize; }
        }

        public string MaximizeTooltip
        {
            get { return L.Ui.TopbarMaximize; }
        }

        public string CloseTooltip
        {
            get { return L.Ui.TopbarClose; }
        }

        public bool IsMacPlatform
        {
            get { return MoonLauncher.Core.Platform.PlatformInfo.IsMac; }
        }

        public bool ShowCustomWindowControls
        {
            get { return !IsMacPlatform; }
        }

        public bool IsDarkTheme
        {
            get
            {
                return Settings != null
                    ? Settings.IsDarkTheme
                    : ThemeTokens.CurrentTheme == ThemeTokens.ThemeDarkValue;
            }
        }

        public ViewModelBase CurrentView
        {
            get { return _currentView; }
            private set
            {
                if (ReferenceEquals(_currentView, value))
                {
                    return;
                }

                _currentView = value;
                RaisePropertyChanged("CurrentView");
            }
        }

        public string Status
        {
            get { return L.App.StatusReady; }
        }

        public string SearchShortcutLabel
        {
            get { return MoonLauncher.Core.Platform.PlatformInfo.IsMac ? "⌘K" : "Ctrl K"; }
        }

        public bool HasSearchText
        {
            get { return !string.IsNullOrEmpty(_globalSearchText); }
        }

        public string GlobalSearchText
        {
            get { return _globalSearchText; }
            set
            {
                if (_globalSearchText == value)
                {
                    return;
                }

                _globalSearchText = value ?? string.Empty;
                RaisePropertyChanged("GlobalSearchText");
                RaisePropertyChanged("HasSearchText");
                IsSearchOpen = true;
                RefreshSearchResults();
            }
        }

        public IList<GlobalSearchEntry> SearchResults
        {
            get { return _searchResults; }
            private set
            {
                _searchResults = new List<GlobalSearchEntry>(value);
                RaisePropertyChanged("SearchResults");
                RaisePropertyChanged("HasSearchResults");
                RaisePropertyChanged("IsSearchEmpty");
                SelectedSearchResult = _searchResults.Count > 0 ? _searchResults[0] : null;
            }
        }

        public GlobalSearchEntry SelectedSearchResult
        {
            get { return _selectedSearchResult; }
            set
            {
                if (ReferenceEquals(_selectedSearchResult, value))
                {
                    return;
                }

                _selectedSearchResult = value;
                RaisePropertyChanged("SelectedSearchResult");
            }
        }

        public bool HasSearchResults
        {
            get { return _searchResults.Count > 0; }
        }

        public bool IsSearchEmpty
        {
            get { return IsSearchOpen && !HasSearchResults; }
        }

        public bool IsSearchOpen
        {
            get { return _isSearchOpen; }
            set
            {
                if (_isSearchOpen == value)
                {
                    return;
                }

                _isSearchOpen = value;
                RaisePropertyChanged("IsSearchOpen");
                RaisePropertyChanged("IsSearchEmpty");
            }
        }

        public bool IsTaskDrawerOpen
        {
            get { return _isTaskDrawerOpen; }
            set
            {
                if (_isTaskDrawerOpen == value)
                {
                    return;
                }

                _isTaskDrawerOpen = value;
                RaisePropertyChanged("IsTaskDrawerOpen");
            }
        }

        public bool HasActiveTasks
        {
            get { return _hasActiveTasks; }
            set
            {
                if (_hasActiveTasks == value)
                {
                    return;
                }

                _hasActiveTasks = value;
                RaisePropertyChanged("HasActiveTasks");
            }
        }

        public TasksViewModel Tasks
        {
            get { return _tasks; }
            private set
            {
                _tasks = value;
                RaisePropertyChanged("Tasks");
            }
        }

        public VersionsViewModel Download
        {
            get { return _download; }
            private set
            {
                _download = value;
                RaisePropertyChanged("Download");
            }
        }

        public void AttachDownload(VersionsViewModel download)
        {
            Download = download;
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
            Content = content;
        }

        public MoreViewModel More
        {
            get { return _more; }
            private set
            {
                _more = value;
                RaisePropertyChanged("More");
            }
        }

        public void AttachMore(MoreViewModel more)
        {
            More = more;
        }

        public HomeViewModel Home
        {
            get { return _home; }
            private set
            {
                _home = value;
                RaisePropertyChanged("Home");
            }
        }

        public void AttachHome(HomeViewModel home)
        {
            Home = home;
        }

        public AccountsViewModel Accounts
        {
            get { return _accounts; }
            private set
            {
                _accounts = value;
                RaisePropertyChanged("Accounts");
            }
        }

        public void AttachAccounts(AccountsViewModel accounts)
        {
            if (accounts != null)
            {
                accounts.ToastRequested = message =>
                {
                    var ignored = ShowToastAsync(message);
                };
            }

            Accounts = accounts;
        }

        public SettingsViewModel Settings
        {
            get { return _settings; }
            private set
            {
                _settings = value;
                RaisePropertyChanged("Settings");
            }
        }

        public void AttachSettings(SettingsViewModel settings)
        {
            if (_settings != null)
            {
                _settings.PropertyChanged -= OnSettingsPropertyChanged;
            }

            if (settings != null)
            {
                settings.ToastRequested = message =>
                {
                    var ignored = ShowToastAsync(message);
                };
                settings.PropertyChanged += OnSettingsPropertyChanged;
            }

            Settings = settings;
            RaisePropertyChanged("IsDarkTheme");
        }

        public void AttachTasks(TasksViewModel tasks)
        {
            if (Tasks != null)
            {
                Tasks.HasActiveTasksChanged -= OnHasActiveTasksChanged;
            }

            Tasks = tasks;
            if (Tasks != null)
            {
                HasActiveTasks = Tasks.HasActiveTasks;
                Tasks.HasActiveTasksChanged += OnHasActiveTasksChanged;
            }
        }

        public string ToastText
        {
            get { return _toastText; }
            private set
            {
                _toastText = value;
                RaisePropertyChanged("ToastText");
            }
        }

        public bool IsToastVisible
        {
            get { return _isToastVisible; }
            private set
            {
                _isToastVisible = value;
                RaisePropertyChanged("IsToastVisible");
            }
        }

        private readonly HashSet<string> _pluginPageKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _pluginNavPageKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _builtinPageKeys;
        private readonly HashSet<string> _builtinNavKeys;
        private byte[] _pluginBackgroundBytes;

        public byte[] PluginBackgroundBytes
        {
            get { return _pluginBackgroundBytes; }
            private set
            {
                _pluginBackgroundBytes = value;
                RaisePropertyChanged("PluginBackgroundBytes");
                RaisePropertyChanged("HasPluginBackground");
            }
        }

        public bool HasPluginBackground
        {
            get { return _pluginBackgroundBytes != null && _pluginBackgroundBytes.Length > 0; }
        }

        public void SetPluginBackground(byte[] bytes)
        {
            PluginBackgroundBytes = bytes;
        }

        public void SyncPluginPages(IList<WidgetPageViewModel> navPages, IList<WidgetPageViewModel> pages)
        {
            var oldKeys = new List<string>(_pluginPageKeys);
            foreach (string key in oldKeys)
            {
                _pageFactories.Remove(key);
                _pages.Remove(key);
                _pluginPageKeys.Remove(key);
            }

            for (int i = NavItems.Count - 1; i >= 0; i--)
            {
                string key = NavItems[i].Key;
                if ((_pluginNavPageKeys.Contains(key) || oldKeys.Contains(key))
                    && !_builtinNavKeys.Contains(key))
                {
                    NavItems.RemoveAt(i);
                }
            }
            _pluginNavPageKeys.Clear();

            if (pages != null)
            {
                foreach (WidgetPageViewModel page in pages)
                {
                    if (page == null || string.IsNullOrEmpty(page.Key))
                    {
                        continue;
                    }

                    if (_builtinPageKeys.Contains(page.Key) || _pageFactories.ContainsKey(page.Key))
                    {
                        MoonLauncher.Core.Logging.Log.Warn("plugin page key rejected because it is already registered: " + page.Key);
                        continue;
                    }

                    if (_pluginPageKeys.Contains(page.Key))
                    {
                        MoonLauncher.Core.Logging.Log.Warn("duplicate plugin page key skipped: " + page.Key);
                        continue;
                    }

                    WidgetPageViewModel captured = page;
                    _pageFactories[page.Key] = () => captured;
                    _pluginPageKeys.Add(page.Key);
                }
            }

            if (navPages != null)
            {
                foreach (WidgetPageViewModel item in navPages)
                {
                    if (item == null || string.IsNullOrEmpty(item.Key))
                    {
                        continue;
                    }

                    if (_builtinNavKeys.Contains(item.Key))
                    {
                        MoonLauncher.Core.Logging.Log.Warn("plugin navigation key rejected because it is built in: " + item.Key);
                        continue;
                    }

                    WidgetPageViewModel captured = item;
                    bool exists = false;
                    for (int i = 0; i < NavItems.Count; i++)
                    {
                        if (string.Equals(NavItems[i].Key, captured.Key, StringComparison.Ordinal))
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                    {
                        if (_pageFactories.ContainsKey(captured.Key) && !_pluginPageKeys.Contains(captured.Key))
                        {
                            MoonLauncher.Core.Logging.Log.Warn("plugin navigation key rejected because it is occupied: " + captured.Key);
                            continue;
                        }

                        NavItems.Add(new NavigationEntry(captured.Key, () => captured.Title, NavigateFromEntry));
                        _pluginNavPageKeys.Add(captured.Key);
                    }
                }
            }

            string currentKey = _navigation.CurrentPageKey;
            if (!string.IsNullOrEmpty(currentKey) && !_pageFactories.ContainsKey(currentKey))
            {
                foreach (string oldKey in oldKeys)
                {
                    if (currentKey.StartsWith(oldKey, StringComparison.Ordinal))
                    {
                        _navigation.NavigateTo(PageKeys.Home);
                        break;
                    }
                }
            }

            RaisePropertyChanged("NavItems");
        }

        public void RegisterPage(string pageKey, Func<ViewModelBase> factory)
        {
            if (string.IsNullOrEmpty(pageKey))
            {
                throw new ArgumentNullException("pageKey");
            }

            if (factory == null)
            {
                throw new ArgumentNullException("factory");
            }

            _pageFactories[pageKey] = factory;
        }

        public bool IsToastWarning
        {
            get { return _isToastWarning; }
            private set
            {
                if (_isToastWarning == value)
                {
                    return;
                }

                _isToastWarning = value;
                RaisePropertyChanged("IsToastWarning");
            }
        }

        public Task ShowToastAsync(string message)
        {
            return ShowToastAsync(message, false);
        }

        public async Task ShowToastAsync(string message, bool warning)
        {
            int sequence = 0;
            Action show = () =>
            {
                sequence = ++_toastSequence;
                IsToastWarning = warning;
                ToastText = message ?? string.Empty;
                IsToastVisible = true;
            };
            if (_dispatcher.IsUiThread)
            {
                show();
            }
            else
            {
                var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _dispatcher.Post(() =>
                {
                    try
                    {
                        show();
                        ready.TrySetResult(true);
                    }
                    catch (Exception ex)
                    {
                        ready.TrySetException(ex);
                    }
                });
                await ready.Task.ConfigureAwait(false);
            }

            await Task.Delay(TimeSpan.FromSeconds(ThemeTokens.NotificationSeconds)).ConfigureAwait(false);
            if (sequence != _toastSequence)
            {
                return;
            }

            _dispatcher.Post(() =>
            {
                if (sequence == _toastSequence)
                {
                    IsToastVisible = false;
                }
            });
        }

        public void MoveSearchSelection(int delta)
        {
            if (_searchResults.Count == 0)
            {
                SelectedSearchResult = null;
                return;
            }

            int index = _selectedSearchResult == null ? -1 : _searchResults.IndexOf(_selectedSearchResult);
            if (index < 0)
            {
                SelectedSearchResult = delta >= 0 ? _searchResults[0] : _searchResults[_searchResults.Count - 1];
                return;
            }

            int next = (index + delta) % _searchResults.Count;
            if (next < 0)
            {
                next += _searchResults.Count;
            }

            SelectedSearchResult = _searchResults[next];
        }

        private List<GlobalSearchEntry> BuildSearchEntries()
        {
            return new List<GlobalSearchEntry>
            {
                new GlobalSearchEntry(PageKeys.Home, null, () => L.Ui.HomeLaunch, () => L.Ui.SearchLaunchHint, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Download, "game", () => L.Ui.NavDownload, () => L.Ui.SearchDownloadHint, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Download, "mod", () => L.Ui.NavContent, () => L.Ui.SearchDownloadHint, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Download, "pack", () => L.ContentUi.SectionModpack, () => L.ContentUi.DescriptionModpack, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Download, "resource", () => L.ContentUi.SectionResourcePack, () => L.ContentUi.DescriptionResourcePack, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Download, "shader", () => L.ContentUi.SectionShader, () => L.ContentUi.DescriptionShader, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Download, "data", () => L.ContentUi.SectionDataPack, () => L.ContentUi.DescriptionDataPack, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Multiplayer, null, () => L.Ui.NavMultiplayer, () => L.MultiplayerUi.TaowareDescription, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.Widgets, null, () => L.Widgets.Title, () => L.Widgets.Subtitle, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(PageKeys.More, "maintenance", () => L.Ui.NavMore, () => L.Ui.SearchMoreHint, () => L.Ui.SearchGroupPages),
                new GlobalSearchEntry(null, null, () => L.Ui.TasksTitle, () => L.Ui.TopbarTasks, () => L.Ui.SearchGroupPages, () => IsTaskDrawerOpen = true),
                new GlobalSearchEntry(PageKeys.Settings, "sec-launch", () => L.SettingsUi.BasicLaunchTitle, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-download", () => L.Ui.SettingsDownload, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-account", () => L.SettingsUi.AccountTitle, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-ui", () => L.SettingsUi.AppearanceSection, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-update", () => L.SettingsUi.UpdateSection, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-java", () => L.SettingsUi.JavaSection, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-args", () => L.SettingsUi.ArgumentsTitle, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
                new GlobalSearchEntry(PageKeys.Settings, "sec-mirrors", () => L.SettingsUi.MirrorsTitle, () => L.Ui.SearchSettingsHint, () => L.Ui.SearchGroupSettings),
            };
        }

        private void NavigateFromEntry(string pageKey)
        {
            if (_pageFactories.ContainsKey(pageKey))
            {
                _navigation.NavigateTo(pageKey);
            }
        }

        private void OpenSearch()
        {
            IsSearchOpen = true;
            RefreshSearchResults();
        }

        private void ToggleSearch()
        {
            if (IsSearchOpen)
            {
                CloseSearch();
            }
            else
            {
                OpenSearch();
            }
        }

        private void CloseSearch()
        {
            IsSearchOpen = false;
            if (!string.IsNullOrEmpty(_globalSearchText))
            {
                _globalSearchText = string.Empty;
                RaisePropertyChanged("GlobalSearchText");
                RaisePropertyChanged("HasSearchText");
            }
        }

        private void ConfirmSearchSelection()
        {
            GlobalSearchEntry target = _selectedSearchResult ?? (_searchResults.Count > 0 ? _searchResults[0] : null);
            ExecuteSearchResult(target);
        }

        private void OpenAccountDialog()
        {
            if (Accounts != null)
            {
                Accounts.OpenManager();
            }
        }

        private void CloseOverlays()
        {
            if (IsSearchOpen)
            {
                CloseSearch();
                return;
            }

            if (Content != null && Content.IsLocalDialogOpen)
            {
                Content.CloseLocalDialog();
                return;
            }

            if (Home != null && Home.IsInstanceDialogOpen)
            {
                Home.CloseInstanceDialog();
                return;
            }

            if (Settings != null && Settings.IsMirrorDialogOpen)
            {
                Settings.CloseMirrorDialog();
                return;
            }

            if (More != null && More.IsCrashDialogOpen)
            {
                More.CloseCrashDialog();
                return;
            }

            if (Accounts != null && Accounts.IsAddDialogOpen)
            {
                Accounts.CloseAddDialogFromOverlay();
                return;
            }

            if (Accounts != null && Accounts.IsSkinDialogOpen)
            {
                Accounts.CloseSkinCommand.Execute(null);
                return;
            }

            if (Accounts != null && Accounts.IsManagerDialogOpen)
            {
                Accounts.CloseManagerDialog();
                return;
            }

            if (More != null && More.IsSourcesDialogOpen)
            {
                More.CloseSourcesDialog();
                return;
            }

            if (More != null && More.IsLogDialogOpen)
            {
                More.CloseLogDialog();
                return;
            }

            if (Content != null && Content.IsImportDialogOpen)
            {
                Content.CloseImportDialog();
                return;
            }

            if (IsTaskDrawerOpen)
            {
                IsTaskDrawerOpen = false;
                return;
            }

            if (Content != null && Content.IsDetailsOpen)
            {
                Content.CloseDetails();
                return;
            }

            if (Home != null && Home.IsAccountMenuOpen)
            {
                Home.IsAccountMenuOpen = false;
            }
        }

        private void RefreshSearchResults()
        {
            string query = _globalSearchText.Trim();
            var results = new List<GlobalSearchEntry>();
            const int maxResults = 12;

            if (Home != null && Home.Versions != null)
            {
                int versionLimit = string.IsNullOrEmpty(query) ? 3 : 6;
                int addedVersions = 0;
                for (int i = 0; i < Home.Versions.Count && addedVersions < versionLimit && results.Count < maxResults; i++)
                {
                    InstalledVersion version = Home.Versions[i];
                    if (version == null)
                    {
                        continue;
                    }

                    string versionId = version.Id ?? string.Empty;
                    string loader = FormatLoader(version.Loader);
                    var entry = new GlobalSearchEntry(
                        PageKeys.Home,
                        null,
                        () => versionId,
                        () => string.IsNullOrEmpty(loader) ? L.Ui.SearchVersionHint : loader + " · " + L.Ui.SearchVersionHint,
                        () => L.Ui.SearchGroupVersions,
                        () => SelectVersionFromSearch(version));
                    if (entry.Matches(query))
                    {
                        results.Add(entry);
                        addedVersions++;
                    }
                }
            }

            for (int i = 0; i < _searchEntries.Count && results.Count < maxResults; i++)
            {
                if (_searchEntries[i].Matches(query))
                {
                    results.Add(_searchEntries[i]);
                }
            }

            SearchResults = results;
        }

        private void SelectVersionFromSearch(InstalledVersion version)
        {
            if (Home != null && version != null)
            {
                Home.SelectedVersion = version;
            }

            NavigateFromEntry(PageKeys.Home);
        }

        private static string FormatLoader(VersionLoader loader)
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
                    return L.Versions.VanillaLabel;
            }
        }

        private void ExecuteSearchResult(GlobalSearchEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            _globalSearchText = string.Empty;
            RaisePropertyChanged("GlobalSearchText");
            RaisePropertyChanged("HasSearchText");
            IsSearchOpen = false;

            if (entry.ExecuteAction != null)
            {
                entry.ExecuteAction();
                return;
            }

            if (string.IsNullOrEmpty(entry.PageKey) || !_pageFactories.ContainsKey(entry.PageKey))
            {
                return;
            }

            _navigation.NavigateTo(entry.PageKey);
            var sections = CurrentView as ISectionAwareViewModel;
            if (sections != null && entry.Section != null)
            {
                sections.SelectSection(entry.Section);
            }
        }

        private void ShowAllTasks()
        {
            IsTaskDrawerOpen = false;
            if (!_pageFactories.ContainsKey(PageKeys.More))
            {
                return;
            }

            _navigation.NavigateTo(PageKeys.More);
            var sections = CurrentView as ISectionAwareViewModel;
            if (sections != null)
            {
                sections.SelectSection("tasks");
            }
        }

        private void OnHasActiveTasksChanged(object sender, EventArgs args)
        {
            HasActiveTasks = Tasks.HasActiveTasks;
        }

        private void OnNavigationChanged()
        {
            CloseOverlays();
            ApplyNavigation();
        }

        public ViewModelBase GetOrCreatePage(string pageKey)
        {
            if (string.IsNullOrEmpty(pageKey))
            {
                return null;
            }

            ViewModelBase page;
            if (_pages.TryGetValue(pageKey, out page))
            {
                return page;
            }

            Func<ViewModelBase> factory;
            if (!_pageFactories.TryGetValue(pageKey, out factory))
            {
                return null;
            }

            page = factory();
            _pages[pageKey] = page;
            return page;
        }

        private void ApplyNavigation()
        {
            string key = _navigation.CurrentPageKey;
            ViewModelBase page = GetOrCreatePage(key);
            if (!ReferenceEquals(_activeLifecycle, page))
            {
                if (_activeLifecycle != null)
                {
                    _activeLifecycle.OnNavigatedFrom();
                }

                _activeLifecycle = page as IPageLifecycle;
                if (_activeLifecycle != null)
                {
                    _activeLifecycle.OnNavigatedTo();
                }
            }

            if (page != null)
            {
                CurrentView = page;
                if (key == PageKeys.Download && Download != null)
                {
                    Task load = Download.EnsureManifestLoaded();
                }
            }

            for (int i = 0; i < NavItems.Count; i++)
            {
                NavItems[i].SyncSelected(string.Equals(NavItems[i].Key, key, StringComparison.Ordinal));
            }

            BackCommand.RaiseCanExecuteChanged();
        }

        private void OnCultureChanged()
        {
            if (_dispatcher.IsUiThread)
            {
                ApplyCultureChange();
            }
            else
            {
                _dispatcher.Post(ApplyCultureChange);
            }
        }

        public void Dispose()
        {
            L.Changed -= OnCultureChanged;
            ThemeTokens.ThemeChanged -= OnThemeTokensChanged;
            _navigation.CurrentPageChanged -= OnNavigationChanged;
        }

        private void OnSettingsPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsDarkTheme" || args.PropertyName == "ThemeMode")
            {
                RaisePropertyChanged("IsDarkTheme");
            }
        }

        private void OnThemeTokensChanged(object sender, EventArgs args)
        {
            if (_dispatcher.IsUiThread)
            {
                RaisePropertyChanged("IsDarkTheme");
            }
            else
            {
                _dispatcher.Post(() => RaisePropertyChanged("IsDarkTheme"));
            }
        }

        private void ApplyCultureChange()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Status");
            RaisePropertyChanged("SearchHint");
            RaisePropertyChanged("SearchTriggerLabel");
            RaisePropertyChanged("SearchPlaceholder");
            RaisePropertyChanged("SearchEmptyText");
            RaisePropertyChanged("TasksTitle");
            RaisePropertyChanged("ViewAllTasksText");
            RaisePropertyChanged("SearchTooltip");
            RaisePropertyChanged("TasksTooltip");
            RaisePropertyChanged("ToggleThemeTooltip");
            RaisePropertyChanged("MinimizeTooltip");
            RaisePropertyChanged("MaximizeTooltip");
            RaisePropertyChanged("CloseTooltip");
            for (int i = 0; i < NavItems.Count; i++)
            {
                NavItems[i].RefreshLabel();
            }

            for (int i = 0; i < _searchEntries.Count; i++)
            {
                _searchEntries[i].Refresh();
            }

            RefreshSearchResults();
        }
    }
}
