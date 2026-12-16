using System;

namespace MoonLauncher.Core.Game.Loaders
{
    public sealed class LoaderVersionInfo
    {
        public string Version { get; set; }

        public string Label { get; set; }

        public bool IsStable { get; set; } = true;

        public bool IsPreview { get; set; }

        public string CompatibleForgeVersion { get; set; }

        public static bool IsModernRuntime(string mcVersion)
        {
            return LoaderProfileBuilder.IsModernModRuntime(mcVersion);
        }

        public static bool IsForgeCompatible(string forgeVersion, string optiFineForgeCompat)
        {
            if (string.IsNullOrWhiteSpace(forgeVersion) || string.IsNullOrWhiteSpace(optiFineForgeCompat))
            {
                return false;
            }

            string compat = optiFineForgeCompat.Trim();
            if (compat.StartsWith("Forge", StringComparison.OrdinalIgnoreCase))
            {
                compat = compat.Substring("Forge".Length).Trim();
            }

            if (compat.Length == 0 || string.Equals(compat, "N/A", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (compat.StartsWith("#", StringComparison.Ordinal))
            {
                string build = compat.Substring(1).Trim();
                string[] parts = forgeVersion.Split('.', '-');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (string.Equals(parts[i], build, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            return string.Equals(forgeVersion, compat, StringComparison.OrdinalIgnoreCase)
                || forgeVersion.EndsWith("-" + compat, StringComparison.OrdinalIgnoreCase);
        }
    }
}
