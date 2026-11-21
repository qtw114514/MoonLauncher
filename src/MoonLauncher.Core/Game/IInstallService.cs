using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Core.Game
{
    public sealed class InstallProgressInfo
    {
        public string Stage { get; set; }

        public double Ratio { get; set; }
    }

    public interface IInstallService
    {
        Task InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken);

        Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken);

        Task DeleteVersionAsync(string versionId);
    }
}
