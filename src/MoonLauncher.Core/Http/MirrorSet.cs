using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Http
{
    // 资源类与版本清单类分开成组；组内顺序即默认优先级
    public static class MirrorSet
    {
        public const string GroupVersionManifest = "version-manifest";
        public const string GroupAssets = "assets";

        // BMCLAPI 在国内网络下通常最快，官方源兜底
        private static readonly string[] BuiltinVersionManifest =
        {
            "https://bmclapi2.bangbang93.com",
            "https://piston-meta.mojang.com",
        };

        private static readonly string[] BuiltinAssets =
        {
            "https://bmclapi2.bangbang93.com",
            "https://resources.download.minecraft.net",
        };

        public static IList<string> Sources(string group)
        {
            return Sources(group, null);
        }

        // Settings 里 mirrors.<group> 字符串数组可覆盖内置表
        public static IList<string> Sources(string group, MoonLauncher.Core.Settings.Settings settings)
        {
            string policy = settings == null
                ? MirrorRules.ModeMirrorFirst
                : settings.GetString("download.gameSource", MirrorRules.ModeMirrorFirst);
            bool officialOnly = string.Equals(policy, MirrorRules.ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            IList<string> baseSources = null;
            if (settings != null && !officialOnly)
            {
                IList<string> custom = settings.GetStringList("mirrors." + group);
                if (custom != null && custom.Count > 0)
                {
                    baseSources = custom;
                }
            }

            if (baseSources == null)
            {
                if (string.Equals(group, GroupVersionManifest, StringComparison.OrdinalIgnoreCase))
                {
                    baseSources = new List<string>(BuiltinVersionManifest);
                }
                else if (string.Equals(group, GroupAssets, StringComparison.OrdinalIgnoreCase))
                {
                    baseSources = new List<string>(BuiltinAssets);
                }
                else
                {
                    return new List<string>();
                }
            }

            if (settings != null)
            {
                var filtered = new List<string>();
                for (int i = 0; i < baseSources.Count; i++)
                {
                    string source = baseSources[i];
                    if (!IsMirrorEnabled(source, settings))
                    {
                        continue;
                    }

                    if (officialOnly && !IsOfficial(source))
                    {
                        continue;
                    }

                    filtered.Add(source);
                }

                if (string.Equals(policy, "officialFirst", StringComparison.OrdinalIgnoreCase))
                {
                    var official = new List<string>();
                    var mirrors = new List<string>();
                    for (int i = 0; i < filtered.Count; i++)
                    {
                        if (IsOfficial(filtered[i]))
                        {
                            official.Add(filtered[i]);
                        }
                        else
                        {
                            mirrors.Add(filtered[i]);
                        }
                    }

                    official.AddRange(mirrors);
                    filtered = official;
                }

                baseSources = filtered;
            }

            IList<string> result = new List<string>(baseSources);
            if (settings != null && !officialOnly)
            {
                IList<string> customMirrors = CustomMirrorStore.Urls(settings);
                if (customMirrors.Count > 0)
                {
                    bool append = string.Equals(policy, "officialFirst", StringComparison.OrdinalIgnoreCase);
                    int index = append ? result.Count : (result.Count > 1 ? 1 : result.Count);
                    for (int i = 0; i < customMirrors.Count; i++)
                    {
                        result.Insert(index + i, customMirrors[i]);
                    }
                }
            }

            return result;
        }

        // mirrors.bmclapi / mirrors.mcim 总开关按 URL 子串判定；MirrorSet 与 MirrorRules 共用
        internal static bool IsMirrorEnabled(string url, MoonLauncher.Core.Settings.Settings settings)
        {
            if (settings == null)
            {
                return true;
            }

            if (!settings.GetBool("mirrors.bmclapi", true) && url.IndexOf("bmclapi", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            if (!settings.GetBool("mirrors.mcim", true) && url.IndexOf("mcimirror", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return true;
        }

        private static bool IsOfficial(string url)
        {
            return url.IndexOf("mojang.com", StringComparison.OrdinalIgnoreCase) >= 0
                || url.IndexOf("minecraft.net", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
