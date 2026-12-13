using System;
using System.IO;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Content
{
    public static class ContentDirs
    {
        public const string DefaultIsolation = "modded";

        public static bool IsIsolated(VersionLoader loader, string isolation)
        {
            return string.Equals(isolation, "all", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(isolation, "modded", StringComparison.OrdinalIgnoreCase)
                    && loader != VersionLoader.Vanilla);
        }

        public static string GetGameDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            if (repo == null)
            {
                throw new ArgumentNullException("repo");
            }

            if (string.IsNullOrEmpty(versionId))
            {
                throw new ArgumentNullException("versionId");
            }

            return IsIsolated(loader, isolation)
                ? repo.VersionDir(versionId)
                : repo.GameDir;
        }

        public static string GetModsDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            return Path.Combine(GetGameDir(repo, versionId, loader, isolation), "mods");
        }

        public static string GetResourcePacksDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            string root = string.IsNullOrEmpty(versionId) ? repo.GameDir : GetGameDir(repo, versionId, loader, isolation);
            return Path.Combine(root, "resourcepacks");
        }

        public static string GetShaderPacksDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            string root = string.IsNullOrEmpty(versionId) ? repo.GameDir : GetGameDir(repo, versionId, loader, isolation);
            return Path.Combine(root, "shaderpacks");
        }

        public static string GetConfigDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            string root = string.IsNullOrEmpty(versionId) ? repo.GameDir : GetGameDir(repo, versionId, loader, isolation);
            return Path.Combine(root, "config");
        }

        public static string GetSavesDir(GameRepo repo, string versionId, VersionLoader loader, string isolation)
        {
            string root = string.IsNullOrEmpty(versionId) ? repo.GameDir : GetGameDir(repo, versionId, loader, isolation);
            return Path.Combine(root, "saves");
        }
    }
}
