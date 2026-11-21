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
            var viewModel = App.MainWindow == null ? null : App.MainWindow.DataContext as MainViewModel;
            if (viewModel == null)
            {
                return;
            }

            string text = string.IsNullOrEmpty(message) ? title : message;
            _ = viewModel.ShowToastAsync(text ?? string.Empty);
        }
    }
}
