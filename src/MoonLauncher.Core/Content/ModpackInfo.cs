using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Content
{
    public enum ModpackFormat
    {
        Modrinth,
        CurseForge,
    }

    // 解析后的整合包清单；ImportedPack 与导出共用
    public class ModpackInfo
    {
        public ModpackFormat Format { get; set; }

        public string Name { get; set; }

        public string Version { get; set; }

        public string Author { get; set; }

        public string Summary { get; set; }

        public string McVersion { get; set; }

        // Vanilla 表示整合包不要求加载器
        public VersionLoader Loader { get; set; }

        public string LoaderVersion { get; set; }
    }
}
