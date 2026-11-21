using System;
using System.Threading.Tasks;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Updates;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private bool _autoCheckUpdates;
        private UpdateCheckResult _updateResult;
        private UpdateStatusKind _updateStatusKind;
        private string _updateVersion;

        public bool AutoCheckUpdates
        {
            get { return _autoCheckUpdates; }
            set
            {
                if (_autoCheckUpdates == value)
                {
                    return;
                }

                _autoCheckUpdates = value;
                RaisePropertyChanged("AutoCheckUpdates");
                RaisePropertyChanged("CheckUpdatesOnStartup");
                _settings.Set("updates.autoCheck", value);
            }
        }

        public bool CheckUpdatesOnStartup
        {
            get { return AutoCheckUpdates; }
            set { AutoCheckUpdates = value; }
        }

        public UpdateCheckResult UpdateResult
        {
            get { return _updateResult; }
            private set
            {
                _updateResult = value;
                RaisePropertyChanged("UpdateResult");
            }
        }

        public string UpdateStatusText
        {
            get
            {
                switch (_updateStatusKind)
                {
                    case UpdateStatusKind.Checking:
                        return L.SettingsUi.CheckingUpdates;
                    case UpdateStatusKind.Available:
                        return string.Format(L.SettingsUi.UpdateAvailableFormat, _updateVersion);
                    case UpdateStatusKind.NoUpdate:
                        return L.SettingsUi.NoUpdateAvailable + " · v" + AppVersion;
                    case UpdateStatusKind.Failed:
                        return L.SettingsUi.UpdateCheckFailed;
                    default:
                        return string.Format(L.SettingsUi.CurrentVersionFormat, "v" + AppVersion)
                            + " · " + L.SettingsUi.UpdateNotChecked;
                }
            }
        }

        public AsyncRelayCommand CheckUpdateCommand { get; private set; }

        public string AutoCheckUpdatesLabel { get { return L.SettingsUi.AutoCheckUpdates; } }
        public string CheckUpdateText { get { return L.SettingsUi.CheckUpdate; } }

        public async Task CheckUpdateAsync()
        {
            if (_updates == null)
            {
                return;
            }

            _updateStatusKind = UpdateStatusKind.Checking;
            RaisePropertyChanged("UpdateStatusText");
            try
            {
                UpdateCheckResult result = await _updates.CheckForUpdateAsync().ConfigureAwait(false);
                if (result == null)
                {
                    _updateStatusKind = UpdateStatusKind.Failed;
                }
                else
                {
                    UpdateResult = result;
                    if (result.HasUpdate)
                    {
                        _updateVersion = result.Artifact.Version;
                        _updateStatusKind = UpdateStatusKind.Available;
                    }
                    else
                    {
                        _updateStatusKind = UpdateStatusKind.NoUpdate;
                    }
                }
            }
            catch (Exception)
            {
                _updateStatusKind = UpdateStatusKind.Failed;
            }

            RaisePropertyChanged("UpdateStatusText");
        }

        private void InitializeUpdateSettings()
        {
            _autoCheckUpdates = _settings.GetBool("updates.autoCheck", true);
            CheckUpdateCommand = new AsyncRelayCommand(CheckUpdateAsync, () => _updates != null);
        }

        private void RefreshUpdateLabels()
        {
            RaisePropertyChanged("AutoCheckUpdatesLabel");
            RaisePropertyChanged("CheckUpdateText");
            RaisePropertyChanged("UpdateStatusText");
        }

        private enum UpdateStatusKind
        {
            None,
            Checking,
            Available,
            NoUpdate,
            Failed,
        }
    }
}
