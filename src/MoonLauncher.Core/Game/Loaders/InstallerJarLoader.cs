using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Game.Loaders
{
    // Forge / NeoForge 共用的 installer jar 安装流程
    internal abstract class InstallerJarLoader : ILoaderInstaller
    {
        // 进版本 id 与日志
        protected abstract string IdPrefix { get; }

        protected abstract string OfficialMavenBase { get; }

        protected abstract string MetadataRelativePath(string mcVersion);

        // 缺省与构件同根
        // Forge 分键 json 只在 files.minecraftforge.net/maven 提供
        protected virtual string OfficialMetadataBase
        {
            get { return OfficialMavenBase; }
        }

        // 排在 maven 候选之前的专用列表源
        protected virtual IList<LoaderMetadataSource> ExtraMetadataSources(LoaderInstallContext context)
        {
            return new List<LoaderMetadataSource>();
        }

        // 额外 maven 根，排在 BMCLAPI 与官方之间
        // 同时用于 metadata 与构件下载
        protected virtual IList<string> ExtraMavenRoots
        {
            get { return new List<string>(); }
        }

        // maven 版本号是否属于该 MC 版本
        protected abstract bool MatchesMcVersion(string mcVersion, string mavenVersion);

        // 裸版本号转完整 maven 版本号
        protected abstract string FullVersion(string mcVersion, string bareVersion);

        // maven 仓库内的相对路径
        protected abstract string InstallerJarPath(string fullVersion);

        // UI 展示与安装入参使用的裸版本号
        protected abstract string BareVersion(string mcVersion, string mavenVersion);

        public async Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(LoaderInstallContext context)
        {
            List<string> versions = await ListVersionsAsync(context).ConfigureAwait(false);
            var result = new List<LoaderVersionInfo>(versions.Count);
            for (int i = 0; i < versions.Count; i++)
            {
                string version = versions[i];
                result.Add(new LoaderVersionInfo
                {
                    Version = version,
                    Label = version,
                    IsStable = IsStableVersion(version),
                });
            }

            return result;
        }

        private static bool IsStableVersion(string version)
        {
            return version.IndexOf("-alpha", StringComparison.OrdinalIgnoreCase) < 0
                && version.IndexOf("-beta", StringComparison.OrdinalIgnoreCase) < 0
                && version.IndexOf("-rc", StringComparison.OrdinalIgnoreCase) < 0;
        }

        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            var cache = new LoaderMetadataCache(context.Repo.GameDir);
            List<LoaderMetadataSource> sources = BuildMetadataSources(context);
            Exception lastError = null;
            bool validShapeSeen = false;

            var uncachedSources = new Dictionary<string, LoaderMetadataSource>(StringComparer.OrdinalIgnoreCase);
            var uncachedUrls = new List<string>(sources.Count);
            for (int i = 0; i < sources.Count; i++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                string cached = cache.ReadFresh(sources[i].Url);
                if (cached != null)
                {
                    List<string> cachedVersions = ParseMetadataVersions(cached, context.McVersion, sources[i].BareVersionArray);
                    if (cachedVersions != null)
                    {
                        if (cachedVersions.Count > 0)
                        {
                            return FilterForMc(cachedVersions, context);
                        }

                        validShapeSeen = true;
                        continue;
                    }
                }

                if (!uncachedSources.ContainsKey(sources[i].Url))
                {
                    uncachedSources[sources[i].Url] = sources[i];
                    uncachedUrls.Add(sources[i].Url);
                }
            }

            if (uncachedUrls.Count > 0)
            {
                var netHttp = context.Http as NetHttpClient;
                try
                {
                    List<string> winner = await SourceRacer.RaceAsync(
                        uncachedUrls,
                        async (url, ct) =>
                        {
                            LoaderMetadataSource source = uncachedSources[url];
                            string text = netHttp != null
                                ? await netHttp.GetStringOnceAsync(url, ct).ConfigureAwait(false)
                                : await context.Http.GetStringAsync(url, ct).ConfigureAwait(false);
                            List<string> versions = ParseMetadataVersions(text, context.McVersion, source.BareVersionArray);
                            if (versions == null)
                            {
                                throw new InvalidDataException("invalid loader metadata shape: " + url);
                            }

                            cache.Write(url, text);
                            if (versions.Count == 0)
                            {
                                validShapeSeen = true;
                                throw new InvalidDataException("no matching versions in source: " + url);
                            }

                            return FilterForMc(versions, context);
                        },
                        context.CancellationToken).ConfigureAwait(false);
                    return winner;
                }
                catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            for (int i = 0; i < sources.Count; i++)
            {
                string stale = cache.ReadStale(sources[i].Url);
                if (stale == null)
                {
                    continue;
                }

                List<string> mavenVersions = ParseMetadataVersions(stale, context.McVersion, sources[i].BareVersionArray);
                if (mavenVersions != null && mavenVersions.Count > 0)
                {
                    return FilterForMc(mavenVersions, context);
                }
            }

            if (validShapeSeen)
            {
                return new List<string>();
            }

            throw new IOException(L.Loaders.ListFailed, lastError);
        }

        // 形状不符返回 null，网络异常直接抛出
        private static async Task<List<string>> FetchSourceVersionsAsync(LoaderInstallContext context, LoaderMetadataCache cache, LoaderMetadataSource source)
        {
            string text = cache.ReadFresh(source.Url);
            bool fromNetwork = false;
            if (text == null)
            {
                text = await context.Http.GetStringAsync(source.Url, context.CancellationToken).ConfigureAwait(false);
                fromNetwork = true;
            }

            List<string> versions = ParseMetadataVersions(text, context.McVersion, source.BareVersionArray);
            if (versions != null && fromNetwork)
            {
                cache.Write(source.Url, text);
            }

            return versions;
        }

        // 指定版本是否存在，要看全部源的并集
        private async Task<List<string>> ListAllVersionsAsync(LoaderInstallContext context)
        {
            var cache = new LoaderMetadataCache(context.Repo.GameDir);
            List<LoaderMetadataSource> sources = BuildMetadataSources(context);
            var union = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < sources.Count; i++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                List<string> mavenVersions = null;
                try
                {
                    mavenVersions = await FetchSourceVersionsAsync(context, cache, sources[i]).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                }

                if (mavenVersions == null)
                {
                    string stale = cache.ReadStale(sources[i].Url);
                    if (stale != null)
                    {
                        mavenVersions = ParseMetadataVersions(stale, context.McVersion, sources[i].BareVersionArray);
                    }
                }

                if (mavenVersions == null)
                {
                    continue;
                }

                List<string> bare = FilterForMc(mavenVersions, context);
                for (int j = 0; j < bare.Count; j++)
                {
                    if (seen.Add(bare[j]))
                    {
                        union.Add(bare[j]);
                    }
                }
            }

            return union;
        }

        private List<LoaderMetadataSource> BuildMetadataSources(LoaderInstallContext context)
        {
            IList<LoaderMetadataSource> extra = ExtraMetadataSources(context);
            IList<string> mavenUrls = MavenRepoCandidates.Urls(
                context.Settings, OfficialMetadataBase, MetadataRelativePath(context.McVersion), ExtraMavenRoots);
            var sources = new List<LoaderMetadataSource>(extra.Count + mavenUrls.Count);
            for (int i = 0; i < extra.Count; i++)
            {
                sources.Add(extra[i]);
            }

            for (int i = 0; i < mavenUrls.Count; i++)
            {
                sources.Add(new LoaderMetadataSource(mavenUrls[i], false));
            }

            return sources;
        }

        private List<string> FilterForMc(List<string> mavenVersions, LoaderInstallContext context)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = mavenVersions.Count - 1; i >= 0; i--)
            {
                if (MatchesMcVersion(context.McVersion, mavenVersions[i]))
                {
                    string bare = BareVersion(context.McVersion, mavenVersions[i]);
                    if (seen.Add(bare))
                    {
                        result.Add(bare);
                    }
                }
            }

            return result;
        }

        // 支持按 MC 分键的对象、maven-metadata.xml、顶层 versions 数组
        // 返回 null 表示形状不符
        // 无该 MC 版本返回空列表
        internal static List<string> ParseMetadataVersions(string text, string mcVersion)
        {
            return ParseMetadataVersions(text, mcVersion, false);
        }

        // 响应直接是版本号数组
        internal static List<string> ParseMetadataVersions(string text, string mcVersion, bool bareVersionArray)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            string trimmed = text.TrimStart();
            if (bareVersionArray)
            {
                return ParseBareVersionArray(trimmed);
            }

            if (trimmed.StartsWith("<", StringComparison.Ordinal))
            {
                return ParseXmlVersions(trimmed);
            }

            JNode root;
            try
            {
                root = JNode.Parse(trimmed);
            }
            catch (Exception)
            {
                return null;
            }

            if (root == null || root.Type != JNodeType.Object)
            {
                return null;
            }

            JNode versions = JsonFields.Nav(root, "versions");
            if (versions == null || versions.Type != JNodeType.Array)
            {
                versions = JsonFields.Nav(root, mcVersion);
            }

            if (versions == null)
            {
                return IsKeyedByMcVersion(root) ? new List<string>() : (List<string>)null;
            }

            if (versions.Type != JNodeType.Array)
            {
                return null;
            }

            var result = new List<string>();
            for (int i = 0; i < versions.Count; i++)
            {
                JNode item = versions.Get(i);
                if (item != null && item.Type == JNodeType.String)
                {
                    result.Add(item.AsString());
                }
            }

            return result;
        }

        // 元素为版本号字符串或带 version 字段的对象
        // 空数组是合法结果
        private static List<string> ParseBareVersionArray(string json)
        {
            JNode root;
            try
            {
                root = JNode.Parse(json);
            }
            catch (Exception)
            {
                return null;
            }

            if (root == null || root.Type != JNodeType.Array)
            {
                return null;
            }

            var result = new List<string>();
            for (int i = 0; i < root.Count; i++)
            {
                JNode item = root.Get(i);
                if (item == null)
                {
                    continue;
                }

                if (item.Type == JNodeType.String)
                {
                    result.Add(item.AsString());
                    continue;
                }

                string version = JsonFields.String(item, "version");
                if (version != null)
                {
                    result.Add(version);
                }
            }

            return result;
        }

        // 每个值都是版本号数组
        private static bool IsKeyedByMcVersion(JNode root)        {
            bool any = false;
            foreach (var pair in root.Properties())
            {
                if (pair.Value == null || pair.Value.Type != JNodeType.Array)
                {
                    return false;
                }

                any = true;
            }

            return any;
        }

        private static List<string> ParseXmlVersions(string xml)
        {
            const string open = "<version>";
            const string close = "</version>";
            var result = new List<string>();
            int pos = 0;
            while (true)
            {
                int start = xml.IndexOf(open, pos, StringComparison.Ordinal);
                if (start < 0)
                {
                    break;
                }

                start += open.Length;
                int end = xml.IndexOf(close, start, StringComparison.Ordinal);
                if (end < 0)
                {
                    break;
                }

                string version = xml.Substring(start, end - start).Trim();
                if (version.Length > 0)
                {
                    result.Add(version);
                }

                pos = end + close.Length;
            }

            return result.Count == 0 ? null : result;
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            GameRepo.ValidateVersionId(context.McVersion);
            List<string> versions = await ListVersionsAsync(context).ConfigureAwait(false);
            if (versions.Count == 0)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (" + IdPrefix + " " + context.McVersion + ")");
            }

            string bare = context.LoaderVersion;
            if (bare == null)
            {
                bare = versions[0];
            }
            else if (!versions.Contains(bare))
            {
                List<string> union = await ListAllVersionsAsync(context).ConfigureAwait(false);
                if (!union.Contains(bare))
                {
                    throw new InvalidOperationException(L.Loaders.VersionNotFound + " (" + bare + ")");
                }
            }

            GameRepo.ValidateVersionId(bare);
            string full = FullVersion(context.McVersion, bare);
            context.NewVersionId = context.McVersion + "-" + IdPrefix + "-" + bare;
            GameRepo.ValidateVersionId(context.NewVersionId);
            context.ResolvedLoaderVersion = bare;

            string relativePath = InstallerJarPath(full);
            List<string> urls = MavenRepoCandidates.Urls(context.Settings, OfficialMavenBase, relativePath, ExtraMavenRoots);

            string tempDir = Path.Combine(Path.GetTempPath(), "moonlauncher-installer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string jarPath = Path.Combine(tempDir, Path.GetFileName(relativePath));
            try
            {
                context.Report(L.Loaders.StageInstaller, 0.2);
                await FetchInstallerJarAsync(context, urls, jarPath).ConfigureAwait(false);

                JNode versionJson = await ExtractVersionJsonAsync(jarPath, context, tempDir).ConfigureAwait(false);
                await context.WriteVersionJsonAsync(versionJson).ConfigureAwait(false);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        // installer 会以用户权限运行
        // 无可信校验值时拒绝安装
        // 优先使用 .sha1 副车
        // 副车不可用时要求两个独立 host 内容一致
        private static async Task FetchInstallerJarAsync(LoaderInstallContext context, IList<string> jarUrls, string jarPath)
        {
            string sha1 = await TryFetchSidecarSha1Async(context, jarUrls).ConfigureAwait(false);
            if (sha1 != null)
            {
                await context.DownloadFileAsync(RemoteFile.Create(jarPath, sha1, -1, jarUrls)).ConfigureAwait(false);
                return;
            }

            await ConsensusFetchAsync(context, jarUrls, jarPath).ConfigureAwait(false);
        }

        // 副车不可用返回 null，改用共识校验
        private static async Task<string> TryFetchSidecarSha1Async(LoaderInstallContext context, IList<string> jarUrls)
        {
            var sidecarUrls = new List<string>(jarUrls.Count);
            foreach (string url in jarUrls)
            {
                sidecarUrls.Add(url + ".sha1");
            }

            string text;
            try
            {
                text = await context.GetStringFirstWorkingAsync(sidecarUrls).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("installer sha1 sidecar unavailable: " + ex.Message);
                return null;
            }

            string hash = FirstToken(text);
            if (hash == null || hash.Length != 40 || !IsHex(hash))
            {
                // 镜像可能返回 200 错误页，副车必须是 40 位十六进制
                Log.Warn("installer sha1 sidecar malformed");
                return null;
            }

            return hash.ToLowerInvariant();
        }

        private static async Task ConsensusFetchAsync(LoaderInstallContext context, IList<string> jarUrls, string jarPath)
        {
            // 按 host 去重，避免同一镜像产生假共识
            var picked = new List<string>();
            var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < jarUrls.Count; i++)
            {
                Uri uri;
                if (Uri.TryCreate(jarUrls[i], UriKind.Absolute, out uri) && hosts.Add(uri.Host))
                {
                    picked.Add(jarUrls[i]);
                }
            }

            var options = new DownloadOptions
            {
                Checkpoint = context.Options.Checkpoint,
                OfflineWait = context.Options.OfflineWait,
                SpeedLimitBytesPerSecond = context.Options.SpeedLimitBytesPerSecond,
                VerifyExistingContent = context.Options.VerifyExistingContent,
                OnOfflineWaitChanged = context.Options.OnOfflineWaitChanged,
            };
            var downloaded = new List<string>();
            Exception lastError = null;
            // 单 host 失败换下一个
            // 凑满两个 host 就停止
            for (int i = 0; i < picked.Count && downloaded.Count < 2; i++)
            {
                string path = jarPath + ".consensus-" + i;
                try
                {
                    var item = GameDownloadOptions.ToItem(RemoteFile.Create(path, null, -1, new List<string> { picked[i] }));
                    await context.Downloader.DownloadFileAsync(item, options, context.CancellationToken).ConfigureAwait(false);
                    downloaded.Add(path);
                }
                catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    TryDeleteFile(path);
                }
            }

            if (downloaded.Count == 0)
            {
                throw new IOException(L.Http.AllSourcesFailed, lastError);
            }

            if (downloaded.Count < 2)
            {
                TryDeleteFiles(downloaded);
                throw new InvalidDataException(L.Loaders.InstallerChecksumUnavailable);
            }

            string first = FileHash.Sha1File(downloaded[0]);
            string second = FileHash.Sha1File(downloaded[1]);
            if (!string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFiles(downloaded);
                throw new InvalidDataException(L.Loaders.InstallerChecksumMismatch);
            }

            File.Copy(downloaded[0], jarPath, true);
            TryDeleteFiles(downloaded);
            Log.Info("installer checksum accepted by cross-mirror consensus: " + first);
        }

        private static void TryDeleteFiles(IList<string> paths)
        {
            for (int i = 0; i < paths.Count; i++)
            {
                TryDeleteFile(paths[i]);
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
            }
        }

        private static string FirstToken(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            int end = 0;
            while (end < text.Length && !char.IsWhiteSpace(text[end]))
            {
                end++;
            }

            return end == 0 ? null : text.Substring(0, end);
        }

        private static bool IsHex(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

        private const int MaxEntries = 20000;
        private const long MaxEntryBytes = 256L * 1024 * 1024;
        private const long MaxTotalBytes = 2L * 1024 * 1024 * 1024;
        private const double MaxCompressionRatio = 200;
        private const long MaxTextEntryBytes = 16L * 1024 * 1024;

        private static async Task<JNode> ExtractVersionJsonAsync(string jarPath, LoaderInstallContext context, string tempDir)
        {
            using (var stream = new FileStream(jarPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                ZipSafety.ValidateArchive(zip, MaxEntries, MaxEntryBytes, MaxTotalBytes, MaxCompressionRatio);
                long totalExtractedBytes = 0;
                ZipArchiveEntry profileEntry = zip.GetEntry("install_profile.json");
                if (profileEntry == null)
                {
                    throw new InvalidDataException(L.Loaders.ProfileMissing);
                }

                JNode profile = JNode.Parse(ReadEntryText(profileEntry));
                JNode legacyVersionInfo = JsonFields.Nav(profile, "versionInfo");
                if (legacyVersionInfo != null && legacyVersionInfo.Type == JNodeType.Object)
                {
                    ExtractLegacyUniversal(zip, profile, context.Repo, ref totalExtractedBytes);
                    return legacyVersionInfo;
                }

                string jsonPath = (JsonFields.String(profile, "json") ?? "/version.json").TrimStart('/');
                ZipArchiveEntry jsonEntry = zip.GetEntry(jsonPath);
                if (jsonEntry == null)
                {
                    throw new InvalidDataException(L.Loaders.ProfileMissing);
                }

                ExtractMavenPrefix(zip, context.Repo.LibrariesDir, ref totalExtractedBytes);
                ExtractInstallerData(zip, tempDir, ref totalExtractedBytes);
                JNode versionJson = JNode.Parse(ReadEntryText(jsonEntry));
                await DownloadProcessorLibraries(profile, versionJson, context).ConfigureAwait(false);
                await RunProcessors(profile, jarPath, tempDir, context).ConfigureAwait(false);
                if (string.IsNullOrEmpty(JsonFields.String(versionJson, "mainClass")))
                {
                    throw new InvalidDataException(L.Loaders.ProfileMissing);
                }

                return versionJson;
            }
        }

        private static async Task DownloadProcessorLibraries(JNode profile, JNode versionJson, LoaderInstallContext context)
        {
            var root = JNode.CreateObject();
            var libraries = JNode.CreateArray();
            AppendLibraries(libraries, JsonFields.Nav(profile, "libraries"));
            AppendLibraries(libraries, JsonFields.Nav(versionJson, "libraries"));
            root["libraries"] = libraries;
            VersionInfo info = VersionInfo.FromJson("processor-dependencies", root, true);
            var installer = new GameInstaller(context.Http, context.RacingDownloader, context.Downloader, context.Repo.GameDir, context.Settings);
            await installer.InstallLoaderLibrariesAsync(info, context.Progress, context.CancellationToken, context.Options).ConfigureAwait(false);
        }

        private static void AppendLibraries(JNode target, JNode source)
        {
            if (source == null || source.Type != JNodeType.Array)
            {
                return;
            }

            for (int i = 0; i < source.Count; i++)
            {
                target.Add(JNode.Parse(source.Get(i).Serialize()));
            }
        }

        private static async Task RunProcessors(JNode profile, string installerPath, string tempDir, LoaderInstallContext context)
        {
            JNode processors = JsonFields.Nav(profile, "processors");
            if (processors == null || processors.Type != JNodeType.Array)
            {
                return;
            }

            var variables = BuildVariables(profile, installerPath, tempDir, context);
            for (int i = 0; i < processors.Count; i++)
            {
                JNode processor = processors.Get(i);
                context.CancellationToken.ThrowIfCancellationRequested();
                if (!ShouldRunOnClient(processor))
                {
                    continue;
                }

                string coordinates = JsonFields.String(processor, "jar");
                string processorJar = ArtifactPath(context.Repo.LibrariesDir, coordinates);
                if (processorJar == null || !File.Exists(processorJar))
                {
                    throw new FileNotFoundException(L.Game.ProcessorOutputInvalid, coordinates);
                }

                var classpath = new List<string> { processorJar };
                JNode classpathNodes = JsonFields.Nav(processor, "classpath");
                if (classpathNodes != null && classpathNodes.Type == JNodeType.Array)
                {
                    for (int j = 0; j < classpathNodes.Count; j++)
                    {
                        string classpathCoordinates = classpathNodes.Get(j).AsString();
                        string path = ArtifactPath(context.Repo.LibrariesDir, classpathCoordinates);
                        if (path == null || !File.Exists(path))
                        {
                            throw new FileNotFoundException(L.Game.ProcessorOutputInvalid, classpathCoordinates ?? coordinates);
                        }

                        if (!classpath.Contains(path))
                        {
                            classpath.Add(path);
                        }
                    }
                }

                var arguments = new List<string>();
                JNode args = JsonFields.Nav(processor, "args");
                if (args != null && args.Type == JNodeType.Array)
                {
                    for (int j = 0; j < args.Count; j++)
                    {
                        arguments.Add(Expand(args.Get(j).AsString(), variables, context.Repo.LibrariesDir));
                    }
                }

                var request = new ProcessorRequest
                {
                    JavaVersion = VersionInfo.Load(context.Repo.VersionsDir, context.McVersion),
                    Classpath = classpath,
                    MainClass = ReadMainClass(processorJar),
                    Arguments = arguments,
                    WorkingDirectory = tempDir,
                    Name = coordinates,
                };
                if (string.IsNullOrEmpty(request.MainClass))
                {
                    throw new InvalidDataException(L.Game.ProcessorFailed + " (" + coordinates + ")");
                }

                await context.ProcessorRunner.RunAsync(context, request).ConfigureAwait(false);
                ValidateOutputs(JsonFields.Nav(processor, "outputs"), variables, tempDir, context);
            }
        }

        internal static bool ShouldRunOnClient(JNode processor)
        {
            JNode sides = JsonFields.Nav(processor, "sides");
            if (sides == null || sides.Type != JNodeType.Array || sides.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < sides.Count; i++)
            {
                if (string.Equals(sides.Get(i).AsString(), "client", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static Dictionary<string, string> BuildVariables(JNode profile, string installerPath, string tempDir, LoaderInstallContext context)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "SIDE", "client" },
                { "ROOT", context.Repo.GameDir },
                { "INSTALLER", installerPath },
                { "LIBRARY_DIR", context.Repo.LibrariesDir },
                { "MINECRAFT_JAR", context.Repo.VersionJarPath(context.McVersion) },
                { "CLIENT_DATA", Path.Combine(tempDir, "data", "client.lzma") },
            };
            JNode data = JsonFields.Nav(profile, "data");
            if (data != null && data.Type == JNodeType.Object)
            {
                foreach (var pair in data.Properties())
                {
                    // 1.20.1 起 data 值按 side 分键
                    // 安装只取 client 侧
                    JNode node = pair.Value;
                    if (node != null && node.Type == JNodeType.Object)
                    {
                        node = JsonFields.Nav(node, "client");
                    }

                    if (node != null && node.Type == JNodeType.String)
                    {
                        values[pair.Key] = StripQuotes(node.AsString());
                    }
                }
            }

            var names = new List<string>(values.Keys);
            for (int i = 0; i < names.Count; i++)
            {
                values[names[i]] = Expand(values[names[i]], values, context.Repo.LibrariesDir);
            }

            return values;
        }

        // 部分 data 值带成对单引号
        // 不剥会原样进 processor 参数
        private static string StripQuotes(string value)
        {
            if (value != null && value.Length > 1 && value[0] == '\'' && value[value.Length - 1] == '\'')
            {
                return value.Substring(1, value.Length - 2);
            }

            return value;
        }

        private static string Expand(string value, Dictionary<string, string> variables, string librariesDir)
        {
            if (value == null)
            {
                return string.Empty;
            }

            string result = value;
            if (result.Length > 2 && result[0] == '[' && result[result.Length - 1] == ']')
            {
                return ArtifactPath(librariesDir, result.Substring(1, result.Length - 2)) ?? result;
            }

            foreach (var pair in variables)
            {
                string replacement = pair.Value;
                if (replacement != null && replacement.Length > 2 && replacement[0] == '[' && replacement[replacement.Length - 1] == ']')
                {
                    replacement = ArtifactPath(librariesDir, replacement.Substring(1, replacement.Length - 2)) ?? replacement;
                }

                result = result.Replace("{" + pair.Key + "}", replacement ?? string.Empty);
                result = result.Replace("${" + pair.Key + "}", replacement ?? string.Empty);
            }

            string installer;
            if (result.StartsWith("/data/", StringComparison.Ordinal)
                && variables.TryGetValue("INSTALLER", out installer))
            {
                result = Path.Combine(Path.GetDirectoryName(installer), result.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            }

            return result;
        }

        private static string ArtifactPath(string librariesDir, string coordinates)
        {
            MavenName maven = MavenName.Parse(coordinates);
            return maven == null ? null : RemoteFile.CombineLibrariesPath(librariesDir, maven.RelativePath);
        }

        private static string ReadMainClass(string jarPath)
        {
            using (var stream = new FileStream(jarPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                ZipArchiveEntry entry = zip.GetEntry("META-INF/MANIFEST.MF");
                if (entry == null)
                {
                    return null;
                }

                string manifest = ZipSafety.ReadEntryTextBounded(entry, MaxTextEntryBytes);
                foreach (string line in manifest.Replace("\r\n", "\n").Split('\n'))
                {
                    if (line.StartsWith("Main-Class:", StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring("Main-Class:".Length).Trim();
                    }
                }
            }

            return null;
        }

        private static void ValidateOutputs(JNode outputs, Dictionary<string, string> variables, string tempDir, LoaderInstallContext context)
        {
            if (outputs == null || outputs.Type != JNodeType.Object)
            {
                return;
            }

            foreach (var pair in outputs.Properties())
            {
                string expanded = Expand(pair.Key, variables, context.Repo.LibrariesDir);
                string path = Path.IsPathRooted(expanded) ? expanded : Path.Combine(tempDir, expanded);
                // Forge 的 outputs 值也可能是占位符
                // 与键一样展开
                string expected = pair.Value != null && pair.Value.Type == JNodeType.String
                    ? Expand(pair.Value.AsString(), variables, context.Repo.LibrariesDir)
                    : null;
                if (!FileHash.Matches(path, expected, -1))
                {
                    throw new IOException(L.Game.ProcessorOutputInvalid + " (" + path + ")");
                }
            }
        }

        private static void ExtractInstallerData(ZipArchive zip, string tempDir, ref long totalExtractedBytes)
        {
            const string prefix = "data/";
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                string target = SafeExtractPath(tempDir, entry.FullName);
                ZipSafety.ExtractToFileBounded(entry, target, MaxEntryBytes, ref totalExtractedBytes, MaxTotalBytes);
            }
        }

        private static string SafeExtractPath(string root, string relative)
        {
            string fullRoot = Path.GetFullPath(root);
            string target = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidDataException(L.Loaders.ProfileMissing);
            }

            return target;
        }

        private static void ExtractLegacyUniversal(ZipArchive zip, JNode profile, GameRepo repo, ref long totalExtractedBytes)
        {
            JNode install = JsonFields.Nav(profile, "install");
            string filePath = JsonFields.String(install, "filePath");
            string targetPath = JsonFields.String(install, "path");
            if (filePath == null || targetPath == null)
            {
                return;
            }

            ZipArchiveEntry entry = zip.GetEntry(filePath);
            if (entry == null)
            {
                throw new InvalidDataException(L.Loaders.ProfileMissing);
            }

            string relativePath = targetPath;
            if (targetPath.IndexOf(':') >= 0)
            {
                MavenName maven = MavenName.Parse(targetPath);
                if (maven == null)
                {
                    throw new InvalidDataException(L.Loaders.ProfileMissing);
                }

                relativePath = maven.RelativePath;
            }

            string target = SafeExtractPath(repo.LibrariesDir, relativePath);
            ZipSafety.ExtractToFileBounded(entry, target, MaxEntryBytes, ref totalExtractedBytes, MaxTotalBytes);
        }

        private static void ExtractMavenPrefix(ZipArchive zip, string librariesDir, ref long totalExtractedBytes)
        {
            const string prefix = "maven/";
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.FullName.Length <= prefix.Length
                    || !entry.FullName.StartsWith(prefix, StringComparison.Ordinal)
                    || string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                string relative = entry.FullName.Substring(prefix.Length);
                string target = SafeExtractPath(librariesDir, relative);
                ZipSafety.ExtractToFileBounded(entry, target, MaxEntryBytes, ref totalExtractedBytes, MaxTotalBytes);
            }
        }

        private static string ReadEntryText(ZipArchiveEntry entry)
        {
            return ZipSafety.ReadEntryTextBounded(entry, MaxTextEntryBytes);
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
            catch (Exception)
            {
            }
        }
    }

    // BareVersionArray 表示响应直接是版本号数组
    internal sealed class LoaderMetadataSource
    {
        public LoaderMetadataSource(string url, bool bareVersionArray)
        {
            Url = url;
            BareVersionArray = bareVersionArray;
        }

        public string Url { get; private set; }

        public bool BareVersionArray { get; private set; }
    }
}
