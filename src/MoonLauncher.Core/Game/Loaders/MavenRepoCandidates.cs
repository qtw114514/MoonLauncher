using System;
using System.Collections.Generic;
using MoonLauncher.Core.Http;

namespace MoonLauncher.Core.Game.Loaders
{
    // loader 构件与元数据的候选 maven 根，顺序即优先级：
    // 私有 pull-through（download.mavenMirror，分号分隔多个，按标准 maven 布局代理）、BMCLAPI /maven、官方仓库根，按顺序尝试
    internal static class MavenRepoCandidates
    {
        public const string MavenMirrorKey = "download.mavenMirror";
        public const string BmclapiMavenBase = "https://bmclapi2.bangbang93.com/maven/";

        public static IList<string> Roots(MoonLauncher.Core.Settings.Settings settings, string officialBase)
        {
            return Roots(settings, officialBase, null);
        }

        // extraRoots 插在 BMCLAPI 之后、官方之前（如高校 BMCLAPI 镜像站）
        public static IList<string> Roots(MoonLauncher.Core.Settings.Settings settings, string officialBase, IList<string> extraRoots)
        {
            string mode = settings == null
                ? MirrorRules.ModeMirrorFirst
                : settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
            bool officialOnly = string.Equals(mode, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            bool officialFirst = string.Equals(mode, MirrorRules.ModeOfficialFirst, StringComparison.OrdinalIgnoreCase);
            string official = string.IsNullOrEmpty(officialBase)
                ? null
                : officialBase.EndsWith("/", StringComparison.Ordinal) ? officialBase : officialBase + "/";
            var roots = new List<string>();
            if (officialFirst && official != null)
            {
                roots.Add(official);
            }

            if (!officialOnly)
            {
                if (settings != null)
                {
                    string[] parts = settings.GetString(MavenMirrorKey, string.Empty).Split(';');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string root = parts[i].Trim().TrimEnd('/');
                        if (root.Length > 0)
                        {
                            roots.Add(root + "/");
                        }
                    }
                }

                if (MirrorSet.IsMirrorEnabled(BmclapiMavenBase, settings))
                {
                    roots.Add(BmclapiMavenBase);
                }

                bool extraEnabled = settings == null || settings.GetBool("mirrors.bmclapi", true);
                if (extraEnabled && extraRoots != null)
                {
                    for (int i = 0; i < extraRoots.Count; i++)
                    {
                        string root = extraRoots[i];
                        if (!string.IsNullOrEmpty(root) && MirrorSet.IsMirrorEnabled(root, settings))
                        {
                            roots.Add(root.EndsWith("/", StringComparison.Ordinal) ? root : root + "/");
                        }
                    }
                }
            }

            if (!officialFirst && official != null)
            {
                roots.Add(official);
            }

            return roots;
        }

        public static List<string> Urls(MoonLauncher.Core.Settings.Settings settings, string officialBase, string relativePath)
        {
            return Urls(settings, officialBase, relativePath, null);
        }

        public static List<string> Urls(MoonLauncher.Core.Settings.Settings settings, string officialBase, string relativePath, IList<string> extraRoots)
        {
            IList<string> roots = Roots(settings, officialBase, extraRoots);
            var urls = new List<string>(roots.Count);
            for (int i = 0; i < roots.Count; i++)
            {
                urls.Add(roots[i] + relativePath);
            }

            return urls;
        }
    }
}
