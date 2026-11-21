namespace MoonLauncher.Core.Content
{
    public sealed class MrpackExportResult
    {
        // 在 Modrinth 上按哈希查到、只写下载地址的文件数
        public int ReferencedFiles { get; internal set; }

        // 打进 overrides/ 的文件数
        public int OverriddenFiles { get; internal set; }

        public string OutputPath { get; internal set; }
    }
}
