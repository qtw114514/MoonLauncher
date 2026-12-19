using System;
using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Accounts
{
    public sealed class YggdrasilAccount : IAccount
    {
        public YggdrasilAccount()
        {
            Id = Guid.NewGuid().ToString("N");
        }

        public string Id { get; set; }

        public AccountKind Kind
        {
            get { return AccountKind.Yggdrasil; }
        }

        public string UserName { get; set; }

        // 带横线小写十六进制
        public string Uuid { get; set; }

        // 认证服务器 API 根地址，如 https://littleskin.cn/api/yggdrasil（不带末尾斜杠）
        public string BaseUrl { get; set; }

        public string WebsiteUrl
        {
            get
            {
                string url = (BaseUrl ?? string.Empty).Trim().TrimEnd('/');
                const string suffix = "/api/yggdrasil";
                return url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                    ? url.Substring(0, url.Length - suffix.Length)
                    : url;
            }
        }

        // meta.serverName，取不到时存主机名
        public string ServerName { get; set; }

        public string AccessToken { get; set; }

        public string ClientToken { get; set; }

        public IGameSession ToSession()
        {
            return new Session(this);
        }

        private sealed class Session : IGameSession, IAuthServerSession
        {
            private readonly YggdrasilAccount _account;

            public Session(YggdrasilAccount account)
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

            // 启动参数 --userType 的 ${user_type} 占位值；官方客户端只有 msa / legacy，
            // 外置登录由 authlib-injector 接管会话，这里填 "yggdrasil" 供启动脚本区分
            public string UserType
            {
                get { return "yggdrasil"; }
            }

            public string Xuid
            {
                get { return null; }
            }

            public string AuthServerUrl
            {
                get { return _account.BaseUrl; }
            }
        }
    }
}
