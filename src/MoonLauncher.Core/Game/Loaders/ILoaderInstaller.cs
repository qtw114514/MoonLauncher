using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Game.Loaders
{
    internal interface ILoaderInstaller
    {
        Task<List<string>> ListVersionsAsync(LoaderInstallContext context);

        Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(LoaderInstallContext context);

        // context.LoaderVersion 为 null 时实现内部取最新；实现负责设置 context.NewVersionId
        Task InstallAsync(LoaderInstallContext context);
    }
}
