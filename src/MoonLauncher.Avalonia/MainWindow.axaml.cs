using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace MoonLauncher.Avalonia
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == WindowStateProperty)
            {
                UpdateChrome();
            }
        }

        // 纯视觉：无边框窗口的拖动、最大化边距与窗口按钮不涉及业务状态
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

        private void UpdateChrome()
        {
            Border root = this.FindControl<Border>("Root");
            if (root == null)
            {
                return;
            }

            if (WindowState == WindowState.Maximized)
            {
                root.Margin = new Thickness(0);
                root.CornerRadius = new CornerRadius(0);
                root.BorderThickness = new Thickness(0);
            }
            else
            {
                root.Margin = new Thickness(14);
                root.CornerRadius = new CornerRadius(12);
                root.BorderThickness = new Thickness(1);
            }
        }
    }
}
