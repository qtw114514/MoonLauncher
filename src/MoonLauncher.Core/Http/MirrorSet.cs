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
            "https://files.mcimirror.top",
        };

        public static IList<string> Sources(string group)
        {
            return Sources(group, null);
        }

        // Settings 里 mirrors.<group> 字符串数组可覆盖内置表
        public static IList<string> Sources(string group, MoonLauncher.Core.Settings.Settings settings)
        {
            IList<string> baseSources = null;
            if (settings != null)
            {
                IList<string> custom = settings.GetStringList("mirrors." + group);
                if (custom != null && custom.Count > 0)
                {
                    baseSources = custom;
                }
            }

            bool builtin = false;
            if (baseSources == null)
            {
                builtin = true;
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

            if (builtin && settings != null)
            {
                bool bmclapi = settings.GetBool("mirrors.bmclapi", true);
                bool mcim = settings.GetBool("mirrors.mcim", true);
                var filtered = new List<string>();
                for (int i = 0; i < baseSources.Count; i++)
                {
                    string source = baseSources[i];
                    if (!bmclapi && source.IndexOf("bmclapi", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    if (!mcim && source.IndexOf("mcimirror", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    filtered.Add(source);
                }

                baseSources = filtered;
            }

            IList<string> result = new List<string>(baseSources);
            if (settings != null)
            {
                IList<string> customMirrors = CustomMirrorStore.Urls(settings);
                if (customMirrors.Count > 0)
                {
                    int index = result.Count > 1 ? 1 : result.Count;
                    for (int i = 0; i < customMirrors.Count; i++)
                    {
                        result.Insert(index + i, customMirrors[i]);
                    }
                }
            }

            return result;
        }
    }
}
