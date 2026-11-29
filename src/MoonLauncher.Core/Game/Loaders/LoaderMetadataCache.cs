using System;
using System.IO;
using System.Text;

namespace MoonLauncher.Core.Game.Loaders
{
    // loader 元数据磁盘缓存：TTL 内直接使用；网络候选全部失败时回退过期缓存（stale-if-error），离线也能列已缓存版本
    internal sealed class LoaderMetadataCache
    {
        internal static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

        private readonly string _dir;

        public LoaderMetadataCache(string gameDir)
        {
            _dir = Path.Combine(gameDir, "cache", "loader-meta");
        }

        public string ReadFresh(string url)
        {
            try
            {
                string path = PathFor(url);
                if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < Ttl)
                {
                    return File.ReadAllText(path);
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        public string ReadStale(string url)
        {
            try
            {
                string path = PathFor(url);
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public void Write(string url, string content)
        {
            try
            {
                Directory.CreateDirectory(_dir);
                File.WriteAllText(PathFor(url), content);
            }
            catch (Exception)
            {
            }
        }

        private string PathFor(string url)
        {
            return Path.Combine(_dir, FileHash.Sha1Hex(Encoding.UTF8.GetBytes(url)) + ".txt");
        }
    }
}
