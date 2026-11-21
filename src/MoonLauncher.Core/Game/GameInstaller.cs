using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Game
{
    public sealed class InstallProgress
    {
        public string Stage { get; internal set; }
        public double Ratio { get; internal set; }
        public int CompletedItems { get; internal set; }
        public int TotalItems { get; internal set; }
    }

    // 原版安装依次处理 version json、client jar、libraries 与 natives、asset index 与 assets
    public sealed class GameInstaller
    {
        private const double ManifestEnd = 0.02;
        private const double VersionJsonEnd = 0.06;
        private const double ClientEnd = 0.16;
        private const double LibrariesEnd = 0.56;
        private const double AssetIndexEnd = 0.64;

        private static readonly string[] NativeExtensions = { ".dll", ".so", ".dylib", ".jnilib" };

        private readonly IHttpClient _http;
        private readonly RacingDownloader _downloader;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private readonly string _gameDir;
        private readonly VersionList _versionList;

        public GameInstaller(IHttpClient http, RacingDownloader downloader, string gameDir)
            : this(http, downloader, gameDir, null)
        {
        }

        public GameInstaller(IHttpClient http, RacingDownloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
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
            _downloader = downloader;
            _settings = settings;
            _gameDir = Path.GetFullPath(gameDir);
            _versionList = new VersionList(http, settings, downloader);
        }

        public async Task InstallAsync(string versionId, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            var repo = new GameRepo(_gameDir);
            Report(progress, L.Game.StageManifest, 0, 0, 0);
            List<VersionEntry> entries = await _versionList.FetchAsync(cancellationToken).ConfigureAwait(false);
            VersionEntry entry = VersionList.FindById(entries, versionId);
            if (entry == null)
            {
                throw new InvalidOperationException(L.Game.VersionNotFound + " (" + versionId + ")");
            }

            Report(progress, L.Game.StageVersionJson, ManifestEnd, 0, 0);
            string jsonText = await GetStringFirstWorking(
                MirrorUrls.SamePathOnManifestMirrors(entry.Url, _settings), cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(entry.Sha1)
                && !string.Equals(FileHash.Sha1Hex(System.Text.Encoding.UTF8.GetBytes(jsonText)), entry.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException(L.Game.ChecksumMismatch + " (" + versionId + ".json)");
            }

            JNode json = JNode.Parse(jsonText);
            string versionDir = repo.VersionDir(versionId);
            bool dirExisted = Directory.Exists(versionDir);
            try
            {
                Directory.CreateDirectory(versionDir);
                File.WriteAllText(repo.VersionJsonPath(versionId), jsonText);
                var info = VersionInfo.FromJson(versionId, json);

                Report(progress, L.Game.StageClient, VersionJsonEnd, 0, 0);
                await InstallClientJar(repo, json, versionId, progress, cancellationToken).ConfigureAwait(false);

                Report(progress, L.Game.StageLibraries, ClientEnd, 0, 0);
                await InstallLibraries(repo, info, progress, cancellationToken).ConfigureAwait(false);

                Report(progress, L.Game.StageNatives, LibrariesEnd, 0, 0);
                ExtractNatives(repo, info);
                Report(progress, L.Game.StageNatives, AssetIndexEnd - 0.04, 1, 1);

                Report(progress, L.Game.StageAssetIndex, AssetIndexEnd - 0.04, 0, 0);
                JNode assetIndex = await InstallAssetIndex(repo, json, progress, cancellationToken).ConfigureAwait(false);

                Report(progress, L.Game.StageAssets, AssetIndexEnd, 0, 0);
                await InstallAssets(repo, assetIndex, progress, cancellationToken).ConfigureAwait(false);
                Report(progress, L.Game.StageAssets, 1, 1, 1);
            }
            catch
            {
                if (!dirExisted)
                {
                    TryDeleteDir(versionDir);
                }

                throw;
            }
        }

        private async Task InstallClientJar(GameRepo repo, JNode json, string versionId, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            JNode client = JsonFields.Nav(JsonFields.Nav(json, "downloads"), "client");
            if (client == null)
            {
                return;
            }

            var file = RemoteFile.Create(
                repo.VersionJarPath(versionId),
                JsonFields.String(client, "sha1"),
                JsonFields.Long(client, "size", -1),
                MirrorUrls.SamePathOnManifestMirrors(JsonFields.String(client, "url"), _settings));
            await DownloadIfNeeded(file, progress, L.Game.StageClient, VersionJsonEnd, ClientEnd, 0, 1, cancellationToken).ConfigureAwait(false);
        }

        // 加载器安装复用：写 inheritsFrom 版本 json 后只补 libraries，jar 与资源已由原版安装负责
        internal async Task InstallLoaderLibrariesAsync(VersionInfo info, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            var repo = new GameRepo(_gameDir);
            await InstallLibraries(repo, info, progress, cancellationToken).ConfigureAwait(false);
        }

        private async Task InstallLibraries(GameRepo repo, VersionInfo info, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            var files = new List<RemoteFile>();
            for (int i = 0; i < info.Libraries.Count; i++)
            {
                Library lib = info.Libraries[i];
                if (!lib.IsNative)
                {
                    RemoteFile artifact = lib.MainArtifact(repo.LibrariesDir);
                    if (artifact != null && artifact.Urls.Count > 0 && !IsEmbeddedArtifactPresent(lib, artifact))
                    {
                        files.Add(artifact);
                    }
                }
                else if (lib.IsLegacyNative)
                {
                    // 旧格式原生库先下载，解压放在下一阶段
                    RemoteFile artifact = lib.NativeArtifact(repo.LibrariesDir);
                    if (artifact != null && artifact.Urls.Count > 0)
                    {
                        files.Add(artifact);
                    }
                }
                else
                {
                    // 1.19+：原生 jar 就是主构件
                    RemoteFile artifact = lib.MainArtifact(repo.LibrariesDir);
                    if (artifact != null && artifact.Urls.Count > 0)
                    {
                        files.Add(artifact);
                    }
                }
            }

            await DownloadFiles(files, progress, L.Game.StageLibraries, ClientEnd, LibrariesEnd, cancellationToken).ConfigureAwait(false);
        }

        private async Task DownloadFiles(List<RemoteFile> files, IProgress<InstallProgress> progress, string stage, double from, double to, CancellationToken cancellationToken)
        {
            int threads = _settings == null ? 8 : Math.Max(1, Math.Min(32, _settings.GetInt("download.threads", 8)));
            int next = -1;
            var workers = new List<Task>();
            for (int i = 0; i < Math.Min(threads, files.Count); i++)
            {
                workers.Add(Task.Run(async () =>
                {
                    while (true)
                    {
                        int index = Interlocked.Increment(ref next);
                        if (index >= files.Count)
                        {
                            return;
                        }

                        await DownloadIfNeeded(files[index], progress, stage, from, to, index, files.Count, cancellationToken).ConfigureAwait(false);
                    }
                }));
            }

            await Task.WhenAll(workers).ConfigureAwait(false);
        }

        // 加载器安装器内嵌构件的 downloads.artifact.url 是空串；文件已随安装器解压落盘，缺了才走下载
        private static bool IsEmbeddedArtifactPresent(Library lib, RemoteFile artifact)
        {
            string url = JsonFields.String(JsonFields.Nav(JsonFields.Nav(lib.Json, "downloads"), "artifact"), "url");
            return url != null && url.Length == 0 && File.Exists(artifact.LocalPath);
        }

        private void ExtractNatives(GameRepo repo, VersionInfo info)
        {
            string nativesDir = repo.NativesDir(info.Id);
            Directory.CreateDirectory(nativesDir);
            for (int i = 0; i < info.Libraries.Count; i++)
            {
                Library lib = info.Libraries[i];
                if (!lib.IsNative)
                {
                    continue;
                }

                RemoteFile artifact = lib.IsLegacyNative ? lib.NativeArtifact(repo.LibrariesDir) : lib.MainArtifact(repo.LibrariesDir);
                if (artifact == null || !File.Exists(artifact.LocalPath))
                {
                    Log.Warn("native jar missing: " + (lib.Name ?? "?"));
                    continue;
                }

                var excludes = new List<string>();
                JNode excludeNode = JsonFields.Nav(JsonFields.Nav(lib.Json, "extract"), "exclude");
                if (excludeNode != null && excludeNode.Type == JNodeType.Array)
                {
                    for (int j = 0; j < excludeNode.Count; j++)
                    {
                        JNode item = excludeNode.Get(j);
                        if (item != null && item.Type == JNodeType.String)
                        {
                            excludes.Add(item.AsString());
                        }
                    }
                }

                try
                {
                    using (var stream = new FileStream(artifact.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (entry.Length == 0 && string.IsNullOrEmpty(entry.Name))
                            {
                                continue;
                            }

                            string name = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                            if (name.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                            {
                                continue;
                            }

                            if (IsExcluded(name, excludes))
                            {
                                continue;
                            }

                            string extension = Path.GetExtension(name).ToLowerInvariant();
                            bool isNative = false;
                            for (int j = 0; j < NativeExtensions.Length; j++)
                            {
                                if (extension == NativeExtensions[j])
                                {
                                    isNative = true;
                                    break;
                                }
                            }

                            if (!isNative)
                            {
                                continue;
                            }

                            string target = Path.Combine(nativesDir, Path.GetFileName(name));
                            using (var input = entry.Open())
                            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
                            {
                                input.CopyTo(output);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("extract natives failed " + artifact.LocalPath + ": " + ex.Message);
                }
            }
        }

        private async Task<JNode> InstallAssetIndex(GameRepo repo, JNode json, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            JNode assetIndex = JsonFields.Nav(json, "assetIndex");
            string url = JsonFields.String(assetIndex, "url");
            string id = JsonFields.String(assetIndex, "id");
            if (url == null || id == null)
            {
                return null;
            }

            string path = Path.Combine(repo.AssetsDir, "indexes", id + ".json");
            var file = RemoteFile.Create(
                path,
                JsonFields.String(assetIndex, "sha1"),
                JsonFields.Long(assetIndex, "size", -1),
                MirrorUrls.SamePathOnManifestMirrors(url, _settings));
            await DownloadIfNeeded(file, progress, L.Game.StageAssetIndex, LibrariesEnd + 0.04, AssetIndexEnd, 0, 1, cancellationToken).ConfigureAwait(false);
            return JNode.Parse(File.ReadAllText(path));
        }

        private async Task InstallAssets(GameRepo repo, JNode assetIndex, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
        {
            JNode objects = JsonFields.Nav(assetIndex, "objects");
            if (objects == null || objects.Type != JNodeType.Object || objects.Count == 0)
            {
                return;
            }

            var files = new List<RemoteFile>();
            foreach (var pair in objects.Properties())
            {
                if (pair.Value == null)
                {
                    continue;
                }

                string hash = JsonFields.String(pair.Value, "hash");
                if (string.IsNullOrEmpty(hash) || hash.Length < 2)
                {
                    continue;
                }

                files.Add(RemoteFile.Create(
                    Path.Combine(repo.AssetsDir, "objects", hash.Substring(0, 2), hash),
                    hash,
                    JsonFields.Long(pair.Value, "size", -1),
                    MirrorUrls.AssetUrls(hash, _settings)));
            }

            await DownloadFiles(files, progress, L.Game.StageAssets, AssetIndexEnd, 1, cancellationToken).ConfigureAwait(false);
        }

        private async Task<string> GetStringFirstWorking(IList<string> urls, CancellationToken cancellationToken)
        {
            Exception lastError = null;
            foreach (string url in urls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await _http.GetStringAsync(url).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw new IOException(L.Http.AllSourcesFailed, lastError);
        }

        private async Task DownloadIfNeeded(RemoteFile file, IProgress<InstallProgress> progress, string stage, double from, double to, int index, int total, CancellationToken cancellationToken)
        {
            int divisor = Math.Max(1, total);
            if (FileHash.Matches(file.LocalPath, file.Sha1, file.Size))
            {
                Report(progress, stage, from + (to - from) * (index + 1) / divisor, index + 1, total);
                return;
            }

            // 本地已有且无从校验：安装器落盘文件（旧版 Forge universal）不重复下载
            if (string.IsNullOrEmpty(file.Sha1) && file.Size < 0 && File.Exists(file.LocalPath))
            {
                Report(progress, stage, from + (to - from) * (index + 1) / divisor, index + 1, total);
                return;
            }

            if (file.Urls.Count == 0)
            {
                throw new IOException(L.Game.NoDownloadSource + " (" + Path.GetFileName(file.LocalPath) + ")");
            }

            if (!string.IsNullOrEmpty(file.Sha1) || file.Size >= 0)
            {
                await _downloader.DownloadAsync(file.Urls, file.LocalPath, file.Sha1, file.Size, null, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _downloader.DownloadAsync(file.Urls, file.LocalPath, null, cancellationToken).ConfigureAwait(false);
            }

            Report(progress, stage, from + (to - from) * (index + 1) / divisor, index + 1, total);
        }

        private static bool IsExcluded(string name, List<string> excludes)
        {
            if (name.StartsWith("META-INF", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            for (int i = 0; i < excludes.Count; i++)
            {
                if (name.StartsWith(excludes[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void Report(IProgress<InstallProgress> progress, string stage, double ratio, int done, int total)
        {
            if (progress == null)
            {
                return;
            }

            progress.Report(new InstallProgress
            {
                Stage = stage,
                Ratio = ratio,
                CompletedItems = done,
                TotalItems = total,
            });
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

        private static void TryDeleteDir(string path)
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
    }
}
