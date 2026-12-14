namespace MoonLauncher.Core.Game.Loaders
{
    public sealed class LoaderInstallOptions
    {
        public bool WithOptiFine { get; set; }

        public string OptiFineVersion { get; set; }

        public bool WithLiteLoader { get; set; }

        public string LiteLoaderVersion { get; set; }

        public bool WithQuiltStandardLibraries { get; set; }
    }
}
