namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class InstalledWidget
    {
        public InstalledWidget(string pluginId, string widgetId, string version, string title, string description, string icon, bool isEnabled)
        {
            PluginId = pluginId;
            WidgetId = widgetId;
            Version = version;
            Title = title;
            Description = description;
            Icon = icon;
            IsEnabled = isEnabled;
        }

        public string PluginId { get; private set; }

        public string WidgetId { get; private set; }

        public string Version { get; private set; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public string Icon { get; private set; }

        public bool IsEnabled { get; private set; }
    }
}
