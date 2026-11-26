using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Content
{
    public sealed class ContentDownloadService
    {
        private readonly GameRepo _repo;
        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly DownloadOptions _options;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly IInstallService _installService;

        public ContentDownloadService(GameRepo repo, IHttpClient http, Downloader downloader, MoonLauncher.Core.Settings.Settings settings, IInstallService installService = null)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (downloader == null)
            {
                throw new ArgumentNullException("downloader");
            }

            _repo = repo;
            _http = http;
            _downloader = downloader;
            _options = GameDownloadOptions.Create(settings, "download.modSource");
            _settings = settings;
            _installService = installService;
        }

        // 整合包安装进度分三段：下载包、补装游戏、导入包文件
        private const double ModpackDownloadPhaseEnd = 0.1;
        private const double ModpackGameInstallPhaseEnd = 0.7;

        public async Task<string> InstallAsync(
            ProjectFileEntry file,
            ContentProjectType type,
            string versionId,
            VersionLoader loader,
            string worldDir,
            IProgress<double> progress,
            CancellationToken cancellationToken,
            Action checkpoint = null,
            bool createInstanceIfMissing = false)
        {
            if (file == null)
            {
                throw new ArgumentNullException("file");
            }

            string fileName = ValidateFileName(file.FileName);
            if (string.IsNullOrWhiteSpace(file.Url))
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.NoDownloadUrl, fileName));
            }

            if (type == ContentProjectType.Modpack)
            {
                return await InstallModpackAsync(file, fileName, versionId, createInstanceIfMissing, progress, checkpoint, cancellationToken).ConfigureAwait(false);
            }

            string targetDir = GetTargetDirectory(type, versionId, loader, worldDir);
            string target = Path.Combine(targetDir, fileName);
            if (File.Exists(target))
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Mod.Duplicate, fileName));
            }

            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(targetDir);
            string temp = Path.Combine(targetDir, "." + fileName + "." + Guid.NewGuid().ToString("N") + ".download");
            bool committed = false;
            try
            {
                await DownloadToAsync(file, temp, progress, 0.0, 1.0, checkpoint, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!MatchesDownload(temp, file))
                {
                    throw new IOException("content checksum mismatch");
                }

                if (type == ContentProjectType.DataPack && !Datapacks.IsValidPack(temp))
                {
                    throw new InvalidOperationException(L.Content.Datapack.Invalid);
                }

                if (File.Exists(target))
                {
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Mod.Duplicate, fileName));
                }

                File.Move(temp, target);
                committed = true;
                return target;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    string.Format(CultureInfo.CurrentCulture, L.Content.DownloadFailed, fileName),
                    ex);
            }
            finally
            {
                if (!committed)
                {
                    TryDelete(temp);
                }
            }
        }

        private async Task<string> InstallModpackAsync(
            ProjectFileEntry file,
            string fileName,
            string versionId,
            bool createInstanceIfMissing,
            IProgress<double> progress,
            Action checkpoint,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(versionId) && !createInstanceIfMissing)
            {
                throw new ArgumentNullException("versionId");
            }

            string tempDir = Path.Combine(_repo.GameDir, ".ml-download-" + Guid.NewGuid().ToString("N"));
            string temp = Path.Combine(tempDir, fileName);
            try
            {
                Directory.CreateDirectory(tempDir);
                await DownloadToAsync(file, temp, progress, 0.0, ModpackDownloadPhaseEnd, checkpoint, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!MatchesDownload(temp, file))
                {
                    throw new IOException("content checksum mismatch");
                }

                var importer = new ModpackImporter(
                    _repo,
                    _downloader,
                    new CurseForgeProvider(_http, GetCurseForgeKey, GetMcimMirrorEnabled),
                    _settings);
                if (createInstanceIfMissing && _installService != null)
                {
                    return await ImportAsNewInstanceAsync(importer, temp, file, fileName, versionId, progress, checkpoint, cancellationToken).ConfigureAwait(false);
                }

                ReportPhase(progress, ModpackGameInstallPhaseEnd);
                ImportedPack imported = await importer.ImportAsync(temp, versionId, null, cancellationToken, checkpoint, ImportPhaseProgress(progress)).ConfigureAwait(false);
                ReportPhase(progress, 1.0);
                return _repo.VersionDir(imported.VersionId);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid, ex);
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    string.Format(CultureInfo.CurrentCulture, L.Content.DownloadFailed, fileName),
                    ex);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        // 整合包创建新实例：同名实例兼容就直接导入；否则装清单要求的 mc+loader，装完按包名改名
        private async Task<string> ImportAsNewInstanceAsync(
            ModpackImporter importer,
            string temp,
            ProjectFileEntry file,
            string fileName,
            string versionId,
            IProgress<double> progress,
            Action checkpoint,
            CancellationToken cancellationToken)
        {
            ModpackInfo info = ModpackImporter.ReadInfo(temp);
            string desired = SanitizeInstanceId(PreferredInstanceName(info, file, fileName, versionId));

            InstalledVersion existing = FindInstalled(desired);
            if (existing != null && importer.CanImport(existing, info))
            {
                ReportPhase(progress, ModpackGameInstallPhaseEnd);
                ImportedPack direct = await importer.ImportAsync(temp, desired, null, cancellationToken, checkpoint, ImportPhaseProgress(progress)).ConfigureAwait(false);
                ReportPhase(progress, 1.0);
                return _repo.VersionDir(direct.VersionId);
            }

            if (string.IsNullOrEmpty(info.McVersion))
            {
                throw new InvalidOperationException(L.Content.Pack.McUnknown);
            }

            string targetId = existing != null || Directory.Exists(_repo.VersionDir(desired))
                ? UniqueInstanceId(desired)
                : desired;
            string cleanupId = null;
            try
            {
                IProgress<InstallProgressInfo> installProgress = progress == null
                    ? null
                    : new ProgressSink<InstallProgressInfo>(p => progress.Report(
                        ModpackDownloadPhaseEnd + Math.Max(0, Math.Min(1, p.Ratio)) * (ModpackGameInstallPhaseEnd - ModpackDownloadPhaseEnd)));
                string createdId = await _installService.InstallAsync(
                    info.Loader, info.McVersion, info.LoaderVersion, installProgress, cancellationToken, checkpoint).ConfigureAwait(false);
                cleanupId = createdId;
                if (!string.Equals(createdId, targetId, StringComparison.Ordinal))
                {
                    RenameInstance(createdId, targetId);
                    cleanupId = targetId;
                }

                ReportPhase(progress, ModpackGameInstallPhaseEnd);
                ImportedPack imported = await importer.ImportAsync(temp, targetId, null, cancellationToken, checkpoint, ImportPhaseProgress(progress)).ConfigureAwait(false);
                ReportPhase(progress, 1.0);
                return _repo.VersionDir(imported.VersionId);
            }
            catch
            {
                // 导入失败时删掉本次新建的实例；LoaderInstaller 顺带补装的原版保留
                if (cleanupId != null)
                {
                    TryDeleteDirectory(_repo.VersionDir(cleanupId));
                }

                throw;
            }
        }

        private static void ReportPhase(IProgress<double> progress, double value)
        {
            if (progress != null)
            {
                progress.Report(value);
            }
        }

        // 导入阶段映射到 0.7–1.0；导入器按包内文件数报比例
        private IProgress<double> ImportPhaseProgress(IProgress<double> progress)
        {
            if (progress == null)
            {
                return null;
            }

            return new ProgressSink<double>(ratio => progress.Report(
                ModpackGameInstallPhaseEnd + Math.Max(0, Math.Min(1, ratio)) * (1.0 - ModpackGameInstallPhaseEnd)));
        }

        // Progress<T> 会切到线程池回调，测试与阶段顺序都要同步语义
        private sealed class ProgressSink<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public ProgressSink(Action<T> handler)
            {
                _handler = handler;
            }

            public void Report(T value)
            {
                _handler(value);
            }
        }

        private static string PreferredInstanceName(ModpackInfo info, ProjectFileEntry file, string fileName, string versionId)
        {
            if (!string.IsNullOrWhiteSpace(info.Name))
            {
                return info.Name;
            }

            if (!string.IsNullOrWhiteSpace(versionId))
            {
                return versionId;
            }

            if (file != null && !string.IsNullOrWhiteSpace(file.DisplayName))
            {
                return file.DisplayName;
            }

            return Path.GetFileNameWithoutExtension(fileName);
        }

        // 实例 id 即 versions/ 下的目录名，非法字符换成 -；Windows 目录名不能以点或空格结尾
        private static string SanitizeInstanceId(string raw)
        {
            string name = raw ?? string.Empty;
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = new char[name.Length];
            int length = 0;
            for (int i = 0; i < name.Length; i++)
            {
                chars[length++] = Array.IndexOf(invalid, name[i]) >= 0 ? '-' : name[i];
            }

            string id = new string(chars, 0, length).Trim().TrimEnd('.', ' ');
            return id.Length == 0 ? "modpack" : id;
        }

        private InstalledVersion FindInstalled(string id)
        {
            foreach (InstalledVersion version in _repo.ListInstalled())
            {
                if (string.Equals(version.Id, id, StringComparison.Ordinal))
                {
                    return version;
                }
            }

            return null;
        }

        private string UniqueInstanceId(string baseId)
        {
            for (int i = 1; ; i++)
            {
                string candidate = baseId + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                if (!Directory.Exists(_repo.VersionDir(candidate)))
                {
                    return candidate;
                }
            }
        }

        // 安装器按 mc+loader 定 id；版本目录改名时 json/jar 文件名与 json 里的 id 字段要一起换
        private void RenameInstance(string fromId, string toId)
        {
            string toDir = _repo.VersionDir(toId);
            Directory.Move(_repo.VersionDir(fromId), toDir);

            string jsonPath = Path.Combine(toDir, toId + ".json");
            string fromJson = Path.Combine(toDir, fromId + ".json");
            if (File.Exists(fromJson))
            {
                JNode json = JNode.Parse(File.ReadAllText(fromJson));
                json["id"] = JNode.CreateString(toId);
                File.WriteAllText(jsonPath, json.Serialize());
                if (!string.Equals(fromJson, jsonPath, Platform.PlatformInfo.PathComparison))
                {
                    File.Delete(fromJson);
                }
            }

            string fromJar = Path.Combine(toDir, fromId + ".jar");
            if (File.Exists(fromJar))
            {
                File.Move(fromJar, Path.Combine(toDir, toId + ".jar"));
            }
        }

        private string GetCurseForgeKey()
        {
            return _settings == null ? string.Empty : _settings.GetString("content.curseforgeApiKey", string.Empty);
        }

        private bool GetMcimMirrorEnabled()
        {
            return _settings != null && _settings.GetBool("mirrors.mcim", true);
        }

        // 进度从 Downloader 的 700ms 计时事件转发，按文件大小换算成 from–to 区间内的比例；小文件可能一次都不报
        private async Task DownloadToAsync(ProjectFileEntry file, string temp, IProgress<double> progress, double from, double to, Action checkpoint, CancellationToken cancellationToken)
        {
            var item = new DownloadItem
            {
                LocalPath = temp,
                Sha1 = file.Sha1,
                Size = file.Size,
            };
            item.Urls.Add(file.Url);
            foreach (string alt in file.AltUrls)
            {
                if (!string.IsNullOrEmpty(alt))
                {
                    item.Urls.Add(alt);
                }
            }

            // 大小未知时算不出比例，不报
            Action<DownloadProgress> forward = progress == null || file.Size <= 0
                ? (Action<DownloadProgress>)null
                : p => progress.Report(from + (to - from) * Math.Min(1.0, p.ReceivedBytes / (double)file.Size));
            if (forward != null)
            {
                _downloader.ProgressChanged += forward;
            }

            try
            {
                await _downloader.DownloadFileAsync(item, OptionsFor(checkpoint), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (forward != null)
                {
                    _downloader.ProgressChanged -= forward;
                }
            }
        }

        // 有暂停门时按调用建一份带 Checkpoint 的选项；没有就共用构造时的默认选项
        private DownloadOptions OptionsFor(Action checkpoint)
        {
            if (checkpoint == null)
            {
                return _options;
            }

            DownloadOptions options = GameDownloadOptions.Create(_settings, "download.modSource");
            options.Checkpoint = checkpoint;
            return options;
        }

        private static bool MatchesDownload(string path, ProjectFileEntry file)
        {
            return File.Exists(path)
                && ((string.IsNullOrEmpty(file.Sha1) && file.Size < 0) || FileHash.Matches(path, file.Sha1, file.Size));
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private string GetTargetDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDir)
        {
            switch (type)
            {
                case ContentProjectType.Mod:
                    if (string.IsNullOrEmpty(versionId))
                    {
                        throw new ArgumentNullException("versionId");
                    }

                    string isolation = _settings == null ? "none" : _settings.GetString("launch.isolation", "none");
                    return ContentDirs.GetModsDir(_repo, versionId, loader, isolation);
                case ContentProjectType.ResourcePack:
                    return Path.Combine(_repo.GameDir, "resourcepacks");
                case ContentProjectType.Shader:
                    return Path.Combine(_repo.GameDir, "shaderpacks");
                case ContentProjectType.DataPack:
                    if (string.IsNullOrEmpty(worldDir))
                    {
                        throw new ArgumentNullException("worldDir");
                    }

                    string fullWorldDir = Path.GetFullPath(worldDir);
                    string savesDir = Path.GetFullPath(Path.Combine(_repo.GameDir, "saves"));
                    if (!fullWorldDir.StartsWith(savesDir + Path.DirectorySeparatorChar, Platform.PlatformInfo.PathComparison)
                        && !fullWorldDir.StartsWith(savesDir + Path.AltDirectorySeparatorChar, Platform.PlatformInfo.PathComparison))
                    {
                        throw new InvalidOperationException(L.Content.Pack.PathUnsafe);
                    }

                    return Path.Combine(fullWorldDir, "datapacks");
                default:
                    throw new ArgumentOutOfRangeException("type");
            }
        }

        internal static string ValidateFileName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)
                || fileName != fileName.Trim()
                || fileName == "."
                || fileName == ".."
                || Path.IsPathRooted(fileName)
                || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || fileName.IndexOf('/') >= 0
                || fileName.IndexOf('\\') >= 0
                || fileName.IndexOf(':') >= 0
                || !string.Equals(Path.GetFileName(fileName), fileName, Platform.PlatformInfo.PathComparison))
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, fileName));
            }

            return fileName;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
