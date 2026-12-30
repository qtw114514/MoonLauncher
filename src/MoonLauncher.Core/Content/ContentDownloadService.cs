using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;
using MoonLauncher.Core.Worlds;

namespace MoonLauncher.Core.Content
{
    public sealed class ContentDownloadService
    {
        private readonly GameRepo _repo;
        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly DownloadOptions _options;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private static readonly object TargetGatesSync = new object();
        private static readonly Dictionary<string, SemaphoreSlim> TargetGates = new Dictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);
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
            _downloader = downloader.CreateIsolated();
            _options = GameDownloadOptions.Create(settings, "download.modSource");
            _settings = settings;
            _installService = installService;
        }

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
            bool createInstanceIfMissing = false,
            IProgress<ContentDownloadProgress> detailedProgress = null,
            byte[] iconPng = null,
            string instanceName = null)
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
                return await InstallModpackAsync(file, fileName, versionId, createInstanceIfMissing, progress, checkpoint, cancellationToken, detailedProgress, iconPng, instanceName).ConfigureAwait(false);
            }

            if (type == ContentProjectType.World)
            {
                return await InstallWorldAsync(file, fileName, versionId, progress, checkpoint, cancellationToken, detailedProgress).ConfigureAwait(false);
            }

            VersionLoader targetLoader = string.IsNullOrEmpty(versionId) ? loader : ResolveTargetLoader(versionId, loader);
            if (type == ContentProjectType.Mod && !string.IsNullOrEmpty(versionId))
            {
                string targetMcVersion = ResolveTargetMcVersion(versionId);
                if (!ContentCompatibility.IsFileCompatible(file, type, targetMcVersion, targetLoader))
                {
                    throw new InvalidOperationException(L.Content.Mod.Incompatible);
                }
            }

            string targetDir = GetTargetDirectory(type, versionId, targetLoader, worldDir);
            string target = Path.Combine(targetDir, fileName);
            SemaphoreSlim gate = TargetGate(target);
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (File.Exists(target))
                {
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Mod.Duplicate, fileName));
                }

                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(targetDir);
                string temp = Path.Combine(targetDir, "." + fileName + ".download");
                bool committed = false;
                bool preserveTemp = false;
                try
                {
                    await DownloadToAsync(file, temp, progress, 0.0, 1.0, checkpoint, cancellationToken, detailedProgress).ConfigureAwait(false);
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

                    List<KeyValuePair<string, string>> backedUpMods = null;
                    if (type == ContentProjectType.Mod)
                    {
                        backedUpMods = BackupSupersededMods(targetDir, temp, fileName);
                    }

                    try
                    {
                        File.Move(temp, target);
                        committed = true;
                    }
                    catch
                    {
                        RestoreBackedUpMods(backedUpMods);
                        throw;
                    }

                    DeleteBackedUpMods(backedUpMods);
                    return target;
                }
                catch (OperationCanceledException)
                {
                    preserveTemp = true;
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
                    if (!committed && !preserveTemp)
                    {
                        TryDelete(temp);
                        TryDelete(temp + ".mltmp");
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }

        private static SemaphoreSlim TargetGate(string target)
        {
            string key = Path.GetFullPath(target);
            lock (TargetGatesSync)
            {
                SemaphoreSlim gate;
                if (!TargetGates.TryGetValue(key, out gate))
                {
                    gate = new SemaphoreSlim(1, 1);
                    TargetGates[key] = gate;
                }

                return gate;
            }
        }

        private const double WorldDownloadPhaseEnd = 0.8;

        private async Task<string> InstallWorldAsync(
            ProjectFileEntry file,
            string fileName,
            string versionId,
            IProgress<double> progress,
            Action checkpoint,
            CancellationToken cancellationToken,
            IProgress<ContentDownloadProgress> detailedProgress)
        {
            string targetDir = GetTargetDirectory(ContentProjectType.World, versionId, VersionLoader.Vanilla, null);
            SemaphoreSlim gate = TargetGate(Path.Combine(targetDir, fileName));
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            string tempDir = Path.Combine(_repo.GameDir, ".ml-world-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                string temp = Path.Combine(tempDir, fileName);
                await DownloadToAsync(file, temp, progress, 0.0, WorldDownloadPhaseEnd, checkpoint, cancellationToken, detailedProgress).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!MatchesDownload(temp, file))
                {
                    throw new IOException("content checksum mismatch");
                }

                string extractDir = Path.Combine(tempDir, "extract");
                Directory.CreateDirectory(extractDir);
                ExtractWorldArchive(temp, extractDir, cancellationToken);
                string worldRoot = FindWorldRoot(extractDir);
                if (worldRoot == null)
                {
                    throw new InvalidOperationException(L.Content.World.InvalidArchive);
                }

                string baseName = worldRoot == extractDir
                    ? SanitizeWorldName(Path.GetFileNameWithoutExtension(fileName))
                    : SanitizeWorldName(Path.GetFileName(worldRoot));
                Directory.CreateDirectory(targetDir);
                string target = UniqueWorldPath(targetDir, baseName);
                ReportPhase(progress, detailedProgress, 0.9);
                Directory.Move(worldRoot, target);
                ReportPhase(progress, detailedProgress, 0.95);

                string levelName = null;
                bool valid = false;
                List<WorldEntry> worlds = new WorldService().Scan(targetDir);
                for (int i = 0; i < worlds.Count; i++)
                {
                    if (string.Equals(worlds[i].DirectoryPath, target, Platform.PlatformInfo.PathComparison))
                    {
                        valid = worlds[i].HasLevelDat;
                        levelName = worlds[i].LevelName;
                        break;
                    }
                }

                if (!valid)
                {
                    TryDeleteDirectory(target);
                    throw new InvalidOperationException(L.Content.World.InvalidArchive);
                }

                ReportPhase(progress, detailedProgress, 1.0);
                return target;
            }
            catch (OperationCanceledException)
            {
                throw;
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
                gate.Release();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void ExtractWorldArchive(string archivePath, string extractDir, CancellationToken cancellationToken)
        {
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(archivePath))
                {
                    if (zip.Entries.Count > MaxWorldEntries)
                    {
                        throw new InvalidOperationException(L.Content.World.InvalidArchive);
                    }

                    long totalLength = 0;
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string relative = entry.FullName.Replace('\\', '/');
                        if (relative.Length == 0 || relative.EndsWith("/", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (relative == "__MACOSX" || relative.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        totalLength += Math.Max(0, entry.Length);
                        if (totalLength > MaxWorldUncompressedBytes)
                        {
                            throw new InvalidOperationException(L.Content.World.InvalidArchive);
                        }

                        string target = LocalContentService.EnsureInsideRoot(extractDir, Path.Combine(extractDir, relative));
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        entry.ExtractToFile(target, true);
                    }
                }
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidOperationException(L.Content.World.InvalidArchive, ex);
            }
        }

        private static string FindWorldRoot(string extractDir)
        {
            var queue = new Queue<string>();
            queue.Enqueue(extractDir);
            while (queue.Count > 0)
            {
                string dir = queue.Dequeue();
                if (File.Exists(Path.Combine(dir, "level.dat")))
                {
                    return dir;
                }

                foreach (string subDir in Directory.GetDirectories(dir))
                {
                    if (LocalContentService.IsReparsePoint(subDir))
                    {
                        continue;
                    }

                    string name = Path.GetFileName(subDir);
                    if (string.Equals(name, "__MACOSX", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    queue.Enqueue(subDir);
                }
            }

            return null;
        }

        private static string SanitizeWorldName(string raw)
        {
            string name = raw ?? string.Empty;
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = new char[name.Length];
            for (int i = 0; i < name.Length; i++)
            {
                chars[i] = Array.IndexOf(invalid, name[i]) >= 0 ? '_' : name[i];
            }

            string cleaned = new string(chars).Trim().TrimEnd('.', ' ');
            return cleaned.Length == 0 ? "world" : cleaned;
        }

        private static string UniqueWorldPath(string savesDir, string baseName)
        {
            string candidate = Path.Combine(savesDir, baseName);
            if (!Directory.Exists(candidate) && !File.Exists(candidate))
            {
                return candidate;
            }

            for (int i = 1; i < 1000; i++)
            {
                candidate = Path.Combine(savesDir, baseName + "-" + i.ToString(CultureInfo.InvariantCulture));
                if (!Directory.Exists(candidate) && !File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new IOException(string.Format(CultureInfo.CurrentCulture, L.Content.Mod.Duplicate, baseName));
        }

        private const int MaxWorldEntries = 20000;
        private const long MaxWorldUncompressedBytes = 20L * 1024 * 1024 * 1024;

        private async Task<string> InstallModpackAsync(
            ProjectFileEntry file,
            string fileName,
            string versionId,
            bool createInstanceIfMissing,
            IProgress<double> progress,
            Action checkpoint,
            CancellationToken cancellationToken,
            IProgress<ContentDownloadProgress> detailedProgress,
            byte[] iconPng,
            string instanceName = null)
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
                await DownloadToAsync(file, temp, progress, 0.0, ModpackDownloadPhaseEnd, checkpoint, cancellationToken, detailedProgress).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!MatchesDownload(temp, file))
                {
                    throw new IOException("content checksum mismatch");
                }

                var importer = new ModpackImporter(
                    _repo,
                    _downloader,
                    new CurseForgeProvider(_http, GetCurseForgeKey, _settings),
                    _settings);
                if (createInstanceIfMissing && _installService != null)
                {
                    return await ImportAsNewInstanceAsync(importer, temp, file, fileName, versionId, progress, checkpoint, cancellationToken, detailedProgress, iconPng, instanceName).ConfigureAwait(false);
                }

                ReportPhase(progress, detailedProgress, ModpackGameInstallPhaseEnd);
                ImportedPack imported = await importer.ImportAsync(temp, versionId, null, cancellationToken, checkpoint, ImportPhaseProgress(progress, detailedProgress)).ConfigureAwait(false);
                TryWriteRequestIcon(iconPng, imported.VersionId);
                ReportPhase(progress, detailedProgress, 1.0);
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

        private async Task<string> ImportAsNewInstanceAsync(
            ModpackImporter importer,
            string temp,
            ProjectFileEntry file,
            string fileName,
            string versionId,
            IProgress<double> progress,
            Action checkpoint,
            CancellationToken cancellationToken,
            IProgress<ContentDownloadProgress> detailedProgress,
            byte[] iconPng,
            string instanceName = null)
        {
            ModpackInfo info = ModpackImporter.ReadInfo(temp);
            string seedName = !string.IsNullOrWhiteSpace(instanceName)
                ? instanceName.Trim()
                : PreferredInstanceName(info, file, fileName, versionId);
            string desired = SanitizeInstanceId(seedName);
            if (string.IsNullOrWhiteSpace(desired))
            {
                desired = SanitizeInstanceId(PreferredInstanceName(info, file, fileName, versionId));
            }

            InstalledVersion existing = FindInstalled(desired);
            if (existing != null || Directory.Exists(_repo.VersionDir(desired)))
            {
                throw new ModpackNameConflictException(desired);
            }

            string targetId = null;
            bool baseAlreadyInstalled = !string.IsNullOrEmpty(info.McVersion)
                && (_repo.IsInstalled(info.McVersion) || Directory.Exists(_repo.VersionDir(info.McVersion)));
            try
            {
                targetId = await CreateModpackInstanceAsync(
                    info, desired, progress, detailedProgress, ModpackDownloadPhaseEnd, checkpoint, cancellationToken).ConfigureAwait(false);

                ReportPhase(progress, detailedProgress, ModpackGameInstallPhaseEnd);
                ImportedPack imported = await importer.ImportAsync(temp, targetId, null, cancellationToken, checkpoint, ImportPhaseProgress(progress, detailedProgress)).ConfigureAwait(false);
                TryWriteRequestIcon(iconPng, imported.VersionId);
                ReportPhase(progress, detailedProgress, 1.0);
                return _repo.VersionDir(imported.VersionId);
            }
            catch
            {
                if (targetId != null)
                {
                    CleanupFailedInstance(targetId, info.McVersion, baseAlreadyInstalled);
                }

                throw;
            }
        }

        public async Task<ImportedPack> ImportLocalModpackAsync(
            string packPath,
            string preferredName,
            IProgress<double> progress,
            CancellationToken cancellationToken,
            Action checkpoint = null)
        {
            if (string.IsNullOrEmpty(packPath) || !File.Exists(packPath))
            {
                throw new FileNotFoundException(L.Content.Pack.Invalid, packPath);
            }

            if (_installService == null)
            {
                throw new InvalidOperationException(L.Content.Pack.McUnknown);
            }

            var importer = new ModpackImporter(
                _repo,
                _downloader,
                new CurseForgeProvider(_http, GetCurseForgeKey, _settings),
                _settings);
            ModpackInfo info = ModpackImporter.ReadInfo(packPath);
            string rawName = !string.IsNullOrWhiteSpace(preferredName)
                ? preferredName
                : (!string.IsNullOrWhiteSpace(info.Name) ? info.Name : Path.GetFileNameWithoutExtension(packPath));
            string desired = SanitizeInstanceId(rawName);
            string targetId = null;
            bool baseAlreadyInstalled = !string.IsNullOrEmpty(info.McVersion)
                && (_repo.IsInstalled(info.McVersion) || Directory.Exists(_repo.VersionDir(info.McVersion)));
            try
            {
                targetId = await CreateModpackInstanceAsync(
                    info, desired, progress, null, 0.0, checkpoint, cancellationToken).ConfigureAwait(false);

                ReportPhase(progress, null, ModpackGameInstallPhaseEnd);
                ImportedPack imported = await importer.ImportAsync(packPath, targetId, null, cancellationToken, checkpoint, ImportPhaseProgress(progress, null)).ConfigureAwait(false);
                ReportPhase(progress, null, 1.0);
                return imported;
            }
            catch
            {
                if (targetId != null)
                {
                    CleanupFailedInstance(targetId, info.McVersion, baseAlreadyInstalled);
                }

                throw;
            }
        }

        private async Task<string> CreateModpackInstanceAsync(
            ModpackInfo info,
            string desired,
            IProgress<double> progress,
            IProgress<ContentDownloadProgress> detailedProgress,
            double phaseStart,
            Action checkpoint,
            CancellationToken cancellationToken)
        {
            if (_installService == null || string.IsNullOrEmpty(info.McVersion))
            {
                throw new InvalidOperationException(L.Content.Pack.McUnknown);
            }

            if (Directory.Exists(_repo.VersionDir(desired)) || _repo.IsInstalled(desired))
            {
                throw new ModpackNameConflictException(desired);
            }
            string targetId = desired;
            bool targetDirectoryExisted = Directory.Exists(_repo.VersionDir(targetId));
            bool baseAlreadyInstalled = _repo.IsInstalled(info.McVersion);
            bool baseDirectoryExisted = Directory.Exists(_repo.VersionDir(info.McVersion));
            var preexistingDirectories = new HashSet<string>(
                Directory.Exists(_repo.VersionsDir) ? Directory.GetDirectories(_repo.VersionsDir) : new string[0],
                StringComparer.OrdinalIgnoreCase);
            IProgress<InstallProgressInfo> installProgress = progress == null && detailedProgress == null
                ? null
                : new ProgressSink<InstallProgressInfo>(p =>
                {
                    double ratio = phaseStart + Math.Max(0, Math.Min(1, p.Ratio)) * (ModpackGameInstallPhaseEnd - phaseStart);
                    if (progress != null)
                    {
                        progress.Report(ratio);
                    }

                    if (detailedProgress != null)
                    {
                        detailedProgress.Report(new ContentDownloadProgress
                        {
                            Ratio = ratio,
                            SpeedBytesPerSecond = p.SpeedBytesPerSecond,
                            ReceivedBytes = p.ReceivedBytes,
                            TotalBytes = p.TotalBytes,
                            SourceName = p.SourceName,
                        });
                    }
                });
            string createdId = null;
            try
            {
                createdId = await _installService.InstallAsync(
                    info.Loader, info.McVersion, info.LoaderVersion, targetId, installProgress, cancellationToken, checkpoint, false).ConfigureAwait(false);
                if (info.Loader != VersionLoader.Vanilla && !baseAlreadyInstalled && _repo.IsInstalled(info.McVersion))
                {
                    _repo.SetInternalDependency(info.McVersion, true);
                }

                if (!string.IsNullOrEmpty(createdId) && !string.Equals(createdId, targetId, StringComparison.Ordinal))
                {
                    string createdDir = _repo.VersionDir(createdId);
                    if (!preexistingDirectories.Contains(createdDir)
                        && !string.Equals(createdId, info.McVersion, StringComparison.Ordinal)
                        && Directory.Exists(createdDir)
                        && !Directory.Exists(_repo.VersionDir(targetId)))
                    {
                        RenameInstance(createdId, targetId);
                    }
                }

                using (var store = new InstanceSettingsStore(_repo, targetId))
                {
                    store.Isolation = "all";
                    store.SaveNow();
                }

                return targetId;
            }
            catch
            {
                if (!targetDirectoryExisted)
                {
                    CleanupFailedInstance(targetId, info.McVersion, baseAlreadyInstalled || baseDirectoryExisted);
                }

                if (!string.IsNullOrEmpty(createdId) && !string.Equals(createdId, targetId, StringComparison.Ordinal))
                {
                    string createdDir = _repo.VersionDir(createdId);
                    if (!preexistingDirectories.Contains(createdDir))
                    {
                        TryDeleteDirectory(createdDir);
                    }
                }

                throw;
            }
        }

        private void CleanupFailedInstance(string instanceId, string mcVersion, bool baseAlreadyInstalled)
        {
            TryDeleteDirectory(_repo.VersionDir(instanceId));
            if (baseAlreadyInstalled || string.IsNullOrEmpty(mcVersion) || string.Equals(mcVersion, instanceId, StringComparison.Ordinal))
            {
                return;
            }

            string baseJson = _repo.VersionJsonPath(mcVersion);
            if (!File.Exists(baseJson))
            {
                return;
            }

            try
            {
                JNode json = JNode.Parse(File.ReadAllText(baseJson));
                if (!JsonFields.Bool(json, GameRepo.InternalDependencyProperty, false))
                {
                    return;
                }

                foreach (string dir in Directory.GetDirectories(_repo.VersionsDir))
                {
                    string otherJson = Path.Combine(dir, Path.GetFileName(dir) + ".json");
                    if (!File.Exists(otherJson))
                    {
                        continue;
                    }

                    JNode other = JNode.Parse(File.ReadAllText(otherJson));
                    if (string.Equals(JsonFields.String(other, "inheritsFrom"), mcVersion, StringComparison.Ordinal))
                    {
                        return;
                    }
                }

                TryDeleteDirectory(_repo.VersionDir(mcVersion));
            }
            catch (Exception ex)
            {
                Log.Warn("cleanup orphaned base version failed: " + ex.Message);
            }
        }

        private void TryWriteRequestIcon(byte[] iconPng, string versionId)
        {
            if (iconPng == null || iconPng.Length == 0)
            {
                return;
            }

            try
            {
                var store = new InstanceIconStore(_repo);
                if (store.GetIconPath(versionId) != null)
                {
                    return;
                }

                store.SetIcon(versionId, iconPng);
            }
            catch (Exception ex)
            {
                Log.Warn("write instance icon failed: " + ex.Message);
            }
        }

        private static void ReportPhase(
            IProgress<double> progress,
            IProgress<ContentDownloadProgress> detailedProgress,
            double value)
        {
            if (progress != null)
            {
                progress.Report(value);
            }

            if (detailedProgress != null)
            {
                detailedProgress.Report(new ContentDownloadProgress { Ratio = value, SourceName = string.Empty });
            }
        }

        private IProgress<double> ImportPhaseProgress(
            IProgress<double> progress,
            IProgress<ContentDownloadProgress> detailedProgress)
        {
            if (progress == null && detailedProgress == null)
            {
                return null;
            }

            return new ProgressSink<double>(ratio =>
            {
                double mapped = ModpackGameInstallPhaseEnd + Math.Max(0, Math.Min(1, ratio)) * (1.0 - ModpackGameInstallPhaseEnd);
                ReportPhase(progress, detailedProgress, mapped);
            });
        }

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
            return CurseForgeProvider.BuiltInApiKey;
        }

        private async Task DownloadToAsync(
            ProjectFileEntry file,
            string temp,
            IProgress<double> progress,
            double from,
            double to,
            Action checkpoint,
            CancellationToken cancellationToken,
            IProgress<ContentDownloadProgress> detailedProgress)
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

            Action<DownloadProgress> forward = progress == null && detailedProgress == null
                ? (Action<DownloadProgress>)null
                : p =>
                {
                    double ratio = file.Size > 0
                        ? from + (to - from) * Math.Min(1.0, p.ReceivedBytes / (double)file.Size)
                        : from;
                    if (progress != null && file.Size > 0)
                    {
                        progress.Report(ratio);
                    }

                    if (detailedProgress != null)
                    {
                        detailedProgress.Report(new ContentDownloadProgress
                        {
                            Ratio = ratio,
                            SpeedBytesPerSecond = p.SpeedBytesPerSecond,
                            ReceivedBytes = p.ReceivedBytes,
                            TotalBytes = p.TotalBytes,
                            SourceName = p.SourceName,
                        });
                    }
                };
            Downloader downloader = _downloader.CreateIsolated();
            if (forward != null)
            {
                downloader.ProgressChanged += forward;
            }

            try
            {
                await downloader.DownloadFileAsync(item, OptionsFor(checkpoint), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (forward != null)
                {
                    downloader.ProgressChanged -= forward;
                }
            }
        }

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

        private string ResolveTargetMcVersion(string versionId)
        {
            List<InstalledVersion> installed = _repo.ListInstalled();
            for (int i = 0; i < installed.Count; i++)
            {
                if (string.Equals(installed[i].Id, versionId, StringComparison.Ordinal))
                {
                    return installed[i].McVersion ?? versionId;
                }
            }

            return null;
        }

        private VersionLoader ResolveTargetLoader(string versionId, VersionLoader fallback)
        {
            if (fallback != VersionLoader.Vanilla)
            {
                return fallback;
            }

            List<InstalledVersion> installed = _repo.ListInstalled();
            for (int i = 0; i < installed.Count; i++)
            {
                if (string.Equals(installed[i].Id, versionId, StringComparison.Ordinal))
                {
                    return installed[i].Loader;
                }
            }

            return fallback;
        }

        private string GetTargetDirectory(ContentProjectType type, string versionId, VersionLoader loader, string worldDir)
        {
            VersionLoader effectiveLoader = string.IsNullOrEmpty(versionId)
                ? loader
                : ContentDirResolver.DetectLoader(_repo, versionId, loader);
            switch (type)
            {
                case ContentProjectType.Mod:
                    if (string.IsNullOrEmpty(versionId))
                    {
                        throw new ArgumentNullException("versionId");
                    }

                    return ContentDirResolver.GetModsDir(_repo, _settings, versionId, effectiveLoader);
                case ContentProjectType.ResourcePack:
                    return ContentDirResolver.GetResourcePacksDir(_repo, _settings, versionId, effectiveLoader);
                case ContentProjectType.Shader:
                    return ContentDirResolver.GetShaderPacksDir(_repo, _settings, versionId, effectiveLoader);
                case ContentProjectType.DataPack:
                    if (string.IsNullOrEmpty(worldDir))
                    {
                        throw new ArgumentNullException("worldDir");
                    }

                    string fullWorldDir = Path.GetFullPath(worldDir);
                    if (!IsInsideSaves(fullWorldDir))
                    {
                        throw new InvalidOperationException(L.Content.Pack.PathUnsafe);
                    }

                    return Path.Combine(fullWorldDir, "datapacks");
                case ContentProjectType.World:
                    return ContentDirResolver.GetSavesDir(_repo, _settings, versionId);
                default:
                    throw new ArgumentOutOfRangeException("type");
            }
        }

        private bool IsInsideSaves(string fullWorldDir)
        {
            string trimmed = fullWorldDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string parent = Path.GetDirectoryName(trimmed);
            if (parent == null || !string.Equals(Path.GetFileName(parent), "saves", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string root = Path.GetDirectoryName(parent);
            if (root == null)
            {
                return false;
            }

            if (string.Equals(root, Path.GetFullPath(_repo.GameDir), Platform.PlatformInfo.PathComparison))
            {
                return true;
            }

            string versionsDir = Path.GetFullPath(_repo.VersionsDir);
            return root.StartsWith(versionsDir + Path.DirectorySeparatorChar, Platform.PlatformInfo.PathComparison)
                || root.StartsWith(versionsDir + Path.AltDirectorySeparatorChar, Platform.PlatformInfo.PathComparison);
        }

        private static List<KeyValuePair<string, string>> BackupSupersededMods(string targetDir, string newFilePath, string newFileName)
        {
            var backups = new List<KeyValuePair<string, string>>();
            string newId = TryReadModId(newFilePath);
            string newStem = StemOf(newFileName);
            string[] existing;
            try
            {
                existing = Directory.GetFiles(targetDir);
            }
            catch (Exception)
            {
                return backups;
            }

            foreach (string path in existing)
            {
                if (string.Equals(path, newFilePath, Platform.PlatformInfo.PathComparison))
                {
                    continue;
                }

                string name = Path.GetFileName(path);
                string logical = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                    ? name.Substring(0, name.Length - ".disabled".Length)
                    : name;
                if (!logical.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string existingId = TryReadModId(path);
                bool same = newId != null && existingId != null
                    ? string.Equals(newId, existingId, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(StemOf(logical), newStem, StringComparison.OrdinalIgnoreCase);
                if (same)
                {
                    string backupPath = path + ".mlbak-" + Guid.NewGuid().ToString("N");
                    try
                    {
                        File.Move(path, backupPath);
                        backups.Add(new KeyValuePair<string, string>(path, backupPath));
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            return backups;
        }

        private static void RestoreBackedUpMods(List<KeyValuePair<string, string>> backups)
        {
            if (backups == null)
            {
                return;
            }

            for (int i = backups.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (File.Exists(backups[i].Value) && !File.Exists(backups[i].Key))
                    {
                        File.Move(backups[i].Value, backups[i].Key);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static void DeleteBackedUpMods(List<KeyValuePair<string, string>> backups)
        {
            if (backups == null)
            {
                return;
            }

            for (int i = 0; i < backups.Count; i++)
            {
                TryDelete(backups[i].Value);
            }
        }

        private static string TryReadModId(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    return ModJarMeta.ReadModId(zip);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static string StemOf(string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            var parts = new List<string>(stem.Split('-', '_', '+'));
            while (parts.Count > 1 && IsVersionish(parts[parts.Count - 1]))
            {
                parts.RemoveAt(parts.Count - 1);
            }

            return string.Join("-", parts.ToArray());
        }

        private static bool IsVersionish(string token)
        {
            if (token.Length == 0)
            {
                return true;
            }

            char first = token[0];
            if (char.IsDigit(first))
            {
                return true;
            }

            if ((first == 'v' || first == 'V') && token.Length > 1 && char.IsDigit(token[1]))
            {
                return true;
            }

            switch (token.ToLowerInvariant())
            {
                case "forge":
                case "fabric":
                case "neoforge":
                case "quilt":
                case "optifine":
                case "mc":
                    return true;
                default:
                    return false;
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
