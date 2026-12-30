using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class InstalledWidget
    {
        public InstalledWidget(
            string pluginId,
            string widgetId,
            string version,
            string title,
            string description,
            string icon,
            bool isEnabled,
            string kind = "l0",
            IList<string> permissions = null,
            WidgetContributionDefinition contribution = null,
            string author = "",
            string minHostVersion = "",
            bool hasExecutableEntry = false)
        {
            HasExecutableEntry = hasExecutableEntry;
            PluginId = pluginId;
            WidgetId = widgetId;
            Version = version;
            Title = title;
            Description = description;
            Icon = icon;
            IsEnabled = isEnabled;
            Kind = kind;
            Permissions = new List<string>(permissions ?? new string[0]).AsReadOnly();
            Contribution = contribution;
            Author = author ?? string.Empty;
            MinHostVersion = minHostVersion ?? string.Empty;
        }

        public WidgetContributionDefinition Contribution { get; private set; }

        public bool HasExecutableEntry { get; private set; }

        public string PluginId { get; private set; }

        public string WidgetId { get; private set; }

        public string Version { get; private set; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public string Icon { get; private set; }

        public bool IsEnabled { get; private set; }

        public string Kind { get; private set; }

        public IList<string> Permissions { get; private set; }

        public IList<string> Hosts
        {
            get { return Permissions; }
        }

        public string Author { get; private set; }

        public string MinHostVersion { get; private set; }
    }
}
