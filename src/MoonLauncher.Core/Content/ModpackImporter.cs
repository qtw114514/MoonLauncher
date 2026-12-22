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

namespace MoonLauncher.Core.Content
{
    // .mrpack（modrinth.index.json + overrides/）与 CurseForge 整合包（manifest.json + overrides）双格式
    public sealed class ModpackImporter
    {
        private readonly GameRepo _repo;
        private readonly Downloader _downloader;
        private readonly DownloadOptions _options;
        private readonly CurseForgeProvider _curseForge;
        private readonly MoonLauncher.Core.Settings.Settings _settings;

        public ModpackImporter(GameRepo repo, Downloader downloader, CurseForgeProvider curseForge, MoonLauncher.Core.Settings.Settings settings)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (downloader == null)
            {
                throw new ArgumentNullException("downloader");
            }

            _repo = repo;
            _downloader = downloader.CreateIsolated();
            _options = GameDownloadOptions.Create(settings, "download.modSource");
            _curseForge = curseForge;
            _settings = settings;
        }

        // 只解析不安装；格式不符抛 InvalidOperationException（词条 content.pack.invalid）
        public static ModpackInfo ReadInfo(string packPath)
        {
            using (ZipArchive zip = ZipFile.OpenRead(packPath))
            {
                return Parse(zip).Info;
            }
        }

        private const int MaxEntries = 20000;
        private const long MaxTotalUncompressedBytes = 20L * 1024 * 1024 * 1024;
        private const int MaxManifestBytes = 16 * 1024 * 1024;
        private const int MaxIconBytes = 1024 * 1024;
        private const long MinFreeDiskBytes = 256L * 1024 * 1024;
        private static readonly object ImportGatesSync = new object();
        private static readonly Dictionary<string, SemaphoreSlim> ImportGates = new Dictionary<string, SemaphoreSlim>(Platform.PlatformInfo.PathComparer);

        private static SemaphoreSlim InstanceGate(string gameDir, string versionId)
        {
            string key = Path.GetFullPath(gameDir) + "|" + versionId;
            lock (ImportGatesSync)
            {
                SemaphoreSlim gate;
                if (!ImportGates.TryGetValue(key, out gate))
                {
                    gate = new SemaphoreSlim(1, 1);
                    ImportGates[key] = gate;
                }

                return gate;
            }
        }

        private static readonly string[] IconEntryNames = { "icon.png", "pack.png", "overrides/pack.png" };

