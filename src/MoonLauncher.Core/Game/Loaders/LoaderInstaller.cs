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
            _gameDir = Path.GetFullPath(gameDir);
            _processorRunner = processorRunner;
        }

        public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint = null)
        {
            return InstallAsync(loader, mcVersion, loaderVersion, null, progress, cancellationToken, checkpoint);
        }

        public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false)
        {
            return InstallAsync(
                loader,
                mcVersion,
                loaderVersion,
                customVersionId,
                progress,
                cancellationToken,
                checkpoint,
                allowExisting,
                new LoaderInstallOptions { WithOptiFine = withOptiFine });
        }

        public async Task<string> InstallAsync(
            VersionLoader loader,
            string mcVersion,
            string loaderVersion,
            string customVersionId,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken,
            Action checkpoint,
            bool allowExisting,
            LoaderInstallOptions options)
        {
            if (string.IsNullOrEmpty(mcVersion))
            {
                throw new ArgumentNullException("mcVersion");
            }

            options = options ?? new LoaderInstallOptions();
            string targetId = string.IsNullOrWhiteSpace(customVersionId) ? null : customVersionId.Trim();
            var repo = new GameRepo(_gameDir);
            if (!allowExisting && targetId != null && Directory.Exists(repo.VersionDir(targetId)))
            {
                throw new InvalidOperationException(string.Format(L.Game.VersionAlreadyExists, targetId));
            }

            bool vanillaAlreadyInstalled = repo.IsInstalled(mcVersion);
            await EnsureVanillaAsync(mcVersion, progress, cancellationToken, checkpoint).ConfigureAwait(false);
            if (!vanillaAlreadyInstalled)
            {
                repo.SetInternalDependency(mcVersion, true);
            }
            bool modernRuntime = LoaderProfileBuilder.IsModernModRuntime(mcVersion);
            if (options.WithOptiFine && modernRuntime && loader == VersionLoader.Vanilla)
            {
                throw new InvalidOperationException(L.Loaders.OptiFineRequiresModLoader);
            }

            if (options.WithLiteLoader && modernRuntime)
            {
                throw new InvalidOperationException(L.Loaders.LiteLoaderUnsupportedMc);
            }

            if (loader == VersionLoader.Vanilla && options.WithOptiFine)
            {
                return await RunInstallerAsync(
                    VersionLoader.OptiFine,
                    mcVersion,
                    options.OptiFineVersion,
                    targetId,
                    null,
                    progress,
                    cancellationToken,
                    checkpoint,
                    allowExisting).ConfigureAwait(false);
            }

            if (loader == VersionLoader.Forge && (options.WithLiteLoader || (options.WithOptiFine && !modernRuntime)))
            {
                string forgeId = await RunInstallerAsync(
                    VersionLoader.Forge,
                    mcVersion,
                    loaderVersion,
                    null,
                    null,
                    progress,
                    cancellationToken,
                    checkpoint,
                    true).ConfigureAwait(false);
                repo.SetInternalDependency(forgeId, true);
                string baseId = forgeId;
                if (options.WithLiteLoader)
                {
                    baseId = await RunInstallerAsync(
                        VersionLoader.LiteLoader,
                        mcVersion,
                        options.LiteLoaderVersion,
                        null,
                        baseId,
                        progress,
                        cancellationToken,
                        checkpoint,
                        true).ConfigureAwait(false);
                    repo.SetInternalDependency(baseId, true);
                }

                if (options.WithOptiFine)
                {
                    return await RunInstallerAsync(
                        VersionLoader.OptiFine,
                        mcVersion,
                        options.OptiFineVersion,
                        targetId,
                        baseId,
                        progress,
                        cancellationToken,
                        checkpoint,
                        allowExisting).ConfigureAwait(false);
                }

                if (targetId == null)
                {
                    return baseId;
                }

                return await PromoteDependencyVersionAsync(baseId, targetId, allowExisting).ConfigureAwait(false);
            }

            string installedId = await RunInstallerAsync(
                loader,
                mcVersion,
                loaderVersion,
                targetId,
                null,
                progress,
                cancellationToken,
                checkpoint,
                allowExisting).ConfigureAwait(false);
            var modHelper = new ModDependencyInstaller(_http, _downloader, _gameDir, _settings);
            if (options.WithOptiFine && (loader == VersionLoader.Fabric || loader == VersionLoader.Quilt || modernRuntime))
            {
                await InstallOptiFineModAsync(mcVersion, options.OptiFineVersion, installedId, loader, progress, cancellationToken).ConfigureAwait(false);
                if (loader == VersionLoader.Fabric || loader == VersionLoader.Quilt)
                {
                    await modHelper.InstallModrinthModAsync(ModDependencyInstaller.OptiFabricProjectId, mcVersion, installedId, VersionLoader.Fabric, cancellationToken).ConfigureAwait(false);
                }
            }

            if (loader == VersionLoader.Quilt && options.WithQuiltStandardLibraries)
            {
                await modHelper.InstallModrinthModAsync(ModDependencyInstaller.QslProjectId, mcVersion, installedId, VersionLoader.Quilt, cancellationToken).ConfigureAwait(false);
            }

            return installedId;
        }

        private Task<string> PromoteDependencyVersionAsync(string baseId, string targetId, bool allowExisting)
        {
            var repo = new GameRepo(_gameDir);
            if (!allowExisting && Directory.Exists(repo.VersionDir(targetId)))
            {
                throw new InvalidOperationException(string.Format(L.Game.VersionAlreadyExists, targetId));
            }

            Json.JNode json = Json.JNode.Parse(File.ReadAllText(repo.VersionJsonPath(baseId)));
            json["id"] = Json.JNode.CreateString(targetId);
            json.Remove(GameRepo.InternalDependencyProperty);
            string jsonPath = repo.VersionJsonPath(targetId);
            Directory.CreateDirectory(repo.VersionDir(targetId));
            File.WriteAllText(jsonPath + ".mltmp", json.Serialize());
            if (File.Exists(jsonPath))
            {
                File.Replace(jsonPath + ".mltmp", jsonPath, null);
            }
            else
            {
                File.Move(jsonPath + ".mltmp", jsonPath);
            }

            File.WriteAllText(Path.Combine(repo.VersionDir(targetId), GameRepo.CompletionMarker), string.Empty);
            return Task.FromResult(targetId);
        }

        private async Task EnsureVanillaAsync(string mcVersion, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint)
        {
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
        }

        private async Task<string> RunInstallerAsync(
            VersionLoader loader,
            string mcVersion,
            string loaderVersion,
            string customVersionId,
            string baseVersionId,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken,
            Action checkpoint,
            bool allowExisting)
        {
            LoaderInstallContext context = CreateContext(mcVersion, loaderVersion, customVersionId, progress, cancellationToken, checkpoint, allowExisting);
            context.BaseVersionId = baseVersionId;
            await CreateInstaller(loader).InstallAsync(context).ConfigureAwait(false);
            return context.NewVersionId;
        }

        private async Task InstallOptiFineModAsync(
            string mcVersion,
            string optiFineVersion,
            string versionId,
            VersionLoader loader,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken)
        {
            await new ModDependencyInstaller(_http, _downloader, _gameDir, _settings)
                .InstallOptiFineModAsync(_http, _racingDownloader, mcVersion, optiFineVersion, versionId, loader, progress, cancellationToken)
                .ConfigureAwait(false);
        }

        public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
        {
            return new ModDependencyInstaller(_http, _downloader, _gameDir, _settings)
                .InstallModrinthModAsync(projectId, mcVersion, versionId, loader, cancellationToken);
        }

        public void RemoveOptiFineMod(string versionId, VersionLoader loader)
        {
            new ModDependencyInstaller(_http, _downloader, _gameDir, _settings).RemoveOptiFineMod(versionId, loader);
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

        public async Task<List<string>> ListVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(mcVersion))
            {
                throw new ArgumentNullException("mcVersion");
            }

            ILoaderInstaller installer = CreateInstaller(loader);
            return await installer.ListVersionsAsync(CreateListContext(mcVersion, cancellationToken)).ConfigureAwait(false);
        }

        public Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(mcVersion))
            {
                throw new ArgumentNullException("mcVersion");
            }

            ILoaderInstaller installer = CreateInstaller(loader);
            return installer.ListVersionDetailsAsync(CreateListContext(mcVersion, cancellationToken));
        }

        private LoaderInstallContext CreateListContext(string mcVersion, CancellationToken cancellationToken)
        {
            return new LoaderInstallContext(
                _http,
                _racingDownloader,
                _downloader,
                _settings,
                new GameRepo(_gameDir),
                mcVersion,
                null,
                null,
                cancellationToken);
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
                case VersionLoader.LiteLoader:
                    return new LiteLoaderInstaller();
                default:
                    throw new NotSupportedException(L.Loaders.NotSupported + " (" + loader + ")");
            }
        }
    }
}
