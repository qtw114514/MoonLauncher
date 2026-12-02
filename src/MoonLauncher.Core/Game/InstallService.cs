using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Game
{
    public sealed class InstallService : IInstallService
    {
        private readonly GameInstaller _gameInstaller;
        private readonly LoaderInstaller _loaderInstaller;
        private readonly FabricApiInstaller _fabricApiInstaller;
        private readonly GameRepo _repo;
        private readonly Func<string, bool> _recycle;

        public InstallService(
            IHttpClient http,
            RacingDownloader racingDownloader,
            Downloader downloader,
            string gameDir,
            MoonLauncher.Core.Settings.Settings settings,
            Func<string, bool> recycle)
        {
            _gameInstaller = new GameInstaller(http, racingDownloader, downloader, gameDir, settings);
            _loaderInstaller = new LoaderInstaller(http, racingDownloader, downloader, gameDir, settings);
            _fabricApiInstaller = new FabricApiInstaller(http, downloader, gameDir, settings);
            _repo = new GameRepo(gameDir);
            _recycle = recycle;
        }

        public async Task<string> InstallAsync(
            VersionLoader loader,
            string mcVersion,
            string loaderVersion,
            IProgress<InstallProgressInfo> progress,
            CancellationToken cancellationToken,
            Action checkpoint = null)
        {
            IProgress<InstallProgress> coreProgress = ToCoreProgress(progress);
            if (loader == VersionLoader.Vanilla)
            {
                await _gameInstaller.InstallAsync(mcVersion, coreProgress, cancellationToken, checkpoint).ConfigureAwait(false);
                return mcVersion;
            }

            return await _loaderInstaller.InstallAsync(loader, mcVersion, loaderVersion, coreProgress, cancellationToken, checkpoint).ConfigureAwait(false);
        }

        public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            return _loaderInstaller.ListVersionsAsync(loader, mcVersion, cancellationToken);
        }

        public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
        {
            return _fabricApiInstaller.InstallAsync(mcVersion, versionId, cancellationToken);
        }

        public Task DeleteVersionAsync(string versionId)
        {
            if (string.IsNullOrWhiteSpace(versionId) || Path.GetFileName(versionId) != versionId)
            {
                throw new ArgumentException("Invalid version id", "versionId");
            }

            string root = Path.GetFullPath(_repo.VersionsDir);
            string directory = Path.GetFullPath(_repo.VersionDir(versionId));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!directory.StartsWith(prefix, Platform.PlatformInfo.PathComparison) || !Directory.Exists(directory))
            {
                return Task.CompletedTask;
            }

            if (_recycle != null && _recycle(directory))
            {
                return Task.CompletedTask;
            }

            Directory.Delete(directory, true);
            return Task.CompletedTask;
        }

        private static IProgress<InstallProgress> ToCoreProgress(IProgress<InstallProgressInfo> progress)
        {
            if (progress == null)
            {
                return null;
            }

            return new Progress<InstallProgress>(p =>
                progress.Report(new InstallProgressInfo
                {
                    Stage = p.Stage,
                    Ratio = p.Ratio,
                    SpeedBytesPerSecond = p.SpeedBytesPerSecond,
                    ReceivedBytes = p.ReceivedBytes,
                    TotalBytes = p.TotalBytes,
                    SourceName = p.SourceName,
                }));
        }
    }
}