        public static byte[] ReadIcon(string packPath)
        {
            if (string.IsNullOrEmpty(packPath) || !File.Exists(packPath))
            {
                return null;
            }

            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(packPath))
                {
                    string prefix = FindManifestPrefix(zip) ?? string.Empty;
                    foreach (string name in IconEntryNames)
                    {
                        ZipArchiveEntry entry = zip.GetEntry(prefix + name);
                        if (entry == null || entry.Length > MaxIconBytes)
                        {
                            continue;
                        }

                        byte[] bytes;
                        using (Stream stream = entry.Open())
                        using (var memory = new MemoryStream())
                        {
                            var buffer = new byte[8192];
                            int total = 0;
                            while (total <= MaxIconBytes)
                            {
                                int read = stream.Read(buffer, 0, Math.Min(buffer.Length, MaxIconBytes + 1 - total));
                                if (read <= 0)
                                {
                                    break;
                                }

                                memory.Write(buffer, 0, read);
                                total += read;
                            }

                            if (total > MaxIconBytes)
                            {
                                continue;
                            }

                            bytes = memory.ToArray();
                        }

                        if (HasPngSignature(bytes))
                        {
                            return bytes;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("read pack icon failed: " + ex.Message);
            }

            return null;
        }

        private static bool HasPngSignature(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 4
                && bytes[0] == 0x89 && bytes[1] == 0x50
                && bytes[2] == 0x4E && bytes[3] == 0x47;
        }

        public async Task<ImportedPack> ImportAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken, Action checkpoint = null, IProgress<double> fileProgress = null)
        {
            if (string.IsNullOrEmpty(packPath))
            {
                throw new ArgumentNullException("packPath");
            }

            if (string.IsNullOrEmpty(targetVersionId))
            {
                throw new ArgumentNullException("targetVersionId");
            }

            SemaphoreSlim instanceGate = InstanceGate(_repo.GameDir, targetVersionId);
            await instanceGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await ImportSerializedAsync(packPath, targetVersionId, progress, cancellationToken, checkpoint, fileProgress).ConfigureAwait(false);
            }
            finally
            {
                instanceGate.Release();
            }
        }

        private async Task<ImportedPack> ImportSerializedAsync(string packPath, string targetVersionId, IProgress<string> progress, CancellationToken cancellationToken, Action checkpoint, IProgress<double> fileProgress)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ParsedPack parsed;
            using (ZipArchive zip = ZipFile.OpenRead(packPath))
            {
                parsed = Parse(zip);
            }

            ModpackInfo info = parsed.Info;
            InstalledVersion target = FindVersion(targetVersionId);
            if (target == null)
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.TargetMissing, targetVersionId));
            }

            bool standaloneVanillaTarget = info.Loader == VersionLoader.Vanilla
                && string.Equals(target.McVersion, info.McVersion, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(info.McVersion) && !_repo.IsInstalled(info.McVersion) && !standaloneVanillaTarget)
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.GameMissing, info.McVersion));
            }

            if (info.Loader != VersionLoader.Vanilla && target.Loader != info.Loader)
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.LoaderMissing, info.Loader));
            }

            if (info.Loader != VersionLoader.Vanilla && !string.IsNullOrEmpty(info.LoaderVersion))
            {
                // 包声明可能是裸号（47.1.106）或带 MC 前缀（1.20.1-47.1.106），两边都归一化再比
                string installedLoaderVersion = StripMcPrefix(GetInstalledLoaderVersion(target, info.Loader), info.McVersion);
                string declaredLoaderVersion = StripMcPrefix(info.LoaderVersion, info.McVersion);
                if (!string.Equals(installedLoaderVersion, declaredLoaderVersion, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.LoaderMissing, info.Loader));
                }
            }

            string transactionDir = Path.Combine(_repo.GameDir, ".ml-pack-" + Guid.NewGuid().ToString("N"));
            string stagingDir = Path.Combine(transactionDir, "new");
            try
            {
                Directory.CreateDirectory(stagingDir);
                List<PackDownload> downloads = info.Format == ModpackFormat.Modrinth
                    ? PlanModrinthFiles(parsed.Files, target, stagingDir)
                    : await PlanCurseForgeFilesAsync(parsed.Files, target, stagingDir, progress, cancellationToken).ConfigureAwait(false);
                EnsureDiskSpace(stagingDir, downloads, parsed);
                int downloaded = await DownloadFilesAsync(downloads, progress, checkpoint, fileProgress, cancellationToken).ConfigureAwait(false);

                if (progress != null)
                {
                    progress.Report(L.Content.Pack.StageExtract);
                }

                int overridden = ExtractOverrides(packPath, parsed, target, stagingDir, cancellationToken);
                Dictionary<string, string> previousManaged = ReadManagedFiles(targetVersionId);
                CommitStagedFiles(stagingDir, downloads, previousManaged, targetVersionId);
                WriteRecord(targetVersionId, info);
                TryWriteInstanceIcon(packPath, targetVersionId);

                Log.Info("modpack imported: " + info.Name + " -> " + targetVersionId);
                return new ImportedPack
                {
                    Format = info.Format,
                    Name = info.Name,
                    Version = info.Version,
                    Author = info.Author,
                    Summary = info.Summary,
                    McVersion = info.McVersion,
                    Loader = info.Loader,
                    LoaderVersion = info.LoaderVersion,
                    VersionId = targetVersionId,
                    DownloadedFiles = downloaded,
                    OverriddenFiles = overridden,
                };
            }
            finally
            {
                TryDeleteDirectory(transactionDir);
            }
        }

        private InstalledVersion FindVersion(string versionId)
        {
            foreach (InstalledVersion version in _repo.ListInstalled())
            {
                if (string.Equals(version.Id, versionId, StringComparison.Ordinal))
                {
                    return version;
                }
            }

            return null;
        }

        // 与 ImportAsync 前置校验同源，供调用方判断能否直接导入而不抛异常；读版本文件失败按不兼容处理
        public bool CanImport(InstalledVersion target, ModpackInfo info)
        {
            if (target == null || info == null)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(info.McVersion) && !_repo.IsInstalled(info.McVersion))
            {
                return false;
            }

            if (info.Loader == VersionLoader.Vanilla)
            {
                return true;
            }

            if (target.Loader != info.Loader)
            {
                return false;
            }

            if (string.IsNullOrEmpty(info.LoaderVersion))
            {
                return true;
            }

            try
            {
                string installed = StripMcPrefix(GetInstalledLoaderVersion(target, info.Loader), info.McVersion);
                return string.Equals(installed, StripMcPrefix(info.LoaderVersion, info.McVersion), StringComparison.Ordinal);
            }
            catch (Exception ex)
            {
                Log.Warn("probe loader version failed: " + ex.Message);
                return false;
            }
        }

        private string GetInstalledLoaderVersion(InstalledVersion target, VersionLoader loader)
        {
            return GetInstalledLoaderVersion(_repo, target, loader);
        }

        internal static string GetInstalledLoaderVersion(GameRepo repo, InstalledVersion target, VersionLoader loader)
        {
            if (repo == null || target == null || string.IsNullOrEmpty(target.VersionJsonPath) || !File.Exists(target.VersionJsonPath))
            {
                return null;
            }

            JNode json = JNode.Parse(File.ReadAllText(target.VersionJsonPath));

            string declared = JsonFields.String(json, Game.Loaders.LoaderInstallContext.LoaderVersionField);
            if (!string.IsNullOrEmpty(declared))
            {
                return declared;
            }

            string libraryVersion = null;
            for (int depth = 0; json != null && depth < 8; depth++)
            {
                string argumentVersion = GetLoaderArgumentVersion(json, loader);
                if (!string.IsNullOrEmpty(argumentVersion))
                {
                    return StripMcPrefix(argumentVersion, target.McVersion);
                }

                JNode libraries = json["libraries"];
                if (libraryVersion == null && libraries != null && libraries.Type == JNodeType.Array)
                {
                    for (int i = 0; i < libraries.Count; i++)
                    {
                        MavenName maven = MavenName.Parse(JsonFields.String(libraries.Get(i), "name"));
                        if (IsLoaderLibrary(maven, loader))
                        {
                            libraryVersion = maven.Version;
                            break;
                        }
                    }
                }

                string parent = JsonFields.String(json, "inheritsFrom");
                string parentPath = !GameRepo.IsValidVersionId(parent) ? null : repo.VersionJsonPath(parent);
                json = string.IsNullOrEmpty(parentPath) || !File.Exists(parentPath)
                    ? null
                    : JNode.Parse(File.ReadAllText(parentPath));
            }

            if (loader == VersionLoader.NeoForge)
            {
                const string marker = "-neoforge-";
                int at = target.Id == null ? -1 : target.Id.IndexOf(marker, StringComparison.Ordinal);
                if (at >= 0 && at + marker.Length < target.Id.Length)
                {
                    return target.Id.Substring(at + marker.Length);
                }
            }

            return StripMcPrefix(libraryVersion, target.McVersion);
        }

        private static string GetLoaderArgumentVersion(JNode json, VersionLoader loader)
        {
            string primary = loader == VersionLoader.NeoForge
                ? "--fml.neoForgeVersion"
                : loader == VersionLoader.Forge ? "--fml.forgeVersion" : null;
            if (primary == null)
            {
                return null;
            }

            string secondary = loader == VersionLoader.NeoForge ? "--fml.forgeVersion" : null;
            string secondaryValue = null;
            JNode game = JsonFields.Nav(JsonFields.Nav(json, "arguments"), "game");
            if (game == null || game.Type != JNodeType.Array)
            {
                return null;
            }

            for (int i = 0; i + 1 < game.Count; i++)
            {
                JNode argument = game.Get(i);
                JNode value = game.Get(i + 1);
                if (argument == null || argument.Type != JNodeType.String || value == null || value.Type != JNodeType.String)
                {
                    continue;
                }

                if (string.Equals(argument.AsString(), primary, StringComparison.OrdinalIgnoreCase))
                {
                    return value.AsString();
                }

                if (secondaryValue == null && string.Equals(argument.AsString(), secondary, StringComparison.OrdinalIgnoreCase))
                {
                    secondaryValue = value.AsString();
                }
            }

            return secondaryValue;
        }

        private static bool IsLoaderLibrary(MavenName maven, VersionLoader loader)
        {
            if (maven == null)
            {
                return false;
            }

            switch (loader)
            {
                case VersionLoader.Forge:
                    return maven.Group == "net.minecraftforge"
                        && (maven.Artifact == "forge" || maven.Artifact == "fmlloader" || maven.Artifact == "minecraftforge");
                case VersionLoader.NeoForge:
                    // fancymodloader 是新旧 NeoForge 共同的特征库
                    return (maven.Group == "net.neoforged"
                            && (maven.Artifact == "neoforge" || maven.Artifact == "forge" || maven.Artifact == "fmlloader"))
                        || (maven.Group == "net.neoforged.fancymodloader"
                            && (maven.Artifact == "loader" || maven.Artifact == "earlydisplay"));
                case VersionLoader.Fabric:
                    return maven.Group == "net.fabricmc" && maven.Artifact == "fabric-loader";
                case VersionLoader.Quilt:
                    return maven.Group == "org.quiltmc" && maven.Artifact == "quilt-loader";
                case VersionLoader.LiteLoader:
                    return maven.Group == "com.mumfrey" && maven.Artifact == "liteloader";
                default:
                    return false;
            }
        }

        private string GetInstanceGameDir(InstalledVersion target)
        {
            return ContentDirResolver.GetGameDir(_repo, _settings, target.Id, target.Loader);
        }

        private string GetModsDir(InstalledVersion target)
        {
            return ContentDirResolver.GetModsDir(_repo, _settings, target.Id, target.Loader);
        }

        private int ExtractOverrides(string packPath, ParsedPack parsed, InstalledVersion targetVersion, string stagingDir, CancellationToken cancellationToken)
        {
            int count = 0;
            var prefixes = new List<string>(parsed.OverridePrefixes);
            prefixes.Sort((left, right) => left.Length.CompareTo(right.Length));
            using (ZipArchive zip = ZipFile.OpenRead(packPath))
            {
                foreach (string prefix in prefixes)
                {
                    var matches = new List<KeyValuePair<ZipArchiveEntry, string>>();
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        string fullName = NormalizePath(entry.FullName);
                        if (fullName.Length == 0 || fullName.EndsWith("/", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (!fullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string relative = StripMinecraftPrefix(fullName.Substring(prefix.Length));
                        if (!IsSafeRelative(relative))
                        {
                            throw new InvalidOperationException(
                                string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, fullName));
                        }

                        matches.Add(new KeyValuePair<ZipArchiveEntry, string>(entry, relative));
                    }

                    matches.Sort((left, right) => string.CompareOrdinal(left.Value, right.Value));
                    long totalExtractedBytes = 0;
                    foreach (KeyValuePair<ZipArchiveEntry, string> match in matches)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string target = ToStagingPath(ResolvePackPath(match.Value, targetVersion), stagingDir);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        totalExtractedBytes = ExtractEntryBounded(match.Key, target, totalExtractedBytes, MaxTotalUncompressedBytes, cancellationToken);
                        count++;
                    }
                }
            }

            return count;
        }

        private static long ExtractEntryBounded(ZipArchiveEntry entry, string target, long totalExtracted, long maxTotalBytes, CancellationToken cancellationToken)
        {
            using (Stream input = entry.Open())
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                long total = totalExtracted;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    total += read;
                    if (total > maxTotalBytes)
                    {
                        throw new InvalidOperationException(L.Content.Pack.Invalid);
                    }

                    output.Write(buffer, 0, read);
                }

                return total;
            }
        }

        private static string StripMinecraftPrefix(string relative)
        {
            const string prefix = ".minecraft/";
            return relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? relative.Substring(prefix.Length)
                : relative;
        }

        private List<PackDownload> PlanModrinthFiles(List<PackFileRef> files, InstalledVersion target, string stagingDir)
        {
            var downloads = new List<PackDownload>(files.Count);
            foreach (PackFileRef file in files)
            {
                string path = ToStagingPath(ResolvePackPath(file.Path, target), stagingDir);
                var download = new PackDownload
                {
                    Path = path,
                    Sha1 = file.Sha1,
                    Sha512 = file.Sha512,
                    Size = file.Size,
                    DisplayName = Path.GetFileName(path),
                };
                download.Urls.AddRange(file.Downloads);
                downloads.Add(download);
            }

            return downloads;
        }

        private async Task<List<PackDownload>> PlanCurseForgeFilesAsync(List<PackFileRef> files, InstalledVersion target, string stagingDir, IProgress<string> progress, CancellationToken cancellationToken)
        {
            if (_curseForge == null)
            {
                throw new InvalidOperationException(L.Content.SourceDisabled);
            }

            var required = new List<PackFileRef>();
            foreach (PackFileRef file in files)
            {
                if (file.Required)
                {
                    required.Add(file);
                }
            }

            if (required.Count == 0)
            {
                return new List<PackDownload>();
            }

            if (progress != null)
            {
                progress.Report(L.Content.Pack.StageResolve);
            }

            var fileIds = new List<string>();
            var projectIds = new List<string>();
            foreach (PackFileRef file in required)
            {
                fileIds.Add(file.FileId);
                if (!string.IsNullOrEmpty(file.ProjectId))
                {
                    projectIds.Add(file.ProjectId);
                }
            }

            Task<Dictionary<string, ProjectFileEntry>> filesTask = _curseForge.GetFilesByIdsAsync(fileIds, cancellationToken);
            Task<Dictionary<string, int>> classIdsTask = projectIds.Count > 0
                ? TryGetProjectClassIdsAsync(projectIds, cancellationToken)
                : Task.FromResult(new Dictionary<string, int>(StringComparer.Ordinal));
            await Task.WhenAll(filesTask, classIdsTask).ConfigureAwait(false);
            Dictionary<string, ProjectFileEntry> resolved = filesTask.Result;
            Dictionary<string, int> classIds = classIdsTask.Result;

            string instanceGameDir = GetInstanceGameDir(target);
            var downloads = new List<PackDownload>(required.Count);
            foreach (PackFileRef file in required)
            {
                ProjectFileEntry entry;
                if (!resolved.TryGetValue(file.FileId, out entry) || string.IsNullOrEmpty(entry.Url))
                {
                    throw new InvalidOperationException(
                        string.Format(CultureInfo.CurrentCulture, L.Content.Pack.NoDownloadUrl, file.FileId));
                }

                if (!IsSafeFileName(entry.FileName))
                {
                    throw new InvalidOperationException(
                        string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, entry.FileName));
                }

                string folder = ResolveCurseForgeFolder(file, entry, classIds, instanceGameDir);
                var download = new PackDownload
                {
                    Path = ToStagingPath(Path.Combine(folder, entry.FileName), stagingDir),
                    Sha1 = entry.Sha1,
                    Size = entry.Size,
                    DisplayName = entry.FileName,
                };
                download.Urls.Add(entry.Url);
                download.Urls.AddRange(entry.AltUrls);
                downloads.Add(download);
            }

            return downloads;
        }

        private async Task<Dictionary<string, int>> TryGetProjectClassIdsAsync(List<string> projectIds, CancellationToken cancellationToken)
        {
            try
            {
                return await _curseForge.GetProjectClassIdsAsync(projectIds, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("curseforge project category lookup failed: " + ex.Message);
                return new Dictionary<string, int>(StringComparer.Ordinal);
            }
        }

        private static string ResolveCurseForgeFolder(
            PackFileRef file,
            ProjectFileEntry entry,
            Dictionary<string, int> classIds,
            string instanceGameDir)
        {
            int classId;
            if (!string.IsNullOrEmpty(file.ProjectId) && classIds.TryGetValue(file.ProjectId, out classId))
            {
                switch (classId)
                {
                    case 6:
                        return Path.Combine(instanceGameDir, "mods");
                    case 12:
                        return Path.Combine(instanceGameDir, "resourcepacks");
                    case 6552:
                        return Path.Combine(instanceGameDir, "shaderpacks");
                    default:
                        throw new InvalidOperationException(
                            string.Format(CultureInfo.CurrentCulture, L.Content.Pack.UnknownFileCategory, entry.FileName ?? file.FileId));
                }
            }

            if (entry.FileName != null && entry.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(instanceGameDir, "mods");
            }

            throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, L.Content.Pack.UnknownFileCategory, entry.FileName ?? file.FileId));
        }

        private static void EnsureDiskSpace(string stagingDir, List<PackDownload> downloads, ParsedPack parsed)
        {
            var seen = new HashSet<string>(Platform.PlatformInfo.PathComparer);
            long required = 0;
            foreach (PackDownload download in downloads)
            {
                if (seen.Add(download.Path) && download.Size > 0)
                {
                    required += download.Size;
                }
            }

            required += parsed.OverrideUncompressedBytes;
            required += MinFreeDiskBytes;
            string root = Path.GetPathRoot(Path.GetFullPath(stagingDir));
            if (string.IsNullOrEmpty(root))
            {
                return;
            }

            var drive = new DriveInfo(root);
            if (drive.AvailableFreeSpace < required)
            {
                throw new IOException(string.Format(
                    CultureInfo.CurrentCulture,
                    L.Content.Pack.NotEnoughDiskSpace,
                    (required / 1048576L).ToString(CultureInfo.InvariantCulture),
                    (drive.AvailableFreeSpace / 1048576L).ToString(CultureInfo.InvariantCulture)));
            }
        }

        private async Task<int> DownloadFilesAsync(List<PackDownload> files, IProgress<string> progress, Action checkpoint, IProgress<double> fileProgress, CancellationToken cancellationToken)
        {
            var unique = new List<PackDownload>(files.Count);
            var seenPaths = new HashSet<string>(Platform.PlatformInfo.PathComparer);
            foreach (PackDownload file in files)
            {
                if (seenPaths.Add(file.Path))
                {
                    unique.Add(file);
                }
            }

            if (unique.Count == 0)
            {
                return 0;
            }

            int threads = _settings == null
                ? Downloader.DefaultFileConcurrency
                : _settings.GetInt("download.threads", Downloader.DefaultFileConcurrency);
            threads = Math.Max(1, Math.Min(Downloader.MaxFileConcurrency, threads));
            int done = 0;
            var progressGate = new object();
            var errors = new List<Exception>();
            var errorGate = new object();
            using (var semaphore = new SemaphoreSlim(threads))
            {
                var tasks = new List<Task>(files.Count);
                foreach (PackDownload file in unique)
                {
                    try
                    {
                        await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    tasks.Add(DownloadPlannedFileAsync(
                        file, unique.Count, progress, checkpoint, fileProgress, semaphore,
                        progressGate, errorGate, errors, () => ++done, cancellationToken));
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (errors.Count == 1)
            {
                throw errors[0];
            }

            if (errors.Count > 1)
            {
                var messages = new List<string>(errors.Count);
                foreach (Exception error in errors)
                {
                    messages.Add(error.Message);
                }

                throw new InvalidOperationException(string.Join(" | ", messages.ToArray()), new AggregateException(errors));
            }

            return done;
        }

        private async Task DownloadPlannedFileAsync(
            PackDownload file,
            int total,
            IProgress<string> progress,
            Action checkpoint,
            IProgress<double> fileProgress,
            SemaphoreSlim semaphore,
            object progressGate,
            object errorGate,
            List<Exception> errors,
            Func<int> completed,
            CancellationToken cancellationToken)
        {
            try
            {
                await DownloadWithFallbackAsync(
                    file.Urls, file.Path, file.Sha1, file.Sha512, file.Size, file.DisplayName, checkpoint, cancellationToken).ConfigureAwait(false);
                lock (progressGate)
                {
                    int done = completed();
                    if (progress != null)
                    {
                        progress.Report(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.StageDownload, done, total));
                    }

                    if (fileProgress != null)
                    {
                        fileProgress.Report(done / (double)total);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                lock (errorGate)
                {
                    errors.Add(ex);
                }
            }
            finally
            {
                semaphore.Release();
            }
        }

        private string ResolvePackPath(string packPath, InstalledVersion target)
        {
            string isolation = ContentDirResolver.ResolveIsolation(_repo, _settings, target.Id);
            bool isolated = ContentDirs.IsIsolated(target.Loader, isolation);
            if (!IsSafeRelative(packPath)
                || (isolated && IsInstanceInternalPackPath(packPath, target))
                || (!isolated && IsSharedInternalPackPath(packPath)))
            {
                throw new InvalidOperationException(
                    string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, packPath));
            }

            string instanceGameDir = GetInstanceGameDir(target);
            return Path.Combine(instanceGameDir, packPath.Replace('/', Path.DirectorySeparatorChar));
        }

        private static bool IsInstanceInternalPackPath(string packPath, InstalledVersion target)
        {
            string normalized = StripMinecraftPrefix(NormalizePath(packPath).TrimStart('/'));
            if (normalized.IndexOf('/') >= 0 || normalized.Length == 0)
            {
                return false;
            }

            return string.Equals(normalized, target.Id + ".json", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, "moonlauncher.json", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(".ml-", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(".moonlauncher-", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSharedInternalPackPath(string packPath)
        {
            string normalized = NormalizePath(packPath).TrimStart('/');
            int slash = normalized.IndexOf('/');
            string first = slash < 0 ? normalized : normalized.Substring(0, slash);
            return string.Equals(first, "versions", StringComparison.OrdinalIgnoreCase)
                || string.Equals(first, "libraries", StringComparison.OrdinalIgnoreCase)
                || string.Equals(first, "assets", StringComparison.OrdinalIgnoreCase)
                || string.Equals(first, "natives", StringComparison.OrdinalIgnoreCase)
                || string.Equals(first, "logs", StringComparison.OrdinalIgnoreCase)
                || first.StartsWith(".ml-", StringComparison.OrdinalIgnoreCase);
        }

        private string ToStagingPath(string finalPath, string stagingDir)
        {
            string gameRoot = Path.GetFullPath(_repo.GameDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string fullFinalPath = Path.GetFullPath(finalPath);
            if (!fullFinalPath.StartsWith(gameRoot, Platform.PlatformInfo.PathComparison))
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, finalPath));
            }

            return Path.Combine(stagingDir, fullFinalPath.Substring(gameRoot.Length));
        }

        private void CommitStagedFiles(string stagingDir, List<PackDownload> downloads, Dictionary<string, string> previousManaged, string targetVersionId)
        {
            string stagingRoot = Path.GetFullPath(stagingDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string gameRoot = Path.GetFullPath(_repo.GameDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string backupDir = Path.Combine(Path.GetDirectoryName(stagingRoot.TrimEnd(Path.DirectorySeparatorChar)), "backup");
            var stagedHashes = new Dictionary<string, string>(Platform.PlatformInfo.PathComparer);
            foreach (PackDownload download in downloads)
            {
                string full = Path.GetFullPath(download.Path);
                if (full.StartsWith(stagingRoot, Platform.PlatformInfo.PathComparison))
                {
                    stagedHashes[NormalizePath(full.Substring(stagingRoot.Length))] = download.Sha1;
                }
            }

            var newRelativeSet = new HashSet<string>(Platform.PlatformInfo.PathComparer);
            var newHashes = new Dictionary<string, string>(Platform.PlatformInfo.PathComparer);
            var newRelativeList = new List<string>();
            var commits = new List<PackCommit>();
            try
            {
                foreach (string source in Directory.GetFiles(stagingRoot, "*", SearchOption.AllDirectories))
                {
                    string relative = source.Substring(stagingRoot.Length);
                    string normalizedRel = NormalizePath(relative);
                    if (!IsSafeRelative(normalizedRel))
                    {
                        continue;
                    }

                    string finalPath = Path.Combine(_repo.GameDir, relative);
                    string previousHash = null;
                    bool wasManaged = previousManaged != null && previousManaged.TryGetValue(normalizedRel, out previousHash);
                    if (wasManaged && !File.Exists(finalPath))
                    {
                        Log.Info("keep user-deleted pack file absent: " + normalizedRel);
                        continue;
                    }

                    if (wasManaged && !string.IsNullOrEmpty(previousHash) && FileHash.Sha1File(finalPath) != previousHash)
                    {
                        newRelativeSet.Add(normalizedRel);
                        newRelativeList.Add(normalizedRel);
                        newHashes[normalizedRel] = previousHash;
                        Log.Info("keep user-modified pack file: " + normalizedRel);
                        continue;
                    }

                    newRelativeSet.Add(normalizedRel);
                    newRelativeList.Add(normalizedRel);
                    string stagedHash;
                    if (!stagedHashes.TryGetValue(normalizedRel, out stagedHash) || string.IsNullOrEmpty(stagedHash))
                    {
                        stagedHash = FileHash.Sha1File(source);
                    }

                    newHashes[normalizedRel] = stagedHash;
                    var commit = new PackCommit { FinalPath = finalPath };
                    if (File.Exists(finalPath))
                    {
                        commit.HadOriginal = true;
                        commit.BackupPath = Path.Combine(backupDir, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(commit.BackupPath));
                        File.Copy(finalPath, commit.BackupPath, true);
                    }

                    commits.Add(commit);
                    Directory.CreateDirectory(Path.GetDirectoryName(finalPath));
                    commit.Installed = true;
                    MoveFile(source, finalPath);
                }

                if (previousManaged != null)
                {
                    foreach (KeyValuePair<string, string> pair in previousManaged)
                    {
                        string oldRel = NormalizePath(pair.Key);
                        if (!IsSafeRelative(oldRel))
                        {
                            continue;
                        }

                        for (int variant = 0; variant < 2; variant++)
                        {
                            string candidateRel = variant == 0 ? oldRel : oldRel + ".disabled";
                            if (newRelativeSet.Contains(candidateRel))
                            {
                                continue;
                            }

                            string oldFull = Path.GetFullPath(Path.Combine(_repo.GameDir, candidateRel.Replace('/', Path.DirectorySeparatorChar)));
                            if (!oldFull.StartsWith(gameRoot, Platform.PlatformInfo.PathComparison) || !File.Exists(oldFull))
                            {
                                continue;
                            }

                            if (!string.IsNullOrEmpty(pair.Value) && FileHash.Sha1File(oldFull) != pair.Value)
                            {
                                continue;
                            }

                            string backupPath = Path.Combine(backupDir, "removed", candidateRel.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(backupPath));
                            File.Copy(oldFull, backupPath, true);
                            var commit = new PackCommit
                            {
                                FinalPath = oldFull,
                                BackupPath = backupPath,
                                HadOriginal = true,
                                Installed = false,
                            };
                            commits.Add(commit);
                            File.Delete(oldFull);
                        }
                    }
                }

                newRelativeList.Sort(StringComparer.OrdinalIgnoreCase);
                string managedPath = ManagedFilesPath(targetVersionId);
                var managedCommit = new PackCommit { FinalPath = managedPath, Installed = true };
                if (File.Exists(managedPath))
                {
                    managedCommit.HadOriginal = true;
                    managedCommit.BackupPath = Path.Combine(backupDir, "managed", "files.json");
                    Directory.CreateDirectory(Path.GetDirectoryName(managedCommit.BackupPath));
                    File.Copy(managedPath, managedCommit.BackupPath, true);
                }

                commits.Add(managedCommit);
                WriteManagedFiles(targetVersionId, newRelativeList, newHashes);
            }
            catch
            {
                Rollback(commits);
                throw;
            }
        }

        private static void MoveFile(string source, string dest)
        {
            if (File.Exists(dest))
            {
                try
                {
                    File.Replace(source, dest, null);
                    return;
                }
                catch (PlatformNotSupportedException)
                {
                }
                catch (IOException)
                {
                    File.Delete(dest);
                }
            }

            File.Move(source, dest);
        }

        private string ManagedFilesPath(string versionId)
        {
            return Path.Combine(_repo.VersionDir(versionId), ".moonlauncher-modpack-files.json");
        }

        private Dictionary<string, string> ReadManagedFiles(string versionId)
        {
            var result = new Dictionary<string, string>(Platform.PlatformInfo.PathComparer);
            string path = ManagedFilesPath(versionId);
            if (!File.Exists(path))
            {
                return result;
            }

            try
            {
                JNode root = JNode.Parse(File.ReadAllText(path));
                JNode files = root == null ? null : root["files"];
                if (files != null && files.Type == JNodeType.Array)
                {
                    for (int i = 0; i < files.Count; i++)
                    {
                        JNode entry = files.Get(i);
                        if (entry == null)
                        {
                            continue;
                        }

                        if (entry.Type == JNodeType.String)
                        {
                            string legacy = entry.AsString();
                            if (!string.IsNullOrEmpty(legacy))
                            {
                                result[legacy] = null;
                            }
                        }
                        else if (entry.Type == JNodeType.Object)
                        {
                            string rel = JsonFields.String(entry, "path");
                            if (!string.IsNullOrEmpty(rel))
                            {
                                result[rel] = JsonFields.String(entry, "sha1");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("read modpack managed files failed: " + ex.Message);
            }

            return result;
        }

        internal Action BeforeWriteManagedFiles { get; set; }

        private void WriteManagedFiles(string versionId, List<string> managed, Dictionary<string, string> hashes)
        {
            if (BeforeWriteManagedFiles != null)
            {
                BeforeWriteManagedFiles();
            }

            string path = ManagedFilesPath(versionId);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var root = JNode.CreateObject();
            var array = JNode.CreateArray();
            for (int i = 0; i < managed.Count; i++)
            {
                var entry = JNode.CreateObject();
                entry["path"] = JNode.CreateString(managed[i]);
                string hash;
                if (hashes.TryGetValue(managed[i], out hash) && !string.IsNullOrEmpty(hash))
                {
                    entry["sha1"] = JNode.CreateString(hash);
                }

                array.Add(entry);
            }

            root["files"] = array;
            try
            {
                File.WriteAllText(temp, root.Serialize());
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temp, path, null, true);
                    }
                    catch (FileNotFoundException)
                    {
                        File.Move(temp, path);
                    }
                }
                else
                {
                    File.Move(temp, path);
                }

                temp = null;
            }
            finally
            {
                if (temp != null)
                {
                    TryDelete(temp);
                }
            }
        }


        private static void Rollback(List<PackCommit> commits)
        {
            for (int i = commits.Count - 1; i >= 0; i--)
            {
                PackCommit commit = commits[i];
                try
                {
                    if (commit.Installed)
                    {
                        TryDelete(commit.FinalPath);
                    }

                    if (commit.HadOriginal && File.Exists(commit.BackupPath))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(commit.FinalPath));
                        File.Copy(commit.BackupPath, commit.FinalPath, true);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("rollback pack file failed: " + ex.Message);
                }
            }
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

        private async Task DownloadWithFallbackAsync(List<string> urls, string path, string sha1, string sha512, long size, string displayName, Action checkpoint, CancellationToken cancellationToken)
        {
            var item = new DownloadItem
            {
                LocalPath = path,
                Sha1 = sha1,
                Size = size,
            };
            foreach (string url in urls)
            {
                if (!string.IsNullOrEmpty(url))
                {
                    item.Urls.Add(url);
                }
            }

            Exception last = null;
            if (item.Urls.Count > 0)
            {
                try
                {
                    await _downloader.DownloadFileAsync(item, OptionsFor(checkpoint), cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(sha512)
                        || string.Equals(FileHash.Sha512File(path), sha512, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    last = new IOException("checksum mismatch");
                    TryDelete(path);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    last = ex;
                    TryDelete(path);
                }
            }

            Log.Warn("pack file download failed: " + displayName);
            throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, L.Content.DownloadFailed, displayName),
                last);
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

        private void TryWriteInstanceIcon(string packPath, string versionId)
        {
            try
            {
                byte[] png = ReadIcon(packPath);
                if (png == null)
                {
                    return;
                }

                var store = new InstanceIconStore(_repo);
                if (store.GetIconPath(versionId) != null)
                {
                    return;
                }

                store.SetIcon(versionId, png);
            }
            catch (Exception ex)
            {
                Log.Warn("write pack icon failed: " + ex.Message);
            }
        }

        private void WriteRecord(string versionId, ModpackInfo info)
        {
            if (_settings == null)
            {
                return;
            }

            try
            {
                JNode existing = _settings.GetNode("packs.installed");
                var list = JNode.CreateArray();
                if (existing != null && existing.Type == JNodeType.Array)
                {
                    for (int i = 0; i < existing.Count; i++)
                    {
                        JNode item = existing.Get(i);
                        if (item != null && !string.Equals(JsonFields.String(item, "versionId"), versionId, StringComparison.Ordinal))
                        {
                            list.Add(item);
                        }
                    }
                }

                var record = JNode.CreateObject();
                record["versionId"] = JNode.CreateString(versionId);
                record["name"] = JNode.CreateString(info.Name);
                record["packVersion"] = JNode.CreateString(info.Version);
                record["format"] = JNode.CreateString(info.Format == ModpackFormat.CurseForge ? "curseforge" : "modrinth");
                record["mcVersion"] = JNode.CreateString(info.McVersion);
                record["loader"] = JNode.CreateString(info.Loader.ToString().ToLowerInvariant());
                record["importedAt"] = JNode.CreateString(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
                list.Add(record);
                _settings.SetNode("packs.installed", list);
            }
            catch (Exception ex)
            {
                Log.Warn("write pack record failed: " + ex.Message);
            }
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

        private static ParsedPack Parse(ZipArchive zip)
        {
            if (zip.Entries.Count > MaxEntries)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            long totalLength = 0;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                totalLength += Math.Max(0, entry.Length);
                if (totalLength > MaxTotalUncompressedBytes)
                {
                    throw new InvalidOperationException(L.Content.Pack.Invalid);
                }
            }

            string prefix = FindManifestPrefix(zip);
            if (prefix == null)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            ParsedPack parsed = null;
            if (zip.GetEntry(prefix + "modrinth.index.json") != null)
            {
                parsed = ParseModrinth(zip, prefix);
            }
            else
            {
                ZipArchiveEntry manifest = zip.GetEntry(prefix + "manifest.json");
                if (manifest != null)
                {
                    JNode json = ReadEntryJson(manifest);
                    if (string.Equals(JsonFields.String(json, "manifestType"), "minecraftModpack", StringComparison.OrdinalIgnoreCase))
                    {
                        parsed = ParseCurseForge(zip, prefix, json);
                    }
                }
            }

            if (parsed == null)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string fullName = NormalizePath(entry.FullName);
                foreach (string overridePrefix in parsed.OverridePrefixes)
                {
                    if (fullName.StartsWith(overridePrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        parsed.OverrideUncompressedBytes += Math.Max(0, entry.Length);
                        break;
                    }
                }
            }

            return parsed;
        }

        private static string FindManifestPrefix(ZipArchive zip)
        {
            if (zip.GetEntry("modrinth.index.json") != null || zip.GetEntry("manifest.json") != null)
            {
                return string.Empty;
            }

            string found = null;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string full = NormalizePath(entry.FullName);
                int slash = full.IndexOf('/');
                if (slash <= 0 || full.IndexOf('/', slash + 1) >= 0)
                {
                    continue;
                }

                string leaf = full.Substring(slash + 1);
                if (!string.Equals(leaf, "modrinth.index.json", StringComparison.Ordinal)
                    && !string.Equals(leaf, "manifest.json", StringComparison.Ordinal))
                {
                    continue;
                }

                string candidate = full.Substring(0, slash + 1);
                if (found != null && !string.Equals(found, candidate, StringComparison.Ordinal))
                {
                    return null;
                }

                found = candidate;
            }

            return found;
        }

        private static ParsedPack ParseModrinth(ZipArchive zip, string prefix)
        {
            JNode json = ReadEntryJson(zip.GetEntry(prefix + "modrinth.index.json"));
            string game = JsonFields.String(json, "game");
            if ((game != null && game != "minecraft") || JsonFields.Long(json, "formatVersion", 1) != 1)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            var parsed = new ParsedPack
            {
                EntryPrefix = prefix,
                Info = new ModpackInfo
                {
                    Format = ModpackFormat.Modrinth,
                    Name = JsonFields.String(json, "name"),
                    Version = JsonFields.String(json, "versionId"),
                    Summary = JsonFields.String(json, "summary"),
                },
            };
            parsed.OverridePrefixes.Add(prefix + "overrides/");
            parsed.OverridePrefixes.Add(prefix + "client-overrides/");

            JNode dependencies = json["dependencies"];
            parsed.Info.McVersion = JsonFields.String(dependencies, "minecraft");
            if (string.IsNullOrEmpty(parsed.Info.McVersion))
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            foreach (var pair in LoaderKeys)
            {
                string version = JsonFields.String(dependencies, pair.Key);
                if (string.IsNullOrEmpty(version))
                {
                    continue;
                }

                version = StripMcPrefix(version, parsed.Info.McVersion);
                parsed.Info.Loader = pair.Value;
                parsed.Info.LoaderVersion = version;
                break;
            }

            JNode files = json["files"];
            if (files != null && files.Type == JNodeType.Array)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    JNode file = files.Get(i);
                    if (string.Equals(JsonFields.String(file["env"], "client"), "unsupported", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string path = JsonFields.String(file, "path");
                    if (!IsSafeRelative(path ?? string.Empty))
                    {
                        throw new InvalidOperationException(
                            string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, path));
                    }

                    var reference = new PackFileRef
                    {
                        Path = path,
                        Sha1 = JsonFields.String(file["hashes"], "sha1"),
                        Sha512 = JsonFields.String(file["hashes"], "sha512"),
                        Size = JsonFields.Long(file, "fileSize", -1),
                    };
                    JNode downloads = file["downloads"];
                    if (downloads != null && downloads.Type == JNodeType.Array)
                    {
                        for (int d = 0; d < downloads.Count; d++)
                        {
                            JNode url = downloads.Get(d);
                            if (url != null && url.Type == JNodeType.String)
                            {
                                reference.Downloads.Add(url.AsString());
                            }
                        }
                    }

                    if (reference.Downloads.Count == 0)
                    {
                        throw new InvalidOperationException(
                            string.Format(CultureInfo.CurrentCulture, L.Content.Pack.NoDownloadUrl, path));
                    }

                    parsed.Files.Add(reference);
                }
            }

            return parsed;
        }

        private static ParsedPack ParseCurseForge(ZipArchive zip, string prefix, JNode json)
        {
            var parsed = new ParsedPack
            {
                EntryPrefix = prefix,
                Info = new ModpackInfo
                {
                    Format = ModpackFormat.CurseForge,
                    Name = JsonFields.String(json, "name"),
                    Version = JsonFields.String(json, "version"),
                    Author = JsonFields.String(json, "author"),
                },
            };

            parsed.Info.McVersion = JsonFields.String(json["minecraft"], "version");
            if (string.IsNullOrEmpty(parsed.Info.McVersion))
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            JNode loaders = json["minecraft"] == null ? null : json["minecraft"]["modLoaders"];
            if (loaders != null && loaders.Type == JNodeType.Array)
            {
                JNode chosen = null;
                for (int i = 0; i < loaders.Count; i++)
                {
                    chosen = loaders.Get(i);
                    JNode primary = chosen["primary"];
                    if (primary != null && primary.Type == JNodeType.Bool && primary.AsBool())
                    {
                        break;
                    }
                }

                string id = chosen == null ? null : JsonFields.String(chosen, "id");
                if (!string.IsNullOrEmpty(id))
                {
                    int dash = id.IndexOf('-');
                    string kind = (dash < 0 ? id : id.Substring(0, dash)).ToLowerInvariant();
                    string version = dash < 0 ? null : id.Substring(dash + 1);
                    switch (kind)
                    {
                        case "forge":
                            parsed.Info.Loader = VersionLoader.Forge;
                            break;
                        case "neoforge":
                            parsed.Info.Loader = VersionLoader.NeoForge;
                            break;
                        case "fabric":
                            parsed.Info.Loader = VersionLoader.Fabric;
                            break;
                        case "quilt":
                            parsed.Info.Loader = VersionLoader.Quilt;
                            break;
                        default:
                            throw new InvalidOperationException(L.Content.Pack.Invalid);
                    }

                    parsed.Info.LoaderVersion = StripMcPrefix(version, parsed.Info.McVersion);
                }
            }

            JNode files = json["files"];
            if (files != null && files.Type == JNodeType.Array)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    JNode file = files.Get(i);
                    string projectId = CurseForgeProvider.IdOf(file, "projectID");
                    string fileId = CurseForgeProvider.IdOf(file, "fileID");
                    if (string.IsNullOrEmpty(projectId) || string.IsNullOrEmpty(fileId))
                    {
                        continue;
                    }

                    parsed.Files.Add(new PackFileRef
                    {
                        ProjectId = projectId,
                        FileId = fileId,
                        Required = JsonFields.Bool(file, "required", true),
                    });
                }
            }

            string overrides = JsonFields.String(json, "overrides") ?? "overrides";
            overrides = NormalizePath(overrides).Trim('/');
            if (!IsSafeRelative(overrides))
            {
                throw new InvalidOperationException(
                    string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, overrides));
            }

            parsed.OverridePrefixes.Add(prefix + overrides + "/");
            return parsed;
        }

        private static readonly KeyValuePair<string, VersionLoader>[] LoaderKeys =
        {
            new KeyValuePair<string, VersionLoader>("neoforge", VersionLoader.NeoForge),
            new KeyValuePair<string, VersionLoader>("forge", VersionLoader.Forge),
            new KeyValuePair<string, VersionLoader>("fabric-loader", VersionLoader.Fabric),
            new KeyValuePair<string, VersionLoader>("quilt-loader", VersionLoader.Quilt),
        };

        private static string StripMcPrefix(string version, string mcVersion)
        {
            if (version != null && mcVersion != null && version.StartsWith(mcVersion + "-", StringComparison.Ordinal))
            {
                return version.Substring(mcVersion.Length + 1);
            }

            return version;
        }

        private static JNode ReadEntryJson(ZipArchiveEntry entry)
        {
            if (entry == null || entry.Length > MaxManifestBytes)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            byte[] raw;
            using (Stream stream = entry.Open())
            using (var memory = new MemoryStream())
            {
                var buffer = new byte[16384];
                int total = 0;
                while (true)
                {
                    int toRead = Math.Min(buffer.Length, MaxManifestBytes + 1 - total);
                    int read = stream.Read(buffer, 0, toRead);
                    if (read <= 0)
                    {
                        break;
                    }

                    total += read;
                    if (total > MaxManifestBytes)
                    {
                        throw new InvalidOperationException(L.Content.Pack.Invalid);
                    }

                    memory.Write(buffer, 0, read);
                }

                raw = memory.ToArray();
            }

            string text;
            using (var ms = new MemoryStream(raw))
            using (var reader = new StreamReader(ms))
            {
                text = reader.ReadToEnd();
            }

            JNode json = JNode.Parse(text);
            if (json == null || json.Type != JNodeType.Object)
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            return json;
        }

        private static readonly HashSet<string> ReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        internal static bool IsSafeRelative(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string normalized = NormalizePath(path);
            if (normalized.StartsWith("/", StringComparison.Ordinal))
            {
                return false;
            }

            string[] segments = normalized.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (!IsSafeSegment(segments[i]))
                {
                    return false;
                }
            }

            return true;
        }

        internal static bool IsSafeFileName(string fileName)
        {
            return !string.IsNullOrEmpty(fileName)
                && fileName.IndexOf('/') < 0
                && fileName.IndexOf('\\') < 0
                && IsSafeSegment(fileName);
        }

        private static bool IsSafeSegment(string segment)
        {
            if (segment.Length == 0
                || segment == "."
                || segment == ".."
                || segment.EndsWith(".", StringComparison.Ordinal)
                || segment.EndsWith(" ", StringComparison.Ordinal))
            {
                return false;
            }

            int dot = segment.IndexOf('.');
            string stem = dot < 0 ? segment : segment.Substring(0, dot);
            if (ReservedNames.Contains(stem))
            {
                return false;
            }

            for (int i = 0; i < segment.Length; i++)
            {
                char c = segment[i];
                if (c < 32 || c == '<' || c == '>' || c == ':' || c == '"' || c == '|' || c == '?' || c == '*')
                {
                    return false;
                }
            }

            return true;
        }

        private static string NormalizePath(string path)
        {
            return path.Replace('\\', '/');
        }

        private sealed class PackCommit
        {
            internal string FinalPath;
            internal string BackupPath;
            internal bool HadOriginal;
            internal bool Installed;
        }

        private sealed class PackDownload
        {
            internal string Path;
            internal readonly List<string> Urls = new List<string>();
            internal string Sha1;
            internal string Sha512;
            internal long Size;
            internal string DisplayName;
        }

        private sealed class PackFileRef
        {
            internal string Path;
            internal readonly List<string> Downloads = new List<string>();
            internal string Sha1;
            internal string Sha512;
            internal long Size;
            internal string ProjectId;
            internal string FileId;
            internal bool Required = true;
        }

        private sealed class ParsedPack
        {
            internal ModpackInfo Info;
            internal string EntryPrefix = string.Empty;
            internal long OverrideUncompressedBytes;
            internal readonly List<PackFileRef> Files = new List<PackFileRef>();
            internal readonly List<string> OverridePrefixes = new List<string>();
        }
    }
}
