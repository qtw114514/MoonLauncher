using System;
using System.IO;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Settings;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Core.Content
{
    // 统一按版本解析有效隔离模式与游戏目录：版本 moonlauncher.json > 全局 launch.isolation > 默认 none
    public static class ContentDirResolver
    {
        public const string SelectedVersionKey = "game.selectedVersion";

        public static string ResolveVersionId(CoreSettings settings, string versionId)
        {
            if (!string.IsNullOrWhiteSpace(versionId))
            {
                return versionId;
            }

            return settings == null ? null : settings.GetString(SelectedVersionKey, null);
        }

        // 已安装版本以 version json（含 inheritsFrom 链）为准；json 尚未落盘时回退调用方给定的 loader
        public static VersionLoader DetectLoader(GameRepo repo, string versionId, VersionLoader fallback = VersionLoader.Vanilla)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (string.IsNullOrEmpty(versionId))
            {
                return fallback;
            }

            string jsonPath = repo.VersionJsonPath(versionId);
            if (!File.Exists(jsonPath))
            {
                return fallback;
            }

            try
            {
                return GameRepo.DetectLoader(JNode.Parse(File.ReadAllText(jsonPath)), repo.VersionsDir);
            }
            catch (Exception ex)
            {
                Log.Warn("detect loader for " + versionId + " failed: " + ex.Message);
                return fallback;
            }
        }

        public static string ResolveIsolation(GameRepo repo, CoreSettings settings, string versionId)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (!string.IsNullOrEmpty(versionId))
            {
                string overridden = new InstanceSettingsStore(repo, versionId).Isolation;
                if (!string.IsNullOrWhiteSpace(overridden))
                {
                    return overridden;
                }
            }

            if (settings != null)
            {
                string global = settings.GetString("launch.isolation", ContentDirs.DefaultIsolation);
                if (!string.IsNullOrWhiteSpace(global))
                {
                    return global;
                }
            }

            return ContentDirs.DefaultIsolation;
        }

        public static string GetGameDir(GameRepo repo, CoreSettings settings, string versionId = null, VersionLoader? loader = null)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            string id = ResolveVersionId(settings, versionId);
            if (string.IsNullOrEmpty(id))
            {
                return repo.GameDir;
            }

            VersionLoader effectiveLoader = loader ?? DetectLoader(repo, id);
            string isolation = ResolveIsolation(repo, settings, id);
            return ContentDirs.GetGameDir(repo, id, effectiveLoader, isolation);
        }

        public static string GetModsDir(GameRepo repo, CoreSettings settings, string versionId = null, VersionLoader? loader = null)
        {
            return Path.Combine(GetGameDir(repo, settings, versionId, loader), "mods");
        }

        public static string GetResourcePacksDir(GameRepo repo, CoreSettings settings, string versionId = null, VersionLoader? loader = null)
        {
            return Path.Combine(GetGameDir(repo, settings, versionId, loader), "resourcepacks");
        }

        public static string GetShaderPacksDir(GameRepo repo, CoreSettings settings, string versionId = null, VersionLoader? loader = null)
        {
            return Path.Combine(GetGameDir(repo, settings, versionId, loader), "shaderpacks");
        }

        public static string GetConfigDir(GameRepo repo, CoreSettings settings, string versionId = null, VersionLoader? loader = null)
        {
            return Path.Combine(GetGameDir(repo, settings, versionId, loader), "config");
        }

        public static string GetSavesDir(GameRepo repo, CoreSettings settings, string versionId = null, VersionLoader? loader = null)
        {
            return Path.Combine(GetGameDir(repo, settings, versionId, loader), "saves");
        }
    }
}
