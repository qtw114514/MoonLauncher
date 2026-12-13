namespace MoonLauncher.Core.Worlds
{
    public sealed class WorldEntry
    {
        public string DirectoryName { get; set; }

        public string DirectoryPath { get; set; }

        public string LevelName { get; set; }

        // level.dat 中 Data.Version.Name；缺失或损坏时为 null
        public string VersionName { get; set; }

        public bool HasLevelDat { get; set; }

        public bool HasError { get; set; }
    }
}
