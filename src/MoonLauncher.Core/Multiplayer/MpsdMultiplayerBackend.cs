using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class MpsdMultiplayerBackend : IMultiplayerBackend
    {
        private readonly MpsdSessionClient _client;

        public MpsdMultiplayerBackend(MpsdSessionClient client)
        {
            if (client == null)
            {
                throw new ArgumentNullException("client");
            }

            _client = client;
        }

        public MultiplayerBackendKind Kind
        {
            get { return MultiplayerBackendKind.XboxLive; }
        }

        public Task<IList<Friend>> GetFriendsAsync(CancellationToken cancellationToken)
        {
            return _client.GetFriendsAsync(cancellationToken);
        }

        public Task<Room> CreateRoomAsync(RoomOptions options, CancellationToken cancellationToken)
        {
            return _client.CreateRoomAsync(options, cancellationToken);
        }

        public Task<Room> GetRoomAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            return _client.GetRoomAsync(reference, cancellationToken);
        }

        public Task<MultiplayerInvite> InviteAsync(SessionReference reference, string invitedXuid, CancellationToken cancellationToken)
        {
            return _client.InviteAsync(reference, invitedXuid, cancellationToken);
        }

        public Task<Room> AcceptInviteAsync(MultiplayerInvite invite, CancellationToken cancellationToken)
        {
            return _client.AcceptInviteAsync(invite, cancellationToken);
        }

        public Task CloseRoomAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            return _client.CloseRoomAsync(reference, cancellationToken);
        }
    }
}
