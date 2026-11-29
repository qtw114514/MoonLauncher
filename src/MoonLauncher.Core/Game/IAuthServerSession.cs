namespace MoonLauncher.Core.Game
{
    // 外置登录（authlib-injector）的会话额外携带认证服务器 API 地址；
    // 启动服务据此追加 -javaagent 参数。官方与离线会话不实现本接口
    public interface IAuthServerSession
    {
        string AuthServerUrl { get; }
    }
}
