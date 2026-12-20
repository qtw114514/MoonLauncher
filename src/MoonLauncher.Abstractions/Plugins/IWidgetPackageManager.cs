using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IWidgetPackageManager
    {
        Task<WidgetInstallResult> InstallAsync(string sourcePath, IEnumerable<string> grantedDomains, CancellationToken cancellationToken);

        Task<string> InvokeL1Async(string pluginId, string widgetId, string method, string argumentsJson, CancellationToken cancellationToken);
    }
}
