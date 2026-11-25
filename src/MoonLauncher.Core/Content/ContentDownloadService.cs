using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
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

        public ContentDownloadService(GameRepo repo, IHttpClient http, Downloader downloader, MoonLauncher.Core.Settings.Settings settings)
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
        }

        public async Task<string> InstallAsync(
            ProjectFileEntry file,
            ContentProjectType type,
            string versionId,
            VersionLoader loader,
            string worldDir,
            IProgress<long> progress,
            CancellationToken cancellationToken)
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
                return await InstallModpackAsync(file, fileName, versionId, progress, cancellationToken).ConfigureAwait(false);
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
                await DownloadToAsync(file, temp, progress, cancellationToken).ConfigureAwait(false);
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
            IProgress<long> progress,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            string tempDir = Path.Combine(_repo.GameDir, ".ml-download-" + Guid.NewGuid().ToString("N"));
            string temp = Path.Combine(tempDir, fileName);
            try
            {
                Directory.CreateDirectory(tempDir);
                await DownloadToAsync(file, temp, progress, cancellationToken).ConfigureAwait(false);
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
                ImportedPack imported = await importer.ImportAsync(temp, versionId, null, cancellationToken).ConfigureAwait(false);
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

        private string GetCurseForgeKey()
        {
            return _settings == null ? string.Empty : _settings.GetString("content.curseforgeApiKey", string.Empty);
        }

        private bool GetMcimMirrorEnabled()
        {
            return _settings != null && _settings.GetBool("mirrors.mcim", true);
        }

        // 进度从 Downloader 的 700ms 计时事件转发累计字节；小文件可能一次都不报
        private async Task DownloadToAsync(ProjectFileEntry file, string temp, IProgress<long> progress, CancellationToken cancellationToken)
        {
            var item = new DownloadItem
            {
                LocalPath = temp,
                Sha1 = file.Sha1,
                Size = file.Size,
            };
            item.Urls.Add(file.Url);

            Action<DownloadProgress> forward = progress == null
                ? (Action<DownloadProgress>)null
                : p => progress.Report(p.ReceivedBytes);
            if (forward != null)
            {
                _downloader.ProgressChanged += forward;
            }

            try
            {
                await _downloader.DownloadFileAsync(item, _options, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (forward != null)
                {
                    _downloader.ProgressChanged -= forward;
                }
            }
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
