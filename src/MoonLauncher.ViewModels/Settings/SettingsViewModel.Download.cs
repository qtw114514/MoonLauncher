using System.Collections.Generic;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private IList<SettingOption> _downloadSourceOptions;
        private IList<SettingOption> _proxyModeOptions;
        private string _gameSource;
        private string _modSource;
        private int _speedLimitKbps;
        private string _proxyMode;
        private string _proxyAddress;

        public IList<SettingOption> DownloadSourceOptions
        {
            get { return _downloadSourceOptions; }
        }

        public IList<SettingOption> ProxyModeOptions
        {
            get { return _proxyModeOptions; }
        }

        public string ProxyMode
        {
            get { return _proxyMode; }
            set
            {
                value = value ?? "system";
                if (_proxyMode == value)
                {
                    return;
                }

                _proxyMode = value;
                RaisePropertyChanged("ProxyMode");
                RaisePropertyChanged("ShowProxyAddress");
                PersistProxy();
            }
        }

        public string ProxyAddress
        {
            get { return _proxyAddress; }
            set
            {
                value = value ?? string.Empty;
                if (_proxyAddress == value)
                {
                    return;
                }

                _proxyAddress = value;
                RaisePropertyChanged("ProxyAddress");
                if (_proxyMode == "custom")
                {
                    PersistProxy();
                }
            }
        }

        public bool ShowProxyAddress
        {
            get { return _proxyMode == "custom"; }
        }

        // 设置值即 network.proxy 本体：system/direct 原样存，custom 存地址；空地址先落回 system
        private void PersistProxy()
        {
            string value = _proxyMode;
            if (value == "custom")
            {
                string address = (_proxyAddress ?? string.Empty).Trim();
                value = address.Length == 0 ? "system" : address;
            }

            _settings.Set("network.proxy", value);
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
        public string ProxyLabel { get { return L.SettingsUi.Proxy; } }

        private void InitializeDownloadSettings()
        {
            _downloadSourceOptions = new List<SettingOption>
            {
                new SettingOption("mirrorFirst", () => L.SettingsUi.SourceMirrorFirst),
                new SettingOption("officialFirst", () => L.SettingsUi.SourceOfficialFirst),
                new SettingOption("officialOnly", () => L.SettingsUi.SourceOfficialOnly),
            };
            _proxyModeOptions = new List<SettingOption>
            {
                new SettingOption("system", () => L.SettingsUi.ProxySystem),
                new SettingOption("direct", () => L.SettingsUi.ProxyDirect),
                new SettingOption("custom", () => L.SettingsUi.ProxyCustom),
            };
            _gameSource = _settings.GetString("download.gameSource", "mirrorFirst");
            _modSource = _settings.GetString("download.modSource", "mirrorFirst");
            _speedLimitKbps = _settings.GetInt("download.speedLimitKbps", 0);
            string proxy = _settings.GetString("network.proxy", "system");
            if (string.Equals(proxy, "system", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(proxy, "direct", System.StringComparison.OrdinalIgnoreCase))
            {
                _proxyMode = proxy.ToLowerInvariant();
                _proxyAddress = string.Empty;
            }
            else
            {
                _proxyMode = "custom";
                _proxyAddress = proxy;
            }
        }

        private void RefreshDownloadLabels()
        {
            RaisePropertyChanged("GameSourceLabel");
            RaisePropertyChanged("ModSourceLabel");
            RaisePropertyChanged("SpeedLimitLabel");
            RaisePropertyChanged("ProxyLabel");
            RefreshOptionLabels(_downloadSourceOptions);
            RefreshOptionLabels(_proxyModeOptions);
        }
    }
}
