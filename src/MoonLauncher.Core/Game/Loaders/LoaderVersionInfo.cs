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
    }
}
