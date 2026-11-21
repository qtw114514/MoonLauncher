namespace MoonLauncher.Core.Content
{
    public sealed class ImportedPack : ModpackInfo
    {
        // 整合包内容实际写入的版本 id
        public string VersionId { get; set; }

        public int DownloadedFiles { get; set; }

        public int OverriddenFiles { get; set; }
    }
}
