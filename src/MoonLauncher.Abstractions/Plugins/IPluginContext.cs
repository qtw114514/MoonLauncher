using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IPluginContext
    {
        string PluginId { get; }

        string PluginDirectory { get; }

        Task<string> InvokeHostAsync(string method, string argumentsJson);
    }
}
