using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    public sealed class LoaderInstaller
    {
        private readonly IHttpClient _http;
        private readonly RacingDownloader _racingDownloader;
        private readonly Downloader _downloader;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly string _gameDir;
        private readonly IProcessorRunner _processorRunner;

        public LoaderInstaller(IHttpClient http, RacingDownloader racingDownloader, Downloader downloader, string gameDir)
            : this(http, racingDownloader, downloader, gameDir, null)
        {
        }

        public LoaderInstaller(IHttpClient http, RacingDownloader racingDownloader, Downloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings)
            : this(http, racingDownloader, downloader, gameDir, settings, null)
        {
        }

        internal LoaderInstaller(IHttpClient http, RacingDownloader racingDownloader, Downloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings, IProcessorRunner processorRunner)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (racingDownloader == null)
            {
                throw new ArgumentNullException("racingDownloader");
            }

            if (downloader == null)
            {
                throw new ArgumentNullException("downloader");
            }

            if (string.IsNullOrEmpty(gameDir))
            {
                throw new ArgumentNullException("gameDir");
            }

            _http = http;
            _racingDownloader = racingDownloader;
            _downloader = downloader;
            _settings = settings;
            _gameDir = System.IO.Path.GetFullPath(gameDir);
            _processorRunner = processorRunner;
        }

        public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint = null)
        {
            return InstallAsync(loader, mcVersion, loaderVersion, null, progress, cancellationToken, checkpoint);
        }

        public async Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false)
        {
            if (string.IsNullOrEmpty(mcVersion))
            {
                throw new ArgumentNullException("mcVersion");
            }

            if (withOptiFine && loader == VersionLoader.Forge)
            {
                return await InstallForgeWithOptiFineAsync(mcVersion, loaderVersion, customVersionId, progress, cancellationToken, checkpoint, allowExisting).ConfigureAwait(false);
            }

            var repo = new GameRepo(_gameDir);
            var vanillaInstaller = new GameInstaller(_http, _racingDownloader, _downloader, _gameDir, _settings);
            if (!repo.IsInstalled(mcVersion))
            {
                await vanillaInstaller.InstallAsync(mcVersion, progress, cancellationToken, checkpoint).ConfigureAwait(false);
            }
            else
            {
                VersionInfo vanilla = VersionInfo.Load(repo.VersionsDir, mcVersion);
                await vanillaInstaller.EnsureVersionFilesAsync(vanilla, progress, cancellationToken, verifyExistingContent: true).ConfigureAwait(false);
            }

            ILoaderInstaller installer = CreateInstaller(loader);
            var context = new LoaderInstallContext(
                _http,
                _racingDownloader,
                _downloader,
                _settings,
                repo,
                mcVersion,
                loaderVersion,
                progress,
                cancellationToken);
            context.AllowExisting = allowExisting;
            if (!string.IsNullOrWhiteSpace(customVersionId))
            {
                context.CustomVersionId = customVersionId.Trim();
            }
            if (checkpoint != null)
            {
                context.Options.Checkpoint = checkpoint;
            }
            if (_processorRunner != null)
            {
                context.ProcessorRunner = _processorRunner;
            }

            await installer.InstallAsync(context).ConfigureAwait(false);
            return context.NewVersionId;
        }

        private async Task<string> InstallForgeWithOptiFineAsync(
            string mcVersion,
            string forgeVersion,
            string customVersionId,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken,
            Action checkpoint,
            bool allowExisting)
        {
            string targetId = string.IsNullOrWhiteSpace(customVersionId) ? null : customVersionId.Trim();
            var repo = new GameRepo(_gameDir);
            if (!allowExisting && targetId != null && System.IO.Directory.Exists(repo.VersionDir(targetId)))
            {
                throw new InvalidOperationException(string.Format(L.Game.VersionAlreadyExists, targetId));
            }

            var vanillaInstaller = new GameInstaller(_http, _racingDownloader, _downloader, _gameDir, _settings);
            if (!repo.IsInstalled(mcVersion))
            {
                await vanillaInstaller.InstallAsync(mcVersion, progress, cancellationToken, checkpoint).ConfigureAwait(false);
            }
            else
            {
                VersionInfo vanilla = VersionInfo.Load(repo.VersionsDir, mcVersion);
                await vanillaInstaller.EnsureVersionFilesAsync(vanilla, progress, cancellationToken, verifyExistingContent: true).ConfigureAwait(false);
            }

            LoaderInstallContext forgeContext = CreateContext(mcVersion, forgeVersion, null, progress, cancellationToken, checkpoint, true);
            await CreateInstaller(VersionLoader.Forge).InstallAsync(forgeContext).ConfigureAwait(false);
            repo.SetInternalDependency(forgeContext.NewVersionId, true);

            LoaderInstallContext optiFineContext = CreateContext(mcVersion, null, targetId, progress, cancellationToken, checkpoint, allowExisting);
            optiFineContext.BaseVersionId = forgeContext.NewVersionId;
            await CreateInstaller(VersionLoader.OptiFine).InstallAsync(optiFineContext).ConfigureAwait(false);
            return optiFineContext.NewVersionId;
        }

        private LoaderInstallContext CreateContext(
            string mcVersion,
            string loaderVersion,
            string customVersionId,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken,
            Action checkpoint,
            bool allowExisting)
        {
            var context = new LoaderInstallContext(
                _http,
                _racingDownloader,
                _downloader,
                _settings,
                new GameRepo(_gameDir),
                mcVersion,
                loaderVersion,
                progress,
                cancellationToken)
            {
                AllowExisting = allowExisting,
                CustomVersionId = customVersionId,
            };
            if (checkpoint != null)
            {
                context.Options.Checkpoint = checkpoint;
            }
            if (_processorRunner != null)
            {
                context.ProcessorRunner = _processorRunner;
            }

            return context;
        }

        public Task<List<string>> ListVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(mcVersion))
            {
                throw new ArgumentNullException("mcVersion");
            }

            ILoaderInstaller installer = CreateInstaller(loader);
            var context = new LoaderInstallContext(
                _http,
                _racingDownloader,
                _downloader,
                _settings,
                new GameRepo(_gameDir),
                mcVersion,
                null,
                null,
                cancellationToken);
            return installer.ListVersionsAsync(context);
        }

        private static ILoaderInstaller CreateInstaller(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return new ForgeInstaller();
                case VersionLoader.NeoForge:
                    return new NeoForgeInstaller();
                case VersionLoader.Fabric:
                    return new FabricInstaller();
                case VersionLoader.Quilt:
                    return new QuiltInstaller();
                case VersionLoader.OptiFine:
                    return new OptiFineInstaller();
                default:
                    throw new NotSupportedException(L.Loaders.NotSupported + " (" + loader + ")");
            }
        }
    }
}
