using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetInstallResult
    {
        public WidgetInstallResult(string pluginId, string version, IList<InstalledWidget> widgets)
        {
            PluginId = pluginId;
            Version = version;
            Widgets = new List<InstalledWidget>(widgets).AsReadOnly();
        }

        public string PluginId { get; private set; }

        public string Version { get; private set; }

        public IList<InstalledWidget> Widgets { get; private set; }
    }
}
