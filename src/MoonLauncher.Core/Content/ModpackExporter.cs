using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;

namespace MoonLauncher.Core.Content
{
    // 导出 Modrinth 格式 .mrpack：能在 Modrinth 按 sha1 查到的 mods / resourcepacks 只写下载地址，
    // 查不到的（自制 Mod、配置等）打进 overrides/
    public sealed class ModpackExporter
    {
        private readonly GameRepo _repo;
        private readonly ModrinthProvider _modrinth;
        private readonly MoonLauncher.Core.Settings.Settings _settings;

        public ModpackExporter(GameRepo repo, ModrinthProvider modrinth, MoonLauncher.Core.Settings.Settings settings)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (modrinth == null)
            {
                throw new ArgumentNullException("modrinth");
            }

            _repo = repo;
            _modrinth = modrinth;
            _settings = settings;
        }

        public async Task<MrpackExportResult> ExportMrpackAsync(string versionId, ModpackInfo info, string outputPath, IProgress<string> progress, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            if (info == null)
            {
                throw new ArgumentNullException("info");
            }

            if (string.IsNullOrEmpty(outputPath))
            {
                throw new ArgumentNullException("outputPath");
            }

            cancellationToken.ThrowIfCancellationRequested();
            InstalledVersion target = FindVersion(versionId);
            if (target == null)
            {
                throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, L.Content.Pack.TargetMissing, versionId));
            }

            // 收集文件：相对游戏目录路径（mods/、resourcepacks/、config/，/ 分隔）
            List<string> collected = Collect(target);

            // 算哈希并在 Modrinth 查下载地址；查询失败不中止导出，全部进 overrides
            var hashes = new Dictionary<string, KeyValuePair<string, long>>(StringComparer.OrdinalIgnoreCase);
            foreach (string relative in collected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string full = FullPath(target, relative);
                try
                {
                    hashes[relative] = new KeyValuePair<string, long>(
                        FileHash.Sha1File(full).ToLowerInvariant(),
                        new FileInfo(full).Length);
                }
                catch (Exception ex)
                {
                    Log.Warn("hash failed for " + relative + ": " + ex.Message);
                }
            }

            Dictionary<string, JNode> found = new Dictionary<string, JNode>(StringComparer.OrdinalIgnoreCase);
            if (hashes.Count > 0)
            {
                var sha1s = new List<string>();
                foreach (KeyValuePair<string, long> pair in hashes.Values)
                {
                    sha1s.Add(pair.Key);
                }

                try
                {
                    found = await _modrinth.LookupFilesBySha1Async(sha1s, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    Log.Warn("modrinth hash lookup failed, everything goes to overrides: " + ex.Message);
                }
            }

            var files = JNode.CreateArray();
            var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string relative in collected)
            {
                KeyValuePair<string, long> pair;
                JNode version;
                if (!hashes.TryGetValue(relative, out pair) || !found.TryGetValue(pair.Key, out version))
                {
                    continue;
                }

                string url = FindFileUrl(version, pair.Key);
                if (string.IsNullOrEmpty(url))
                {
                    continue;
                }

                var file = JNode.CreateObject();
                file["path"] = JNode.CreateString(relative);
                var hashNode = JNode.CreateObject();
                hashNode["sha1"] = JNode.CreateString(pair.Key);
                hashNode["sha512"] = JNode.CreateString(FileHash.Sha512File(FullPath(target, relative)).ToLowerInvariant());
                file["hashes"] = hashNode;
                var env = JNode.CreateObject();
                env["client"] = JNode.CreateString("required");
                env["server"] = JNode.CreateString("required");
                file["env"] = env;
                var downloads = JNode.CreateArray();
                downloads.Add(JNode.CreateString(url));
                file["downloads"] = downloads;
                file["fileSize"] = JNode.CreateNumber(pair.Value);
                files.Add(file);
                referenced.Add(relative);
            }

            var dependencies = JNode.CreateObject();
            dependencies["minecraft"] = JNode.CreateString(info.McVersion ?? target.McVersion ?? target.Id);
            VersionLoader effectiveLoader = info.Loader != VersionLoader.Vanilla ? info.Loader : target.Loader;
            string loaderKey = LoaderDependencyKey(effectiveLoader);
            string loaderVersion = !string.IsNullOrEmpty(info.LoaderVersion)
                ? info.LoaderVersion
                : (effectiveLoader == VersionLoader.Vanilla
                    ? null
                    : ModpackImporter.GetInstalledLoaderVersion(_repo, target, effectiveLoader));
            if (loaderKey != null && !string.IsNullOrEmpty(loaderVersion))
            {
                dependencies[loaderKey] = JNode.CreateString(loaderVersion);
            }

            var index = JNode.CreateObject();
            index["formatVersion"] = JNode.CreateNumber(1);
            index["game"] = JNode.CreateString("minecraft");
            index["versionId"] = JNode.CreateString(string.IsNullOrWhiteSpace(info.Version) ? "1.0.0" : info.Version.Trim());
            index["name"] = JNode.CreateString(string.IsNullOrWhiteSpace(info.Name) ? versionId : info.Name.Trim());
            index["summary"] = JNode.CreateString(info.Summary ?? string.Empty);
            index["files"] = files;
            index["dependencies"] = dependencies;

            var overrides = new List<string>();
            foreach (string relative in collected)
            {
                if (!referenced.Contains(relative))
                {
                    overrides.Add(relative);
                }
            }

            WritePack(outputPath, index, target, overrides, cancellationToken);

            if (progress != null)
            {
                progress.Report(string.Format(CultureInfo.CurrentCulture, L.Content.Export.Done, referenced.Count, overrides.Count));
            }

            Log.Info("mrpack exported: " + outputPath);
            return new MrpackExportResult
            {
                ReferencedFiles = referenced.Count,
                OverriddenFiles = overrides.Count,
                OutputPath = outputPath,
            };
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

        private string Isolation()
        {
            return _settings == null ? ContentDirs.DefaultIsolation : _settings.GetString("launch.isolation", ContentDirs.DefaultIsolation);
        }

        private List<string> Collect(InstalledVersion target)
        {
            var list = new List<string>();
            string isolation = Isolation();
            CollectFiles(ContentDirs.GetModsDir(_repo, target.Id, target.Loader, isolation), "mods", false, list);
            CollectFiles(ContentDirs.GetResourcePacksDir(_repo, target.Id, target.Loader, isolation), "resourcepacks", false, list);
            CollectFiles(ContentDirs.GetShaderPacksDir(_repo, target.Id, target.Loader, isolation), "shaderpacks", false, list);
            CollectFiles(ContentDirs.GetConfigDir(_repo, target.Id, target.Loader, isolation), "config", true, list);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        private static void CollectFiles(string dir, string prefix, bool recursive, List<string> list)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(dir);
            }
            catch (Exception ex)
            {
                Log.Warn("collect files failed in " + dir + ": " + ex.Message);
                return;
            }

            foreach (string file in files)
            {
                list.Add(prefix + "/" + Path.GetFileName(file));
            }

            if (!recursive)
            {
                return;
            }

            foreach (string sub in Directory.GetDirectories(dir))
            {
                string name = Path.GetFileName(sub);
                if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                CollectFiles(sub, prefix + "/" + name, true, list);
            }
        }

        private string FullPath(InstalledVersion target, string relative)
        {
            string gameDir = ContentDirs.GetGameDir(_repo, target.Id, target.Loader, Isolation());
            return Path.Combine(gameDir, relative.Replace('/', Path.DirectorySeparatorChar));
        }

        private static string FindFileUrl(JNode version, string sha1)
        {
            JNode files = version == null ? null : version["files"];
            if (files == null || files.Type != JNodeType.Array)
            {
                return null;
            }

            for (int i = 0; i < files.Count; i++)
            {
                JNode file = files.Get(i);
                string fileSha1 = JsonFields.String(file["hashes"], "sha1");
                if (string.Equals(fileSha1, sha1, StringComparison.OrdinalIgnoreCase))
                {
                    return JsonFields.String(file, "url");
                }
            }

            return null;
        }

        private static string LoaderDependencyKey(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return "forge";
                case VersionLoader.NeoForge:
                    return "neoforge";
                case VersionLoader.Fabric:
                    return "fabric-loader";
                case VersionLoader.Quilt:
                    return "quilt-loader";
                default:
                    return null;
            }
        }

        private void WritePack(string outputPath, JNode index, InstalledVersion target, List<string> overrides, CancellationToken cancellationToken)
        {
            string fullPath = Path.GetFullPath(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            string tempPath = fullPath + ".tmp";
            try
            {
                // ns2.0 的 ZipArchive 条目名只支持 UTF-8，非 UTF-8 命名的文件会乱码
                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry indexEntry = zip.CreateEntry("modrinth.index.json");
                    using (var writer = new StreamWriter(indexEntry.Open()))
                    {
                        writer.Write(index.Serialize());
                    }

                    foreach (string relative in overrides)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        ZipArchiveEntry entry = zip.CreateEntry("overrides/" + relative);
                        using (var source = new FileStream(FullPath(target, relative), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var destination = entry.Open())
                        {
                            source.CopyTo(destination);
                        }
                    }
                }

                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }

                File.Move(tempPath, fullPath);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                }

                throw;
            }
        }
    }
}
