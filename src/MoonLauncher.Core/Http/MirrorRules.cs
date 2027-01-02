using System;
using System.Collections.Generic;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Http
{
    public sealed class MirrorRule
    {
        public MirrorRule()
        {
        }

        public MirrorRule(string prefix, string replacement, string name)
        {
            Prefix = prefix;
            Replacement = replacement;
            Name = name;
        }

        public string Prefix { get; set; }

        public string Replacement { get; set; }

        // 按名禁用用；空名不参与禁用匹配
        public string Name { get; set; }
    }

    // 前缀替换式镜像规则引擎；自定义规则（mirrors.rules）先于内置规则
    public sealed class MirrorRules
    {
        public const string ModeMirrorFirst = "mirrorFirst";
        public const string ModeOfficialFirst = "officialFirst";
        public const string ModeOfficialOnly = "officialOnly";

        public const string CustomRulesKey = "mirrors.rules";
        public const string DisabledNamesKey = "mirrors.disabled";

        // 失败计数达到该值后候选排尾
        private const int DemoteThreshold = 3;
        internal static TimeSpan FailureCooldown = TimeSpan.FromSeconds(60);
        internal static Func<DateTime> UtcNowProvider = () => DateTime.UtcNow;

        private const string Bmclapi = "https://bmclapi2.bangbang93.com";
        private const string McimApi = "https://mod.mcimirror.top";

        // BMCLAPI 路径事实：piston-meta/piston-data 只换主机；资源挂 /assets；各 Maven 仓库合并在 /maven；
        // fabric meta 挂 /fabric-meta；authlib-injector 官方镜像入口为 /mirrors/authlib-injector
        // MCIM 文件镜像与 API 同域，同路径映射；
        // mediafilez.forgecdn.net 明确不映射，它没有对应镜像
        private static readonly MirrorRule[] Builtin =
        {
            new MirrorRule("https://piston-meta.mojang.com/", Bmclapi + "/", "BMCLAPI"),
            new MirrorRule("https://piston-data.mojang.com/", Bmclapi + "/", "BMCLAPI"),
            new MirrorRule("https://launchermeta.mojang.com/", Bmclapi + "/", "BMCLAPI"),
            new MirrorRule("https://resources.download.minecraft.net/", Bmclapi + "/assets/", "BMCLAPI"),
            new MirrorRule("https://libraries.minecraft.net/", Bmclapi + "/maven/", "BMCLAPI"),
            new MirrorRule("https://maven.minecraftforge.net/", Bmclapi + "/maven/", "BMCLAPI"),
            new MirrorRule("https://maven.neoforged.net/releases/", Bmclapi + "/maven/", "BMCLAPI"),
            new MirrorRule("https://meta.fabricmc.net/", Bmclapi + "/fabric-meta/", "BMCLAPI"),
            new MirrorRule("https://maven.fabricmc.net/", Bmclapi + "/maven/", "BMCLAPI"),
            new MirrorRule("https://maven.quiltmc.org/repository/release/", Bmclapi + "/maven/", "BMCLAPI"),
            new MirrorRule("https://authlib-injector.yushi.moe/", Bmclapi + "/mirrors/authlib-injector/", "BMCLAPI"),
            new MirrorRule("https://api.modrinth.com/", McimApi + "/modrinth/", "MCIM"),
            new MirrorRule("https://cdn.modrinth.com/", McimApi + "/", "MCIM"),
            new MirrorRule("https://api.curseforge.com/", McimApi + "/curseforge/", "MCIM"),
            new MirrorRule("https://edge.forgecdn.net/", McimApi + "/", "MCIM"),
        };

        private static readonly Dictionary<string, FailureState> FailureCounts = new Dictionary<string, FailureState>(StringComparer.OrdinalIgnoreCase);

        private readonly SettingsStore _settings;

        public MirrorRules(SettingsStore settings)
        {
            _settings = settings;
        }

        public IList<string> Expand(string url)
        {
            string mode = _settings == null
                ? ModeMirrorFirst
                : _settings.GetString("download.gameSource", ModeMirrorFirst);
            return Expand(url, mode);
        }

        public IList<string> Expand(string url, string sourceMode)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(url))
            {
                return result;
            }

            bool officialOnly = string.Equals(sourceMode, ModeOfficialOnly, StringComparison.OrdinalIgnoreCase);
            bool mirrorInput = IsMirrorInput(url);
            if (mirrorInput && (officialOnly || !MirrorSet.IsMirrorEnabled(url, _settings)))
            {
                return result;
            }

            var mirrors = new List<string>();
            if (!officialOnly)
            {
                foreach (MirrorRule rule in EnabledRules())
                {
                    if (url.StartsWith(rule.Prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        mirrors.Add(rule.Replacement + url.Substring(rule.Prefix.Length));
                    }
                }
            }

            bool officialFirst = string.Equals(sourceMode, ModeOfficialFirst, StringComparison.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (officialFirst)
            {
                AddDistinct(result, seen, url);
            }

            foreach (string mirror in mirrors)
            {
                AddDistinct(result, seen, mirror);
            }

            AddDistinct(result, seen, url);
            return DemoteFailingHosts(result);
        }

        public Func<string, IList<string>> CreateExpander(string sourceMode)
        {
            return url => Expand(url, sourceMode);
        }

        public static void ReportFailure(string url)
        {
            string host = HostOf(url);
            if (host == null)
            {
                return;
            }

            bool demoted = false;
            lock (FailureCounts)
            {
                DateTime now = UtcNowProvider();
                FailureState state;
                if (FailureCounts.TryGetValue(host, out state) && !IsExpired(state, now))
                {
                    state.Count++;
                    state.LastFailureUtc = now;
                }
                else
                {
                    state = new FailureState { Count = 1, LastFailureUtc = now };
                    FailureCounts[host] = state;
                }

                demoted = state.Count == DemoteThreshold;
            }

            if (demoted)
            {
                Log.Warn("download host demoted for " + (int)FailureCooldown.TotalSeconds + "s: " + host);
            }
        }

        public static void ReportSuccess(string url)
        {
            string host = HostOf(url);
            if (host == null)
            {
                return;
            }

            lock (FailureCounts)
            {
                FailureState state;
                if (FailureCounts.TryGetValue(host, out state))
                {
                    state.Count--;
                    if (state.Count <= 0)
                    {
                        FailureCounts.Remove(host);
                    }
                }
            }
        }

        internal static void ResetFailureCounts()
        {
            lock (FailureCounts)
            {
                FailureCounts.Clear();
            }
        }

        private bool IsMirrorInput(string url)
        {
            foreach (MirrorRule rule in Builtin)
            {
                if (url.StartsWith(rule.Replacement, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            foreach (MirrorRule rule in ReadCustomRules())
            {
                if (url.StartsWith(rule.Replacement, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private List<MirrorRule> EnabledRules()
        {
            var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IList<string> disabledNames = _settings == null ? null : _settings.GetStringList(DisabledNamesKey);
            if (disabledNames != null)
            {
                foreach (string name in disabledNames)
                {
                    if (!string.IsNullOrEmpty(name))
                    {
                        disabled.Add(name);
                    }
                }
            }

            var rules = new List<MirrorRule>();
            foreach (MirrorRule rule in ReadCustomRules())
            {
                if (IsEnabled(rule, disabled))
                {
                    rules.Add(rule);
                }
            }

            foreach (MirrorRule rule in Builtin)
            {
                if (IsEnabled(rule, disabled))
                {
                    rules.Add(rule);
                }
            }

            return rules;
        }

        private bool IsEnabled(MirrorRule rule, HashSet<string> disabled)
        {
            if (!string.IsNullOrEmpty(rule.Name) && disabled.Contains(rule.Name))
            {
                return false;
            }

            return MirrorSet.IsMirrorEnabled(rule.Replacement, _settings);
        }

        private List<MirrorRule> ReadCustomRules()
        {
            var rules = new List<MirrorRule>();
            if (_settings == null)
            {
                return rules;
            }

            JNode node = _settings.GetNode(CustomRulesKey);
            if (node == null || node.Type != JNodeType.Array)
            {
                return rules;
            }

            for (int i = 0; i < node.Count; i++)
            {
                JNode entry = node.Get(i);
                if (entry == null || entry.Type != JNodeType.Object)
                {
                    continue;
                }

                string prefix = entry["prefix"] == null ? string.Empty : entry["prefix"].AsString();
                string replacement = entry["replacement"] == null ? string.Empty : entry["replacement"].AsString();
                if (string.IsNullOrEmpty(prefix) || string.IsNullOrEmpty(replacement))
                {
                    continue;
                }

                rules.Add(new MirrorRule(prefix, replacement, entry["name"] == null ? string.Empty : entry["name"].AsString()));
            }

            return rules;
        }

        public static IList<string> OrderByHealth(IList<string> urls)
        {
            if (urls == null || urls.Count <= 1)
            {
                return urls == null ? new List<string>() : new List<string>(urls);
            }

            return DemoteFailingHosts(urls);
        }

        private static List<string> DemoteFailingHosts(IList<string> urls)
        {
            var normal = new List<string>(urls.Count);
            var demoted = new List<string>();
            DateTime now = UtcNowProvider();
            lock (FailureCounts)
            {
                foreach (string url in urls)
                {
                    string host = HostOf(url);
                    FailureState state;
                    if (host != null && FailureCounts.TryGetValue(host, out state))
                    {
                        if (IsExpired(state, now))
                        {
                            FailureCounts.Remove(host);
                            normal.Add(url);
                        }
                        else if (state.Count >= DemoteThreshold)
                        {
                            demoted.Add(url);
                        }
                        else
                        {
                            normal.Add(url);
                        }
                    }
                    else
                    {
                        normal.Add(url);
                    }
                }
            }

            normal.AddRange(demoted);
            return normal;
        }

        private static bool IsExpired(FailureState state, DateTime now)
        {
            return FailureCooldown > TimeSpan.Zero && now - state.LastFailureUtc >= FailureCooldown;
        }

        private sealed class FailureState
        {
            public int Count;
            public DateTime LastFailureUtc;
        }

        private static string HostOf(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) ? uri.Host : null;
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
