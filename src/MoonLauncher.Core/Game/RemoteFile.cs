using System.Collections.Generic;
using System.IO;

namespace MoonLauncher.Core.Game
{
    // 一个待下载的远程文件：多路 URL 按优先级排列，首个可用的胜出
    public sealed class RemoteFile
    {
        public IList<string> Urls { get; internal set; }
        public string LocalPath { get; internal set; }
        public string Sha1 { get; internal set; }
        public long Size { get; internal set; }

        internal static RemoteFile Create(string localPath, string sha1, long size, IList<string> urls)
        {
            return new RemoteFile
            {
                LocalPath = localPath,
                Sha1 = sha1,
                Size = size,
                Urls = urls ?? new List<string>(),
            };
        }

        internal static string CombineLibrariesPath(string librariesDir, string mavenRelativePath)
        {
            return Path.Combine(librariesDir, mavenRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
