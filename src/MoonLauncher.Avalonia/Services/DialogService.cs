using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class DialogService : IDialogService
    {
        public Task ShowMessageAsync(string title, string message)
        {
            return ShowAsync(title, message, false);
        }

        public Task<bool> ShowConfirmAsync(string title, string message)
        {
            return ShowAsync(title, message, true);
        }

        public async Task ShowCrashAsync(CrashReport report)
        {
            var text = new StringBuilder();
            if (report != null)
            {
                for (int i = 0; i < report.Causes.Count; i++)
                {
                    CrashCause cause = report.Causes[i];
                    text.AppendLine("• " + cause.Message);
                    if (!string.IsNullOrEmpty(cause.Details))
                    {
                        text.AppendLine("  " + cause.Details);
                    }
                }

                if (report.Suggestions.Count > 0)
                {
                    text.AppendLine();
                    for (int i = 0; i < report.Suggestions.Count; i++)
                    {
                        text.AppendLine("• " + report.Suggestions[i]);
                    }
                }
            }

            await ShowAsync(report == null ? L.Crash.Title : report.Title, text.ToString(), false);
        }

        private static async Task<bool> ShowAsync(string title, string message, bool confirm)
        {
            Window owner = App.MainWindow;
            if (owner == null)
            {
                return false;
            }

            var result = new TaskCompletionSource<bool>();
            var window = new Window
            {
                Title = title ?? string.Empty,
                Width = 520,
                MaxHeight = 520,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = (IBrush)Application.Current.Resources["Brush.Background"],
            };

            var content = new StackPanel { Margin = new Thickness(22), Spacing = 14 };
            var body = new SelectableTextBlock
            {
                Text = message ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (IBrush)Application.Current.Resources["Brush.TextSecondary"],
                MaxHeight = 340,
            };
            content.Children.Add(new ScrollViewer { Content = body, MaxHeight = 340 });

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 10,
            };
            if (confirm)
            {
                var cancel = new Button { Content = L.Ui.CommonCancel, MinWidth = 80 };
                cancel.Click += (sender, args) => { result.TrySetResult(false); window.Close(); };
                buttons.Children.Add(cancel);
            }

            var ok = new Button
            {
                Content = confirm ? L.Ui.CommonOk : L.Ui.CommonClose,
                Classes = { "primary" },
                MinWidth = 80,
            };
            ok.Click += (sender, args) => { result.TrySetResult(true); window.Close(); };
            buttons.Children.Add(ok);
            content.Children.Add(buttons);
            window.Content = content;
            window.Closed += (sender, args) => result.TrySetResult(false);
            await window.ShowDialog(owner);
            return await result.Task;
        }
    }
}
