using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Plugins
{
    public interface IWidgetManager
    {
        event EventHandler Changed;

        Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken);

        Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken);

        Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken);

        Task UninstallAsync(string pluginId, CancellationToken cancellationToken);
    }
}
