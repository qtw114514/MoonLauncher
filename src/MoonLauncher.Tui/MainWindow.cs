using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Input;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tui.Themes;
using MoonLauncher.Tui.Views;
using MoonLauncher.Tui.Views.Overlays;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Content;
using MoonLauncher.ViewModels.Game;
using MoonLauncher.ViewModels.Multiplayer;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using MoonLauncher.ViewModels.Ui.Widgets;
using Terminal.Gui;

namespace MoonLauncher.Tui
{
    internal sealed class MainWindow : Toplevel
    {
        private readonly MainViewModel _viewModel;
        private readonly AccountStore _accountStore;
        private readonly FrameView _topBar;
        private readonly Label _brandLabel;
        private readonly List<Button> _navButtons = new List<Button>();
        private readonly Button _searchButton;
        private readonly Button _tasksButton;
        private readonly Button _themeButton;
        private readonly View _pageHost;
        private readonly FrameView _toastFrame;
        private readonly Label _toastLabel;
        private readonly StatusBar _statusBar;

        private readonly Dictionary<ViewModelBase, PageView> _pageCache = new Dictionary<ViewModelBase, PageView>();
        private readonly List<INotifyPropertyChanged> _dialogSources = new List<INotifyPropertyChanged>();
        private readonly DeferredRequestQueue<ModalRequest> _pendingModals = new DeferredRequestQueue<ModalRequest>();
        private PageView _activePage;
        private bool _modalActive;
        private bool _themeUpdateQueued;
        private bool _applyingTopBarLayout;

        private sealed class ModalRequest
        {
            public ModalRequest(Dialog dialog, ICommand closeCommand)
            {
                Dialog = dialog;
                CloseCommand = closeCommand;
            }

            public Dialog Dialog { get; private set; }

            public ICommand CloseCommand { get; private set; }
        }

        public MainWindow(MainViewModel viewModel, AccountStore accountStore = null)
        {
            _viewModel = viewModel;
            _accountStore = accountStore;
            Width = Dim.Fill();
            Height = Dim.Fill();
            ColorScheme = TuiTheme.Canvas;

            _topBar = new FrameView
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                Height = 3,
                BorderStyle = LineStyle.Rounded,
                ColorScheme = TuiTheme.TopBar,
            };
            _topBar.Padding.Thickness = new Thickness(1, 0, 1, 0);

            _brandLabel = new Label
            {
                X = 0,
                Y = 0,
                ColorScheme = TuiTheme.TopBar,
            };
            _topBar.Add(_brandLabel);

            Pos navX = Pos.Right(_brandLabel) + 3;
            for (int i = 0; i < _viewModel.NavItems.Count; i++)
            {
                NavigationEntry entry = _viewModel.NavItems[i];
                string pageKey = entry.Key;
                Button navBtn = TuiComponents.CreateNavButton(entry.Label, entry.IsSelected, () =>
                    TuiComponents.ExecuteCommand(_viewModel.NavigateCommand, pageKey));
                navBtn.X = navX;
                navBtn.Y = 0;
                _navButtons.Add(navBtn);
                _topBar.Add(navBtn);
                entry.PropertyChanged += OnNavEntryChanged;
                navX = Pos.Right(navBtn) + 1;
            }

