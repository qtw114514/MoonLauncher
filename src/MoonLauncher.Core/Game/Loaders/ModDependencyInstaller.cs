using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class ModDependencyInstaller
    {
        public const string FabricApiProjectId = "fabric-api";
        public const string QslProjectId = "qsl";
        public const string OptiFabricProjectId = "optifabric";

        private readonly ModrinthProvider _modrinth;
        private readonly Downloader _downloader;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly GameRepo _repo;

        public ModDependencyInstaller(IHttpClient http, Downloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings)
        {
            _modrinth = new ModrinthProvider(http, settings);
            _downloader = downloader;
            _settings = settings;
            _repo = new GameRepo(gameDir);
        }

        public async Task InstallModrinthModAsync(
            string projectId,
            string mcVersion,
            string versionId,
            VersionLoader loader,
            CancellationToken cancellationToken)
        {
            List<ProjectFileEntry> files = await _modrinth
                .ListFilesAsync(projectId, mcVersion, loader, cancellationToken)
                .ConfigureAwait(false);
            if (files.Count == 0 && loader == VersionLoader.Quilt)
            {
                files = await _modrinth
                    .ListFilesAsync(projectId, mcVersion, VersionLoader.Fabric, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (files.Count == 0)
            {
                throw new InvalidOperationException(string.Format(L.Loaders.ModDependencyNoMatch, mcVersion));
            }

            ProjectFileEntry file = files[0];
            await DownloadToModsAsync(file, mcVersion, versionId, loader, cancellationToken).ConfigureAwait(false);
        }

        public async Task InstallOptiFineModAsync(
            IHttpClient http,
            RacingDownloader racingDownloader,
            string mcVersion,
            string optiFineVersion,
            string versionId,
            VersionLoader loader,
            IProgress<InstallProgress> progress,
            CancellationToken cancellationToken)
        {
            var context = new LoaderInstallContext(http, racingDownloader, _downloader, _settings, _repo, mcVersion, optiFineVersion, progress, cancellationToken);
            string tempDir = Path.Combine(Path.GetTempPath(), "moonlauncher-optifine-mod-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string jarPath = await new OptiFineInstaller().ResolveInstallerJarAsync(context, tempDir).ConfigureAwait(false);
                string modsDir = ContentDirResolver.GetModsDir(_repo, _settings, versionId, loader);
                Directory.CreateDirectory(modsDir);
                string target = Path.Combine(modsDir, Path.GetFileName(jarPath));
                if (!File.Exists(target))
                {
                    File.Copy(jarPath, target);
                }
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        public void RemoveOptiFineMod(string versionId, VersionLoader loader)
        {
            string modsDir = ContentDirResolver.GetModsDir(_repo, _settings, versionId, loader);
            if (!Directory.Exists(modsDir))
            {
                return;
            }

            string[] files = Directory.GetFiles(modsDir, "*.jar");
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (name.StartsWith("OptiFine_", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("optifabric", StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(files[i]); } catch { }
                }
            }
        }

        private async Task DownloadToModsAsync(
            ProjectFileEntry file,
            string mcVersion,
            string versionId,
            VersionLoader loader,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(file.FileName) || Path.GetFileName(file.FileName) != file.FileName)
            {
                throw new InvalidDataException(L.Loaders.ModDependencyNoMatch);
            }

            string modsDir = ContentDirResolver.GetModsDir(_repo, _settings, versionId, loader);
            Directory.CreateDirectory(modsDir);
            RemoteFile remote = RemoteFile.Create(
                Path.Combine(modsDir, file.FileName),
                file.Sha1,
                file.Size,
                new List<string> { file.Url });
            DownloadItem item = GameDownloadOptions.ToItem(remote);
            if (item.IsValid(false))
            {
                return;
            }

            await _downloader
                .DownloadFileAsync(item, GameDownloadOptions.Create(_settings, "download.modSource"), cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
