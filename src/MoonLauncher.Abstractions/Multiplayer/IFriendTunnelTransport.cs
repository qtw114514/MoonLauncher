using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Multiplayer
{
    public interface IFriendTunnelTransport
    {
        Task<IFriendTunnelListener> ListenAsync(string endpoint, CancellationToken cancellationToken);

        Task<IFriendTunnelConnection> ConnectAsync(string endpoint, CancellationToken cancellationToken);
    }

    public interface IFriendTunnelListener
    {
        string Endpoint { get; }

        Task<IFriendTunnelConnection> AcceptAsync(CancellationToken cancellationToken);

        Task CloseAsync(CancellationToken cancellationToken);
    }

    public interface IFriendTunnelConnection
    {
        bool IsOpen { get; }

        Task SendAsync(byte[] payload, CancellationToken cancellationToken);

        // null 表示对端已关闭且缓冲数据已读完
        Task<byte[]> ReceiveAsync(CancellationToken cancellationToken);

        Task CloseAsync(CancellationToken cancellationToken);
    }
}
