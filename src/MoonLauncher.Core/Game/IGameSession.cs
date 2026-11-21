using System;
using System.Security.Cryptography;
using System.Text;

namespace MoonLauncher.Core.Game
{
    // 登录由 Accounts 域后续实现；启动服务只消费这份身份快照
    public interface IGameSession
    {
        string PlayerName { get; }

        // 带连字符的小写十六进制
        string Uuid { get; }

        string AccessToken { get; }

        // msa / legacy
        string UserType { get; }

        // 微软账号才有；脱机为 null
        string Xuid { get; }
    }

    // 脱机会话：UUID 用官方离线算法 nameUUIDFromBytes("OfflinePlayer:<name>")
    public sealed class OfflineGameSession : IGameSession
    {
        public OfflineGameSession(string playerName)
        {
            if (string.IsNullOrEmpty(playerName))
            {
                throw new ArgumentNullException("playerName");
            }

            PlayerName = playerName;
            Uuid = OfflineUuid(playerName);
            AccessToken = "0";
            UserType = "legacy";
        }

        public string PlayerName { get; private set; }

        public string Uuid { get; private set; }

        public string AccessToken { get; private set; }

        public string UserType { get; private set; }

        public string Xuid
        {
            get { return null; }
        }

        internal static string OfflineUuid(string playerName)
        {
            byte[] hash;
            using (MD5 md5 = MD5.Create())
            {
                hash = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" + playerName));
            }

            hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
            hash[8] = (byte)((hash[8] & 0x3f) | 0x80);

            // Java 的 UUID.toString 按字节原序输出；不能用 Guid(byte[])（前几段按小端解析）
            var text = new StringBuilder(36);
            for (int i = 0; i < hash.Length; i++)
            {
                if (i == 4 || i == 6 || i == 8 || i == 10)
                {
                    text.Append('-');
                }

                text.Append(hash[i].ToString("x2"));
            }

            return text.ToString();
        }
    }
}
