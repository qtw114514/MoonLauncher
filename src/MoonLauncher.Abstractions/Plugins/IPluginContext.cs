namespace MoonLauncher.Abstractions.Plugins
{
    public interface IPluginContext
    {
        string PluginId { get; }

        string PluginDirectory { get; }
    }
}
