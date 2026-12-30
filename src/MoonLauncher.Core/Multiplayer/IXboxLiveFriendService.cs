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

        Task<XboxFriendAddResult> AddFriendByGamertagAsync(MicrosoftAccount account, string gamertag, CancellationToken cancellationToken);

        Task<IList<FriendRequest>> GetFriendRequestsAsync(MicrosoftAccount account, CancellationToken cancellationToken);

        Task RespondFriendRequestAsync(MicrosoftAccount account, string xuid, bool accept, CancellationToken cancellationToken);

        Task<MultiplayerInvite> SendInviteAsync(MicrosoftAccount account, XboxInviteConfig config, string roomCode, string invitedXuid, CancellationToken cancellationToken);

        Task<string> ResolveInviteRoomCodeAsync(MicrosoftAccount account, string handleId, CancellationToken cancellationToken);
    }

    public sealed class XboxFriendAddResult
    {
        public string Gamertag { get; set; }

        public string Xuid { get; set; }

        public bool IsFriend { get; set; }
    }
}
