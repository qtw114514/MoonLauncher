namespace MoonLauncher.Core.Content
{
    // 本地 mods / resourcepacks 目录里的一个文件
    public sealed class LocalModItem
    {
        public string FilePath { get; internal set; }

        public string FileName
        {
            get { return System.IO.Path.GetFileName(FilePath); }
        }

        // 元数据里的显示名；读不出来由 LocalContent 回退成文件名
        public string DisplayName { get; internal set; }

        public string Version { get; internal set; }

        public string Description { get; internal set; }

        // fabric / quilt / forge / neoforge；非 Mod 文件（如资源包）为空
        public string Loader { get; internal set; }

        public bool Enabled { get; internal set; }

        public long Size { get; internal set; }

        // 读取元数据失败的原因；文件仍会列出
        public string LoadError { get; internal set; }

        public byte[] Icon { get; internal set; }
    }
}
