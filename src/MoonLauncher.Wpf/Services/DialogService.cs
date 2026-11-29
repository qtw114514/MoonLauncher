using System.Text;
using System.Threading.Tasks;
using System.Windows;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Wpf.Services
{
    public sealed class DialogService : IDialogService
    {
        public Task ShowMessageAsync(string title, string message)
        {
            MessageBox.Show(message ?? string.Empty, title ?? string.Empty, MessageBoxButton.OK, MessageBoxImage.Information);
            return Task.CompletedTask;
        }

        public Task<bool> ShowConfirmAsync(string title, string message)
        {
            MessageBoxResult result = MessageBox.Show(
                message ?? string.Empty,
                title ?? string.Empty,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            return Task.FromResult(result == MessageBoxResult.Yes);
        }

        public Task<bool> ShowRetryAsync(string title, string message, string retryText)
        {
            // WPF 的 MessageBox 按钮文案固定，Yes 视为重试；content 页未在 WPF 组装，此路径不可达
            MessageBoxResult result = MessageBox.Show(
                message ?? string.Empty,
                title ?? string.Empty,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            return Task.FromResult(result == MessageBoxResult.Yes);
        }

        // 崩溃报告拼成纯文本；原因与建议各成一段
        public Task ShowCrashAsync(CrashReport report)
        {
            var text = new StringBuilder();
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

            MessageBox.Show(text.ToString(), report.Title ?? string.Empty, MessageBoxButton.OK, MessageBoxImage.Error);
            return Task.CompletedTask;
        }
    }
}
