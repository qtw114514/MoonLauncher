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
                    foreach (string name in IconEntryNames)
                    {
                        ZipArchiveEntry entry = zip.GetEntry(name);
                        if (entry == null)
                        {
                            continue;
                        }

                        byte[] bytes;
                        using (Stream stream = entry.Open())
                        using (var memory = new MemoryStream())
                        {
                            stream.CopyTo(memory);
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

        // 目标版本缺失、原版或加载器不满足时抛 InvalidOperationException（对应词条），UI 据此引导安装
        // fileProgress 按包内文件数报 0-1 比例；progress 是阶段文案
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

            if (!string.IsNullOrEmpty(info.McVersion) && !_repo.IsInstalled(info.McVersion))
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
                int downloaded;
                if (info.Format == ModpackFormat.Modrinth)
                {
                    downloaded = await DownloadModrinthFilesAsync(parsed.Files, target, stagingDir, progress, checkpoint, fileProgress, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    downloaded = await DownloadCurseForgeFilesAsync(parsed.Files, target, stagingDir, progress, checkpoint, fileProgress, cancellationToken).ConfigureAwait(false);
                }

                if (progress != null)
                {
                    progress.Report(L.Content.Pack.StageExtract);
                }

                int overridden = ExtractOverrides(packPath, parsed, target, stagingDir, cancellationToken);
                List<string> previousManaged = ReadManagedFiles(targetVersionId);
                CommitStagedFiles(stagingDir, previousManaged, targetVersionId);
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
                string parentPath = string.IsNullOrEmpty(parent) ? null : repo.VersionJsonPath(parent);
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
                default:
                    return false;
            }
        }

        private string Isolation()
        {
            return _settings == null ? ContentDirs.DefaultIsolation : _settings.GetString("launch.isolation", ContentDirs.DefaultIsolation);
        }

        private string GetInstanceGameDir(InstalledVersion target)
        {
            return ContentDirs.GetGameDir(_repo, target.Id, target.Loader, Isolation());
        }

        private string GetModsDir(InstalledVersion target)
        {
            return ContentDirs.GetModsDir(_repo, target.Id, target.Loader, Isolation());
        }

        private int ExtractOverrides(string packPath, ParsedPack parsed, InstalledVersion targetVersion, string stagingDir, CancellationToken cancellationToken)
        {
            int count = 0;
            using (ZipArchive zip = ZipFile.OpenRead(packPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string fullName = NormalizePath(entry.FullName);
                    if (fullName.Length == 0 || fullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (string prefix in parsed.OverridePrefixes)
                    {
                        if (!fullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string relative = fullName.Substring(prefix.Length);
                        if (!IsSafeRelative(relative))
                        {
                            throw new InvalidOperationException(
                                string.Format(CultureInfo.CurrentCulture, L.Content.Pack.PathUnsafe, fullName));
                        }

                        string target = ToStagingPath(ResolvePackPath(relative, targetVersion), stagingDir);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        entry.ExtractToFile(target, true);
                        count++;
                        break;
                    }
                }
            }

            return count;
        }

        private Task<int> DownloadModrinthFilesAsync(List<PackFileRef> files, InstalledVersion target, string stagingDir, IProgress<string> progress, Action checkpoint, IProgress<double> fileProgress, CancellationToken cancellationToken)
        {
            var downloads = new List<PackDownload>(files.Count);
            foreach (PackFileRef file in files)
            {
                string path = ToStagingPath(ResolvePackPath(file.Path, target), stagingDir);
                var download = new PackDownload
                {
                    Path = path,
                    Sha1 = file.Sha1,
                    Size = file.Size,
                    DisplayName = Path.GetFileName(path),
                };
                download.Urls.AddRange(file.Downloads);
                downloads.Add(download);
            }

            return DownloadFilesAsync(downloads, progress, checkpoint, fileProgress, cancellationToken);
        }

        private async Task<int> DownloadCurseForgeFilesAsync(List<PackFileRef> files, InstalledVersion target, string stagingDir, IProgress<string> progress, Action checkpoint, IProgress<double> fileProgress, CancellationToken cancellationToken)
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
                return 0;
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

                string folder = ResolveCurseForgeFolder(file, entry, classIds, instanceGameDir);
                var download = new PackDownload
                {
                    Path = ToStagingPath(Path.Combine(folder, Path.GetFileName(entry.FileName)), stagingDir),
                    Sha1 = entry.Sha1,
                    Size = entry.Size,
                    DisplayName = entry.FileName,
                };
                download.Urls.Add(entry.Url);
                download.Urls.AddRange(entry.AltUrls);
                downloads.Add(download);
            }

            return await DownloadFilesAsync(downloads, progress, checkpoint, fileProgress, cancellationToken).ConfigureAwait(false);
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

        private async Task<int> DownloadFilesAsync(List<PackDownload> files, IProgress<string> progress, Action checkpoint, IProgress<double> fileProgress, CancellationToken cancellationToken)
        {
            if (files.Count == 0)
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
                foreach (PackDownload file in files)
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
                        file, files.Count, progress, checkpoint, fileProgress, semaphore,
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
                    file.Urls, file.Path, file.Sha1, file.Size, file.DisplayName, checkpoint, cancellationToken).ConfigureAwait(false);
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
            string instanceGameDir = GetInstanceGameDir(target);
            return Path.Combine(instanceGameDir, packPath.Replace('/', Path.DirectorySeparatorChar));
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

        private void CommitStagedFiles(string stagingDir, List<string> previousManaged, string targetVersionId)
        {
            string stagingRoot = Path.GetFullPath(stagingDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string backupDir = Path.Combine(Path.GetDirectoryName(stagingRoot.TrimEnd(Path.DirectorySeparatorChar)), "backup");
            var newRelativeSet = new HashSet<string>(Platform.PlatformInfo.PathComparer);
            var newRelativeList = new List<string>();
            var commits = new List<PackCommit>();
            try
            {
                foreach (string source in Directory.GetFiles(stagingRoot, "*", SearchOption.AllDirectories))
                {
                    string relative = source.Substring(stagingRoot.Length);
                    string normalizedRel = NormalizePath(relative);
                    newRelativeSet.Add(normalizedRel);
                    newRelativeList.Add(normalizedRel);
                    string finalPath = Path.Combine(_repo.GameDir, relative);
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
                    File.Copy(source, finalPath, true);
                }

                if (previousManaged != null)
                {
                    string gameRoot = Path.GetFullPath(_repo.GameDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
                    for (int i = 0; i < previousManaged.Count; i++)
                    {
                        string oldRel = NormalizePath(previousManaged[i]);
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
                WriteManagedFiles(targetVersionId, newRelativeList);
            }
            catch
            {
                Rollback(commits);
                throw;
            }
        }

        private string ManagedFilesPath(string versionId)
        {
            return Path.Combine(_repo.VersionDir(versionId), ".moonlauncher-modpack-files.json");
        }

        private List<string> ReadManagedFiles(string versionId)
        {
            var result = new List<string>();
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
                        string rel = files.Get(i) == null ? null : files.Get(i).AsString();
                        if (!string.IsNullOrEmpty(rel))
                        {
                            result.Add(rel);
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

        private void WriteManagedFiles(string versionId, List<string> managed)
        {
            string path = ManagedFilesPath(versionId);
            string temp = path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var root = JNode.CreateObject();
            var array = JNode.CreateArray();
            for (int i = 0; i < managed.Count; i++)
            {
                array.Add(JNode.CreateString(managed[i]));
            }

            root["files"] = array;
            File.WriteAllText(temp, root.Serialize());
            if (File.Exists(path))
            {
                File.Replace(temp, path, null);
            }
            else
            {
                File.Move(temp, path);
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

        // 多候选与重试由 Downloader 负责；DownloadFailed 的包装与显示名保持不变
        private async Task DownloadWithFallbackAsync(List<string> urls, string path, string sha1, long size, string displayName, Action checkpoint, CancellationToken cancellationToken)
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
                    if (FileHash.Matches(path, sha1, size))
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
                JNode list = _settings.GetNode("packs.installed");
                if (list == null || list.Type != JNodeType.Array)
                {
                    list = JNode.CreateArray();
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

        // ---------------- 解析 ----------------

        private static ParsedPack Parse(ZipArchive zip)
        {
            if (zip.GetEntry("modrinth.index.json") != null)
            {
                return ParseModrinth(zip);
            }

            ZipArchiveEntry manifest = zip.GetEntry("manifest.json");
            if (manifest != null)
            {
                JNode json = ReadEntryJson(manifest);
                if (json != null && string.Equals(JsonFields.String(json, "manifestType"), "minecraftModpack", StringComparison.OrdinalIgnoreCase))
                {
                    return ParseCurseForge(zip, json);
                }
            }

            throw new InvalidOperationException(L.Content.Pack.Invalid);
        }

        private static ParsedPack ParseModrinth(ZipArchive zip)
        {
            JNode json = ReadEntryJson(zip.GetEntry("modrinth.index.json"));
            string game = JsonFields.String(json, "game");
            if (game != null && game != "minecraft")
            {
                throw new InvalidOperationException(L.Content.Pack.Invalid);
            }

            var parsed = new ParsedPack
            {
                Info = new ModpackInfo
                {
                    Format = ModpackFormat.Modrinth,
                    Name = JsonFields.String(json, "name"),
                    Version = JsonFields.String(json, "versionId"),
                    Summary = JsonFields.String(json, "summary"),
                },
            };
            parsed.OverridePrefixes.Add("overrides/");
            parsed.OverridePrefixes.Add("client-overrides/");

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

        private static ParsedPack ParseCurseForge(ZipArchive zip, JNode json)
        {
            var parsed = new ParsedPack
            {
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

            parsed.OverridePrefixes.Add(overrides + "/");
            return parsed;
        }

        private static readonly KeyValuePair<string, VersionLoader>[] LoaderKeys =
        {
            new KeyValuePair<string, VersionLoader>("neoforge", VersionLoader.NeoForge),
            new KeyValuePair<string, VersionLoader>("forge", VersionLoader.Forge),
            new KeyValuePair<string, VersionLoader>("fabric-loader", VersionLoader.Fabric),
            new KeyValuePair<string, VersionLoader>("quilt-loader", VersionLoader.Quilt),
        };

        // 个别清单把加载器版本写成 1.20.1-47.2.0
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
            string text;
            using (var reader = new StreamReader(entry.Open()))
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

        // 越界路径（..、绝对路径、盘符）拒绝导入
        internal static bool IsSafeRelative(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string normalized = NormalizePath(path);
            if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Contains(":"))
            {
                return false;
            }

            foreach (string segment in normalized.Split('/'))
            {
                if (segment == "..")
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
            internal long Size;
            internal string DisplayName;
        }

        private sealed class PackFileRef
        {
            internal string Path;
            internal readonly List<string> Downloads = new List<string>();
            internal string Sha1;
            internal long Size;
            internal string ProjectId;
            internal string FileId;
            internal bool Required = true;
        }

        private sealed class ParsedPack
        {
            internal ModpackInfo Info;
            internal readonly List<PackFileRef> Files = new List<PackFileRef>();
            internal readonly List<string> OverridePrefixes = new List<string>();
        }
    }
}
