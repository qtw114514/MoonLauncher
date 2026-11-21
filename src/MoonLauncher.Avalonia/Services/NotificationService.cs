using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Avalonia.Services
{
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
            var panel = new StackPanel { Margin = new Thickness(ThemeTokens.SpacingCard), Spacing = 4 };
            panel.Children.Add(new TextBlock
            {
                Text = title ?? string.Empty,
                FontSize = ThemeTokens.FontSizeBody,
                Foreground = (IBrush)Application.Current.Resources["Brush.TextPrimary"],
            });
            panel.Children.Add(new TextBlock
            {
                Text = message ?? string.Empty,
                FontSize = ThemeTokens.FontSizeCaption,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (IBrush)Application.Current.Resources["Brush.TextSecondary"],
            });

            var window = new Window
            {
                SystemDecorations = SystemDecorations.None,
                CanResize = false,
                Topmost = true,
                ShowInTaskbar = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                MaxWidth = 380,
                Background = Brushes.Transparent,
                Content = new Border
                {
                    Background = (IBrush)Application.Current.Resources["Brush.Dialog"],
                    BorderBrush = (IBrush)Application.Current.Resources["Brush.LineStrong"],
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(ThemeTokens.CornerRadiusCard),
                    Child = panel,
                },
            };

            window.Opened += (sender, args) =>
            {
                Screen screen = window.Screens.Primary;
                if (screen == null)
                {
                    return;
                }

                PixelRect area = screen.WorkingArea;
                window.Position = new PixelPoint(
                    area.Right - (int)window.Bounds.Width - (int)ThemeTokens.SpacingPage,
                    area.Bottom - (int)window.Bounds.Height - (int)ThemeTokens.SpacingPage);
            };
            window.Show();
            DispatcherTimer.RunOnce(window.Close, TimeSpan.FromSeconds(ThemeTokens.NotificationSeconds));
        }
    }
}
