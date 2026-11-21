using System;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Accounts
{
    public sealed class MicrosoftAccount : IAccount
    {
        public MicrosoftAccount()
        {
            Id = Guid.NewGuid().ToString("N");
        }

        public string Id { get; set; }

        public AccountKind Kind
        {
            get { return AccountKind.Microsoft; }
        }

        public string UserName { get; set; }

        // 带横线小写十六进制（IGameSession.Uuid 契约）
        public string Uuid { get; set; }

        public string Xuid { get; set; }

        // Minecraft 服务访问令牌
        public string AccessToken { get; set; }

        // 微软 OAuth refresh token，刷新登录状态的唯一凭据
        public string RefreshToken { get; set; }

        // XSTS 完整授权令牌
        public string XstsToken { get; set; }

        // XSTS 返回的 uhs（用户哈希），与 XstsToken 配对使用
        public string XstsUhs { get; set; }

        // Minecraft 令牌过期时刻（UTC）
        public DateTime ExpiresAtUtc { get; set; }

        // 到期前 5 分钟就算需刷新，避免游戏启动途中令牌失效
        public bool NeedsRefresh
        {
            get { return DateTime.UtcNow >= ExpiresAtUtc.AddMinutes(-5); }
        }

        public IGameSession ToSession()
        {
            return new Session(this);
        }

        private sealed class Session : IGameSession
        {
            private readonly MicrosoftAccount _account;

            public Session(MicrosoftAccount account)
            {
                _account = account;
            }

            public string PlayerName
            {
                get { return _account.UserName; }
            }

            public string Uuid
            {
                get { return _account.Uuid; }
            }

            public string AccessToken
            {
                get { return _account.AccessToken; }
            }

            public string UserType
            {
                get { return "msa"; }
            }

            public string Xuid
            {
                get { return _account.Xuid; }
            }
        }
    }
}
