using System;
using System.Collections.Generic;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Content
{
    public static class ContentCompatibility
    {
        public static bool IsFileCompatible(
            ProjectFileEntry file,
            ContentProjectType type,
            string targetMcVersion,
            VersionLoader targetLoader)
        {
            if (file == null)
            {
                return false;
            }

            if (type != ContentProjectType.Mod)
            {
                return true;
            }

            if (file.GameVersions != null && file.GameVersions.Count > 0 && !string.IsNullOrWhiteSpace(targetMcVersion))
            {
                if (!ContainsIgnoreCase(file.GameVersions, targetMcVersion.Trim()))
                {
                    return false;
                }
            }

            if (file.Loaders != null && file.Loaders.Count > 0)
            {
                string expectedLoader = LoaderName(targetLoader);
                if (expectedLoader == null)
                {
                    return false;
                }

                if (!ContainsIgnoreCase(file.Loaders, expectedLoader)
                    && (targetLoader != VersionLoader.Quilt || !ContainsIgnoreCase(file.Loaders, "fabric")))
                {
                    return false;
                }
            }

            return true;
        }

        public static ProjectFileEntry SelectBestCompatible(
            IList<ProjectFileEntry> files,
            ContentProjectType type,
            string targetMcVersion,
            VersionLoader targetLoader)
        {
            if (files == null || files.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < files.Count; i++)
            {
                if (IsFileCompatible(files[i], type, targetMcVersion, targetLoader))
                {
                    return files[i];
                }
            }

            return null;
        }

        private static bool ContainsIgnoreCase(IList<string> list, string target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string LoaderName(VersionLoader loader)
        {
            switch (loader)
            {
                case VersionLoader.Forge:
                    return "forge";
                case VersionLoader.NeoForge:
                    return "neoforge";
                case VersionLoader.Fabric:
                    return "fabric";
                case VersionLoader.Quilt:
                    return "quilt";
                case VersionLoader.OptiFine:
                    return "optifine";
                case VersionLoader.LiteLoader:
                    return "liteloader";
                default:
                    return null;
            }
        }
    }
}
