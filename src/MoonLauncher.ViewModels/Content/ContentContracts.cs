using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Worlds;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.ViewModels.Content
{
    public sealed class ContentTarget
    {
        public string Id { get; set; }

        public string McVersion { get; set; }

        public VersionLoader Loader { get; set; }

        public string DisplayName
        {
            get
            {
                string loader;
                switch (Loader)
                {
                    case VersionLoader.Fabric:
                        loader = L.Versions.LoaderFabric;
                        break;
                    case VersionLoader.Forge:
                        loader = L.Versions.LoaderForge;
                        break;
                    case VersionLoader.NeoForge:
                        loader = L.Versions.LoaderNeoForge;
                        break;
                    case VersionLoader.Quilt:
                        loader = L.Versions.LoaderQuilt;
                        break;
                    case VersionLoader.OptiFine:
                        loader = L.Versions.LoaderOptiFine;
                        break;
                    case VersionLoader.LiteLoader:
                        loader = L.Versions.LoaderLiteLoader;
                        break;
                    default:
                        loader = L.Versions.LoaderVanilla;
                        break;
                }

                return string.IsNullOrEmpty(Id) ? loader : Id + " · " + loader;
            }
        }
    }

    public sealed class ContentWorld
    {
        public string Name { get; set; }

        public string DirectoryPath { get; set; }
    }

    public sealed class ContentInstallRequest
    {
        public ProjectFileEntry File { get; set; }

        public ContentProjectType Type { get; set; }

        public string VersionId { get; set; }

        public VersionLoader Loader { get; set; }

        public string WorldDirectory { get; set; }

        // 整合包专用：目标实例不存在时按清单自动安装 mc+loader 建新实例
        public bool CreateInstanceIfMissing { get; set; }

        public string InstanceName { get; set; }

        public byte[] IconPng { get; set; }
    }

    public interface IContentQueryTranslator
    {
        string Translate(string query);
    }

    public interface IContentTargetService
    {
        List<ContentTarget> ListTargets();

        List<ContentWorld> ListWorlds(string versionId);

        string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory);

        string GetWorldLevelName(string worldDirectoryPath);
    }

    public interface IContentInstaller
    {
        // progress 报 0-1 的比例；checkpoint 是任务层暂停门，下载循环在每个缓冲前调用，null 表示不暂停
        Task<string> InstallAsync(ContentInstallRequest request, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<ContentDownloadProgress> detailedProgress = null);
    }

    public interface IContentLocalService
    {
        List<LocalModItem> Scan(string directory);

        string SetEnabled(LocalModItem item, bool enabled);

        void Delete(LocalModItem item);
    }

    public interface IModpackService
    {
        Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken);

        Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null);

        Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken);
    }

    public interface IMcmodIntroService
    {
        Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken);
    }

    public sealed class ZhContentQueryTranslator : IContentQueryTranslator
    {
        public string Translate(string query)
        {
            return ZhSearch.Translate(query);
        }
    }

    public sealed class CoreContentTargetService : IContentTargetService
    {
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;

        public CoreContentTargetService(GameRepo repo, CoreSettings settings)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            _repo = repo;
            _settings = settings;
        }

        public List<ContentTarget> ListTargets()
        {
            List<InstalledVersion> installed = _repo.ListInstalled();
            var targets = new List<ContentTarget>(installed.Count);
            for (int i = 0; i < installed.Count; i++)
            {
                InstalledVersion version = installed[i];
                targets.Add(new ContentTarget
                {
                    Id = version.Id,
                    McVersion = string.IsNullOrEmpty(version.McVersion) ? version.Id : version.McVersion,
                    Loader = version.Loader,
                });
            }

            return targets;
        }

        public List<ContentWorld> ListWorlds(string versionId)
        {
            // 版本隔离开启时游戏读写 versions/<id>/saves，存档列表要与启动目录一致
            string gameDir = ContentDirResolver.GetGameDir(_repo, _settings, versionId);
            List<string> names = Datapacks.ListWorlds(gameDir);
            var worlds = new List<ContentWorld>(names.Count);
            for (int i = 0; i < names.Count; i++)
            {
                worlds.Add(new ContentWorld
                {
                    Name = names[i],
                    DirectoryPath = Path.Combine(gameDir, "saves", names[i]),
                });
            }

            return worlds;
        }

        public string GetLocalDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDirectory)
        {
            VersionLoader effectiveLoader = string.IsNullOrEmpty(versionId)
                ? loader
                : ContentDirResolver.DetectLoader(_repo, versionId, loader);
            switch (type)
            {
                case ContentProjectType.Mod:
                    return ContentDirResolver.GetModsDir(_repo, _settings, versionId, effectiveLoader);
                case ContentProjectType.ResourcePack:
                    return ContentDirResolver.GetResourcePacksDir(_repo, _settings, versionId, effectiveLoader);
                case ContentProjectType.Shader:
                    return ContentDirResolver.GetShaderPacksDir(_repo, _settings, versionId, effectiveLoader);
                case ContentProjectType.DataPack:
                    return string.IsNullOrEmpty(worldDirectory) ? null : Path.Combine(worldDirectory, "datapacks");
                case ContentProjectType.World:
                    return ContentDirResolver.GetSavesDir(_repo, _settings, versionId);
                default:
                    return null;
            }
        }

        public string GetWorldLevelName(string worldDirectoryPath)
        {
            if (string.IsNullOrEmpty(worldDirectoryPath))
            {
                return null;
            }

            string trimmed = worldDirectoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string parent = Path.GetDirectoryName(trimmed);
            if (parent == null)
            {
                return Path.GetFileName(trimmed);
            }

            List<WorldEntry> worlds = new WorldService().Scan(parent);
            for (int i = 0; i < worlds.Count; i++)
            {
                if (string.Equals(worlds[i].DirectoryPath, trimmed, MoonLauncher.Core.Platform.PlatformInfo.PathComparison))
                {
                    return worlds[i].HasLevelDat && !string.IsNullOrEmpty(worlds[i].LevelName)
                        ? worlds[i].LevelName
                        : worlds[i].DirectoryName;
                }
            }

            return Path.GetFileName(trimmed);
        }
    }

    public sealed class CoreContentInstaller : IContentInstaller
    {
        private readonly ContentDownloadService _service;

        public CoreContentInstaller(ContentDownloadService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException("service");
            }

            _service = service;
        }

        public Task<string> InstallAsync(ContentInstallRequest request, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<ContentDownloadProgress> detailedProgress = null)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }

            return _service.InstallAsync(
                request.File,
                request.Type,
                request.VersionId,
                request.Loader,
                request.WorldDirectory,
                progress,
                cancellationToken,
                checkpoint,
                request.CreateInstanceIfMissing,
                detailedProgress,
                request.IconPng,
                request.InstanceName);
        }
    }

    public sealed class CoreContentLocalService : IContentLocalService
    {
        public List<LocalModItem> Scan(string directory)
        {
            return LocalContent.Scan(directory);
        }

        public string SetEnabled(LocalModItem item, bool enabled)
        {
            return LocalContent.SetEnabled(item, enabled);
        }

        public void Delete(LocalModItem item)
        {
            LocalContent.Delete(item);
        }
    }

    public sealed class CoreModpackService : IModpackService
    {
        private readonly ModpackImporter _importer;
        private readonly ModpackExporter _exporter;
        private readonly ContentDownloadService _downloader;

        public CoreModpackService(ModpackImporter importer, ModpackExporter exporter, ContentDownloadService downloader = null)
        {
            if (importer == null)
            {
                throw new ArgumentNullException("importer");
            }

            if (exporter == null)
            {
                throw new ArgumentNullException("exporter");
            }

            _importer = importer;
            _exporter = exporter;
            _downloader = downloader;
        }

        public Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken)
        {
            return _importer.ImportAsync(packPath, targetVersionId, progress, cancellationToken);
        }

        public Task<ImportedPack> ImportAsNewInstanceAsync(string packPath, string preferredName, IProgress<double> progress, CancellationToken cancellationToken, Action checkpoint = null)
        {
            if (_downloader == null)
            {
                throw new InvalidOperationException(L.Content.Pack.McUnknown);
            }

            return _downloader.ImportLocalModpackAsync(packPath, preferredName, progress, cancellationToken, checkpoint);
        }

        public Task<MrpackExportResult> ExportAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken)
        {
            return _exporter.ExportMrpackAsync(versionId, info, outputPath, progress, cancellationToken);
        }
    }

    public sealed class CoreMcmodIntroService : IMcmodIntroService
    {
        private readonly McmodIntro _service;

        public CoreMcmodIntroService(McmodIntro service)
        {
            if (service == null)
            {
                throw new ArgumentNullException("service");
            }

            _service = service;
        }

        public Task<McmodIntroText> FetchAsync(string name, CancellationToken cancellationToken)
        {
            return _service.FetchAsync(name, cancellationToken);
        }
    }
}
