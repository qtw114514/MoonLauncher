using System;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public interface IWidgetSettings
    {
        event Action<string> Changed;

        bool GetBool(string key, bool defaultValue);

        string GetString(string key, string defaultValue);

        void Set(string key, bool value);

        void Set(string key, string value);
    }
}