            _themeButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ToggleThemeCommand));
            _themeButton.NoDecorations = true;
            _themeButton.NoPadding = true;
            _themeButton.X = Pos.AnchorEnd(5);
            _themeButton.Y = 0;

            _tasksButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ToggleTasksCommand));
            _tasksButton.NoDecorations = true;
            _tasksButton.NoPadding = true;
            _tasksButton.X = Pos.AnchorEnd(19);
            _tasksButton.Y = 0;

            _searchButton = TuiComponents.CreateSecondaryButton(string.Empty, () =>
                TuiComponents.ExecuteCommand(_viewModel.ToggleSearchCommand));
            _searchButton.NoDecorations = true;
            _searchButton.NoPadding = true;
            _searchButton.X = Pos.AnchorEnd(30);
            _searchButton.Y = 0;

            _topBar.Add(_searchButton, _tasksButton, _themeButton);

            _pageHost = new View
            {
                X = 0,
                Y = 3,
                Width = Dim.Fill(),
                Height = Dim.Fill(1),
                ColorScheme = TuiTheme.Canvas,
                CanFocus = true,
            };

            _toastFrame = new FrameView
            {
                X = Pos.AnchorEnd(48),
                Y = Pos.AnchorEnd(4),
                Width = 46,
                Height = 3,
                BorderStyle = LineStyle.Rounded,
                ColorScheme = TuiTheme.Toast,
                Visible = false,
            };
            _toastFrame.Padding.Thickness = new Thickness(1, 0, 1, 0);
            _toastLabel = new Label
            {
                X = 0,
                Y = 0,
                Width = Dim.Fill(),
                ColorScheme = TuiTheme.Toast,
            };
            _toastFrame.Add(_toastLabel);

            _statusBar = new StatusBar
            {
                ColorScheme = TuiTheme.StatusBar,
            };
            RebuildStatusBar();

            Add(_topBar, _pageHost, _toastFrame, _statusBar);

            _topBar.ViewportChanged += OnTopBarViewportChanged;
            KeyDown += OnMainKeyDown;
            _viewModel.PropertyChanged += OnMainViewModelChanged;
            ThemeTokens.ThemeChanged += OnThemeTokensChanged;
            L.Changed += OnCultureChanged;

            HookDialogSources();
            RefreshTopBar();
            SyncCurrentPage();
            RefreshToast();
        }

        private void RebuildStatusBar()
        {
            _statusBar.RemoveAll();
            _statusBar.Add(
                new Shortcut(Key.K.WithCtrl, _viewModel.SearchTriggerLabel, () => TuiComponents.ExecuteCommand(_viewModel.ToggleSearchCommand)),
                new Shortcut(Key.T.WithCtrl, _viewModel.TasksTitle, () => TuiComponents.ExecuteCommand(_viewModel.ToggleTasksCommand)),
                new Shortcut(Key.D.WithCtrl, _viewModel.ToggleThemeTooltip, () => TuiComponents.ExecuteCommand(_viewModel.ToggleThemeCommand)),
                new Shortcut(Key.Q.WithCtrl, _viewModel.CloseTooltip, () => Application.RequestStop(this)));
        }

        private void OnMainKeyDown(object sender, Key key)
        {
            if (key == Key.F1 && _viewModel.NavItems.Count > 0)
            {
                TuiComponents.ExecuteCommand(_viewModel.NavigateCommand, _viewModel.NavItems[0].Key);
                key.Handled = true;
            }
            else if (key == Key.F2 && _viewModel.NavItems.Count > 1)
            {
                TuiComponents.ExecuteCommand(_viewModel.NavigateCommand, _viewModel.NavItems[1].Key);
                key.Handled = true;
            }
            else if (key == Key.F3 && _viewModel.NavItems.Count > 2)
            {
                TuiComponents.ExecuteCommand(_viewModel.NavigateCommand, _viewModel.NavItems[2].Key);
                key.Handled = true;
            }
            else if (key == Key.F4 && _viewModel.NavItems.Count > 3)
            {
                TuiComponents.ExecuteCommand(_viewModel.NavigateCommand, _viewModel.NavItems[3].Key);
                key.Handled = true;
            }
            else if (key == Key.F5 && _viewModel.NavItems.Count > 4)
            {
                TuiComponents.ExecuteCommand(_viewModel.NavigateCommand, _viewModel.NavItems[4].Key);
                key.Handled = true;
            }
            else if (key == Key.Esc)
            {
                TuiComponents.ExecuteCommand(_viewModel.CloseOverlaysCommand);
                key.Handled = true;
            }
            else if (key == Key.Q.WithCtrl)
            {
                Application.RequestStop(this);
                key.Handled = true;
            }
            else if (key == Key.D.WithCtrl)
            {
                TuiComponents.ExecuteCommand(_viewModel.ToggleThemeCommand);
                key.Handled = true;
            }
            else if (key == Key.K.WithCtrl)
            {
                TuiComponents.ExecuteCommand(_viewModel.ToggleSearchCommand);
                key.Handled = true;
            }
            else if (key == Key.T.WithCtrl)
            {
                TuiComponents.ExecuteCommand(_viewModel.ToggleTasksCommand);
                key.Handled = true;
            }
        }

        private void HookDialogSources()
        {
            SubscribeDialogSource(_viewModel.Home);
            SubscribeDialogSource(_viewModel.Download);
            SubscribeDialogSource(_viewModel.Content);
            SubscribeDialogSource(_viewModel.More);
            SubscribeDialogSource(_viewModel.Settings);
            SubscribeDialogSource(_viewModel.Accounts);
        }

        private void SubscribeDialogSource(INotifyPropertyChanged source)
        {
            if (source == null || _dialogSources.Contains(source))
            {
                return;
            }

            source.PropertyChanged += OnDialogSourceChanged;
            _dialogSources.Add(source);
        }

        private void OnNavEntryChanged(object sender, PropertyChangedEventArgs args)
        {
            RefreshTopBar();
            SetNeedsDraw();
        }

        private void OnMainViewModelChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "CurrentView")
            {
                SyncCurrentPage();
                RefreshTopBar();
                return;
            }

            if (args.PropertyName == "IsToastVisible" || args.PropertyName == "ToastText" || args.PropertyName == "IsToastWarning")
            {
                RefreshToast();
                return;
            }

            if (args.PropertyName == "IsSearchOpen" && _viewModel.IsSearchOpen)
            {
                OpenModal(new CommandPaletteDialog(_viewModel), _viewModel.CloseSearchCommand);
                return;
            }

            if (args.PropertyName == "IsTaskDrawerOpen" && _viewModel.IsTaskDrawerOpen)
            {
                OpenModal(new TasksDrawerDialog(_viewModel), _viewModel.CloseTasksCommand);
                return;
            }

            if (args.PropertyName == "Home"
                || args.PropertyName == "Download"
                || args.PropertyName == "Content"
                || args.PropertyName == "More"
                || args.PropertyName == "Settings"
                || args.PropertyName == "Accounts")
            {
                HookDialogSources();
            }

            RefreshTopBar();
        }

        private void OnDialogSourceChanged(object sender, PropertyChangedEventArgs args)
        {
            string name = args.PropertyName;
            if (string.IsNullOrEmpty(name) || !name.EndsWith("DialogOpen", StringComparison.Ordinal))
            {
                return;
            }

            if (name == "IsInstallDialogOpen" && _viewModel.Download != null && _viewModel.Download.IsInstallDialogOpen)
            {
                OpenModal(new InstallVersionDialog(_viewModel.Download), _viewModel.Download.CloseInstallDialogCommand);
            }
            else if (name == "IsImportDialogOpen" && _viewModel.Content != null && _viewModel.Content.IsImportDialogOpen)
            {
                OpenModal(new ImportModpackDialog(_viewModel.Content), _viewModel.Content.CloseImportDialogCommand);
            }
            else if (name == "IsLocalDialogOpen" && _viewModel.Content != null && _viewModel.Content.IsLocalDialogOpen)
            {
                OpenModal(new LocalContentDialog(_viewModel.Content), _viewModel.Content.CloseLocalDialogCommand);
            }
            else if (name == "IsManagerDialogOpen" && _viewModel.Accounts != null && _viewModel.Accounts.IsManagerDialogOpen)
            {
                OpenModal(new AccountManagerDialog(_viewModel.Accounts), _viewModel.Accounts.CloseManagerCommand);
            }
            else if (name == "IsAddDialogOpen" && _viewModel.Accounts != null && _viewModel.Accounts.IsAddDialogOpen)
            {
                OpenModal(new AddAccountDialog(_viewModel.Accounts), _viewModel.Accounts.CloseAddDialogCommand);
            }
            else if (name == "IsInstanceDialogOpen" && _viewModel.Home != null && _viewModel.Home.IsInstanceDialogOpen)
            {
                OpenModal(new InstanceDialog(_viewModel.Home), _viewModel.Home.CloseInstanceDialogCommand);
            }
            else if (name == "IsLogDialogOpen" && _viewModel.More != null && _viewModel.More.IsLogDialogOpen)
            {
                OpenModal(new LauncherLogDialog(_viewModel.More), _viewModel.More.CloseLogDialogCommand);
            }
            else if (name == "IsCrashDialogOpen" && _viewModel.More != null && _viewModel.More.IsCrashDialogOpen)
            {
                OpenModal(new CrashAnalyzerDialog(_viewModel.More), _viewModel.More.CloseCrashDialogCommand);
            }
            else if (name == "IsSourcesDialogOpen" && _viewModel.More != null && _viewModel.More.IsSourcesDialogOpen)
            {
                OpenModal(new SourcesCheckDialog(_viewModel.More), _viewModel.More.CloseSourcesDialogCommand);
            }
            else if (name == "IsMirrorDialogOpen" && _viewModel.Settings != null && _viewModel.Settings.IsMirrorDialogOpen)
            {
                OpenModal(new AddMirrorDialog(_viewModel.Settings), _viewModel.Settings.CloseMirrorDialogCommand);
            }
            else if (name == "IsSkinDialogOpen" && _viewModel.Accounts != null && _viewModel.Accounts.IsSkinDialogOpen)
            {
                OpenModal(
                    new SkinDialog(_viewModel.Accounts, _viewModel.Accounts.EditingSkinRow, _accountStore),
                    _viewModel.Accounts.CloseSkinCommand);
            }
        }

        private void OpenModal(Dialog dialog, ICommand closeCommand)
        {
            if (!Application.Initialized)
            {
                dialog.Dispose();
                return;
            }

            if (_modalActive)
            {
                _pendingModals.Enqueue(new ModalRequest(dialog, closeCommand));
                return;
            }

            Application.Invoke(() =>
            {
                if (_modalActive)
                {
                    _pendingModals.Enqueue(new ModalRequest(dialog, closeCommand));
                    return;
                }

                RunModal(new ModalRequest(dialog, closeCommand));
            });
        }

        private void RunModal(ModalRequest request)
        {
            _modalActive = true;
            try
            {
                Application.Run(request.Dialog);
            }
            finally
            {
                _modalActive = false;
                request.Dialog.Dispose();
                TuiComponents.ExecuteCommand(request.CloseCommand);
                RefreshTopBar();
                OpenNextModal();
            }
        }

        private void OpenNextModal()
        {
            ModalRequest request;
            if (Application.Initialized && _pendingModals.TryDequeue(out request))
            {
                RunModal(request);
            }
        }

        private void OnThemeTokensChanged(object sender, EventArgs args)
        {
            if (_themeUpdateQueued || !Application.Initialized)
            {
                return;
            }

            _themeUpdateQueued = true;
            Application.Invoke(() =>
            {
                _themeUpdateQueued = false;
                TuiTheme.Refresh();
                ApplyThemeAll();
            });
        }

        private void OnCultureChanged()
        {
            if (!Application.Initialized)
            {
                return;
            }

            Application.Invoke(() =>
            {
                RefreshTopBar();
                RebuildStatusBar();
                foreach (PageView page in _pageCache.Values)
                {
                    page.RefreshAll();
                }

                SetNeedsDraw();
            });
        }

        private void ApplyThemeAll()
        {
            ColorScheme = TuiTheme.Canvas;
            _topBar.ColorScheme = TuiTheme.TopBar;
            _brandLabel.ColorScheme = TuiTheme.TopBar;
            _pageHost.ColorScheme = TuiTheme.Canvas;
            _statusBar.ColorScheme = TuiTheme.StatusBar;
            foreach (View child in _statusBar.Subviews)
            {
                child.ColorScheme = TuiTheme.StatusBar;
            }

            RefreshTopBar();
            RefreshToast();
            foreach (PageView page in _pageCache.Values)
            {
                page.ApplyTheme();
            }

            SetNeedsDraw();
        }

        private void RefreshTopBar()
        {
            _brandLabel.Text = TuiComponents.BrandGlyph + " " + _viewModel.Title + " " + _viewModel.VersionText;

            for (int i = 0; i < _navButtons.Count && i < _viewModel.NavItems.Count; i++)
            {
                NavigationEntry entry = _viewModel.NavItems[i];
                Button btn = _navButtons[i];
                btn.Text = TuiComponents.FormatTabLabel(entry.Label, entry.IsSelected);
                btn.ColorScheme = entry.IsSelected ? TuiTheme.ActiveTab : TuiTheme.InactiveTab;
            }

            _searchButton.Text = " " + _viewModel.SearchTriggerLabel + " ";
            _searchButton.ColorScheme = TuiTheme.SecondaryButton;

            int activeCount = _viewModel.Tasks == null ? 0 : _viewModel.Tasks.ActiveTasks.Count;
            _tasksButton.Text = activeCount > 0
                ? " " + _viewModel.TasksTitle + " (" + activeCount + ") "
                : " " + _viewModel.TasksTitle + " ";
            _tasksButton.ColorScheme = activeCount > 0 ? TuiTheme.ActiveTab : TuiTheme.SecondaryButton;

            _themeButton.Text = _viewModel.IsDarkTheme ? " ☀ " : " ☽ ";
            _themeButton.ColorScheme = TuiTheme.SecondaryButton;
            ApplyTopBarLayout();
        }

        private void OnTopBarViewportChanged(object sender, DrawEventArgs args)
        {
            ApplyTopBarLayout();
        }

        private void ApplyTopBarLayout()
        {
            if (_applyingTopBarLayout)
            {
                return;
            }

            int contentWidth = _topBar.Viewport.Width - 2;
            if (contentWidth <= 0)
            {
                contentWidth = Viewport.Width - 6;
            }

            if (contentWidth <= 0)
            {
                return;
            }

            var tabWidths = new List<int>();
            for (int i = 0; i < _navButtons.Count; i++)
            {
                tabWidths.Add(TopBarLayout.MeasureText(_navButtons[i].Text));
            }

            TopBarLayout layout = TopBarLayout.Compute(
                contentWidth,
                TopBarLayout.MeasureText(_brandLabel.Text),
                tabWidths,
                TopBarLayout.MeasureText(_searchButton.Text),
                TopBarLayout.MeasureText(_tasksButton.Text),
                TopBarLayout.MeasureText(_themeButton.Text));

            _applyingTopBarLayout = true;
            try
            {
                _searchButton.Visible = layout.SearchVisible;
                _searchButton.X = layout.SearchX;
                _searchButton.Width = layout.SearchWidth;
                _tasksButton.X = layout.TasksX;
                _tasksButton.Width = layout.TasksWidth;
                _themeButton.X = layout.ThemeX;
                _themeButton.Width = layout.ThemeWidth;

                for (int i = 0; i < _navButtons.Count; i++)
                {
                    TopBarTabSlot slot = i < layout.Tabs.Count ? layout.Tabs[i] : new TopBarTabSlot();
                    _navButtons[i].Visible = slot.Visible;
                    if (slot.Visible)
                    {
                        _navButtons[i].X = slot.X;
                        _navButtons[i].Width = slot.Width;
                    }
                }
            }
            finally
            {
                _applyingTopBarLayout = false;
            }
        }

        private void RefreshToast()
        {
            _toastFrame.Visible = _viewModel.IsToastVisible;
            ColorScheme scheme = _viewModel.IsToastWarning ? TuiTheme.ToastWarning : TuiTheme.Toast;
            _toastFrame.ColorScheme = scheme;
            _toastLabel.ColorScheme = scheme;
            _toastLabel.Text = TuiComponents.ActiveDot + " " + (_viewModel.ToastText ?? string.Empty);
            SetNeedsDraw();
        }

        private void SyncCurrentPage()
        {
            ViewModelBase current = _viewModel.CurrentView;
            if (current == null)
            {
                return;
            }

            if (!_pageCache.TryGetValue(current, out PageView page))
            {
                page = CreatePageView(current);
                if (page == null)
                {
                    return;
                }

                _pageCache[current] = page;
            }

            if (ReferenceEquals(_activePage, page))
            {
                page.RefreshAll();
                return;
            }

            if (_activePage != null)
            {
                _pageHost.Remove(_activePage);
            }

            _activePage = page;
            _pageHost.Add(_activePage);
            _activePage.RefreshAll();
            _activePage.SetFocus();
            SetNeedsDraw();
        }

        private PageView CreatePageView(ViewModelBase vm)
        {
            if (vm is HomeViewModel home)
            {
                return new HomeView(home);
            }

            if (vm is VersionsViewModel download)
            {
                return new DownloadView(download);
            }

            if (vm is ContentViewModel content)
            {
                return new ContentView(content);
            }

            if (vm is SettingsViewModel settings)
            {
                return new SettingsView(settings, () => TuiComponents.ExecuteCommand(_viewModel.OpenAccountDialogCommand));
            }

            if (vm is VersionSettingsViewModel versionSettings)
            {
                return new VersionSettingsView(versionSettings);
            }

            if (vm is MoreViewModel more)
            {
                return new MoreView(more);
            }

            if (vm is WidgetsViewModel widgets)
            {
                return new WidgetsView(widgets);
            }

            if (vm is MultiplayerViewModel multiplayer)
            {
                return new MultiplayerView(multiplayer);
            }

            return null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _topBar.ViewportChanged -= OnTopBarViewportChanged;
                KeyDown -= OnMainKeyDown;
                _viewModel.PropertyChanged -= OnMainViewModelChanged;
                for (int i = 0; i < _viewModel.NavItems.Count; i++)
                {
                    _viewModel.NavItems[i].PropertyChanged -= OnNavEntryChanged;
                }
                ThemeTokens.ThemeChanged -= OnThemeTokensChanged;
                L.Changed -= OnCultureChanged;
                for (int i = 0; i < _dialogSources.Count; i++)
                {
                    _dialogSources[i].PropertyChanged -= OnDialogSourceChanged;
                }

                _dialogSources.Clear();
                ModalRequest pending;
                while (_pendingModals.TryDequeue(out pending))
                {
                    pending.Dialog.Dispose();
                }

                foreach (PageView page in _pageCache.Values)
                {
                    page.Dispose();
                }

                _pageCache.Clear();
            }

            base.Dispose(disposing);
        }
    }
}
