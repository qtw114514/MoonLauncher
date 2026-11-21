using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public class MpsdSessionClientTests
    {
        private const string Scid = "00112233-4455-6677-8899-aabbccddeeff";

        [Fact]
        public async Task CreateUsesUserAuthorizationAndCustomProperties()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(201, SessionJson("followed"));
            var client = Client(http);

            Room room = await client.CreateRoomAsync(Options("followed"), CancellationToken.None);

            MultiplayerHttpRequest request = Assert.Single(http.Requests);
            Assert.Equal("PUT", request.Method);
            EndsWithAuthorizationQuery(request.Url);
            Assert.True(request.Body["constants"]["system"]["capabilities"]["userAuthorizationStyle"].AsBool());
            Assert.Equal("followed", request.Body["properties"]["system"]["joinRestriction"].AsString());
            Assert.Equal("followed", request.Body["properties"]["system"]["readRestriction"].AsString());
            Assert.Equal("secret-code", request.Body["properties"]["custom"]["code"].AsString());
            Assert.Equal("10.0.0.8", request.Body["properties"]["custom"]["vip"].AsString());
            Assert.Equal(25565, request.Body["properties"]["custom"]["port"].AsNumber());
            Assert.Equal("World", request.Body["properties"]["custom"]["world"].AsString());
            Assert.True(request.Body["members"]["me"]["properties"]["system"]["active"].AsBool());
            Assert.Equal("secret-code", room.Code);
            Assert.Equal("World", room.WorldName);
        }

        [Fact]
        public async Task CreateSupportsLocalRestrictionAndRtaConnection()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(200, SessionJson("local"));
            var client = Client(http);
            RoomOptions options = Options("local");
            options.ConnectionId = "10000000-0000-0000-0000-000000000000";
            options.SubscriptionId = "sub";

            await client.CreateRoomAsync(options, CancellationToken.None);

            JNode system = http.Requests[0].Body["members"]["me"]["properties"]["system"];
            Assert.Equal("local", http.Requests[0].Body["properties"]["system"]["joinRestriction"].AsString());
            Assert.Equal(options.ConnectionId, system["connection"].AsString());
            Assert.Equal("sub", system["subscription"]["id"].AsString());
            Assert.Equal("everything", system["subscription"]["changeTypes"].Get(0).AsString());
        }

        [Fact]
        public async Task InviteUsesHandleContract()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(201, InviteJson());
            var client = Client(http);
            SessionReference reference = Reference();

            MultiplayerInvite invite = await client.InviteAsync(reference, "1234", CancellationToken.None);

            MultiplayerHttpRequest request = Assert.Single(http.Requests);
            Assert.Equal("POST", request.Method);
            Assert.Equal("invite", request.Body["type"].AsString());
            Assert.Equal(1, request.Body["version"].AsNumber());
            Assert.Equal(123456, request.Body["inviteAttributes"]["titleId"].AsNumber());
            Assert.Equal("1234", request.Body["invitedXuid"].AsString());
            Assert.Equal(Scid, request.Body["sessionRef"]["scid"].AsString());
            Assert.Equal("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", invite.HandleId);
            Assert.Equal("1234", invite.InvitedXuid);
        }

        [Fact]
        public async Task FriendsAndAcceptInviteReadRealResponses()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(200, "{\"people\":[{\"xuid\":\"1234\",\"gamertag\":\"Alex\",\"presenceState\":\"Online\"}]}");
            http.Enqueue(200, InviteJson());
            http.Enqueue(200, SessionJson("followed"));
            var client = Client(http);

            Friend friend = Assert.Single(await client.GetFriendsAsync(CancellationToken.None));
            Room room = await client.AcceptInviteAsync(new MultiplayerInvite
            {
                HandleId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
            }, CancellationToken.None);

            Assert.Equal("Alex", friend.Gamertag);
            Assert.True(friend.IsOnline);
            Assert.Equal("10.0.0.8", room.VirtualAddress);
            Assert.DoesNotContain("userAuthorizationStyle", http.Requests[0].Url);
            Assert.Contains("/handles/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", http.Requests[1].Url);
        }

        [Theory]
        [InlineData(401, MultiplayerError.Unauthorized)]
        [InlineData(403, MultiplayerError.Unauthorized)]
        [InlineData(404, MultiplayerError.NotFound)]
        [InlineData(500, MultiplayerError.RequestFailed)]
        public async Task HttpErrorsAreMappedWithoutEchoingBody(int status, MultiplayerError expected)
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(status, "sensitive service response");
            var client = Client(http);

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => client.GetRoomAsync(Reference(), CancellationToken.None));

            Assert.Equal(expected, error.Error);
            Assert.Equal(status, error.HttpStatus);
            Assert.DoesNotContain("sensitive", error.Message);
        }

        [Theory]
        [InlineData("not-json")]
        [InlineData("{\"properties\":{\"custom\":{}}}")]
        [InlineData("{\"properties\":{\"custom\":{\"code\":\"x\",\"vip\":\"10.0.0.1\",\"port\":0,\"world\":\"w\"}}}")]
        public async Task InvalidSuccessResponsesAreRejected(string body)
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(200, body);
            var client = Client(http);

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => client.GetRoomAsync(Reference(), CancellationToken.None));

            Assert.Equal(MultiplayerError.InvalidResponse, error.Error);
        }

        [Fact]
        public async Task AcceptedHandleCannotBeReplayed()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(200, InviteJson());
            http.Enqueue(200, SessionJson("followed"));
            var client = Client(http);
            var activation = new MultiplayerInvite { HandleId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" };

            await client.AcceptInviteAsync(activation, CancellationToken.None);
            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => client.AcceptInviteAsync(activation, CancellationToken.None));

            Assert.Equal(MultiplayerError.InviteReplayed, error.Error);
            Assert.Equal(2, http.Requests.Count);
        }

        [Fact]
        public async Task TransportFailureIsMapped()
        {
            var http = new FakeMultiplayerHttp();
            http.Enqueue(new HttpRequestException("offline"));
            var client = Client(http);

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => client.GetRoomAsync(Reference(), CancellationToken.None));

            Assert.Equal(MultiplayerError.RequestFailed, error.Error);
        }

        private static MpsdSessionClient Client(FakeMultiplayerHttp http)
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

        private static RoomOptions Options(string restriction)
        {
            return new RoomOptions
            {
                SessionName = "room-1",
                Code = "secret-code",
                VirtualAddress = "10.0.0.8",
                Port = 25565,
                WorldName = "World",
                JoinRestriction = restriction == "local" ? RoomJoinRestriction.Local : RoomJoinRestriction.Followed,
            };
        }

        private static SessionReference Reference()
        {
            return new SessionReference { Scid = Scid, TemplateName = "moonlauncher", Name = "room-1" };
        }

        private static string SessionJson(string restriction)
        {
            return "{\"sessionRef\":{\"scid\":\"" + Scid + "\",\"templateName\":\"moonlauncher\",\"name\":\"room-1\"}," +
                "\"properties\":{\"system\":{\"joinRestriction\":\"" + restriction + "\"}," +
                "\"custom\":{\"code\":\"secret-code\",\"vip\":\"10.0.0.8\",\"port\":25565,\"world\":\"World\"}}}";
        }

        private static string InviteJson()
        {
            return "{\"id\":\"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\",\"type\":\"invite\"," +
                "\"sessionRef\":{\"scid\":\"" + Scid + "\",\"templateName\":\"moonlauncher\",\"name\":\"room-1\"}," +
                "\"senderXuid\":\"9999\",\"invitedXuid\":\"1234\",\"expiration\":\"2099-01-01T00:00:00Z\"}";
        }

        private static void EndsWithAuthorizationQuery(string url)
        {
            Assert.EndsWith("userAuthorizationStyle=true", url);
        }
    }
}
