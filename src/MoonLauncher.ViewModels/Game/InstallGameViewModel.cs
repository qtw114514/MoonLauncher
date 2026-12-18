using System;
using System.ComponentModel;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.ViewModels.Ui;

namespace MoonLauncher.ViewModels.Game
{
    public sealed class InstallGameViewModel : ViewModelBase
    {
        private readonly VersionsViewModel _download;
        private readonly INavigationService _navigation;

        public InstallGameViewModel(VersionsViewModel download, INavigationService navigation)
        {
            _download = download ?? throw new ArgumentNullException("download");
            _navigation = navigation ?? throw new ArgumentNullException("navigation");
            BackCommand = new RelayCommand(() =>
            {
                _download.CloseInstallDialog();
                _navigation.Back();
            }, null);
            StartCommand = new AsyncRelayCommand(StartAsync, CanStart);
            _download.PropertyChanged += OnDownloadPropertyChanged;
        }

        public VersionsViewModel Download { get { return _download; } }

        public string Title { get { return L.Versions.InstallPageTitle; } }

        public string BackText { get { return L.VersionSettings.Back; } }

        public RelayCommand BackCommand { get; private set; }

        public AsyncRelayCommand StartCommand { get; private set; }

        public void Open(VersionsViewModel.AvailableVersionRow version)
        {
            if (version == null)
            {
                return;
            }

            _download.PrepareInstall(version);
            _navigation.NavigateTo(PageKeys.Install);
        }

        private bool CanStart()
        {
            return _download.SelectedAvailableVersion != null && !_download.IsInstalling;
        }

        private async Task StartAsync()
        {
            await _download.StartInstallAsync().ConfigureAwait(true);
            if (_navigation.CurrentPageKey == PageKeys.Install)
            {
                _navigation.Back();
            }
        }

        private void OnDownloadPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsInstalling" || e.PropertyName == "SelectedAvailableVersion")
            {
                StartCommand.RaiseCanExecuteChanged();
            }
        }
    }
}
