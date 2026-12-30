using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class FriendTunnelBackend : IMultiplayerBackend
    {
        private const string RoomRequest = "moonlauncher-room-v1";
        private readonly IFriendTunnelTransport _transport;
        private readonly string _currentXuid;
        private readonly IList<Friend> _friends;
        private readonly InviteReplayGuard _replayGuard;
        private readonly object _gate = new object();
        private readonly Dictionary<string, HostedRoom> _rooms = new Dictionary<string, HostedRoom>(StringComparer.Ordinal);
        private readonly Dictionary<string, MultiplayerInvite> _invites = new Dictionary<string, MultiplayerInvite>(StringComparer.OrdinalIgnoreCase);

        public FriendTunnelBackend(IFriendTunnelTransport transport, string currentXuid, IList<Friend> friends, InviteReplayGuard replayGuard)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }

            MultiplayerProtocol.ValidateXuid(currentXuid);
            _transport = transport;
            _currentXuid = currentXuid;
            _friends = friends ?? new List<Friend>();
            _replayGuard = replayGuard ?? new InviteReplayGuard();
        }

        public MultiplayerBackendKind Kind
        {
            get { return MultiplayerBackendKind.FriendTunnel; }
        }

        public Task<IList<Friend>> GetFriendsAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = new List<Friend>();
            foreach (Friend friend in _friends)
            {
                result.Add(new Friend
                {
                    Xuid = friend.Xuid,
                    Gamertag = friend.Gamertag,
                    IsOnline = friend.IsOnline,
                    CanInvite = friend.CanInvite,
                });
            }

            return Task.FromResult<IList<Friend>>(result);
        }

        public async Task<Room> CreateRoomAsync(RoomOptions options, CancellationToken cancellationToken)
        {
            ValidateOptions(options);
            IFriendTunnelListener listener = await _transport.ListenAsync(options.VirtualAddress, cancellationToken).ConfigureAwait(false);
            var room = new Room
            {
                Reference = new SessionReference
                {
                    Scid = Guid.Empty.ToString("D"),
                    TemplateName = "friend-tunnel",
                    Name = Guid.NewGuid().ToString("N"),
                },
                Code = options.Code,
                VirtualAddress = listener.Endpoint,
                Port = options.Port,
                WorldName = options.WorldName,
                HostXuid = _currentXuid,
            };
            var hosted = new HostedRoom(room, listener);
            lock (_gate)
            {
                _rooms.Add(room.Reference.Name, hosted);
            }

            hosted.Serving = Task.Run(() => Serve(hosted));
            return room;
        }

        public Task<Room> GetRoomAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MultiplayerProtocol.ValidateReference(reference);
            lock (_gate)
            {
                HostedRoom hosted;
                if (_rooms.TryGetValue(reference.Name, out hosted))
                {
                    return Task.FromResult(hosted.Room);
                }
            }

            throw new MultiplayerException(MultiplayerError.NotFound, L.Multiplayer.RoomNotFound);
        }

        public Task<MultiplayerInvite> InviteAsync(SessionReference reference, string invitedXuid, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MultiplayerProtocol.ValidateXuid(invitedXuid);
            Room room;
            try
            {
                room = GetRoomAsync(reference, cancellationToken).GetAwaiter().GetResult();
            }
            catch (MultiplayerException)
            {
                throw;
            }

            var invite = new MultiplayerInvite
            {
                HandleId = Guid.NewGuid().ToString("D"),
                Session = reference,
                SenderXuid = _currentXuid,
                InvitedXuid = invitedXuid,
                Context = room.VirtualAddress,
                ReceivedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10),
            };
            lock (_gate)
            {
                _invites.Add(invite.HandleId, invite);
            }

            return Task.FromResult(invite);
        }

        public async Task<Room> AcceptInviteAsync(MultiplayerInvite invite, CancellationToken cancellationToken)
        {
            if (invite == null || _replayGuard.IsReplay(invite.HandleId))
            {
                throw new MultiplayerException(MultiplayerError.InviteReplayed, L.Multiplayer.InviteUnavailable);
            }

            string endpoint;
            lock (_gate)
            {
                MultiplayerInvite known;
                if (!_invites.TryGetValue(invite.HandleId, out known) ||
                    !string.Equals(known.InvitedXuid, invite.InvitedXuid, StringComparison.Ordinal) ||
                    !string.Equals(known.Context, invite.Context, StringComparison.Ordinal) ||
                    !string.Equals(known.Session.Name, invite.Session == null ? null : invite.Session.Name, StringComparison.Ordinal))
                {
                    throw new MultiplayerException(MultiplayerError.Unauthorized, L.Multiplayer.InviteUnavailable);
                }

                endpoint = known.Context;
            }

            Room room;
            IFriendTunnelConnection connection = await _transport.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
            try
            {
                await connection.SendAsync(Encoding.UTF8.GetBytes(RoomRequest), cancellationToken).ConfigureAwait(false);
                byte[] payload = await connection.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                if (payload == null)
                {
                    throw new MultiplayerException(MultiplayerError.TransportClosed, L.Multiplayer.TransportClosed);
                }

                room = DecodeRoom(payload);
            }
            finally
            {
                await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            }

            if (!_replayGuard.TryAccept(invite, _currentXuid))
            {
                throw new MultiplayerException(MultiplayerError.InviteReplayed, L.Multiplayer.InviteUnavailable);
            }

            return room;
        }

        public async Task CloseRoomAsync(SessionReference reference, CancellationToken cancellationToken)
        {
            MultiplayerProtocol.ValidateReference(reference);
            HostedRoom hosted;
            lock (_gate)
            {
                if (!_rooms.TryGetValue(reference.Name, out hosted))
                {
                    throw new MultiplayerException(MultiplayerError.NotFound, L.Multiplayer.RoomNotFound);
                }

                _rooms.Remove(reference.Name);
            }

            hosted.Cancellation.Cancel();
            await hosted.Listener.CloseAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task Serve(HostedRoom hosted)
        {
            try
            {
                while (!hosted.Cancellation.IsCancellationRequested)
                {
                    IFriendTunnelConnection connection = await hosted.Listener.AcceptAsync(hosted.Cancellation.Token).ConfigureAwait(false);
                    try
                    {
                        byte[] request = await connection.ReceiveAsync(hosted.Cancellation.Token).ConfigureAwait(false);
                        if (request != null && Encoding.UTF8.GetString(request) == RoomRequest)
                        {
                            await connection.SendAsync(EncodeRoom(hosted.Room), hosted.Cancellation.Token).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (MultiplayerException)
            {
            }
        }

        private static byte[] EncodeRoom(Room room)
        {
            var node = JNode.CreateObject();
            node["reference"] = MultiplayerProtocol.ReferenceNode(room.Reference);
            node["code"] = JNode.CreateString(room.Code);
            node["vip"] = JNode.CreateString(room.VirtualAddress);
            node["port"] = JNode.CreateNumber(room.Port);
            node["world"] = JNode.CreateString(room.WorldName);
            node["hostXuid"] = JNode.CreateString(room.HostXuid);
            return Encoding.UTF8.GetBytes(node.Serialize());
        }

        private static Room DecodeRoom(byte[] payload)
        {
            try
            {
                JNode node = JNode.Parse(Encoding.UTF8.GetString(payload));
                return new Room
                {
                    Reference = MultiplayerProtocol.Reference(node["reference"]),
                    Code = MultiplayerProtocol.RequiredString(node["code"]),
                    VirtualAddress = MultiplayerProtocol.RequiredString(node["vip"]),
                    Port = MultiplayerProtocol.RequiredPort(node["port"]),
                    WorldName = MultiplayerProtocol.RequiredString(node["world"]),
                    HostXuid = MultiplayerProtocol.RequiredString(node["hostXuid"]),
                };
            }
            catch (FormatException ex)
            {
                throw new MultiplayerException(MultiplayerError.InvalidResponse, L.Multiplayer.InvalidResponse, ex);
            }
        }

        private static void ValidateOptions(RoomOptions options)
        {
            if (options == null || string.IsNullOrWhiteSpace(options.Code) || string.IsNullOrWhiteSpace(options.VirtualAddress) ||
                options.Port < 1 || options.Port > 65535 || string.IsNullOrWhiteSpace(options.WorldName))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.Multiplayer.InvalidRoom);
            }
        }

        private sealed class HostedRoom
        {
            internal HostedRoom(Room room, IFriendTunnelListener listener)
            {
                Room = room;
                Listener = listener;
                Cancellation = new CancellationTokenSource();
            }

            internal Room Room { get; private set; }

            internal IFriendTunnelListener Listener { get; private set; }

            internal CancellationTokenSource Cancellation { get; private set; }

            internal Task Serving { get; set; }
        }
    }
}
