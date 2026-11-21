using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MoonLauncher.Core.Game
{
    // 当前唯一消费者是游戏文件安装；将来有跨域需求再下沉到基础设施域
    public static class FileHash
    {
        public static string Sha1Hex(byte[] bytes)
        {
            using (SHA1 sha1 = SHA1.Create())
            {
                return ToHex(sha1.ComputeHash(bytes));
            }
        }

        public static string Sha1File(string path)
        {
            using (SHA1 sha1 = SHA1.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true))
            {
                return ToHex(sha1.ComputeHash(stream));
            }
        }

        public static string Sha512File(string path)
        {
            using (SHA512 sha512 = SHA512.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true))
            {
                return ToHex(sha512.ComputeHash(stream));
            }
        }

        // sha1 为空时只按大小判断（旧格式 json 没有校验和）
        public static bool Matches(string path, string sha1, long size)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return false;
                }

                if (size >= 0 && new FileInfo(path).Length != size)
                {
                    return false;
                }

                if (string.IsNullOrEmpty(sha1))
                {
                    return size >= 0;
                }

                return string.Equals(Sha1File(path), sha1, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
            {
                builder.Append(b.ToString("x2"));
            }

            return builder.ToString();
        }
    }
}
