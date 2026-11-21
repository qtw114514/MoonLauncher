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
            if (settings != null)
            {
                IList<string> custom = settings.GetStringList("mirrors." + group);
                if (custom != null && custom.Count > 0)
                {
                    return custom;
                }
            }

            if (string.Equals(group, GroupVersionManifest, StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>(BuiltinVersionManifest);
            }

            if (string.Equals(group, GroupAssets, StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>(BuiltinAssets);
            }

            return new List<string>();
        }
    }
}
