using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;

namespace MoonLauncher.Core.Game.Loaders
{
    internal sealed class OptiFineVersion
    {
        // 形如 HD_U_I5
        public string Name { get; internal set; }

        // 官网文件名，如 OptiFine_1.12.2_HD_U_I5.jar
        public string FileName { get; internal set; }

        // 兼容的 Forge 版本；null 表示官网标注 N/A
        public string ForgeCompat { get; internal set; }

        public bool Preview { get; internal set; }
    }

    // 官网 downloads 页是 HTML，没有稳定接口；解析抽成纯函数便于离线测试，页面改版时换正则即可
    internal sealed class OptiFineInstaller : ILoaderInstaller
    {
        private const string DownloadsPageUrl = "https://optifine.net/downloads";
        private const string BmclapiOptiFineListPrefix = "https://bmclapi2.bangbang93.com/optifine/";

        public async Task<List<string>> ListVersionsAsync(LoaderInstallContext context)
        {
            List<OptiFineVersion> forMc = await FetchVersionsForMcAsync(context).ConfigureAwait(false);
            var result = new List<string>(forMc.Count);
            foreach (OptiFineVersion entry in forMc)
            {
                result.Add(entry.Name);
            }

            if (result.Count == 0)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (OptiFine " + context.McVersion + ")");
            }

            return result;
        }

        public async Task<List<LoaderVersionInfo>> ListVersionDetailsAsync(LoaderInstallContext context)
        {
            List<OptiFineVersion> forMc = await FetchVersionsForMcAsync(context).ConfigureAwait(false);
            var result = new List<LoaderVersionInfo>(forMc.Count);
            foreach (OptiFineVersion entry in forMc)
            {
                result.Add(new LoaderVersionInfo
                {
                    Version = entry.Name,
                    Label = entry.Name,
                    IsStable = !entry.Preview,
                    IsPreview = entry.Preview,
                    CompatibleForgeVersion = entry.ForgeCompat,
                });
            }

            return result;
        }

        public async Task<string> ResolveInstallerJarAsync(LoaderInstallContext context, string tempDir)
        {
            GameRepo.ValidateVersionId(context.McVersion);
            List<OptiFineVersion> forMc = await FetchVersionsForMcAsync(context).ConfigureAwait(false);
            OptiFineVersion entry = null;
            if (context.LoaderVersion != null)
            {
                entry = forMc.Find(e => string.Equals(e.Name, context.LoaderVersion, StringComparison.OrdinalIgnoreCase));
            }
            else if (forMc.Count > 0)
            {
                entry = forMc[0];
            }

            if (entry == null)
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (OptiFine " + context.McVersion + ")");
            }

