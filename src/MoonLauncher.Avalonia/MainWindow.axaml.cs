using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.Avalonia.Themes;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia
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
            ConfigurePlatformWindowChrome();
            DataContextChanged += OnDataContextChanged;

            if (OperatingSystem.IsWindows())
            {
                Win32Properties.AddWndProcHookCallback(this, ResizeWndProc);
            }
        }

        private bool _skinDragging;
        private Point _skinDragPosition;

        private void OnSkinPreviewPressed(object sender, PointerPressedEventArgs e)
        {
            _skinDragging = true;
            _skinDragPosition = e.GetPosition(SkinPreviewImage);
            e.Pointer.Capture(SkinPreviewImage);
        }

        private void OnSkinPreviewMoved(object sender, PointerEventArgs e)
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

        private void OnSkinPreviewReleased(object sender, PointerReleasedEventArgs e)
        {
            _skinDragging = false;
            e.Pointer.Capture(null);
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        // macOS 启用原生厚标题栏使红绿灯垂直居中于 52px 顶栏，Windows/Linux 用自绘三键
        private void ConfigurePlatformWindowChrome()
        {
            if (OperatingSystem.IsMacOS())
            {
                SystemDecorations = SystemDecorations.Full;
                ExtendClientAreaToDecorationsHint = true;
                ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.PreferSystemChrome
                    | ExtendClientAreaChromeHints.OSXThickTitleBar;
                ExtendClientAreaTitleBarHeightHint = ThemeTokens.SizeTopBar;
            }
            else
            {
                SystemDecorations = SystemDecorations.None;
                ExtendClientAreaToDecorationsHint = true;
                ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
                ExtendClientAreaTitleBarHeightHint = -1;
            }
        }

        // 平台视觉代码：Windows 无边框扩展客户区需手动回传边缘缩放命中
        private IntPtr ResizeWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WmNcHitTest || !CanResize
                || WindowState == WindowState.Maximized || WindowState == WindowState.FullScreen)
            {
                return IntPtr.Zero;
            }

            RECT rect;
            if (!GetWindowRect(hWnd, out rect))
            {
                return IntPtr.Zero;
            }

            int x = (short)((long)lParam & 0xFFFF);
            int y = (short)(((long)lParam >> 16) & 0xFFFF);
            int border = (int)Math.Max(4, Math.Round(ResizeEdgeLogical * RenderScaling));
            bool left = x >= rect.Left && x < rect.Left + border;
            bool right = x >= rect.Right - border && x < rect.Right;
            bool top = y >= rect.Top && y < rect.Top + border;
            bool bottom = y >= rect.Bottom - border && y < rect.Bottom;
            if (!left && !right && !top && !bottom)
            {
                return IntPtr.Zero;
            }

            int code;
            if (top)
            {
                code = left ? HtTopLeft : right ? HtTopRight : HtTop;
            }
            else if (bottom)
            {
                code = left ? HtBottomLeft : right ? HtBottomRight : HtBottom;
            }
            else
            {
                code = left ? HtLeft : HtRight;
            }

            handled = true;
            return new IntPtr(code);
        }

        private const uint WmNcHitTest = 0x84;
        private const double ResizeEdgeLogical = 8;
        private const int HtLeft = 10;
        private const int HtRight = 11;
        private const int HtTop = 12;
        private const int HtTopLeft = 13;
        private const int HtTopRight = 14;
        private const int HtBottom = 15;
        private const int HtBottomLeft = 16;
        private const int HtBottomRight = 17;

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        protected override void OnOpened(EventArgs args)
        {
            base.OnOpened(args);

            Screen screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen == null)
            {
                return;
            }

            PixelRect area = screen.WorkingArea;
            double scaling = screen.Scaling;
            int width = Math.Min((int)Math.Round(Width * scaling), area.Width);
            int height = Math.Min((int)Math.Round(Height * scaling), area.Height);
            MinWidth = Math.Min(MinWidth, area.Width / scaling);
            MinHeight = Math.Min(MinHeight, area.Height / scaling);
            Width = width / scaling;
            Height = height / scaling;
            Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2);
            SchedulePagePrewarm();
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_prewarmCts != null)
            {
                _prewarmCts.Cancel();
                _prewarmCts.Dispose();
                _prewarmCts = null;
            }

            base.OnClosed(e);
        }

        private void SchedulePagePrewarm()
        {
            var viewModel = DataContext as MainViewModel;
            var host = this.FindControl<PageTransitionHost>("PageHost");
            if (viewModel == null || host == null)
            {
                return;
            }

            if (_prewarmCts != null)
            {
                _prewarmCts.Cancel();
                _prewarmCts.Dispose();
            }

            _prewarmCts = new CancellationTokenSource();
            var ignored = PrewarmPagesAsync(viewModel, host, _prewarmCts.Token);
        }

        private static async Task PrewarmPagesAsync(MainViewModel viewModel, PageTransitionHost host, CancellationToken ct)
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

                    string key = pageKeys[i];
                    await Dispatcher.UIThread.InvokeAsync(async () =>
                    {
                        if (ct.IsCancellationRequested)
                        {
                            return;
                        }

                        object page = viewModel.GetOrCreatePage(key);
                        if (page != null)
                        {
                            await host.PrewarmAsync(page, ct);
                        }
                    }, DispatcherPriority.Background);

                    await Task.Delay(60, ct);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void OnDataContextChanged(object sender, EventArgs args)
        {
            MainViewModel viewModel = DataContext as MainViewModel;
            if (viewModel == null)
            {
                return;
            }

            EnsurePlatformShortcuts(viewModel);
            HookDialogFocus(viewModel);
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
                    Dispatcher.UIThread.Post(FocusCommandPalette, DispatcherPriority.Loaded);
                }
                else
                {
                    Dispatcher.UIThread.Post(() => RestoreDialogFocus("IsSearchOpen"), DispatcherPriority.Loaded);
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
                _dialogReturnFocus["IsSearchOpen"] = FocusManager == null ? null : FocusManager.GetFocusedElement();
            }

            TextBox input = this.FindControl<TextBox>("CommandSearchInput");
            if (input != null)
            {
                input.Focus();
                input.SelectAll();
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
                ScrollCommandResultIntoView(viewModel.SelectedSearchResult);
                args.Handled = true;
            }
            else if (args.Key == Key.Up)
            {
                viewModel.MoveSearchSelection(-1);
                ScrollCommandResultIntoView(viewModel.SelectedSearchResult);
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

        private void ScrollCommandResultIntoView(object item)
        {
            if (item == null)
            {
                return;
            }

            ListBox list = this.FindControl<ListBox>("CommandResultsList");
            if (list != null)
            {
                list.ScrollIntoView(item);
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
            bool open = property != null && property.GetValue(sender, null) is bool value && value;
            if (open)
            {
                Dispatcher.UIThread.Post(() => FocusDialog(layerName, name), DispatcherPriority.Loaded);
            }
            else
            {
                Dispatcher.UIThread.Post(() => RestoreDialogFocus(name), DispatcherPriority.Loaded);
            }
        }

        private static string DialogLayerName(string propertyName)
        {
            switch (propertyName)
            {
                case "IsImportDialogOpen":
                    return "ImportLayer";
                case "IsCrashDialogOpen":
                    return "CrashLayer";
                case "IsLogDialogOpen":
                    return "LogLayer";
                case "IsSourcesDialogOpen":
                    return "SourcesLayer";
                case "IsManagerDialogOpen":
                    return "AccountManagerLayer";
                case "IsAddDialogOpen":
                    return "AddAccountLayer";
                case "IsSkinDialogOpen":
                    return "SkinLayer";
                case "IsInstanceDialogOpen":
                    return "InstanceLayer";
                case "IsLocalDialogOpen":
                    return "LocalContentLayer";
                case "IsMirrorDialogOpen":
                    return "MirrorLayer";
                default:
                    return null;
            }
        }

        private void FocusDialog(string layerName, string key)
        {
            Grid layer = this.FindControl<Grid>(layerName);
            if (layer == null)
            {
                return;
            }

            if (!_dialogReturnFocus.ContainsKey(key))
            {
                _dialogReturnFocus[key] = FocusManager == null ? null : FocusManager.GetFocusedElement();
            }

            InputElement fallback = null;
            foreach (Visual visual in layer.GetVisualDescendants())
            {
                var input = visual as InputElement;
                if (input == null || input is ScrollViewer)
                {
                    continue;
                }

                if (!input.Focusable || !input.IsEffectivelyEnabled || !input.IsEffectivelyVisible)
                {
                    continue;
                }

                if (input is TextBox)
                {
                    var textBox = (TextBox)input;
                    textBox.Focus();
                    textBox.SelectAll();
                    return;
                }

                if (input is ComboBox || input is ListBox)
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

        private void EnsurePlatformShortcuts(MainViewModel viewModel)
        {
            if (!MoonLauncher.Core.Platform.PlatformInfo.IsMac)
            {
                return;
            }

            for (int i = 0; i < KeyBindings.Count; i++)
            {
                KeyBinding existing = KeyBindings[i];
                if (existing.Gesture != null && existing.Gesture.KeyModifiers == KeyModifiers.Meta
                    && existing.Gesture.Key == Key.K)
                {
                    existing.Command = viewModel.ToggleSearchCommand;
                    return;
                }
            }

            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.K, KeyModifiers.Meta),
                Command = viewModel.ToggleSearchCommand,
            });
        }

        private void OnTitleBarPressed(object sender, PointerPressedEventArgs args)
        {
            if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (args.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }

            BeginMoveDrag(args);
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

        private void OnLayerScrimPressed(object sender, PointerPressedEventArgs args)
        {
            if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var viewModel = DataContext as MainViewModel;
            var scrim = sender as Border;
            var layer = scrim == null ? null : scrim.Parent as Grid;
            if (viewModel == null || layer == null)
            {
                return;
            }

            switch (layer.Name)
            {
                case "CommandPaletteLayer":
                    viewModel.CloseSearchCommand.Execute(null);
                    break;
                case "ImportLayer":
                    if (viewModel.Content != null)
                    {
                        viewModel.Content.CloseImportDialog();
                    }

                    break;
                case "CrashLayer":
                    if (viewModel.More != null)
                    {
                        viewModel.More.CloseCrashDialog();
                    }

                    break;
                case "LogLayer":
                    if (viewModel.More != null)
                    {
                        viewModel.More.CloseLogDialog();
                    }

                    break;
                case "SourcesLayer":
                    if (viewModel.More != null)
                    {
                        viewModel.More.CloseSourcesDialog();
                    }

                    break;
                case "AccountManagerLayer":
                    if (viewModel.Accounts != null)
                    {
                        viewModel.Accounts.CloseManagerDialog();
                    }

                    break;
                case "AddAccountLayer":
                    if (viewModel.Accounts != null)
                    {
                        viewModel.Accounts.CloseAddDialog();
                    }

                    break;
                case "SkinLayer":
                    if (viewModel.Accounts != null)
                    {
                        viewModel.Accounts.CloseSkinCommand.Execute(null);
                    }

                    break;
                case "InstanceLayer":
                    if (viewModel.Home != null)
                    {
                        viewModel.Home.CloseInstanceDialog();
                    }

                    break;
                case "LocalContentLayer":
                    if (viewModel.Content != null)
                    {
                        viewModel.Content.CloseLocalDialog();
                    }

                    break;
                case "MirrorLayer":
                    if (viewModel.Settings != null)
                    {
                        viewModel.Settings.CloseMirrorDialog();
                    }

                    break;
            }
        }

        private void OnTaskDrawerScrimPressed(object sender, PointerPressedEventArgs args)
        {
            if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var viewModel = DataContext as MainViewModel;
            if (viewModel != null)
            {
                viewModel.CloseTasksCommand.Execute(null);
            }
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    }
}
