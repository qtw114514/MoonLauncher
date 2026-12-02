using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Tasks;

namespace MoonLauncher.ViewModels.Ui
{
    public class MainViewModel : ViewModelBase
    {
        private readonly IUiDispatcher _dispatcher;
        private readonly INavigationService _navigation;
        private readonly Dictionary<string, Func<ViewModelBase>> _pageFactories =
            new Dictionary<string, Func<ViewModelBase>>(StringComparer.Ordinal);
        private readonly Dictionary<string, ViewModelBase> _pages =
            new Dictionary<string, ViewModelBase>(StringComparer.Ordinal);
        private readonly List<GlobalSearchEntry> _searchEntries;
        private ViewModelBase _currentView;
        private string _globalSearchText = string.Empty;
        private List<GlobalSearchEntry> _searchResults = new List<GlobalSearchEntry>();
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
            CloseSearchCommand = new RelayCommand(CloseSearch, null);
            ExecuteSearchResultCommand = new RelayCommand(parameter => ExecuteSearchResult(parameter as GlobalSearchEntry), null);
            ShowTasksCommand = new RelayCommand(() => IsTaskDrawerOpen = true, null);
            ViewAllTasksCommand = new RelayCommand(ShowAllTasks, null);
            CloseTasksCommand = new RelayCommand(() => IsTaskDrawerOpen = false, null);
            CloseOverlaysCommand = new RelayCommand(CloseOverlays, null);
            OpenAccountDialogCommand = new RelayCommand(OpenAccountDialog, null);
            ToggleThemeCommand = new RelayCommand(() => { if (Settings != null) { Settings.ToggleTheme(); } }, null);

            NavItems = new List<NavigationEntry>
            {
                new NavigationEntry(PageKeys.Home, () => L.Ui.NavHome, NavigateFromEntry),
                new NavigationEntry(PageKeys.Download, () => L.Ui.NavDownload, NavigateFromEntry),
                // 联机功能未就绪，先不挂导航
                new NavigationEntry(PageKeys.Settings, () => L.Ui.NavSettings, NavigateFromEntry),
                new NavigationEntry(PageKeys.More, () => L.Ui.NavMore, NavigateFromEntry),
            };

            _searchEntries = BuildSearchEntries();
            L.Changed += OnCultureChanged;
        }

        public IList<NavigationEntry> NavItems { get; private set; }

        public RelayCommand NavigateCommand { get; private set; }

        public RelayCommand BackCommand { get; private set; }

        public RelayCommand OpenSearchCommand { get; private set; }

        public RelayCommand CloseSearchCommand { get; private set; }

        public RelayCommand ExecuteSearchResultCommand { get; private set; }

        public RelayCommand ShowTasksCommand { get; private set; }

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

        public string SearchEmptyText
        {
            get { return L.Ui.GlobalSearchEmpty; }
        }

