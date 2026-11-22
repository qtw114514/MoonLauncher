using System;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    public static class LaunchRules
    {
        public static string CurrentOsName
        {
            get
            {
                if (PlatformInfo.IsWindows)
                {
                    return "windows";
                }

                if (PlatformInfo.IsMac)
                {
                    return "osx";
                }

                return "linux";
            }
        }

        // 无 rules 视为允许；最后一条命中规则决定结果，与官方启动器一致
        public static bool Allows(JNode rules)
        {
            if (rules == null || rules.Type != JNodeType.Array || rules.Count == 0)
            {
                return true;
            }

            bool allowed = false;
            for (int i = 0; i < rules.Count; i++)
            {
                JNode rule = rules.Get(i);
                if (RuleMatches(rule))
                {
                    allowed = string.Equals(JsonFields.String(rule, "action"), "allow", StringComparison.Ordinal);
                }
            }

            return allowed;
        }

        // natives-<os>[-arch]：任意平台的 native classifier
        public static bool IsNativeClassifier(string classifier)
        {
            return !string.IsNullOrEmpty(classifier) && classifier.StartsWith("natives-", StringComparison.Ordinal);
        }

        // 1.19+ 原生库以 natives-<os>[-arch] 作 classifier；osx 与 macos 两种写法都存在
        public static bool IsNativeClassifierForCurrentPlatform(string classifier)
        {
            if (!IsNativeClassifier(classifier))
            {
                return false;
            }

            string rest = classifier.Substring("natives-".Length);
            int osTokenLength;
            bool osMatches;
            if (rest.StartsWith("windows", StringComparison.Ordinal))
            {
                osTokenLength = "windows".Length;
                osMatches = PlatformInfo.IsWindows;
            }
            else if (rest.StartsWith("linux", StringComparison.Ordinal))
            {
                osTokenLength = "linux".Length;
                osMatches = PlatformInfo.IsLinux;
            }
            else if (rest.StartsWith("osx", StringComparison.Ordinal))
            {
                osTokenLength = "osx".Length;
                osMatches = PlatformInfo.IsMac;
            }
            else if (rest.StartsWith("macos", StringComparison.Ordinal))
            {
                osTokenLength = "macos".Length;
                osMatches = PlatformInfo.IsMac;
            }
            else
            {
                return false;
            }

            if (!osMatches)
            {
                return false;
            }

            string suffix = rest.Substring(osTokenLength);
            if (suffix.Length == 0)
            {
                // 无架构后缀的是官方 x64 原生包；arm64 会另给 natives-<os>-arm64
                return PlatformInfo.Arch == "x64";
            }

            return suffix[0] == '-'
                && NativeArchMatches(suffix.Substring(1), PlatformInfo.Arch);
        }

        private static bool NativeArchMatches(string jsonArch, string hostArch)
        {
            if (string.IsNullOrEmpty(jsonArch))
            {
                return false;
            }

            string arch = jsonArch.Trim().ToLowerInvariant();
            if (arch == "arm64" || arch == "aarch64")
            {
                return hostArch == "arm64";
            }

            if (arch == "x86_64" || arch == "x64" || arch == "amd64")
            {
                return hostArch == "x64";
            }

            if (arch == "x86" || arch == "i386" || arch == "i686")
            {
                return hostArch == "x86";
            }

            return string.Equals(jsonArch, hostArch, StringComparison.OrdinalIgnoreCase);
        }

        private static bool RuleMatches(JNode rule)
        {
            JNode os = JsonFields.Nav(rule, "os");
            if (os != null)
            {
                string name = JsonFields.String(os, "name");
                if (name != null && !name.Equals(CurrentOsName, StringComparison.Ordinal))
                {
                    return false;
                }

                string arch = JsonFields.String(os, "arch");
                if (arch != null && !NativeArchMatches(arch, PlatformInfo.Arch))
                {
                    return false;
                }
            }

            JNode features = JsonFields.Nav(rule, "features");
            if (features != null && features.Type == JNodeType.Object)
            {
                foreach (var pair in features.Properties())
                {
                    // 安装阶段没有任何 feature 处于开启状态；要求开启的规则不命中
                    if (pair.Value != null && pair.Value.Type == JNodeType.Bool && pair.Value.AsBool())
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
