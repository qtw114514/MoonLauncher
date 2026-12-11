using System.Collections.Generic;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IL1WidgetPlugin : IPlugin
    {
        Task<IList<L1WidgetDefinition>> GetWidgetsAsync();

        Task<string> InvokeWidgetAsync(string widgetId, string method, string argumentsJson);
    }
}
