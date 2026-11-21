using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.Wpf.Markup;

namespace MoonLauncher.Wpf.Services
{
    // 无标题提示窗，右下角弹出，停留后自关；Toast 通知中心对启动器过重
    public sealed class NotificationService : INotificationService
    {
        private readonly IUiDispatcher _dispatcher;

        public NotificationService(IUiDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public void Show(string title, string message)
        {
            if (_dispatcher.IsUiThread)
            {
                ShowCore(title, message);
            }
            else
            {
                _dispatcher.Post(() => ShowCore(title, message));
            }
        }

        private static void ShowCore(string title, string message)
        {
            var panel = new StackPanel { Margin = new Thickness(ThemeTokens.SpacingCard) };
            panel.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = ThemeTokens.FontSizeBody,
                Foreground = TokenBrush(ThemeTokens.ColorTextPrimary),
            });
            panel.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = ThemeTokens.FontSizeCaption,
                Foreground = TokenBrush(ThemeTokens.ColorTextSecondary),
            });

            var card = new Border
            {
                Background = TokenBrush(ThemeTokens.ColorSurface),
                BorderBrush = TokenBrush(ThemeTokens.ColorBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(ThemeTokens.CornerRadiusCard),
                Child = panel,
            };

            var window = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                MaxWidth = 360,
                Content = card,
            };

            window.Loaded += (sender, args) =>
            {
                window.Left = SystemParameters.WorkArea.Right - window.ActualWidth - ThemeTokens.SpacingPage;
                window.Top = SystemParameters.WorkArea.Bottom - window.ActualHeight - ThemeTokens.SpacingPage;
            };

            // 停留时长取 ThemeTokens.NotificationSeconds
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ThemeTokens.NotificationSeconds) };
            timer.Tick += (sender, args) =>
            {
                timer.Stop();
                window.Close();
            };

            window.Show();
            timer.Start();
        }

        private static SolidColorBrush TokenBrush(string token)
        {
            return (SolidColorBrush)new HexBrushExtension { Token = token }.ProvideValue(null);
        }
    }
}
