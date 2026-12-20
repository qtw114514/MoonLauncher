using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.Core.Multiplayer
{
    public interface IXboxLiveFriendService
    {
        Task<IList<Friend>> GetFriendsAsync(MicrosoftAccount account, XboxInviteConfig config, CancellationToken cancellationToken);

        Task<MultiplayerInvite> SendInviteAsync(MicrosoftAccount account, XboxInviteConfig config, string roomCode, string invitedXuid, CancellationToken cancellationToken);

        Task<string> ResolveInviteRoomCodeAsync(MicrosoftAccount account, string handleId, CancellationToken cancellationToken);
    }
}
