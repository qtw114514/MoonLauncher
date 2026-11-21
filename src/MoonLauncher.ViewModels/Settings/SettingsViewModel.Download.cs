using System.Collections.Generic;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private IList<SettingOption> _downloadSourceOptions;
        private string _gameSource;
        private string _modSource;
        private int _speedLimitKbps;

        public IList<SettingOption> DownloadSourceOptions
        {
            get { return _downloadSourceOptions; }
        }

        public string GameSource
        {
            get { return _gameSource; }
            set
            {
                value = value ?? string.Empty;
                if (_gameSource == value)
                {
                    return;
                }

                _gameSource = value;
                RaisePropertyChanged("GameSource");
                _settings.Set("download.gameSource", value);
            }
        }

        public string ModSource
        {
            get { return _modSource; }
            set
            {
                value = value ?? string.Empty;
                if (_modSource == value)
                {
                    return;
                }

                _modSource = value;
                RaisePropertyChanged("ModSource");
                _settings.Set("download.modSource", value);
            }
        }

        public int SpeedLimitKbps
        {
            get { return _speedLimitKbps; }
            set
            {
                if (_speedLimitKbps == value)
                {
                    return;
                }

                _speedLimitKbps = value;
                RaisePropertyChanged("SpeedLimitKbps");
                RaisePropertyChanged("SpeedLimit");
                _settings.Set("download.speedLimitKbps", value);
            }
        }

        public int SpeedLimit
        {
            get { return SpeedLimitKbps; }
            set { SpeedLimitKbps = value; }
        }

        public string GameSourceLabel { get { return L.SettingsUi.GameSource; } }
        public string ModSourceLabel { get { return L.SettingsUi.ModSource; } }
        public string SpeedLimitLabel { get { return L.SettingsUi.SpeedLimit; } }

        private void InitializeDownloadSettings()
        {
            _downloadSourceOptions = new List<SettingOption>
            {
                new SettingOption("mirrorFirst", () => L.SettingsUi.SourceMirrorFirst),
                new SettingOption("officialFirst", () => L.SettingsUi.SourceOfficialFirst),
                new SettingOption("officialOnly", () => L.SettingsUi.SourceOfficialOnly),
            };
            _gameSource = _settings.GetString("download.gameSource", "mirrorFirst");
            _modSource = _settings.GetString("download.modSource", "mirrorFirst");
            _speedLimitKbps = _settings.GetInt("download.speedLimitKbps", 0);
        }

        private void RefreshDownloadLabels()
        {
            RaisePropertyChanged("GameSourceLabel");
            RaisePropertyChanged("ModSourceLabel");
            RaisePropertyChanged("SpeedLimitLabel");
            RefreshOptionLabels(_downloadSourceOptions);
        }
    }
}
