using System.IO;

namespace MoonLauncher.Core.Content
{
    public enum LocalContentKind
    {
        Mod,
        ResourcePack,
        ShaderPack,
    }

    // 版本设置页管理的本地文件或资源包目录；RootPath 用于约束所有写操作
    public sealed class LocalContentEntry
    {
        public string RootPath { get; internal set; }

        public string FilePath { get; internal set; }

        public LocalContentKind Kind { get; internal set; }

        public bool IsDirectory { get; internal set; }

        public bool Enabled { get; internal set; }

        public long Size { get; internal set; }

        public string DisplayName { get; internal set; }

        public string LoadError { get; internal set; }

        public byte[] Icon { get; internal set; }

        public string FileName
        {
            get { return Path.GetFileName(FilePath); }
        }
    }
}
