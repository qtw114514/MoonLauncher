using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Game
{
    // inheritsFrom 链已合并的最终版本描述；arguments 里的占位符由启动服务在启动时展开
    public sealed class VersionInfo
    {
        private const int MaxInheritDepth = 8;

        private VersionInfo()
        {
        }

        public string Id { get; private set; }

        // 合并后的 version json；inheritsFrom 字段已移除
        public JNode Json { get; private set; }

        // 继承链，首位是自己，末位是最底层的原版
        public IList<string> Chain { get; private set; }

        public string MainClass
        {
            get { return JsonFields.String(Json, "mainClass"); }
        }

        public string Type
        {
            get { return JsonFields.String(Json, "type") ?? "release"; }
        }

        public string AssetsId
        {
            get
            {
                string id = JsonFields.String(JsonFields.Nav(Json, "assetIndex"), "id");
                if (id != null)
                {
                    return id;
                }

                return JsonFields.String(Json, "assets") ?? "legacy";
            }
        }

        public DateTime ReleaseTime { get; private set; }

        public int JavaMajor
        {
            get
            {
                int major = JsonFields.Int(JsonFields.Nav(Json, "javaVersion"), "majorVersion", 0);
                if (major > 0)
                {
                    return major;
                }

                return GuessJavaMajor(ReleaseTime);
            }
        }

        public string JavaComponent
        {
            get { return JsonFields.String(JsonFields.Nav(Json, "javaVersion"), "component"); }
        }

        public int JavaMaxMajor
        {
            get { return UsesLaunchWrapper() ? 8 : 0; }
        }

        public bool UsesLegacyArguments
        {
            get { return JsonFields.Nav(Json, "arguments") == null && JsonFields.String(Json, "minecraftArguments") != null; }
        }

        // 新版两段参数；可能为 null，配合 UsesLegacyArguments 使用
        public JNode Arguments
        {
            get { return JsonFields.Nav(Json, "arguments"); }
        }

        public string LegacyArguments
        {
            get { return JsonFields.String(Json, "minecraftArguments"); }
        }

        // rules 过滤、按 Maven 坐标去重后的库；natives 也在其中，靠 Library.IsNative 区分用途
        public IReadOnlyList<Library> Libraries { get; private set; }

        public static VersionInfo FromJson(string id, JNode json)
        {
            return FromJson(id, json, false);
        }

        // keepAllVersions 给 installer 的 processor 依赖下载用：
        // install_profile 合法地给不同 processor 声明同一构件的不同版本，不能按继承链语义去重
        internal static VersionInfo FromJson(string id, JNode json, bool keepAllVersions)
        {
            var info = new VersionInfo
            {
                Id = id,
                Json = json,
                Chain = new List<string> { id },
            };
            info.ReleaseTime = ParseReleaseTime(JsonFields.String(json, "releaseTime"));
            info.Libraries = CollectLibraries(json, keepAllVersions);
            return info;
        }

        public static VersionInfo Load(string versionsDir, string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentNullException("id");
            }

            GameRepo.ValidateVersionId(id);
            string path = Path.Combine(versionsDir, id, id + ".json");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(L.Game.VersionJsonMissing + " (" + id + ")", path);
            }

            JNode json = JNode.Parse(File.ReadAllText(path));
            return LoadWithChild(versionsDir, id, json);
        }

        internal static VersionInfo LoadWithChild(string versionsDir, string id, JNode childJson)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentNullException("id");
            }

            GameRepo.ValidateVersionId(id);
            if (childJson == null)
            {
                throw new ArgumentNullException("childJson");
            }

            if (childJson.Type != JNodeType.Object)
            {
                throw new FormatException(L.Game.VersionJsonMissing + " (" + id + ")");
            }

            var chain = new List<string> { id };
            JNode merged = JNode.Parse(childJson.Serialize());
            string current = JsonFields.String(childJson, "inheritsFrom");
            for (int depth = 1; current != null && depth < MaxInheritDepth; depth++)
            {
                if (!GameRepo.IsValidVersionId(current))
                {
                    throw new InvalidDataException(L.Game.VersionManifestInvalid);
                }

                if (chain.Contains(current))
                {
                    throw new FormatException(string.Format(L.Game.InheritanceCycle, current));
                }

                string path = Path.Combine(versionsDir, current, current + ".json");
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException(L.Game.ParentVersionMissing + " (" + current + ")", path);
                }

                JNode json = JNode.Parse(File.ReadAllText(path));
                if (json == null || json.Type != JNodeType.Object)
                {
                    throw new FormatException(L.Game.ParentVersionMissing + " (" + current + ")");
                }

                chain.Add(current);
                merged = Combine(merged, json);
                current = JsonFields.String(json, "inheritsFrom");
            }

            merged.Remove("inheritsFrom");
            var info = new VersionInfo
            {
                Id = id,
                Json = merged,
                Chain = chain,
            };
            info.ReleaseTime = ParseReleaseTime(JsonFields.String(merged, "releaseTime"));
            info.Libraries = CollectLibraries(merged);
            return info;
        }

        // child 覆盖 parent 标量；libraries 与 arguments 按 child 在前的顺序拼接
        internal static JNode Combine(JNode child, JNode parent)
        {
            JNode result = JNode.Parse(parent.Serialize());
            foreach (var pair in child.Properties())
            {
                if (pair.Value == null)
                {
                    continue;
                }

                if (pair.Key == "libraries")
                {
                    result["libraries"] = MergeLibraries(pair.Value, JsonFields.Nav(result, "libraries"));
                }
                else if (pair.Key == "arguments")
                {
                    result["arguments"] = MergeArguments(pair.Value, JsonFields.Nav(result, "arguments"));
                }
                else
                {
                    result[pair.Key] = JNode.Parse(pair.Value.Serialize());
                }
            }

            return result;
        }

        private static JNode MergeLibraries(JNode childLibs, JNode parentLibs)
        {
            var merged = JNode.CreateArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            AppendLibraries(merged, seen, childLibs);
            AppendLibraries(merged, seen, parentLibs);
            return merged;
        }

        private static void AppendLibraries(JNode target, HashSet<string> seen, JNode libs)
        {
            if (libs == null || libs.Type != JNodeType.Array)
            {
                return;
            }

            for (int i = 0; i < libs.Count; i++)
            {
                JNode lib = libs.Get(i);
                var parsed = Library.FromJson(lib);
                string key = parsed != null && parsed.Maven != null
                    ? parsed.Maven.IdentityKey + "|" + parsed.IsLegacyNative + "|" + RulesFingerprint(lib)
                    : null;
                if (key != null && !seen.Add(key))
                {
                    continue;
                }

                target.Add(JNode.Parse(lib.Serialize()));
            }
        }

        private static string RulesFingerprint(JNode lib)
        {
            JNode rules = JsonFields.Nav(lib, "rules");
            return rules != null ? rules.Serialize() : string.Empty;
        }

        private static JNode MergeArguments(JNode childArgs, JNode parentArgs)
        {
            JNode merged = childArgs != null && childArgs.Type == JNodeType.Object
                ? JNode.Parse(childArgs.Serialize())
                : JNode.CreateObject();
            if (parentArgs == null || parentArgs.Type != JNodeType.Object)
            {
                return merged;
            }

            foreach (var pair in parentArgs.Properties())
            {
                if (pair.Value == null)
                {
                    continue;
                }

                if (pair.Value.Type != JNodeType.Array)
                {
                    if (JsonFields.Nav(merged, pair.Key) == null)
                    {
                        merged[pair.Key] = JNode.Parse(pair.Value.Serialize());
                    }

                    continue;
                }

                JNode section = JsonFields.Nav(merged, pair.Key);
                if (section == null || section.Type != JNodeType.Array)
                {
                    section = JNode.CreateArray();
                    merged[pair.Key] = section;
                }

                for (int i = 0; i < pair.Value.Count; i++)
                {
                    section.Add(JNode.Parse(pair.Value.Get(i).Serialize()));
                }
            }

            return merged;
        }

        private static IReadOnlyList<Library> CollectLibraries(JNode json)
        {
            return CollectLibraries(json, false);
        }

        private static IReadOnlyList<Library> CollectLibraries(JNode json, bool keepAllVersions)
        {
            var list = new List<Library>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            JNode libs = JsonFields.Nav(json, "libraries");
            if (libs == null || libs.Type != JNodeType.Array)
            {
                return list.AsReadOnly();
            }

            for (int i = 0; i < libs.Count; i++)
            {
                var lib = Library.FromJson(libs.Get(i));
                if (lib == null || !lib.Allowed || lib.Maven == null)
                {
                    continue;
                }

                string key = lib.Maven.IdentityKey + "|" + lib.IsLegacyNative;
                if (keepAllVersions)
                {
                    key = lib.Maven.IdentityKey + ":" + lib.Maven.Version + "|" + lib.IsLegacyNative;
                }

                if (!seen.Add(key))
                {
                    continue;
                }

                list.Add(lib);
            }

            return list.AsReadOnly();
        }

        internal static VersionInfo ForJavaRuntime(int major, string component)
        {
            var json = JNode.CreateObject();
            var java = JNode.CreateObject();
            java["majorVersion"] = JNode.CreateNumber(major);
            java["component"] = JNode.CreateString(component);
            json["javaVersion"] = java;
            return FromJson("java-runtime", json);
        }

        private bool UsesLaunchWrapper()
        {
            string mainClass = MainClass;
            if (mainClass != null && mainClass.StartsWith("net.minecraft.launchwrapper.", StringComparison.Ordinal))
            {
                return true;
            }

            for (int i = 0; i < Libraries.Count; i++)
            {
                string name = Libraries[i].Name;
                if (name != null
                    && (name.StartsWith("net.minecraft:launchwrapper:", StringComparison.Ordinal)
                        || name.StartsWith("optifine:launchwrapper-of:", StringComparison.Ordinal)))
                {
                    return true;
                }
            }

            for (int i = 0; i < Chain.Count; i++)
            {
                string id = Chain[i];
                if (id == null || !id.StartsWith("1.", StringComparison.Ordinal))
                {
                    continue;
                }

                int end = 2;
                while (end < id.Length && char.IsDigit(id[end]))
                {
                    end++;
                }

                int minor;
                if (end > 2 && int.TryParse(id.Substring(2, end - 2), out minor) && minor <= 12)
                {
                    return true;
                }
            }

            return false;
        }

        private static DateTime ParseReleaseTime(string text)
        {
            DateTime value;
            return text != null
                && DateTime.TryParse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out value)
                ? value
                : DateTime.MinValue;
        }

        // 老 JSON 没有 javaVersion 字段；按发布时间推断所需 Java 主版本
        private static int GuessJavaMajor(DateTime releaseTime)
        {
            if (releaseTime == DateTime.MinValue || releaseTime < new DateTime(2021, 5, 1))
            {
                return 8;
            }

            if (releaseTime < new DateTime(2021, 11, 1))
            {
                return 16;
            }

            if (releaseTime < new DateTime(2024, 4, 1))
            {
                return 17;
            }

            return 21;
        }
    }
}
