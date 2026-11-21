using MoonLauncher.Abstractions.Plugins;

namespace MoonLauncher.PluginHost;

internal sealed class HostPluginContext : IPluginContext
{
    public HostPluginContext(string pluginId, string pluginDirectory)
    {
        PluginId = pluginId;
        PluginDirectory = pluginDirectory;
    }

    public string PluginId { get; }

    public string PluginDirectory { get; }
}
