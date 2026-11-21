using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia
{
    public partial class MainWindow : Window
    {
        private readonly List<NavigationEntry> _entries = new List<NavigationEntry>();
        private Border _tabPill;
        private Canvas _tabCanvas;
        private ItemsControl _navList;
        private CancellationTokenSource _pillAnimation;
        private bool _pillPositioned;

        public MainWindow()
        {
            InitializeComponent();
            _tabPill = this.FindControl<Border>("TabPill");
            _navList = this.FindControl<ItemsControl>("NavList");
            _tabCanvas = _tabPill == null ? null : _tabPill.Parent as Canvas;

            DataContextChanged += OnDataContextChanged;
            LayoutUpdated += OnLayoutUpdated;
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        // 纯视觉：把窗口摆到工作区中央，尺寸超出工作区时按工作区收缩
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
            Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == WindowStateProperty)
            {
                Dispatcher.UIThread.Post(UpdateTabPill, DispatcherPriority.Loaded);
            }
        }

        private void OnDataContextChanged(object sender, EventArgs args)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                _entries[i].PropertyChanged -= OnEntryPropertyChanged;
            }

            _entries.Clear();
            MainViewModel viewModel = DataContext as MainViewModel;
            if (viewModel == null)
            {
                return;
            }

            for (int i = 0; i < viewModel.NavItems.Count; i++)
            {
                NavigationEntry entry = viewModel.NavItems[i];
                entry.PropertyChanged += OnEntryPropertyChanged;
                _entries.Add(entry);
            }

            Dispatcher.UIThread.Post(UpdateTabPill, DispatcherPriority.Loaded);
        }

        private void OnEntryPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "IsSelected")
            {
                Dispatcher.UIThread.Post(UpdateTabPill, DispatcherPriority.Loaded);
            }
        }

        // 纯视觉：胶囊指示器按当前选中 Tab 的实测位置移动
        private async void UpdateTabPill()
        {
            if (_tabPill == null || _navList == null || _tabCanvas == null)
            {
                return;
            }

            Button target = null;
            foreach (Button button in _navList.GetVisualDescendants().OfType<Button>())
            {
                NavigationEntry entry = button.DataContext as NavigationEntry;
                if (entry != null && entry.IsSelected)
                {
                    target = button;
                    break;
                }
            }

            if (target == null)
            {
                _tabPill.Opacity = 0;
                return;
            }

            Point? origin = target.TranslatePoint(new Point(0, 0), _tabCanvas);
            if (origin == null)
            {
                return;
            }

            double x = origin.Value.X;
            double y = origin.Value.Y;
            double width = target.Bounds.Width;
            double height = target.Bounds.Height;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            _tabPill.Opacity = 1;

            CancellationTokenSource previous = _pillAnimation;
            _pillAnimation = null;
            if (previous != null)
            {
                previous.Cancel();
            }

            if (!_pillPositioned || !IsVisible)
            {
                PlacePill(x, y, width, height);
                _pillPositioned = true;
                return;
            }

            double currentX = Canvas.GetLeft(_tabPill);
            double currentY = Canvas.GetTop(_tabPill);
            if (Math.Abs(currentX - x) < 0.5 && Math.Abs(currentY - y) < 0.5
                && Math.Abs(_tabPill.Width - width) < 0.5)
            {
                return;
            }

            var easing = new SplineEasing(ThemeTokens.EaseSpringX1, ThemeTokens.EaseSpringY1,
                ThemeTokens.EaseSpringX2, ThemeTokens.EaseSpringY2);
            var animation = new Animation
            {
                Duration = TimeSpan.FromSeconds(ThemeTokens.DurationTabPillSeconds),
                Easing = easing,
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0),
                        Setters =
                        {
                            new Setter(Canvas.LeftProperty, currentX),
                            new Setter(Canvas.TopProperty, currentY),
                            new Setter(WidthProperty, _tabPill.Width),
                            new Setter(HeightProperty, _tabPill.Height),
                        },
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1),
                        Setters =
                        {
                            new Setter(Canvas.LeftProperty, x),
                            new Setter(Canvas.TopProperty, y),
                            new Setter(WidthProperty, width),
                            new Setter(HeightProperty, height),
                        },
                    },
                },
            };

            var source = new CancellationTokenSource();
            _pillAnimation = source;
            try
            {
                await animation.RunAsync(_tabPill, source.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                if (ReferenceEquals(_pillAnimation, source))
                {
                    _pillAnimation = null;
                }
            }

            if (!source.IsCancellationRequested)
            {
                PlacePill(x, y, width, height);
            }
        }

        private void PlacePill(double x, double y, double width, double height)
        {
            Canvas.SetLeft(_tabPill, x);
            Canvas.SetTop(_tabPill, y);
            _tabPill.Width = width;
            _tabPill.Height = height;
        }

        private void OnLayoutUpdated(object sender, EventArgs args)
        {
            if (_tabPill == null || _pillAnimation != null)
            {
                return;
            }

            Button target = null;
            foreach (Button button in _navList.GetVisualDescendants().OfType<Button>())
            {
                NavigationEntry entry = button.DataContext as NavigationEntry;
                if (entry != null && entry.IsSelected)
                {
                    target = button;
                    break;
                }
            }

            if (target == null || target.Bounds.Width <= 0)
            {
                return;
            }

            Point? origin = target.TranslatePoint(new Point(0, 0), _tabCanvas);
            if (origin == null)
            {
                return;
            }

            double x = origin.Value.X;
            double y = origin.Value.Y;
            if (Math.Abs(Canvas.GetLeft(_tabPill) - x) < 0.5
                && Math.Abs(Canvas.GetTop(_tabPill) - y) < 0.5
                && Math.Abs(_tabPill.Width - target.Bounds.Width) < 0.5)
            {
                return;
            }

            PlacePill(x, y, target.Bounds.Width, target.Bounds.Height);
            _pillPositioned = true;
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

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    }
}
