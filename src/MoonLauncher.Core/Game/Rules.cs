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

        // 1.19+ 原生库以 natives-<os>[-arch] 作 classifier；osx 与 macos 两种写法都存在
        public static bool IsNativeClassifierForCurrentPlatform(string classifier)
        {
            if (string.IsNullOrEmpty(classifier) || !classifier.StartsWith("natives-", StringComparison.Ordinal))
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

            // 剩余部分为空（当前平台通 classifier）或恰为当前架构
            string suffix = rest.Substring(osTokenLength);
            if (suffix.Length == 0)
            {
                return true;
            }

            return suffix[0] == '-'
                && string.Equals(suffix.Substring(1), PlatformInfo.Arch, StringComparison.OrdinalIgnoreCase);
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
                if (arch != null)
                {
                    // 官方 JSON 里 arch 只有 x86，语义是 32 位系统
                    if (arch.Equals("x86", StringComparison.Ordinal) && PlatformInfo.Is64Bit)
                    {
                        return false;
                    }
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
