using System.Collections.Generic;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.ViewModels.Settings
{
    public sealed partial class SettingsViewModel
    {
        private IList<SettingOption> _afterLaunchOptions;
        private string _afterLaunch;
        private bool _autoMemory;
        private string _windowTitle;

        public IList<SettingOption> AfterLaunchOptions
        {
            get { return _afterLaunchOptions; }
        }

        public string AfterLaunch
        {
            get { return _afterLaunch; }
            set
            {
                value = value ?? string.Empty;
                if (_afterLaunch == value)
                {
                    return;
                }

                _afterLaunch = value;
                RaisePropertyChanged("AfterLaunch");
                _settings.Set("launch.afterLaunch", value);
            }
        }

        public bool AutoMemory
        {
            get { return _autoMemory; }
            set
            {
                if (_autoMemory == value)
                {
                    return;
                }

                _autoMemory = value;
                RaisePropertyChanged("AutoMemory");
                RaisePropertyChanged("MemoryAuto");
                RaisePropertyChanged("IsMemoryManual");
                _settings.Set("launch.memoryAuto", value);
            }
        }

        public bool MemoryAuto
        {
            get { return AutoMemory; }
            set { AutoMemory = value; }
        }

        public bool IsMemoryManual
        {
            get { return !AutoMemory; }
        }

        public string WindowTitle
        {
            get { return _windowTitle; }
            set
            {
                value = value ?? string.Empty;
                if (_windowTitle == value)
                {
                    return;
                }

                _windowTitle = value;
                RaisePropertyChanged("WindowTitle");
                _settings.Set("launch.windowTitle", value);
            }
        }

        public string AfterLaunchLabel { get { return L.SettingsUi.AfterLaunch; } }
        public string AutoMemoryLabel { get { return L.SettingsUi.AutoMemory; } }
        public string WindowTitleLabel { get { return L.SettingsUi.WindowTitle; } }

        private void InitializeLaunchSettings()
        {
            _afterLaunchOptions = new List<SettingOption>
            {
                new SettingOption("minimize", () => L.SettingsUi.AfterLaunchMinimize),
                new SettingOption("hide", () => L.SettingsUi.AfterLaunchHide),
                new SettingOption("none", () => L.SettingsUi.AfterLaunchNone),
                new SettingOption("close", () => L.SettingsUi.AfterLaunchClose),
            };
            _afterLaunch = _settings.GetString("launch.afterLaunch", "minimize");
            _autoMemory = _settings.GetBool("launch.memoryAuto", true);
            _windowTitle = _settings.GetString("launch.windowTitle", string.Empty);
        }

        private void RefreshLaunchLabels()
        {
            RaisePropertyChanged("AfterLaunchLabel");
            RaisePropertyChanged("AutoMemoryLabel");
            RaisePropertyChanged("WindowTitleLabel");
            RefreshOptionLabels(_afterLaunchOptions);
        }
    }
}
