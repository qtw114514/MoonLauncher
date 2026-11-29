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
    // 装完 Fabric loader 后顺带装 Fabric API：Modrinth 官方 project id 固定为 fabric-api
    internal sealed class FabricApiInstaller
    {
        private const string ProjectId = "fabric-api";

        private readonly ModrinthProvider _modrinth;
        private readonly Downloader _downloader;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly GameRepo _repo;

        public FabricApiInstaller(IHttpClient http, Downloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings)
        {
            _modrinth = new ModrinthProvider(http, () => settings != null && settings.GetBool("mirrors.mcim", true));
            _downloader = downloader;
            _settings = settings;
            _repo = new GameRepo(gameDir);
        }

        public async Task InstallAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
        {
            // Modrinth 按发布从新到旧排序，首个即最新
            List<ProjectFileEntry> files = await _modrinth
                .ListFilesAsync(ProjectId, mcVersion, VersionLoader.Fabric, cancellationToken)
                .ConfigureAwait(false);
            if (files.Count == 0)
            {
                throw new InvalidOperationException(string.Format(L.Loaders.FabricApiNoMatch, mcVersion));
            }

            ProjectFileEntry file = files[0];
            if (string.IsNullOrEmpty(file.FileName) || Path.GetFileName(file.FileName) != file.FileName)
            {
                throw new InvalidDataException(L.Loaders.FabricApiNoMatch);
            }

            string isolation = _settings == null
                ? ContentDirs.DefaultIsolation
                : _settings.GetString("launch.isolation", ContentDirs.DefaultIsolation);
            string modsDir = ContentDirs.GetModsDir(_repo, versionId, VersionLoader.Fabric, isolation);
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
