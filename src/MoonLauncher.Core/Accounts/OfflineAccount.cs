using System;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Accounts
{
    public sealed class OfflineAccount : IAccount
    {
        public OfflineAccount(string userName)
        {
            if (!IsValidName(userName))
            {
                throw new ArgumentException(L.Accounts.Offline.InvalidName, "userName");
            }

            Id = Guid.NewGuid().ToString("N");
            UserName = userName;
        }

        public string Id { get; set; }

        public AccountKind Kind
        {
            get { return AccountKind.Offline; }
        }

        public string UserName { get; set; }

        // null 或空值沿用 UUID 奇偶默认皮肤；有效值为 SkinService.Steve / Alex
        public string Skin { get; set; }

        public IGameSession ToSession()
        {
            return new OfflineGameSession(UserName);
        }

        // 与服务端 offline 模式保持一致的命名约束；UUID 复用 OfflineGameSession 的算法
        public static bool IsValidName(string userName)
        {
            if (string.IsNullOrEmpty(userName) || userName.Length > 16)
            {
                return false;
            }

            foreach (char c in userName)
            {
                if (char.IsWhiteSpace(c))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
