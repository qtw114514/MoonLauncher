using System.Windows;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Wpf.Services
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
            Window window = Application.Current == null ? null : Application.Current.MainWindow;
            var viewModel = window == null ? null : window.DataContext as MainViewModel;
            if (viewModel == null)
            {
                return;
            }

            string text = string.IsNullOrEmpty(message) ? title : message;
            var ignored = viewModel.ShowToastAsync(text ?? string.Empty);
        }
    }
}
