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
        public double SpeedBytesPerSecond { get; internal set; }
        public long ReceivedBytes { get; internal set; }
        public long TotalBytes { get; internal set; }
        public string SourceName { get; internal set; }
    }

    public sealed class GameInstaller
    {
        private const double ManifestEnd = 0.02;
        private const double VersionJsonEnd = 0.06;
        private const double ClientEnd = 0.16;
        private const double LibrariesEnd = 0.56;
        private const double AssetIndexEnd = 0.64;

        private readonly IHttpClient _http;
        private readonly Downloader _downloader;
        private readonly DownloadOptions _options;
        private readonly MoonLauncher.Core.Settings.Settings _settings;
        private static readonly object InstallGatesSync = new object();
        private static readonly Dictionary<string, SemaphoreSlim> InstallGates = new Dictionary<string, SemaphoreSlim>(Platform.PlatformInfo.PathComparer);
        private readonly string _gameDir;
        private readonly VersionList _versionList;

        public GameInstaller(IHttpClient http, RacingDownloader racingDownloader, Downloader downloader, string gameDir)
            : this(http, racingDownloader, downloader, gameDir, null)
        {
        }

        public GameInstaller(IHttpClient http, RacingDownloader racingDownloader, Downloader downloader, string gameDir, MoonLauncher.Core.Settings.Settings settings)
        {
            if (http == null)
            {
                throw new ArgumentNullException("http");
            }

            if (racingDownloader == null)
            {
                throw new ArgumentNullException("racingDownloader");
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
            _downloader = downloader.CreateIsolated();
            _options = GameDownloadOptions.Create(settings);
            _settings = settings;
            _gameDir = Path.GetFullPath(gameDir);
            _versionList = new VersionList(http, settings, racingDownloader);
        }

        public Task InstallAsync(string versionId, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint = null)
        {
            return InstallAsync(versionId, null, progress, cancellationToken, checkpoint);
        }

        public async Task InstallAsync(string versionId, string customVersionId, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint = null)
        {
            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            GameRepo.ValidateVersionId(versionId);
            string targetId = InstallService.SanitizeCustomVersionId(customVersionId) ?? versionId;
            GameRepo.ValidateVersionId(targetId);
            SemaphoreSlim gate = InstallGate(_gameDir, targetId);
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var repo = new GameRepo(_gameDir);
                await InstallCoreAsync(versionId, targetId, progress, cancellationToken, checkpoint).ConfigureAwait(false);
                File.WriteAllText(Path.Combine(repo.VersionDir(targetId), GameRepo.CompletionMarker), string.Empty);
                TryDelete(Path.Combine(repo.VersionDir(targetId), GameRepo.InstallingMarker));
            }
            finally
            {
                gate.Release();
            }
        }

        public async Task EnsureVersionFilesAsync(VersionInfo info, IProgress<InstallProgress> progress, CancellationToken cancellationToken, bool verifyExistingContent = true)
        {
            if (info == null)
            {
                throw new ArgumentNullException("info");
            }

            var repo = new GameRepo(_gameDir);
            DownloadOptions options = OptionsFor(null, verifyExistingContent);

            string jarId = info.Chain != null && info.Chain.Count > 0 ? info.Chain[info.Chain.Count - 1] : info.Id;
            if (!GameRepo.IsValidVersionId(jarId))
            {
                throw new InvalidDataException(L.Game.VersionManifestInvalid);
            }

            await InstallGameFilesAsync(repo, info, jarId, progress, options, cancellationToken, verifyExistingContent).ConfigureAwait(false);

            IList<string> repairedVersions = info.Chain;
            if (repairedVersions == null || repairedVersions.Count == 0)
            {
                repairedVersions = new List<string> { info.Id };
            }

            for (int i = 0; i < repairedVersions.Count; i++)
            {
                if (!GameRepo.IsValidVersionId(repairedVersions[i]))
                {
                    continue;
                }

                string versionDir = repo.VersionDir(repairedVersions[i]);
                File.WriteAllText(Path.Combine(versionDir, GameRepo.CompletionMarker), string.Empty);
                TryDelete(Path.Combine(versionDir, GameRepo.InstallingMarker));
            }
        }

        private async Task InstallCoreAsync(string versionId, string targetId, IProgress<InstallProgress> progress, CancellationToken cancellationToken, Action checkpoint)
        {
            var repo = new GameRepo(_gameDir);
            DownloadOptions options = OptionsFor(checkpoint);
            Report(progress, L.Game.StageManifest, 0, 0, 0);
            List<VersionEntry> entries = await _versionList.FetchAsync(cancellationToken).ConfigureAwait(false);
            VersionEntry entry = VersionList.FindById(entries, versionId);
            if (entry == null)
            {
                throw new InvalidOperationException(L.Game.VersionNotFound + " (" + versionId + ")");
            }

            Report(progress, L.Game.StageVersionJson, ManifestEnd, 0, 0);
            string jsonText = await GetStringFirstWorking(
                MirrorUrls.SamePathOnManifestMirrors(entry.Url, _settings), entry.Sha1, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(entry.Sha1)
                && !string.Equals(FileHash.Sha1Hex(System.Text.Encoding.UTF8.GetBytes(jsonText)), entry.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException(L.Game.ChecksumMismatch + " (" + versionId + ".json)");
            }

            JNode json = JNode.Parse(jsonText);
            if (!string.Equals(targetId, versionId, StringComparison.Ordinal))
            {
                json["id"] = JNode.CreateString(targetId);
                json["moonlauncher:mcVersion"] = JNode.CreateString(versionId);
                jsonText = json.Serialize();
            }

            string versionDir = repo.VersionDir(targetId);
            string jsonPath = repo.VersionJsonPath(targetId);
            string tempJsonPath = jsonPath + ".mltmp";
            string installingMarker = Path.Combine(versionDir, GameRepo.InstallingMarker);
            string completionMarker = Path.Combine(versionDir, GameRepo.CompletionMarker);
            bool dirExisted = Directory.Exists(versionDir);
            try
            {
                Directory.CreateDirectory(versionDir);
                TryDelete(completionMarker);
                File.WriteAllText(installingMarker, string.Empty);
                File.WriteAllText(tempJsonPath, jsonText);
                var info = VersionInfo.FromJson(targetId, json);

                await InstallGameFilesAsync(repo, info, targetId, progress, options, cancellationToken, true).ConfigureAwait(false);

                if (File.Exists(jsonPath))
                {
                    File.Replace(tempJsonPath, jsonPath, null);
                }
                else
                {
                    File.Move(tempJsonPath, jsonPath);
                }

                Report(progress, L.Game.StageAssets, 1, 1, 1);
            }
            catch
            {
                TryDelete(tempJsonPath);
                if (!dirExisted)
                {
                    TryDeleteDir(versionDir);
                }

                throw;
            }
        }

        private async Task InstallGameFilesAsync(
            GameRepo repo,
            VersionInfo info,
            string jarId,
            IProgress<InstallProgress> progress,
            DownloadOptions options,
            CancellationToken cancellationToken,
            bool verifyExistingContent)
        {
            IProgress<InstallProgress> monotonic = new MonotonicInstallProgress(progress);
            Report(monotonic, L.Game.StageClient, VersionJsonEnd, 0, 0);

            await Task.WhenAll(
                InstallClientJar(repo, info.Json, jarId, monotonic, options, cancellationToken),
                InstallLibrariesAndNativesAsync(repo, info, monotonic, options, cancellationToken, verifyExistingContent),
                InstallAssetsStageAsync(repo, info, monotonic, options, cancellationToken)).ConfigureAwait(false);
        }

        private async Task InstallLibrariesAndNativesAsync(
            GameRepo repo,
            VersionInfo info,
            IProgress<InstallProgress> progress,
            DownloadOptions options,
            CancellationToken cancellationToken,
            bool verifyExistingContent)
        {
            Report(progress, L.Game.StageLibraries, ClientEnd, 0, 0);
            await InstallLibraries(repo, info, progress, options, cancellationToken).ConfigureAwait(false);
            Report(progress, L.Game.StageNatives, LibrariesEnd, 0, 0);
            ExtractNatives(repo, info, verifyExistingContent);
            Report(progress, L.Game.StageNatives, AssetIndexEnd - 0.04, 1, 1);
        }

        private async Task InstallAssetsStageAsync(
            GameRepo repo,
            VersionInfo info,
            IProgress<InstallProgress> progress,
            DownloadOptions options,
            CancellationToken cancellationToken)
        {
            Report(progress, L.Game.StageAssetIndex, AssetIndexEnd - 0.04, 0, 0);
            JNode assetIndex = await InstallAssetIndex(repo, info.Json, progress, options, cancellationToken).ConfigureAwait(false);
            if (assetIndex != null)
            {
                Report(progress, L.Game.StageAssets, AssetIndexEnd, 0, 0);
                await InstallAssets(repo, assetIndex, info, progress, options, cancellationToken).ConfigureAwait(false);
            }
        }

        private sealed class MonotonicInstallProgress : IProgress<InstallProgress>
        {
            private readonly IProgress<InstallProgress> _inner;
            private readonly object _gate = new object();
            private double _maxRatio;

            public MonotonicInstallProgress(IProgress<InstallProgress> inner)
            {
                _inner = inner;
            }

            public void Report(InstallProgress value)
            {
                if (_inner == null)
                {
                    return;
                }

                lock (_gate)
                {
                    if (value.Ratio < _maxRatio)
                    {
                        value.Ratio = _maxRatio;
                    }
                    else
                    {
                        _maxRatio = value.Ratio;
                    }

                    _inner.Report(value);
                }
            }
        }

        private async Task InstallClientJar(GameRepo repo, JNode json, string versionId, IProgress<InstallProgress> progress, DownloadOptions options, CancellationToken cancellationToken)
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
            await DownloadIfNeeded(file, progress, L.Game.StageClient, VersionJsonEnd, ClientEnd, options, cancellationToken).ConfigureAwait(false);
        }

        internal async Task InstallLoaderLibrariesAsync(VersionInfo info, IProgress<InstallProgress> progress, CancellationToken cancellationToken, DownloadOptions options = null)
        {
            var repo = new GameRepo(_gameDir);
            await InstallLibraries(repo, info, progress, options ?? _options, cancellationToken).ConfigureAwait(false);
        }

        private static SemaphoreSlim InstallGate(string gameDir, string versionId)
        {
            string key = Path.GetFullPath(gameDir) + "\n" + versionId;
            lock (InstallGatesSync)
            {
                SemaphoreSlim gate;
                if (!InstallGates.TryGetValue(key, out gate))
                {
                    gate = new SemaphoreSlim(1, 1);
                    InstallGates[key] = gate;
                }

                return gate;
            }
        }

        private DownloadOptions OptionsFor(Action checkpoint, bool verifyExistingContent = true)
        {
            if (checkpoint == null && verifyExistingContent)
            {
                return _options;
            }

            DownloadOptions options = GameDownloadOptions.Create(_settings);
            options.Checkpoint = checkpoint;
            options.VerifyExistingContent = verifyExistingContent;
            return options;
        }

        private async Task InstallLibraries(GameRepo repo, VersionInfo info, IProgress<InstallProgress> progress, DownloadOptions options, CancellationToken cancellationToken)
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
                else if (lib.IsNativeForCurrentPlatform)
                {
                    // 1.19+：原生 jar 就是主构件；其他架构的 native 不下载
                    RemoteFile artifact = lib.MainArtifact(repo.LibrariesDir);
                    if (artifact != null && artifact.Urls.Count > 0)
                    {
                        files.Add(artifact);
                    }
                }
            }

            await DownloadFiles(files, progress, L.Game.StageLibraries, ClientEnd, LibrariesEnd, options, cancellationToken).ConfigureAwait(false);
        }

        private async Task DownloadFiles(List<RemoteFile> files, IProgress<InstallProgress> progress, string stage, double from, double to, DownloadOptions options, CancellationToken cancellationToken)
        {
            if (files.Count == 0)
            {
                return;
            }

            var items = new List<DownloadItem>();
            foreach (RemoteFile file in files)
            {
                DownloadItem item = GameDownloadOptions.ToItem(file);
                if (item.Urls.Count == 0 && !item.IsValid(true, options == null || options.VerifyExistingContent))
                {
                    throw new IOException(L.Game.NoDownloadSource + " (" + Path.GetFileName(item.LocalPath) + ")");
                }

                items.Add(item);
            }

            double lastRatio = from;
            Action<DownloadProgress> onProgress = p =>
            {
                double ratio = p.TotalBytes > 0
                    ? from + (to - from) * Math.Min(1.0, (double)p.ReceivedBytes / p.TotalBytes)
                    : from;
                lastRatio = ratio;
                Report(progress, stage, ratio, 0, files.Count, p);
            };
            DownloadOptions stagedOptions = WithOfflineStage(options, progress, stage, () => lastRatio, files.Count);
            Downloader downloader = _downloader.CreateIsolated();
            downloader.ProgressChanged += onProgress;
            try
            {
                await downloader.RunAsync(items, stagedOptions, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                downloader.ProgressChanged -= onProgress;
            }

            Report(progress, stage, to, files.Count, files.Count);
        }

        private static bool IsEmbeddedArtifactPresent(Library lib, RemoteFile artifact)
        {
            string url = JsonFields.String(JsonFields.Nav(JsonFields.Nav(lib.Json, "downloads"), "artifact"), "url");
            return url != null && url.Length == 0 && File.Exists(artifact.LocalPath);
        }

        private void ExtractNatives(GameRepo repo, VersionInfo info, bool force = true)
        {
            NativesExtractor.EnsureCurrentPlatform(repo, info, force);
        }

        private async Task<JNode> InstallAssetIndex(GameRepo repo, JNode json, IProgress<InstallProgress> progress, DownloadOptions options, CancellationToken cancellationToken)
        {
            JNode assetIndex = JsonFields.Nav(json, "assetIndex");
            string url = JsonFields.String(assetIndex, "url");
            string id = JsonFields.String(assetIndex, "id");
            if (url == null || id == null)
            {
                return null;
            }

            string indexesDir = Path.Combine(repo.AssetsDir, "indexes");
            string path = RemoteFile.CombineWithinRoot(indexesDir, id + ".json", "asset index");
            var file = RemoteFile.Create(
                path,
                JsonFields.String(assetIndex, "sha1"),
                JsonFields.Long(assetIndex, "size", -1),
                MirrorUrls.SamePathOnManifestMirrors(url, _settings));
            await DownloadIfNeeded(file, progress, L.Game.StageAssetIndex, AssetIndexEnd - 0.04, AssetIndexEnd, options, cancellationToken).ConfigureAwait(false);
            return JNode.Parse(File.ReadAllText(path));
        }

        private async Task InstallAssets(GameRepo repo, JNode assetIndex, VersionInfo info, IProgress<InstallProgress> progress, DownloadOptions options, CancellationToken cancellationToken)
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

                string objectsDir = Path.Combine(repo.AssetsDir, "objects");
                files.Add(RemoteFile.Create(
                    RemoteFile.CombineWithinRoot(objectsDir, Path.Combine(hash.Substring(0, 2), hash), "asset object"),
                    hash,
                    JsonFields.Long(pair.Value, "size", -1),
                    MirrorUrls.AssetUrls(hash, _settings)));
            }

            await DownloadFiles(files, progress, L.Game.StageAssets, AssetIndexEnd, 1, options, cancellationToken).ConfigureAwait(false);
            if (string.Equals(info.AssetsId, "legacy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(info.AssetsId, "pre-1.6", StringComparison.OrdinalIgnoreCase))
            {
                MaterializeLegacyAssets(repo, objects, cancellationToken);
            }
        }

        private static void MaterializeLegacyAssets(GameRepo repo, JNode objects, CancellationToken cancellationToken)
        {
            string root = Path.GetFullPath(Path.Combine(repo.AssetsDir, "virtual", "legacy"));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (var pair in objects.Properties())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string hash = JsonFields.String(pair.Value, "hash");
                if (string.IsNullOrEmpty(hash) || hash.Length < 2)
                {
                    continue;
                }

                string relative = pair.Key.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                string target = Path.GetFullPath(Path.Combine(root, relative));
                if (!target.StartsWith(prefix, Platform.PlatformInfo.PathComparison))
                {
                    throw new InvalidDataException(L.Game.VersionManifestInvalid);
                }

                long size = JsonFields.Long(pair.Value, "size", -1);
                if (FileHash.Matches(target, hash, size))
                {
                    continue;
                }

                string source = Path.Combine(repo.AssetsDir, "objects", hash.Substring(0, 2), hash);
                string temp = target + ".mltmp";
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                try
                {
                    TryDelete(temp);
                    File.Copy(source, temp, true);
                    if (!FileHash.Matches(temp, hash, size))
                    {
                        throw new IOException(L.Game.ChecksumMismatch);
                    }

                    if (File.Exists(target))
                    {
                        File.Replace(temp, target, null);
                    }
                    else
                    {
                        File.Move(temp, target);
                    }
                }
                catch
                {
                    TryDelete(temp);
                    throw;
                }
            }
        }

        private async Task<string> GetStringFirstWorking(IList<string> urls, string expectedSha1, CancellationToken cancellationToken)
        {
            try
            {
                return await SourceRacer.GetStringAsync(
                    _http,
                    urls,
                    cancellationToken,
                    text =>
                    {
                        if (string.IsNullOrEmpty(text))
                        {
                            return false;
                        }

                        if (!string.IsNullOrEmpty(expectedSha1)
                            && !string.Equals(FileHash.Sha1Hex(System.Text.Encoding.UTF8.GetBytes(text)), expectedSha1, StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        JNode.Parse(text);
                        return true;
                    }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new IOException(L.Http.AllSourcesFailed, ex);
            }
        }

        private async Task DownloadIfNeeded(RemoteFile file, IProgress<InstallProgress> progress, string stage, double from, double to, DownloadOptions options, CancellationToken cancellationToken)
        {
            DownloadItem item = GameDownloadOptions.ToItem(file);
            if (item.IsValid(true, options == null || options.VerifyExistingContent))
            {
                Report(progress, stage, to, 1, 1);
                return;
            }

            if (item.Urls.Count == 0)
            {
                throw new IOException(L.Game.NoDownloadSource + " (" + Path.GetFileName(file.LocalPath) + ")");
            }

            double lastRatio = from;
            Downloader downloader = _downloader.CreateIsolated();
            Action<DownloadProgress> forward = p =>
            {
                double ratio = p.TotalBytes > 0
                    ? from + (to - from) * Math.Min(1.0, p.ReceivedBytes / (double)p.TotalBytes)
                    : from;
                lastRatio = ratio;
                Report(progress, stage, ratio, 0, 1, p);
            };
            DownloadOptions stagedOptions = WithOfflineStage(options, progress, stage, () => lastRatio, 1);
            downloader.ProgressChanged += forward;
            try
            {
                await downloader.DownloadFileAsync(item, stagedOptions, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                downloader.ProgressChanged -= forward;
            }

            Report(progress, stage, to, 1, 1);
        }

        private static DownloadOptions WithOfflineStage(
            DownloadOptions options,
            IProgress<InstallProgress> progress,
            string activeStage,
            Func<double> ratioProvider,
            int totalItems)
        {
            if (options == null || progress == null)
            {
                return options;
            }

            Action<bool> existing = options.OnOfflineWaitChanged;
            return new DownloadOptions
            {
                Checkpoint = options.Checkpoint,
                SpeedLimitBytesPerSecond = options.SpeedLimitBytesPerSecond,
                CandidateExpander = options.CandidateExpander,
                OfflineWait = options.OfflineWait,
                VerifyExistingContent = options.VerifyExistingContent,
                OnOfflineWaitChanged = waiting =>
                {
                    if (existing != null)
                    {
                        existing(waiting);
                    }

                    Report(progress, waiting ? L.Game.StageWaitingNetwork : activeStage, ratioProvider(), 0, totalItems);
                },
            };
        }

        private static void Report(
            IProgress<InstallProgress> progress,
            string stage,
            double ratio,
            int done,
            int total,
            DownloadProgress download = null)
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
                SpeedBytesPerSecond = download == null ? 0 : download.SpeedBytesPerSecond,
                ReceivedBytes = download == null ? -1 : download.ReceivedBytes,
                TotalBytes = download == null ? -1 : download.TotalBytes,
                SourceName = download == null ? string.Empty : download.SourceName,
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
