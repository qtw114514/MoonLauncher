using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game.Loaders
{
    // Forge / NeoForge 共用的 installer jar 安装流程
    internal abstract class InstallerJarLoader : ILoaderInstaller
    {
        // 进版本 id 与日志
        protected abstract string IdPrefix { get; }

        protected abstract string OfficialMavenBase { get; }

        protected abstract IList<string> MetadataUrls { get; }

        // maven 版本号是否属于该 MC 版本
        protected abstract bool MatchesMcVersion(string mcVersion, string mavenVersion);

        // 裸版本号转完整 maven 版本号
        protected abstract string FullVersion(string mcVersion, string bareVersion);

        // maven 仓库内的相对路径
        protected abstract string InstallerJarPath(string fullVersion);

        // UI 展示与安装入参使用的裸版本号
        protected abstract string BareVersion(string mcVersion, string mavenVersion);

        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            JNode metadata = await context.GetJsonFirstWorkingAsync(MetadataUrls).ConfigureAwait(false);
            JNode versions = JsonFields.Nav(metadata, "versions");
            if (versions == null || versions.Type != JNodeType.Array)
            {
                throw new FormatException(L.Loaders.ListFailed);
            }

            var result = new List<string>();
            for (int i = 0; i < versions.Count; i++)
            {
                JNode item = versions.Get(i);
                if (item.Type != JNodeType.String)
                {
                    continue;
                }

                string mavenVersion = item.AsString();
                if (MatchesMcVersion(context.McVersion, mavenVersion))
                {
                    result.Add(BareVersion(context.McVersion, mavenVersion));
                }
            }

            return result;
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            List<string> versions = await ListVersionsAsync(context).ConfigureAwait(false);
            if (versions.Count == 0)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (" + IdPrefix + " " + context.McVersion + ")");
            }

            // metadata 升序，末位最新
            string bare = context.LoaderVersion;
            if (bare == null)
            {
                bare = versions[versions.Count - 1];
            }
            else if (!versions.Contains(bare))
            {
                throw new InvalidOperationException(L.Loaders.VersionNotFound + " (" + bare + ")");
            }

            string full = FullVersion(context.McVersion, bare);
            context.NewVersionId = context.McVersion + "-" + IdPrefix + "-" + bare;

            string relativePath = InstallerJarPath(full);
            var urls = new List<string>
            {
                "https://bmclapi2.bangbang93.com/maven/" + relativePath,
                OfficialMavenBase + relativePath,
            };

            // installer 会以用户权限运行
            // 无可信校验值时拒绝安装
            string sha1 = await FetchInstallerSha1Async(context, urls).ConfigureAwait(false);

            string tempDir = Path.Combine(Path.GetTempPath(), "moonlauncher-installer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string jarPath = Path.Combine(tempDir, Path.GetFileName(relativePath));
            try
            {
                context.Report(L.Loaders.StageInstaller, 0.2);
                await context.DownloadFileAsync(RemoteFile.Create(jarPath, sha1, -1, urls)).ConfigureAwait(false);

                JNode versionJson = await ExtractVersionJsonAsync(jarPath, context, tempDir).ConfigureAwait(false);
                await context.WriteVersionJsonAsync(versionJson).ConfigureAwait(false);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static async Task<string> FetchInstallerSha1Async(LoaderInstallContext context, IList<string> jarUrls)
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
            catch (IOException ex)
            {
                throw new IOException(L.Loaders.InstallerChecksumUnavailable, ex);
            }

            string hash = FirstToken(text);
            if (hash == null || hash.Length != 40 || !IsHex(hash))
            {
                // 镜像可能返回 200 错误页，副车必须是 40 位十六进制
                throw new InvalidDataException(L.Loaders.InstallerChecksumUnavailable);
            }

            return hash.ToLowerInvariant();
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

        private static async Task<JNode> ExtractVersionJsonAsync(string jarPath, LoaderInstallContext context, string tempDir)
        {
            using (var stream = new FileStream(jarPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                ZipArchiveEntry profileEntry = zip.GetEntry("install_profile.json");
                if (profileEntry == null)
                {
                    throw new InvalidDataException(L.Loaders.ProfileMissing);
                }

                JNode profile = JNode.Parse(ReadEntryText(profileEntry));
                JNode legacyVersionInfo = JsonFields.Nav(profile, "versionInfo");
                if (legacyVersionInfo != null && legacyVersionInfo.Type == JNodeType.Object)
                {
                    ExtractLegacyUniversal(zip, profile, context.Repo);
                    return legacyVersionInfo;
                }

                string jsonPath = (JsonFields.String(profile, "json") ?? "/version.json").TrimStart('/');
                ZipArchiveEntry jsonEntry = zip.GetEntry(jsonPath);
                if (jsonEntry == null)
                {
                    throw new InvalidDataException(L.Loaders.ProfileMissing);
                }

                ExtractMavenPrefix(zip, context.Repo.LibrariesDir);
                ExtractInstallerData(zip, tempDir);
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
            VersionInfo info = VersionInfo.FromJson("processor-dependencies", root);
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
                        string path = ArtifactPath(context.Repo.LibrariesDir, classpathNodes.Get(j).AsString());
                        if (path == null || !File.Exists(path))
                        {
                            throw new FileNotFoundException(L.Game.ProcessorOutputInvalid, coordinates);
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
                    if (pair.Value != null && pair.Value.Type == JNodeType.String)
                    {
                        values[pair.Key] = pair.Value.AsString();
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

                using (var reader = new StreamReader(entry.Open()))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.StartsWith("Main-Class:", StringComparison.OrdinalIgnoreCase))
                        {
                            return line.Substring("Main-Class:".Length).Trim();
                        }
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
                string expected = pair.Value != null && pair.Value.Type == JNodeType.String ? pair.Value.AsString() : null;
                if (!FileHash.Matches(path, expected, -1))
                {
                    throw new IOException(L.Game.ProcessorOutputInvalid + " (" + path + ")");
                }
            }
        }

        private static void ExtractInstallerData(ZipArchive zip, string tempDir)
        {
            const string prefix = "data/";
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || string.IsNullOrEmpty(entry.Name))
                {
                    continue;
                }

                string target = SafeExtractPath(tempDir, entry.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                entry.ExtractToFile(target, true);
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

        private static void ExtractLegacyUniversal(ZipArchive zip, JNode profile, GameRepo repo)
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

            string target = RemoteFile.CombineLibrariesPath(repo.LibrariesDir, targetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            entry.ExtractToFile(target, true);
        }

        private static void ExtractMavenPrefix(ZipArchive zip, string librariesDir)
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
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                entry.ExtractToFile(target, true);
            }
        }

        private static string ReadEntryText(ZipArchiveEntry entry)
        {
            using (var reader = new StreamReader(entry.Open()))
            {
                return reader.ReadToEnd();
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
            catch (Exception)
            {
            }
        }
    }
}
