using MoonLauncher.Core.Game;

namespace MoonLauncher.Core.Accounts
{
    public enum AccountKind
    {
        Offline,
        Microsoft,
        Yggdrasil,
    }

    public interface IAccount
    {
        // 存储层用的稳定 Id（Guid "N" 格式），与登录凭据无关
        string Id { get; set; }

        AccountKind Kind { get; }

        string UserName { get; set; }

        IGameSession ToSession();
    }
}
