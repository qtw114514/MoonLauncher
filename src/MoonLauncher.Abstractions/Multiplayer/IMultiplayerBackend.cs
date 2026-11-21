using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MoonLauncher.Abstractions.Multiplayer
{
    public enum MultiplayerBackendKind
    {
        XboxLive,
        FriendTunnel,
    }

    public interface IMultiplayerBackend
    {
        MultiplayerBackendKind Kind { get; }

        Task<IList<Friend>> GetFriendsAsync(CancellationToken cancellationToken);

        Task<Room> CreateRoomAsync(RoomOptions options, CancellationToken cancellationToken);

        Task<Room> GetRoomAsync(SessionReference reference, CancellationToken cancellationToken);

        Task<MultiplayerInvite> InviteAsync(SessionReference reference, string invitedXuid, CancellationToken cancellationToken);

        Task<Room> AcceptInviteAsync(MultiplayerInvite invite, CancellationToken cancellationToken);

        Task CloseRoomAsync(SessionReference reference, CancellationToken cancellationToken);
    }
}
