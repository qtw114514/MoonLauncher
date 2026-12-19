using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.Wpf.Themes;

namespace MoonLauncher.Wpf
{
    public partial class MainWindow : Window
    {
        private readonly Dictionary<string, IInputElement> _dialogReturnFocus = new Dictionary<string, IInputElement>();
        private readonly List<INotifyPropertyChanged> _dialogSources = new List<INotifyPropertyChanged>();
        private MainViewModel _dialogMain;
        private CancellationTokenSource _prewarmCts;

        public MainWindow()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            Loaded += OnWindowLoaded;
            ThemeTokens.ThemeChanged += OnThemeChanged;
            UpdateShadowColors();
        }

        private bool _skinDragging;
        private Point _skinDragPosition;

        private void OnSkinPreviewPressed(object sender, MouseButtonEventArgs e)
        {
            _skinDragging = true;
            _skinDragPosition = e.GetPosition(SkinPreviewImage);
            SkinPreviewImage.CaptureMouse();
        }

        private void OnSkinPreviewMoved(object sender, MouseEventArgs e)
        {
            if (!_skinDragging)
            {
                return;
            }

            Point position = e.GetPosition(SkinPreviewImage);
            var main = DataContext as MainViewModel;
            if (main != null && main.Accounts != null)
            {
                main.Accounts.RotateSkinPreview(position.X - _skinDragPosition.X, position.Y - _skinDragPosition.Y);
            }

            _skinDragPosition = position;
        }

        private void OnSkinPreviewReleased(object sender, MouseButtonEventArgs e)
        {
            _skinDragging = false;
            SkinPreviewImage.ReleaseMouseCapture();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs args)
        {
            SchedulePagePrewarm();
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            var viewModel = args.NewValue as MainViewModel;
            if (viewModel != null)
            {
                HookDialogFocus(viewModel);
                if (IsLoaded)
                {
                    SchedulePagePrewarm();
                }
            }
        }

        private void HookDialogFocus(MainViewModel viewModel)
        {
            if (_dialogMain != null)
            {
                _dialogMain.PropertyChanged -= OnMainViewModelPropertyChanged;
            }

            for (int i = 0; i < _dialogSources.Count; i++)
            {
                _dialogSources[i].PropertyChanged -= OnDialogSourcePropertyChanged;
            }

            _dialogSources.Clear();
            _dialogMain = viewModel;
            _dialogMain.PropertyChanged += OnMainViewModelPropertyChanged;
            SubscribeDialogSource(viewModel.Home);
            SubscribeDialogSource(viewModel.Download);
            SubscribeDialogSource(viewModel.Content);
            SubscribeDialogSource(viewModel.More);
            SubscribeDialogSource(viewModel.Settings);
            SubscribeDialogSource(viewModel.Accounts);
        }

        private void OnMainViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (_dialogMain == null)
            {
                return;
            }

            if (args.PropertyName == "IsSearchOpen")
            {
                if (_dialogMain.IsSearchOpen)
                {
                    Dispatcher.BeginInvoke(new Action(FocusCommandPalette), DispatcherPriority.Loaded);
                }
                else
                {
                    Dispatcher.BeginInvoke(new Action(() => RestoreDialogFocus("IsSearchOpen")), DispatcherPriority.Loaded);
                }

                return;
            }