        public string TasksTitle
        {
            get { return L.Ui.TasksTitle; }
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
            if (settings != null)
            {
                settings.ToastRequested = message =>
                {
                    var ignored = ShowToastAsync(message);
                };
            }

            Settings = settings;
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
            int sequence = ++_toastSequence;
            IsToastWarning = warning;
            ToastText = message ?? string.Empty;
            IsToastVisible = true;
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

        private static List<GlobalSearchEntry> BuildSearchEntries()
        {
            return new List<GlobalSearchEntry>
            {
                new GlobalSearchEntry(PageKeys.Home, null, () => L.Ui.HomeLaunch, () => L.Ui.SearchLaunchHint),
                new GlobalSearchEntry(PageKeys.Download, "game", () => L.Ui.NavDownload, () => L.Ui.SearchDownloadHint),
                new GlobalSearchEntry(PageKeys.Download, "mod", () => L.Ui.NavContent, () => L.Ui.SearchDownloadHint),
                new GlobalSearchEntry(PageKeys.Settings, "sec-launch", () => L.Ui.SettingsLaunch, () => L.Ui.SearchSettingsHint),
                new GlobalSearchEntry(PageKeys.Settings, "sec-download", () => L.Ui.SettingsDownload, () => L.Ui.SearchSettingsHint),
                new GlobalSearchEntry(PageKeys.Settings, "sec-account", () => L.Ui.SettingsAccounts, () => L.Ui.SearchSettingsHint),
                new GlobalSearchEntry(PageKeys.Settings, "sec-ui", () => L.Ui.SettingsGeneral, () => L.Ui.SearchSettingsHint),
                new GlobalSearchEntry(PageKeys.Settings, "sec-java", () => L.Ui.SettingsJavaPath, () => L.Ui.SearchSettingsHint),
                new GlobalSearchEntry(PageKeys.Settings, "sec-update-advanced", () => L.Ui.SettingsVersion, () => L.Ui.SearchSettingsHint),
                new GlobalSearchEntry(PageKeys.More, "tasks", () => L.Ui.TasksTitle, () => L.Ui.TasksTitle),
                new GlobalSearchEntry(PageKeys.More, "maintenance", () => L.Ui.NavMore, () => L.Ui.SearchMoreHint),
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

        private void CloseSearch()
        {
            IsSearchOpen = false;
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
            IsTaskDrawerOpen = false;
            IsSearchOpen = false;
            if (Download != null && Download.IsInstallDialogOpen)
            {
                Download.CloseInstallDialog();
            }

            if (Content != null && Content.IsImportDialogOpen)
            {
                Content.CloseImportDialog();
            }

            // 页内详情同样响应返回：先回列表，而不是直接跳走
            if (Content != null && Content.IsDetailsOpen)
            {
                Content.CloseDetails();
            }

            if (More != null && More.IsCrashDialogOpen)
            {
                More.CloseCrashDialog();
            }

            if (More != null && More.IsLogDialogOpen)
            {
                More.CloseLogDialog();
            }

            if (More != null && More.IsSourcesDialogOpen)
            {
                More.CloseSourcesDialog();
            }

            if (Accounts != null && Accounts.IsManagerDialogOpen)
            {
                Accounts.CloseManagerDialog();
            }

            if (Accounts != null && Accounts.IsAddDialogOpen)
            {
                Accounts.CloseAddDialog();
            }

            if (Home != null && Home.IsAccountMenuOpen)
            {
                Home.IsAccountMenuOpen = false;
            }

            if (Home != null && Home.IsInstanceDialogOpen)
            {
                Home.CloseInstanceDialog();
            }

            if (Content != null && Content.IsLocalDialogOpen)
            {
                Content.CloseLocalDialog();
            }

            if (Settings != null && Settings.IsMirrorDialogOpen)
            {
                Settings.CloseMirrorDialog();
            }

        }

        private void RefreshSearchResults()
        {
            var results = new List<GlobalSearchEntry>();
            for (int i = 0; i < _searchEntries.Count && results.Count < 8; i++)
            {
                if (_searchEntries[i].Matches(_globalSearchText.Trim()))
                {
                    results.Add(_searchEntries[i]);
                }
            }

            SearchResults = results;
        }

        private void ExecuteSearchResult(GlobalSearchEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            GlobalSearchText = string.Empty;
            IsSearchOpen = false;
            if (!_pageFactories.ContainsKey(entry.PageKey))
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

        private void ApplyNavigation()
        {
            string key = _navigation.CurrentPageKey;
            Func<ViewModelBase> factory;
            if (key != null && _pageFactories.TryGetValue(key, out factory))
            {
                ViewModelBase page;
                if (!_pages.TryGetValue(key, out page))
                {
                    page = factory();
                    _pages[key] = page;
                }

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
                _dispatcher.Send(ApplyCultureChange);
            }
        }

        private void ApplyCultureChange()
        {
            RaisePropertyChanged("Title");
            RaisePropertyChanged("Status");
            RaisePropertyChanged("SearchHint");
            RaisePropertyChanged("SearchEmptyText");
            RaisePropertyChanged("TasksTitle");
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
