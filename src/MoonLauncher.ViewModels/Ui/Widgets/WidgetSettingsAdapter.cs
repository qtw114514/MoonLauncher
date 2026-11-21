using System;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public sealed class WidgetSettingsAdapter : IWidgetSettings
    {
        private readonly CoreSettings _settings;

        public WidgetSettingsAdapter(CoreSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            _settings = settings;
            _settings.Changed += OnSettingsChanged;
        }

        public event Action<string> Changed;

        public bool GetBool(string key, bool defaultValue)
        {
            return _settings.GetBool(key, defaultValue);
        }

        public string GetString(string key, string defaultValue)
        {
            return _settings.GetString(key, defaultValue);
        }

        public void Set(string key, bool value)
        {
            _settings.Set(key, value);
        }

        public void Set(string key, string value)
        {
            _settings.Set(key, value);
        }

        private void OnSettingsChanged(string key)
        {
            var handler = Changed;
            if (handler != null)
            {
                handler(key);
            }
        }
    }
}
