using System;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Accounts
{
    public sealed class OfflineAccount : IAccount
    {
        public OfflineAccount(string userName)
            : this(userName, true)
        {
        }

        internal OfflineAccount(string userName, bool validate)
        {
            if (validate && !IsValidName(userName))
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

        public string Skin { get; set; }

        public string CustomSkinPath { get; set; }

        public bool CustomSlim { get; set; }

        public string CustomCapePath { get; set; }

        public IGameSession ToSession()
        {
            return new OfflineGameSession(UserName);
        }

        public static bool IsValidName(string userName)
        {
            if (string.IsNullOrEmpty(userName) || userName.Length < 3 || userName.Length > 16)
            {
                return false;
            }

            for (int i = 0; i < userName.Length; i++)
            {
                char c = userName[i];
                bool valid = (c >= 'a' && c <= 'z')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9')
                    || c == '_';
                if (!valid)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
