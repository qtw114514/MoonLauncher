using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IPlugin
    {
        Task InitializeAsync(IPluginContext context);

        Task<string> InvokeAsync(string method, string argumentsJson);

        Task ShutdownAsync();
    }
}
