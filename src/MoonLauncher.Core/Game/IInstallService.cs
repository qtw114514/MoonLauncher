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

        public double SpeedBytesPerSecond { get; set; }

        public long ReceivedBytes { get; set; } = -1;

        public long TotalBytes { get; set; } = -1;

        public string SourceName { get; set; }
    }

    public interface IInstallService
    {
        Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null);

        Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false);

        Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, Loaders.LoaderInstallOptions options = null);

        Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken);

        Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken);

        Task<List<Loaders.LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken);

        Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken);

        Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken);

        void RemoveOptiFineMod(string versionId, VersionLoader loader);

        Task DeleteVersionAsync(string versionId);
    }
}
