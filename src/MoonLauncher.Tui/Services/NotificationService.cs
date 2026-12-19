using MoonLauncher.Abstractions.Ui;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.Tui.Services
{
    public sealed class NotificationService : INotificationService
    {
        private readonly IUiDispatcher _dispatcher;
        private MainViewModel _mainViewModel;

        public NotificationService(IUiDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public void Attach(MainViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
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

        private void ShowCore(string title, string message)
        {
            if (_mainViewModel == null)
            {
                return;
            }

            string text = string.IsNullOrEmpty(message) ? title : message;
            _ = _mainViewModel.ShowToastAsync(text ?? string.Empty);
        }
    }
}