            if (args.PropertyName == "Home")
            {
                SubscribeDialogSource(_dialogMain.Home);
            }
            else if (args.PropertyName == "Accounts")
            {
                SubscribeDialogSource(_dialogMain.Accounts);
            }
            else if (args.PropertyName == "Download")
            {
                SubscribeDialogSource(_dialogMain.Download);
            }
            else if (args.PropertyName == "Content")
            {
                SubscribeDialogSource(_dialogMain.Content);
            }
            else if (args.PropertyName == "More")
            {
                SubscribeDialogSource(_dialogMain.More);
            }
            else if (args.PropertyName == "Settings")
            {
                SubscribeDialogSource(_dialogMain.Settings);
            }
        }

        private void FocusCommandPalette()
        {
            if (!_dialogReturnFocus.ContainsKey("IsSearchOpen"))
            {
                _dialogReturnFocus["IsSearchOpen"] = FocusManager.GetFocusedElement(this);
            }

            if (CommandSearchInput != null)
            {
                CommandSearchInput.Focus();
                CommandSearchInput.SelectAll();
            }
        }

        private void OnCommandSearchKeyDown(object sender, KeyEventArgs args)
        {
            var viewModel = DataContext as MainViewModel;
            if (viewModel == null)
            {
                return;
            }

            if (args.Key == Key.Down)
            {
                viewModel.MoveSearchSelection(1);
                ScrollSearchSelection(viewModel);
                args.Handled = true;
            }
            else if (args.Key == Key.Up)
            {
                viewModel.MoveSearchSelection(-1);
                ScrollSearchSelection(viewModel);
                args.Handled = true;
            }
            else if (args.Key == Key.Enter)
            {
                viewModel.ConfirmSearchCommand.Execute(null);
                args.Handled = true;
            }
            else if (args.Key == Key.Escape)
            {
                viewModel.CloseSearchCommand.Execute(null);
                args.Handled = true;
            }
        }

        private void ScrollSearchSelection(MainViewModel viewModel)
        {
            if (viewModel.SelectedSearchResult != null)
            {
                CommandResultsList.ScrollIntoView(viewModel.SelectedSearchResult);
            }
        }

        private void SubscribeDialogSource(INotifyPropertyChanged source)
        {
            if (source == null || _dialogSources.Contains(source))
            {
                return;
            }

            source.PropertyChanged += OnDialogSourcePropertyChanged;
            _dialogSources.Add(source);
        }

        private void OnDialogSourcePropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            string name = args.PropertyName;
            if (string.IsNullOrEmpty(name) || !name.EndsWith("DialogOpen", StringComparison.Ordinal))
            {
                return;
            }

            string layerName = DialogLayerName(name);
            if (layerName == null)
            {
                return;
            }

            var property = sender.GetType().GetProperty(name);
            bool open = property != null && property.GetValue(sender, null) is bool && (bool)property.GetValue(sender, null);
            if (open)
            {
                Dispatcher.BeginInvoke(new Action(() => FocusDialog(layerName, name)), DispatcherPriority.Loaded);
            }
            else
            {
                Dispatcher.BeginInvoke(new Action(() => RestoreDialogFocus(name)), DispatcherPriority.Loaded);
            }
        }

        private static string DialogLayerName(string propertyName)
        {
            switch (propertyName)
            {
                case "IsImportDialogOpen": return "ImportLayer";
                case "IsCrashDialogOpen": return "CrashLayer";
                case "IsLogDialogOpen": return "LogLayer";
                case "IsSourcesDialogOpen": return "SourcesLayer";
                case "IsManagerDialogOpen": return "AccountManagerLayer";
                case "IsAddDialogOpen": return "AddAccountLayer";
                case "IsSkinDialogOpen": return "SkinLayer";
                case "IsInstanceDialogOpen": return "InstanceLayer";
                case "IsLocalDialogOpen": return "LocalContentLayer";
                case "IsMirrorDialogOpen": return "MirrorLayer";
                default: return null;
            }
        }

        private void FocusDialog(string layerName, string key)
        {
            var layer = FindName(layerName) as Grid;
            if (layer == null)
            {
                return;
            }

            if (!_dialogReturnFocus.ContainsKey(key))
            {
                _dialogReturnFocus[key] = FocusManager.GetFocusedElement(this);
            }

            IInputElement fallback = null;
            foreach (DependencyObject element in VisualDescendants(layer))
            {
                var input = element as IInputElement;
                var visual = element as UIElement;
                if (input == null || visual == null || element is ScrollViewer || !input.Focusable || !input.IsEnabled || !visual.IsVisible)
                {
                    continue;
                }

                var textBox = element as TextBox;
                if (textBox != null)
                {
                    if (textBox.IsReadOnly)
                    {
                        if (fallback == null)
                        {
                            fallback = textBox;
                        }

                        continue;
                    }

                    textBox.Focus();
                    textBox.SelectAll();
                    return;
                }

                if (element is PasswordBox)
                {
                    ((PasswordBox)element).Focus();
                    return;
                }

                if (element is ComboBox || element is ListBox)
                {
                    input.Focus();
                    return;
                }

                if (fallback == null)
                {
                    fallback = input;
                }
            }

            if (fallback != null)
            {
                fallback.Focus();
            }
        }

        private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (DependencyObject descendant in VisualDescendants(child))
                {
                    yield return descendant;
                }
            }
        }

        private void RestoreDialogFocus(string key)
        {
            IInputElement previous;
            if (_dialogReturnFocus.TryGetValue(key, out previous))
            {
                _dialogReturnFocus.Remove(key);
                if (previous != null)
                {
                    previous.Focus();
                }
            }
        }

        private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs args)
        {
            if (args.ChangedButton != MouseButton.Left || IsInteractiveSource(args.OriginalSource as DependencyObject))
            {
                return;
            }

            if (args.ClickCount == 2)
            {
                ToggleMaximize();
                args.Handled = true;
                return;
            }

            if (args.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        private static bool IsInteractiveSource(DependencyObject source)
        {
            while (source != null)
            {
                if (source is Button || source is TextBox || source is ComboBox)
                {
                    return true;
                }

                source = VisualTreeHelper.GetParent(source);
            }

            return false;
        }

        protected override void OnClosed(EventArgs args)
        {
            ThemeTokens.ThemeChanged -= OnThemeChanged;
            if (_prewarmCts != null)
            {
                _prewarmCts.Cancel();
                _prewarmCts.Dispose();
                _prewarmCts = null;
            }

            base.OnClosed(args);
        }

        private void SchedulePagePrewarm()
        {
            var viewModel = DataContext as MainViewModel;
            if (viewModel == null || PageHost == null)
            {
                return;
            }

            if (_prewarmCts != null)
            {
                _prewarmCts.Cancel();
                _prewarmCts.Dispose();
            }

            _prewarmCts = new CancellationTokenSource();
            var ignored = PrewarmPagesAsync(viewModel, _prewarmCts.Token);
        }

        private async Task PrewarmPagesAsync(MainViewModel viewModel, CancellationToken ct)
        {
            string[] pageKeys =
            {
                PageKeys.Download,
                PageKeys.Settings,
                PageKeys.More,
            };

            try
            {
                await Task.Delay(180, ct);
                for (int i = 0; i < pageKeys.Length; i++)
                {
                    if (ct.IsCancellationRequested)
                    {
                        return;
                    }

                    await Dispatcher.InvokeAsync(new Action(() => { }), DispatcherPriority.Background);
                    object page = viewModel.GetOrCreatePage(pageKeys[i]);
                    if (page != null)
                    {
                        await PageHost.PrewarmAsync(page, ct);
                    }

                    await Task.Delay(60, ct);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void OnThemeChanged(object sender, EventArgs args)
        {
            UpdateShadowColors();
        }

        private void UpdateShadowColors()
        {
            UpdateShadowColor("Shadow.Popup", "Brush.PopupShadow");
            UpdateShadowColor("Shadow.Dialog", "Brush.DrawerShadow");
            UpdateShadowColor("Shadow.Drawer", "Brush.DrawerShadow");
        }

        private void UpdateShadowColor(string shadowKey, string brushKey)
        {
            var effect = TryFindResource(shadowKey) as DropShadowEffect;
            var brush = TryFindResource(brushKey) as SolidColorBrush;
            if (effect != null && brush != null && !effect.IsFrozen)
            {
                effect.SetCurrentValue(DropShadowEffect.ColorProperty, brush.Color);
            }
        }

        private void OnMinimizeClick(object sender, RoutedEventArgs args)
        {
            WindowState = WindowState.Minimized;
        }

        private void OnMaximizeClick(object sender, RoutedEventArgs args)
        {
            ToggleMaximize();
        }

        private void OnCloseClick(object sender, RoutedEventArgs args)
        {
            Close();
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    }
}
