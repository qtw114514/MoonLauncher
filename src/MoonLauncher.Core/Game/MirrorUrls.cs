using System;
using System.Collections.Generic;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Game
{
    // Mojang 各主机在国内的镜像路径事实集中在这里；URL 全部按「基地址 + 原路径」拼接
    internal static class MirrorUrls
    {
        private const string JavaRuntimeIndexPath =
            "/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";

        internal static List<string> VersionManifestUrls(MoonLauncher.Core.Settings.Settings settings)
        {
            var urls = new List<string>();
            foreach (string source in MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings))
            {
                urls.Add(source.TrimEnd('/') + "/mc/game/version_manifest_v2.json");
            }

            return urls;
        }

        // piston-meta / piston-data 系（版本 json、client jar、Java 运行时索引）镜像只换主机，路径不变
        internal static List<string> SamePathOnManifestMirrors(string officialUrl, MoonLauncher.Core.Settings.Settings settings)
        {
            var urls = new List<string>();
            if (string.IsNullOrEmpty(officialUrl))
            {
                return urls;
            }

            int schemeEnd = officialUrl.IndexOf("://", StringComparison.Ordinal);
            int pathStart = schemeEnd >= 0 ? officialUrl.IndexOf('/', schemeEnd + 3) : -1;
            string path = pathStart >= 0 ? officialUrl.Substring(pathStart) : string.Empty;
            string officialHost = path.StartsWith("/v1/objects/", StringComparison.Ordinal)
                ? "https://piston-data.mojang.com"
                : null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string source in MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings))
            {
                string baseUrl = officialHost != null && IsOfficialManifestHost(source) ? officialHost : source;
                AddDistinct(urls, seen, baseUrl.TrimEnd('/') + path);
            }

            AddDistinct(urls, seen, officialUrl);
            return urls;
        }

        internal static List<string> JavaRuntimeIndexUrls(MoonLauncher.Core.Settings.Settings settings)
        {
            return SamePathOnManifestMirrors("https://piston-meta.mojang.com" + JavaRuntimeIndexPath, settings);
        }

        // BMCLAPI 把整个 Maven 仓库镜像在 /maven 路径下
        internal static List<string> LibraryArtifactUrls(string absoluteUrl, string mavenRelativePath, string sourceMode = null)
        {
            var urls = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string mirrorUrl = string.IsNullOrWhiteSpace(absoluteUrl) || string.IsNullOrWhiteSpace(mavenRelativePath)
                ? null
                : "https://bmclapi2.bangbang93.com/maven/" + mavenRelativePath;
            bool mirrorFirst = string.Equals(sourceMode, MoonLauncher.Core.Http.MirrorRules.ModeMirrorFirst, StringComparison.OrdinalIgnoreCase);
            bool officialOnly = string.Equals(sourceMode, MoonLauncher.Core.Http.MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            if (mirrorFirst && mirrorUrl != null)
            {
                AddDistinct(urls, seen, mirrorUrl);
            }

            if (!string.IsNullOrWhiteSpace(absoluteUrl))
            {
                AddDistinct(urls, seen, absoluteUrl);
            }
            if (!mirrorFirst && !officialOnly && mirrorUrl != null)
            {
                AddDistinct(urls, seen, mirrorUrl);
            }

            return urls;
        }

        internal static List<string> AssetUrls(string hash, MoonLauncher.Core.Settings.Settings settings)
        {
            var urls = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string subPath = hash.Substring(0, 2) + "/" + hash;
            foreach (string source in MirrorSet.Sources(MirrorSet.GroupAssets, settings))
            {
                // BMCLAPI 的资源镜像挂在 /assets 子路径，其余源直接按 hash 分目录
                string prefix = source.IndexOf("bmclapi", StringComparison.OrdinalIgnoreCase) >= 0 ? "/assets/" : "/";
                AddDistinct(urls, seen, source.TrimEnd('/') + prefix + subPath);
            }

            return urls;
        }

        private static bool IsOfficialManifestHost(string url)
        {
            return url.IndexOf("mojang.com", StringComparison.OrdinalIgnoreCase) >= 0
                || url.IndexOf("minecraft.net", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void AddDistinct(List<string> urls, HashSet<string> seen, string url)
        {
            if (!string.IsNullOrEmpty(url) && seen.Add(url))
            {
                urls.Add(url);
            }
        }
    }
}
