using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class M1InviteRegressionTests
    {
        private const string Scid = "00112233-4455-6677-8899-aabbccddeeff";
        private const string HandleId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

        [Fact]
        public async Task MpsdRoomFetchFailureDoesNotConsumeInviteHandle()
        {
            var http = new M1FakeHttp();
            http.Enqueue(200, InviteJson(true));
            http.Enqueue(500, "{}");
            http.Enqueue(200, InviteJson(true));
            http.Enqueue(200, SessionJson());
            MpsdSessionClient client = CreateClient(http);
            var activation = new MultiplayerInvite { HandleId = HandleId };

            MultiplayerException firstError = await Assert.ThrowsAsync<MultiplayerException>(
                () => client.AcceptInviteAsync(activation, CancellationToken.None));
            Assert.Equal(MultiplayerError.RequestFailed, firstError.Error);

            Room room = await client.AcceptInviteAsync(activation, CancellationToken.None);
            Assert.Equal("10.0.0.8", room.VirtualAddress);

            MultiplayerException replayError = await Assert.ThrowsAsync<MultiplayerException>(
                () => client.AcceptInviteAsync(activation, CancellationToken.None));
            Assert.Equal(MultiplayerError.InviteReplayed, replayError.Error);
            Assert.Equal(4, http.Requests.Count);
        }

        [Fact]
        public async Task MpsdInviteWithoutValidExpirationIsRejected()
        {
            var missingHttp = new M1FakeHttp();
            missingHttp.Enqueue(200, InviteJson(false));
            MultiplayerException missingError = await Assert.ThrowsAsync<MultiplayerException>(
                () => CreateClient(missingHttp).GetInviteAsync(HandleId, CancellationToken.None));
            Assert.Equal(MultiplayerError.InvalidResponse, missingError.Error);

            var invalidHttp = new M1FakeHttp();
            invalidHttp.Enqueue(200, InviteJson(false, "not-a-date"));
            MultiplayerException invalidError = await Assert.ThrowsAsync<MultiplayerException>(
                () => CreateClient(invalidHttp).GetInviteAsync(HandleId, CancellationToken.None));
            Assert.Equal(MultiplayerError.InvalidResponse, invalidError.Error);
        }

        [Fact]
        public async Task PresenceRejectsFarFutureLastSeenAndAllowsSmallSkew()
        {
            const long now = 1700000000;
            var http = new M1FakeHttp();
            http.Enqueue(200, PresenceJson(now + 86400));
            http.Enqueue(200, PresenceJson(now + 15));
            http.Enqueue(200, PresenceJson(now + 31));
            MpsdSessionClient client = CreateClient(http);
            SessionReference reference = Reference();

            Assert.False(await client.IsPresenceOnlineAsync(reference, now, 120, CancellationToken.None));
            Assert.True(await client.IsPresenceOnlineAsync(reference, now, 120, CancellationToken.None));
            Assert.False(await client.IsPresenceOnlineAsync(reference, now, 120, CancellationToken.None));
        }

        [Fact]
        public void ReplayGuardClampsFarFutureExpirationToDefaultLifetime()
        {
            DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var guard = new InviteReplayGuard(() => now, TimeSpan.FromMinutes(10));
            var invite = new MultiplayerInvite
            {
                HandleId = HandleId,
                InvitedXuid = "1234",
                ReceivedAtUtc = now,
                ExpiresAtUtc = now.AddYears(5),
            };

            Assert.True(guard.TryAccept(invite, "1234"));
            Assert.True(guard.IsReplay(HandleId));

            now = now.AddMinutes(11);
            Assert.False(guard.IsReplay(HandleId));
            Assert.True(guard.TryAccept(invite, "1234"));
        }

        [Fact]
        public async Task FriendTunnelConnectFailureDoesNotBurnHandleAndCopyInstanceWorks()
        {
            var transport = new M1FlakyTunnelTransport();
            var backend = new FriendTunnelBackend(transport, "1234", new List<Friend>(), new InviteReplayGuard());
            Room hosted = await backend.CreateRoomAsync(new RoomOptions
            {
                Code = "code",
                VirtualAddress = "loopback://room/m1",
                Port = 25565,
                WorldName = "World",
            }, CancellationToken.None);
            MultiplayerInvite original = await backend.InviteAsync(hosted.Reference, "1234", CancellationToken.None);
            MultiplayerInvite copy = CopyInvite(original);
            copy.Context = "loopback://room/tampered";

            MultiplayerException unauthorized = await Assert.ThrowsAsync<MultiplayerException>(
                () => backend.AcceptInviteAsync(copy, CancellationToken.None));
            Assert.Equal(MultiplayerError.Unauthorized, unauthorized.Error);

            transport.FailNextConnect = true;
            MultiplayerInvite validCopy = CopyInvite(original);
            await Assert.ThrowsAsync<MultiplayerException>(
                () => backend.AcceptInviteAsync(validCopy, CancellationToken.None));

            Room joined = await backend.AcceptInviteAsync(CopyInvite(original), CancellationToken.None);
            Assert.Equal(hosted.Code, joined.Code);

            MultiplayerException replay = await Assert.ThrowsAsync<MultiplayerException>(
                () => backend.AcceptInviteAsync(CopyInvite(original), CancellationToken.None));
            Assert.Equal(MultiplayerError.InviteReplayed, replay.Error);
            await backend.CloseRoomAsync(hosted.Reference, CancellationToken.None);
        }

        private static MpsdSessionClient CreateClient(IMultiplayerHttpTransport http)
        {
            return new MpsdSessionClient(http, new XboxLiveCredential
            {
                Xuid = "1234",
                UserHash = "uhs",
                XstsToken = "token",
                Scid = Scid,
                TemplateName = "moonlauncher",
                TitleId = 123456,
            }, "http://mpsd.test", "http://social.test");
        }

        private static SessionReference Reference()
        {
            return new SessionReference { Scid = Scid, TemplateName = "moonlauncher", Name = "room-1" };
        }

        private static MultiplayerInvite CopyInvite(MultiplayerInvite source)
        {
            return new MultiplayerInvite
            {
                HandleId = source.HandleId,
                Session = source.Session,
                SenderXuid = source.SenderXuid,
                InvitedXuid = source.InvitedXuid,
                Context = source.Context,
                ReceivedAtUtc = source.ReceivedAtUtc,
                ExpiresAtUtc = source.ExpiresAtUtc,
            };
        }

        private static string InviteJson(bool withExpiration, string expiration = "2099-01-01T00:00:00Z")
        {
            return "{\"id\":\"" + HandleId + "\",\"type\":\"invite\"," +
                "\"sessionRef\":{\"scid\":\"" + Scid + "\",\"templateName\":\"moonlauncher\",\"name\":\"room-1\"}," +
                "\"senderXuid\":\"9999\",\"invitedXuid\":\"1234\"" +
                (withExpiration ? ",\"expiration\":\"" + expiration + "\"" : string.Empty) + "}";
        }

        private static string SessionJson()
        {
            return "{\"sessionRef\":{\"scid\":\"" + Scid + "\",\"templateName\":\"moonlauncher\",\"name\":\"room-1\"}," +
                "\"properties\":{\"system\":{\"joinRestriction\":\"followed\"}," +
                "\"custom\":{\"code\":\"secret-code\",\"vip\":\"10.0.0.8\",\"port\":25565,\"world\":\"World\"}}}";
        }

        private static string PresenceJson(long lastSeen)
        {
            return "{\"properties\":{\"system\":{\"closed\":false},\"custom\":{\"client\":\"" +
                XboxLivePresence.ClientName + "\",\"protocolVersion\":1,\"lastSeen\":" + lastSeen + "}}}";
        }

        private sealed class M1FakeHttp : IMultiplayerHttpTransport
        {
            private readonly Queue<object> _responses = new Queue<object>();
            internal readonly List<MultiplayerHttpRequest> Requests = new List<MultiplayerHttpRequest>();

            internal void Enqueue(int status, string body)
            {
                _responses.Enqueue(new MultiplayerHttpResponse { StatusCode = status, Body = body });
            }

            public Task<MultiplayerHttpResponse> SendAsync(MultiplayerHttpRequest request, CancellationToken cancellationToken)
            {
                Requests.Add(request);
                object next = _responses.Dequeue();
                return Task.FromResult((MultiplayerHttpResponse)next);
            }
        }

        private sealed class M1FlakyTunnelTransport : IFriendTunnelTransport
        {
            private readonly LoopbackFriendTunnelTransport _inner = new LoopbackFriendTunnelTransport();
            internal bool FailNextConnect;

            public Task<IFriendTunnelListener> ListenAsync(string endpoint, CancellationToken cancellationToken)
            {
                return _inner.ListenAsync(endpoint, cancellationToken);
            }

            public Task<IFriendTunnelConnection> ConnectAsync(string endpoint, CancellationToken cancellationToken)
            {
                if (FailNextConnect)
                {
                    FailNextConnect = false;
                    throw new MultiplayerException(MultiplayerError.TransportClosed, "simulated connect failure");
                }

                return _inner.ConnectAsync(endpoint, cancellationToken);
            }
        }
    }
}