            ValidateInstallerFileName(entry.FileName);
            string jarPath = Path.Combine(tempDir, entry.FileName);
            await DownloadInstallerAsync(context, entry, jarPath).ConfigureAwait(false);
            context.ResolvedLoaderVersion = entry.Name;
            return jarPath;
        }

        public async Task InstallAsync(LoaderInstallContext context)
        {
            List<OptiFineVersion> forMc = await FetchVersionsForMcAsync(context).ConfigureAwait(false);
            OptiFineVersion entry = null;

            if (context.LoaderVersion != null)
            {
                for (int i = 0; i < forMc.Count; i++)
                {
                    if (string.Equals(forMc[i].Name, context.LoaderVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = forMc[i];
                        break;
                    }
                }

                if (entry == null)
                {
                    throw new InvalidOperationException(L.Loaders.VersionNotFound + " (" + context.LoaderVersion + ")");
                }
            }
            else if (forMc.Count > 0)
            {
                entry = forMc[0];
            }
            else
            {
                throw new InvalidOperationException(L.Loaders.NoVersionForMc + " (OptiFine " + context.McVersion + ")");
            }

            GameRepo.ValidateVersionId(context.McVersion);
            if (!string.IsNullOrEmpty(context.BaseVersionId))
            {
                GameRepo.ValidateVersionId(context.BaseVersionId);
            }

            ValidateInstallerFileName(entry.FileName);
            GameRepo.ValidateVersionId(entry.Name);
            context.NewVersionId = (context.BaseVersionId ?? context.McVersion) + "-optifine-" + entry.Name;
            GameRepo.ValidateVersionId(context.NewVersionId);

            string libraryName = "optifine:OptiFine:" + context.McVersion + "_" + entry.Name;
            var maven = MavenName.Parse(libraryName);
            string localPath = RemoteFile.CombineLibrariesPath(context.Repo.LibrariesDir, maven.RelativePath);
            string tempDir = Path.Combine(Path.GetTempPath(), "moonlauncher-optifine-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                context.Report(L.Loaders.StageInstaller, 0.2);
                string installerPath = Path.Combine(tempDir, entry.FileName);
                await DownloadInstallerAsync(context, entry, installerPath).ConfigureAwait(false);

                string launchwrapperName = ExtractLaunchWrapper(context, installerPath) ?? "net.minecraft:launchwrapper:1.12";
                Directory.CreateDirectory(Path.GetDirectoryName(localPath));
                var request = new ProcessorRequest
                {
                    JavaVersion = VersionInfo.Load(context.Repo.VersionsDir, context.McVersion),
                    Classpath = new List<string> { installerPath },
                    MainClass = "optifine.Patcher",
                    Arguments = new List<string> { context.Repo.VersionJarPath(context.McVersion), installerPath, localPath },
                    WorkingDirectory = tempDir,
                    Name = entry.FileName,
                };
                await context.ProcessorRunner.RunAsync(context, request).ConfigureAwait(false);
                if (!File.Exists(localPath) || new FileInfo(localPath).Length == 0)
                {
                    throw new IOException(L.Game.ProcessorOutputInvalid + " (" + entry.FileName + ")");
                }

                await WritePatchedVersionJson(context, libraryName, localPath, installerPath, launchwrapperName).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static async Task WritePatchedVersionJson(LoaderInstallContext context, string libraryName, string localPath, string installerPath, string launchwrapperName)
        {
            bool onLoader = !string.IsNullOrEmpty(context.BaseVersionId)
                && !string.Equals(context.BaseVersionId, context.McVersion, StringComparison.OrdinalIgnoreCase);
            string baseVersionId = onLoader ? context.BaseVersionId : context.McVersion;
            JNode baseJson = JNode.Parse(File.ReadAllText(context.Repo.VersionJsonPath(baseVersionId)));
            var json = JNode.CreateObject();
            json["type"] = JNode.CreateString("release");
            string mainClass = onLoader ? JsonFields.String(baseJson, "mainClass") : null;
            json["mainClass"] = JNode.CreateString(
                string.IsNullOrEmpty(mainClass) ? "net.minecraft.launchwrapper.Launch" : mainClass);
            JNode libraries = JNode.CreateArray();
            libraries.Add(LoaderProfileBuilder.EmbeddedLibraryNode(libraryName, localPath));
            libraries.Add(LaunchWrapperNode(launchwrapperName, context.Repo.LibrariesDir));
            json["libraries"] = libraries;
            string tweakClass = ReadManifestTweakClass(localPath)
                ?? ReadManifestTweakClass(installerPath)
                ?? "optifine.OptiFineTweaker";
            LoaderProfileBuilder.AppendTweakClass(json, baseJson, tweakClass);

            await context.WriteVersionJsonAsync(json).ConfigureAwait(false);
        }

        internal static string ReadManifestTweakClass(string jarPath)
        {
            try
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
                        Match match = Regex.Match(reader.ReadToEnd(), @"(?m)^TweakClass:[ \t]*([^\r\n]+)");
                        return match.Success ? match.Groups[1].Value.Trim() : null;
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private const string Sha256MetadataUrlSetting = "optifine.sha256MetadataUrl";

        private static async Task DownloadInstallerAsync(LoaderInstallContext context, OptiFineVersion entry, string installerPath)
        {
            ValidateInstallerFileName(entry.FileName);
            try
            {
                string mode = context.Settings == null
                    ? MirrorRules.ModeMirrorFirst
                    : context.Settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
                bool officialOnly = string.Equals(mode, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
                bool officialFirst = string.Equals(mode, MirrorRules.ModeOfficialFirst, StringComparison.OrdinalIgnoreCase);
                string mirror = BuildMirrorUrl(context.McVersion, entry);
                bool mirrorEnabled = !officialOnly && mirror != null && MirrorSet.IsMirrorEnabled(mirror, context.Settings);
                List<string> urls = null;
                if (!officialFirst && mirrorEnabled)
                {
                    try
                    {
                        urls = new List<string> { mirror };
                        await context.DownloadFileAsync(RemoteFile.Create(installerPath, null, -1, urls)).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        TryDeleteInstaller(installerPath);
                        urls = null;
                    }
                }

                if (urls == null)
                {
                    urls = await ResolveDownloadUrlsAsync(context, entry).ConfigureAwait(false);
                    await context.DownloadFileAsync(RemoteFile.Create(installerPath, null, -1, urls)).ConfigureAwait(false);
                }

                string expectedSha256 = await ResolveTrustedSha256Async(context, entry, urls).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(expectedSha256))
                {
                    VerifyInstallerSha256(installerPath, expectedSha256);
                }
            }
            catch
            {
                TryDeleteInstaller(installerPath);
                throw;
            }
        }

        internal static void ValidateInstallerFileName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)
                || Path.IsPathRooted(fileName)
                || Path.GetFileName(fileName) != fileName
                || fileName.IndexOf('/') >= 0
                || fileName.IndexOf('\\') >= 0
                || fileName.IndexOf(':') >= 0
                || fileName == "."
                || fileName == ".."
                || fileName[0] == '.'
                || fileName[fileName.Length - 1] == '.'
                || char.IsWhiteSpace(fileName[0])
                || char.IsWhiteSpace(fileName[fileName.Length - 1]))
            {
                throw new InvalidDataException(string.Format(L.Content.Pack.PathUnsafe, fileName ?? string.Empty));
            }

            for (int i = 0; i < fileName.Length; i++)
            {
                char c = fileName[i];
                if (char.IsControl(c) || "<>\"|?*".IndexOf(c) >= 0)
                {
                    throw new InvalidDataException(string.Format(L.Content.Pack.PathUnsafe, fileName));
                }
            }
        }

        private static async Task<string> ResolveTrustedSha256Async(LoaderInstallContext context, OptiFineVersion entry, IList<string> downloadUrls)
        {
            string template = context.Settings == null ? null : context.Settings.GetString(Sha256MetadataUrlSetting, null);
            if (string.IsNullOrWhiteSpace(template))
            {
                Log.Warn("optifine sha256 metadata url is not configured; skipping external sha256 check for " + entry.FileName);
                return null;
            }

            string metadataUrl = template
                .Replace("{fileName}", Uri.EscapeDataString(entry.FileName))
                .Replace("{mcVersion}", Uri.EscapeDataString(context.McVersion))
                .Replace("{version}", Uri.EscapeDataString(entry.Name));
            Uri metadataUri;
            if (!Uri.TryCreate(metadataUrl, UriKind.Absolute, out metadataUri)
                || !string.Equals(metadataUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(L.Loaders.InstallerChecksumUnavailable);
            }

            for (int i = 0; i < downloadUrls.Count; i++)
            {
                Uri downloadUri;
                if (Uri.TryCreate(downloadUrls[i], UriKind.Absolute, out downloadUri)
                    && string.Equals(downloadUri.Host, metadataUri.Host, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(L.Loaders.InstallerChecksumUnavailable);
                }
            }

            try
            {
                string text = await context.Http.GetStringAsync(metadataUri.AbsoluteUri, context.CancellationToken).ConfigureAwait(false);
                return ExtractSha256(text, entry.FileName);
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("optifine sha256 metadata unavailable: " + ex.Message);
                throw new InvalidDataException(L.Loaders.InstallerChecksumUnavailable);
            }
        }

        internal static string ExtractSha256(string metadataText, string fileName)
        {
            if (string.IsNullOrWhiteSpace(metadataText))
            {
                return null;
            }

            string trimmed = metadataText.Trim();
            if (IsSha256Hex(trimmed))
            {
                return trimmed.ToLowerInvariant();
            }

            try
            {
                JNode root = JNode.Parse(trimmed);
                if (root == null || root.Type != JNodeType.Object)
                {
                    return null;
                }

                string value = JsonFields.String(root, fileName);
                if (value == null)
                {
                    value = JsonFields.String(root, "sha256");
                }

                if (value == null && root["files"] != null)
                {
                    JNode fileNode = root["files"][fileName];
                    value = fileNode != null && fileNode.Type == JNodeType.Object
                        ? JsonFields.String(fileNode, "sha256")
                        : fileNode == null || fileNode.Type != JNodeType.String ? null : fileNode.AsString();
                }

                return IsSha256Hex(value) ? value.ToLowerInvariant() : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static void VerifyInstallerSha256(string installerPath, string expectedSha256)
        {
            if (!IsSha256Hex(expectedSha256))
            {
                TryDeleteInstaller(installerPath);
                throw new InvalidDataException(L.Loaders.InstallerChecksumUnavailable);
            }

            string actual;
            using (var stream = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
            }

            if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteInstaller(installerPath);
                throw new InvalidDataException(L.Loaders.InstallerChecksumMismatch);
            }
        }

        private static bool IsSha256Hex(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64)
            {
                return false;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                {
                    return false;
                }
            }

            return true;
        }

        private static void TryDeleteInstaller(string path)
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

        private static string BuildMirrorUrl(string mcVersion, OptiFineVersion entry)
        {
            string[] parts = entry.Name.Split('_');
            if (parts.Length < 2)
            {
                return null;
            }

            string type = string.Join("_", parts, 0, parts.Length - 1);
            return "https://bmclapi2.bangbang93.com/optifine/" + mcVersion + "/" + type + "/" + parts[parts.Length - 1];
        }

        private static async Task<List<string>> ResolveDownloadUrlsAsync(LoaderInstallContext context, OptiFineVersion entry)
        {
            var urls = new List<string>();
            string mode = context.Settings == null
                ? MirrorRules.ModeMirrorFirst
                : context.Settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
            bool officialOnly = string.Equals(mode, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            bool officialFirst = string.Equals(mode, MirrorRules.ModeOfficialFirst, StringComparison.OrdinalIgnoreCase);
            string mirror = BuildMirrorUrl(context.McVersion, entry);

            bool mirrorEnabled = !officialOnly && mirror != null && MirrorSet.IsMirrorEnabled(mirror, context.Settings);
            string directUrl = "https://optifine.net/download?f=" + Uri.EscapeDataString(entry.FileName);
            if (officialFirst)
            {
                urls.Add(directUrl);
            }
            else if (mirrorEnabled)
            {
                urls.Add(mirror);
            }

            if (!urls.Contains(directUrl))
            {
                urls.Add(directUrl);
            }

            try
            {
                string page = await context.GetStringFirstWorkingAsync(
                    new List<string> { "https://optifine.net/adloadx?f=" + Uri.EscapeDataString(entry.FileName) }).ConfigureAwait(false);
                string link = ParseDownloadLinkPage(page);
                if (link != null)
                {
                    string adLink = "https://optifine.net/" + link;
                    if (!urls.Contains(adLink))
                    {
                        urls.Add(adLink);
                    }
                }
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn("optifine download page failed: " + ex.Message);
            }

            if (officialFirst && mirrorEnabled)
            {
                urls.Add(mirror);
            }

            if (urls.Count == 0)
            {
                throw new IOException(L.Game.NoDownloadSource + " (" + entry.FileName + ")");
            }

            return urls;
        }

        // 返回 launchwrapper-of 的坐标并把内嵌 jar 解到 libraries；老版本 jar 没有该文件
        private static string ExtractLaunchWrapper(LoaderInstallContext context, string optiFineJarPath)
        {
            using (var stream = new FileStream(optiFineJarPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                ZipArchiveEntry versionEntry = zip.GetEntry("launchwrapper-of.txt");
                if (versionEntry == null)
                {
                    return null;
                }

                string version;
                using (var reader = new StreamReader(versionEntry.Open()))
                {
                    version = reader.ReadToEnd().Trim();
                }

                ZipArchiveEntry jarEntry = zip.GetEntry("launchwrapper-of-" + version + ".jar");
                if (jarEntry == null || version.Length == 0)
                {
                    return null;
                }

                string name = "optifine:launchwrapper-of:" + version;
                string target = RemoteFile.CombineLibrariesPath(
                    context.Repo.LibrariesDir,
                    MavenName.Parse(name).RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                jarEntry.ExtractToFile(target, true);
                return name;
            }
        }

        private static JNode LaunchWrapperNode(string name, string librariesDir)
        {
            if (name.StartsWith("optifine:", StringComparison.Ordinal))
            {
                string localPath = RemoteFile.CombineLibrariesPath(librariesDir, MavenName.Parse(name).RelativePath);
                return LoaderProfileBuilder.EmbeddedLibraryNode(name, localPath);
            }

            var node = JNode.CreateObject();
            node["name"] = JNode.CreateString(name);
            node["url"] = JNode.CreateString("https://libraries.minecraft.net/");
            return node;
        }

        private static async Task<List<OptiFineVersion>> FetchVersionsForMcAsync(LoaderInstallContext context)
        {
            var urls = new List<string>();
            string bmclUrl = BmclapiOptiFineListPrefix + Uri.EscapeDataString(context.McVersion);
            string mode = context.Settings == null
                ? MirrorRules.ModeMirrorFirst
                : context.Settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
            bool officialOnly = string.Equals(mode, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            bool officialFirst = string.Equals(mode, MirrorRules.ModeOfficialFirst, StringComparison.OrdinalIgnoreCase);
            bool mirrorEnabled = !officialOnly && MirrorSet.IsMirrorEnabled(bmclUrl, context.Settings);
            if (officialFirst)
            {
                urls.Add(DownloadsPageUrl);
            }

            if (mirrorEnabled)
            {
                urls.Add(bmclUrl);
            }

            if (!officialFirst)
            {
                urls.Add(DownloadsPageUrl);
            }

            var netHttp = context.Http as NetHttpClient;
            return await SourceRacer.RaceAsync(
                urls,
                async (url, ct) =>
                {
                    string text = netHttp != null
                        ? await netHttp.GetStringOnceAsync(url, ct).ConfigureAwait(false)
                        : await context.Http.GetStringAsync(url, ct).ConfigureAwait(false);
                    if (url.StartsWith(BmclapiOptiFineListPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        List<OptiFineVersion> mirrored = ParseBmclapiList(text, context.McVersion);
                        if (mirrored == null || mirrored.Count == 0)
                        {
                            throw new InvalidDataException("empty optifine mirror list");
                        }

                        return mirrored;
                    }

                    List<OptiFineVersion> all = ParseDownloadsPage(text);
                    if (all.Count == 0)
                    {
                        throw new InvalidDataException(L.Loaders.DownloadsPageChanged);
                    }

                    var matched = new List<OptiFineVersion>();
                    foreach (OptiFineVersion item in all)
                    {
                        if (ExtractOptiFineName(item.FileName, context.McVersion) != null)
                        {
                            matched.Add(item);
                        }
                    }

                    return matched;
                },
                context.CancellationToken).ConfigureAwait(false);
        }

        internal static List<OptiFineVersion> ParseBmclapiList(string jsonText, string mcVersion)
        {
            if (string.IsNullOrWhiteSpace(jsonText))
            {
                return null;
            }

            JNode array = JNode.Parse(jsonText);
            if (array == null || array.Type != JNodeType.Array)
            {
                return null;
            }

            var result = new List<OptiFineVersion>();
            for (int i = 0; i < array.Count; i++)
            {
                JNode item = array.Get(i);
                if (item == null || item.Type != JNodeType.Object)
                {
                    continue;
                }

                string type = JsonFields.String(item, "type");
                string patch = JsonFields.String(item, "patch");
                if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(patch))
                {
                    continue;
                }

                string name = type + "_" + patch;
                string fileName = JsonFields.String(item, "filename");
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    fileName = "OptiFine_" + mcVersion + "_" + name + ".jar";
                }

                string forge = JsonFields.String(item, "forge");
                if (string.IsNullOrWhiteSpace(forge) || string.Equals(forge, "N/A", StringComparison.OrdinalIgnoreCase))
                {
                    forge = null;
                }

                result.Add(new OptiFineVersion
                {
                    Name = name,
                    FileName = fileName,
                    ForgeCompat = forge,
                    Preview = fileName.StartsWith("preview_", StringComparison.OrdinalIgnoreCase),
                });
            }

            return result;
        }

        internal static List<OptiFineVersion> ParseDownloadsPage(string html)
        {
            var result = new List<OptiFineVersion>();
            if (string.IsNullOrEmpty(html))
            {
                return result;
            }

            // 按 <h2>Minecraft x.y.z</h2> 切段；行内字段官网改过排版就会失配
            string[] sections = Regex.Split(html, "<h2>Minecraft ");
            for (int i = 1; i < sections.Length; i++)
            {
                string section = sections[i];
                int headerEnd = section.IndexOf('<');
                if (headerEnd <= 0)
                {
                    continue;
                }

                string mc = section.Substring(0, headerEnd).Trim();
                MatchCollection rows = Regex.Matches(
                    section,
                    "<tr class='downloadLine[^']*'>(.*?)</tr>",
                    RegexOptions.Singleline);
                foreach (Match row in rows)
                {
                    string body = row.Groups[1].Value;
                    Match fileMatch = Regex.Match(body, "adloadx\\?f=([^\"'&]+)");
                    if (!fileMatch.Success)
                    {
                        continue;
                    }

                    string fileName = WebUtility.HtmlDecode(fileMatch.Groups[1].Value);
                    string name = ExtractOptiFineName(fileName, mc);
                    if (name == null)
                    {
                        continue;
                    }

                    string forge = Regex.Match(body, "<td class='colForge'>([^<]*)</td>").Groups[1].Value.Trim();
                    if (forge.StartsWith("Forge ", StringComparison.Ordinal))
                    {
                        forge = forge.Substring("Forge ".Length).Trim();
                    }

                    if (forge.Length == 0 || forge == "N/A")
                    {
                        forge = null;
                    }

                    result.Add(new OptiFineVersion
                    {
                        Name = name,
                        FileName = fileName,
                        ForgeCompat = forge,
                        Preview = fileName.StartsWith("preview_", StringComparison.OrdinalIgnoreCase),
                    });
                }
            }

            return result;
        }

        internal static string ParseDownloadLinkPage(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return null;
            }

            Match match = Regex.Match(html, "downloadx\\?f=[^\"']+");
            return match.Success ? WebUtility.HtmlDecode(match.Value) : null;
        }

        private static string ExtractOptiFineName(string fileName, string mcVersion)
        {
            const string prefix = "OptiFine_";
            const string suffix = ".jar";
            if (!fileName.StartsWith(prefix, StringComparison.Ordinal) || !fileName.EndsWith(suffix, StringComparison.Ordinal))
            {
                return null;
            }

            string middle = fileName.Substring(prefix.Length, fileName.Length - prefix.Length - suffix.Length);
            string mcPrefix = mcVersion + "_";
            return middle.StartsWith(mcPrefix, StringComparison.Ordinal)
                ? middle.Substring(mcPrefix.Length)
                : null;
        }
    }
}
