using System;

namespace MoonLauncher.Core.Accounts
{
    // Message 面向用户（已本地化）；NeedsRelogin=true 表示保存的凭据已失效，界面应引导重新登录
    public sealed class AccountAuthException : Exception
    {
        public AccountAuthException(string message)
            : this(message, false, null)
        {
        }

        public AccountAuthException(string message, bool needsRelogin)
            : this(message, needsRelogin, null)
        {
        }

        public AccountAuthException(string message, bool needsRelogin, Exception inner)
            : base(message, inner)
        {
            NeedsRelogin = needsRelogin;
        }

        public bool NeedsRelogin { get; private set; }
    }
}
