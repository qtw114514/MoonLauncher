using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Game
{
    public enum VersionLoader
    {
        Vanilla,
        Forge,
        NeoForge,
        Fabric,
        Quilt,
        OptiFine,
        LiteLoader,
    }

    public sealed class InstalledVersion
    {
        public string Id { get; internal set; }
        public string Type { get; internal set; }
        public VersionLoader Loader { get; internal set; }

        public string McVersion { get; internal set; }

        public string VersionJsonPath { get; internal set; }
        public bool IsComplete { get; internal set; }
    }

    public sealed class GameRepo
    {
        public const string CompletionMarker = ".moonlauncher-complete";
        public const string InstallingMarker = ".moonlauncher-installing";
        public const string InternalDependencyProperty = "moonlauncher:internalDependency";

        public GameRepo()
            : this(AppPaths.GameDir)
        {
        }

        public GameRepo(string gameDir)
        {
            GameDir = Path.GetFullPath(gameDir);
        }

        public string GameDir { get; private set; }

        public string VersionsDir
        {
            get { return Path.Combine(GameDir, "versions"); }
        }

        public string LibrariesDir
        {
            get { return Path.Combine(GameDir, "libraries"); }
        }

        public string AssetsDir
        {
            get { return Path.Combine(GameDir, "assets"); }
        }

        public static bool IsValidVersionId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)
                || id == "."
                || id == ".."
                || Path.IsPathRooted(id)
                || id.IndexOf('/') >= 0
                || id.IndexOf('\\') >= 0
                || id.IndexOf(':') >= 0
                || id[0] == '.'
                || id[id.Length - 1] == '.'
                || id[0] == ' '
                || id[id.Length - 1] == ' ')
            {
                return false;
            }

            if (Path.GetFileName(id) != id)
            {
                return false;
            }

            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (char.IsControl(c) || "<>\"|?*".IndexOf(c) >= 0)
                {
                    return false;
                }
            }

            return true;
        }

        public static void ValidateVersionId(string id)
        {
            if (!IsValidVersionId(id))
            {
                throw new ArgumentException(L.Game.VersionManifestInvalid, "id");
            }
        }

        public string VersionDir(string id)
        {
            ValidateVersionId(id);
            return Path.Combine(VersionsDir, id);
        }

        public string VersionJsonPath(string id)
        {
            ValidateVersionId(id);
            return Path.Combine(VersionsDir, id, id + ".json");
        }

        public string VersionJarPath(string id)
        {
            ValidateVersionId(id);
            return Path.Combine(VersionsDir, id, id + ".jar");
        }

        public string NativesDir(string id)
        {
            ValidateVersionId(id);
            return Path.Combine(VersionDir(id), "natives-" + LaunchRules.CurrentOsName);
        }

        public bool IsInstalled(string id)
        {
            return IsValidVersionId(id) && File.Exists(VersionJsonPath(id));
        }

        public string GetLoaderVersion(string id)
        {
            string current = id;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int depth = 0; IsValidVersionId(current) && depth < 8 && seen.Add(current); depth++)
            {
                string path = VersionJsonPath(current);
                if (!File.Exists(path))
                {
                    break;
                }

                JNode json = JNode.Parse(File.ReadAllText(path));
                string version = JsonFields.String(json, "moonlauncher:loaderVersion");
                if (!string.IsNullOrEmpty(version))
                {
                    return version;
                }

                current = JsonFields.String(json, "inheritsFrom");
            }

            return null;
        }

        public bool TryGetInstalledOptiFine(string id, string mcVersion, out string optiFineVersion)
        {
            optiFineVersion = null;
            string current = id;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool foundTweaker = false;
            for (int depth = 0; IsValidVersionId(current) && depth < 8 && seen.Add(current); depth++)
            {
                string path = VersionJsonPath(current);
                if (!File.Exists(path))
                {
                    break;
                }

                JNode json;
                try
                {
                    json = JNode.Parse(File.ReadAllText(path));
                }
                catch (Exception ex)
                {
                    Log.Warn("read version json for optifine check failed " + current + ": " + ex.Message);
                    break;
                }

                JNode libs = JsonFields.Nav(json, "libraries");
                if (libs != null && libs.Type == JNodeType.Array)
                {
                    for (int i = 0; i < libs.Count; i++)
                    {
                        string name = JsonFields.String(libs.Get(i), "name");
                        const string prefix = "optifine:OptiFine:";
                        if (name != null && name.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            string raw = name.Substring(prefix.Length);
                            string mcPrefix = mcVersion + "_";
                            optiFineVersion = raw.StartsWith(mcPrefix, StringComparison.OrdinalIgnoreCase)
                                ? raw.Substring(mcPrefix.Length)
                                : raw;
                            return true;
                        }
                    }
                }

                string args = JsonFields.String(json, "minecraftArguments") ?? string.Empty;
                if (args.IndexOf("optifine.OptiFineTweaker", StringComparison.Ordinal) >= 0
                    || args.IndexOf("optifine.OptiFineForgeTweaker", StringComparison.Ordinal) >= 0)
                {
                    foundTweaker = true;
                }

                current = JsonFields.String(json, "inheritsFrom");
            }

            if (foundTweaker)
            {
                return true;
            }

            try
            {
                string modsDir = Path.Combine(VersionDir(id), "mods");
                if (!Directory.Exists(modsDir))
                {
                    modsDir = Path.Combine(GameDir, "mods");
                }

                if (Directory.Exists(modsDir))
                {
                    string prefix = "OptiFine_" + mcVersion + "_";
                    foreach (string file in Directory.GetFiles(modsDir, prefix + "*.jar"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        optiFineVersion = name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                            ? name.Substring(prefix.Length)
                            : name.Substring("OptiFine_".Length);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("scan mods for optifine failed: " + ex.Message);
            }

            return false;
        }

        public void SetInternalDependency(string id, bool value)
        {
            string path = VersionJsonPath(id);
            JNode json = JNode.Parse(File.ReadAllText(path));
            json[InternalDependencyProperty] = JNode.CreateBool(value);
            File.WriteAllText(path, json.Serialize());
        }

        public List<InstalledVersion> ListInstalled()
        {
            var list = new List<InstalledVersion>();
            string[] dirs;
            try
            {
                dirs = Directory.Exists(VersionsDir) ? Directory.GetDirectories(VersionsDir) : new string[0];
            }
            catch (Exception ex)
            {
                Log.Warn("list versions failed: " + ex.Message);
                return list;
            }

            foreach (string dir in dirs)
            {
                string id = Path.GetFileName(dir);
                if (!IsValidVersionId(id))
                {
                    continue;
                }

                string jsonPath = VersionJsonPath(id);
                if (!File.Exists(jsonPath))
                {
                    continue;
                }

                try
                {
                    JNode json = JNode.Parse(File.ReadAllText(jsonPath));
                    if (JsonFields.Bool(json, InternalDependencyProperty, false))
                    {
                        continue;
                    }

                    list.Add(new InstalledVersion
                    {
                        Id = id,
                        Type = JsonFields.String(json, "type") ?? "release",
                        Loader = DetectLoader(json, VersionsDir),
                        McVersion = ResolveBaseId(json, VersionsDir, id),
                        VersionJsonPath = jsonPath,
                        IsComplete = !File.Exists(Path.Combine(VersionDir(id), InstallingMarker))
                            && HasInheritedClientJar(VersionsDir, json, id),
                    });
                }
                catch (Exception ex)
                {
                    Log.Warn("read version " + id + " failed: " + ex.Message);
                }
            }

            return list;
        }

        private static bool HasInheritedClientJar(string versionsDir, JNode json, string id)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string current = id;
            for (int depth = 0; IsValidVersionId(current) && depth < 8 && seen.Add(current); depth++)
            {
                if (File.Exists(Path.Combine(versionsDir, current, current + ".jar")))
                {
                    return true;
                }

                if (current != id)
                {
                    string path = Path.Combine(versionsDir, current, current + ".json");
                    if (!File.Exists(path))
                    {
                        return false;
                    }

                    try
                    {
                        json = JNode.Parse(File.ReadAllText(path));
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("read parent version " + current + " failed: " + ex.Message);
                        return false;
                    }
                }

                current = JsonFields.String(json, "inheritsFrom");
            }

            return false;
        }

        // 沿 inheritsFrom 走到链底；读不到父级时返回已确认的最后一级
        internal static string ResolveBaseId(JNode json, string versionsDir, string id)
        {
            string mcVersion = JsonFields.String(json, "moonlauncher:mcVersion");
            if (!string.IsNullOrEmpty(mcVersion))
            {
                return mcVersion;
            }

            string baseId = id;
            string current = JsonFields.String(json, "inheritsFrom");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            seen.Add(id);
            for (int depth = 0; IsValidVersionId(current) && depth < 8 && seen.Add(current); depth++)
            {
                baseId = current;
                JNode parent = null;
                try
                {
                    string path = Path.Combine(versionsDir, current, current + ".json");
                    if (File.Exists(path))
                    {
                        parent = JNode.Parse(File.ReadAllText(path));
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("read parent version " + current + " failed: " + ex.Message);
                    break;
                }

                if (parent == null)
                {
                    break;
                }

                current = JsonFields.String(parent, "inheritsFrom");
            }

            return baseId;
        }

        // 沿 inheritsFrom 链找加载器特征库；链上都没有才是原版
        internal static VersionLoader DetectLoader(JNode json, string versionsDir)
        {
            string current = null;
            VersionLoader addOn = VersionLoader.Vanilla;
            for (int depth = 0; json != null && depth < 8; depth++)
            {
                VersionLoader loader = DetectLoaderInOwnLibraries(json);
                if (loader != VersionLoader.Vanilla && loader != VersionLoader.OptiFine && loader != VersionLoader.LiteLoader)
                {
                    return loader;
                }

                if (loader == VersionLoader.OptiFine || (loader == VersionLoader.LiteLoader && addOn == VersionLoader.Vanilla))
                {
                    addOn = loader;
                }

                current = JsonFields.String(json, "inheritsFrom");
                if (!IsValidVersionId(current))
                {
                    break;
                }

                json = null;
                try
                {
                    string path = Path.Combine(versionsDir, current, current + ".json");
                    if (File.Exists(path))
                    {
                        json = JNode.Parse(File.ReadAllText(path));
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("read parent version " + current + " failed: " + ex.Message);
                    break;
                }
            }

            return addOn;
        }

        private static VersionLoader DetectLoaderInOwnLibraries(JNode json)
        {
            JNode libs = JsonFields.Nav(json, "libraries");
            if (libs == null || libs.Type != JNodeType.Array)
            {
                return VersionLoader.Vanilla;
            }

            bool forge = false;
            VersionLoader addOn = VersionLoader.Vanilla;
            for (int i = 0; i < libs.Count; i++)
            {
                MavenName maven = MavenName.Parse(JsonFields.String(libs.Get(i), "name"));
                if (maven == null)
                {
                    continue;
                }

                if (maven.Group == "net.neoforged" && (maven.Artifact == "neoforge" || maven.Artifact == "forge" || maven.Artifact == "fmlloader"))
                {
                    return VersionLoader.NeoForge;
                }

                if (maven.Group == "net.neoforged.fancymodloader" && (maven.Artifact == "loader" || maven.Artifact == "earlydisplay"))
                {
                    return VersionLoader.NeoForge;
                }

                if (maven.Group == "net.minecraftforge" && (maven.Artifact == "forge" || maven.Artifact == "fmlloader" || maven.Artifact == "minecraftforge"))
                {
                    forge = true;
                }
                else if (maven.Group == "net.fabricmc" && maven.Artifact == "fabric-loader")
                {
                    return VersionLoader.Fabric;
                }
                else if (maven.Group == "org.quiltmc" && maven.Artifact == "quilt-loader")
                {
                    return VersionLoader.Quilt;
                }
                else if (maven.Group == "optifine")
                {
                    if (addOn == VersionLoader.Vanilla)
                    {
                        addOn = VersionLoader.OptiFine;
                    }
                }
                else if (maven.Group == "com.mumfrey" && maven.Artifact == "liteloader")
                {
                    addOn = VersionLoader.LiteLoader;
                }
            }

            return forge ? VersionLoader.Forge : addOn;
        }
    }
}
