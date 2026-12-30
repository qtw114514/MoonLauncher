using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer;
using CoreSettings = MoonLauncher.Core.Settings.Settings;
using MoonLauncher.Tests.Accounts;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public sealed class XboxLiveFriendServiceTests : IDisposable
    {
        private const string Scid = "00112233-4455-6677-8899-aabbccddeeff";
        private const string RoomCode = "U/YNZE-U61D-2206-HXRG";
        private const string HandleId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

        public XboxLiveFriendServiceTests()
        {
            L.UseCulture(L.FallbackCulture);
        }

        [Fact]
        public async Task TokenExchangeRequestsXboxLiveRelyingPartyAndCachesInMemory()
        {
            var http = new FakeAccountHttp();
            var account = MicrosoftAccount();
            EnqueueTokenChain(http);
            var provider = new XboxLiveTokenProvider(http);

            var first = await provider.GetTokenAsync(account, CancellationToken.None);
            var second = await provider.GetTokenAsync(account, CancellationToken.None);

            Assert.Same(first, second);
            Assert.Equal("uhs-1", first.UserHash);
            Assert.Equal("xsts-1", first.XstsToken);
            Assert.Equal("1234", first.Xuid);
            Assert.Equal("rt-2", account.RefreshToken);
            Assert.Single(http.PostedForms);
            Assert.Equal(2, http.PostedJsons.Count);
            Assert.Equal("http://xboxlive.com", http.PostedJsons[1]["RelyingParty"].AsString());
        }

        [Fact]
        public async Task InvalidRefreshTokenMapsToAuthenticationRequired()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl, "{\"error\":\"invalid_grant\"}"));
            var provider = new XboxLiveTokenProvider(http);

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => provider.GetTokenAsync(MicrosoftAccount(), CancellationToken.None));

            Assert.Equal(MultiplayerError.AuthenticationRequired, error.Error);
        }

        [Fact]
        public async Task FriendsUseMoonLauncherPresenceSessionsNotXboxPresenceState()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"people\":[" +
                "{\"xuid\":\"1111\",\"gamertag\":\"Live\",\"presenceState\":\"Offline\"}," +
                "{\"xuid\":\"2222\",\"gamertag\":\"NoSession\",\"presenceState\":\"Online\"}," +
                "{\"xuid\":\"3333\",\"gamertag\":\"WrongVer\",\"presenceState\":\"Online\"}," +
                "{\"xuid\":\"4444\",\"gamertag\":\"Stale\",\"presenceState\":\"Online\"}]}");
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            transport.Enqueue(200, PresenceJson("MoonLauncher", 1, now));
            transport.Enqueue(404, "{}");
            transport.Enqueue(200, PresenceJson("MoonLauncher", 99, now));
            transport.Enqueue(200, PresenceJson("MoonLauncher", 1, now - 3600));
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            IList<Friend> friends = await service.GetFriendsAsync(MicrosoftAccount(), Config(), CancellationToken.None);

            Assert.Equal(4, friends.Count);
            Assert.True(friends[0].IsOnline);
            Assert.True(friends[0].IsMlOnline);
            Assert.True(friends[0].CanInvite);
            for (int i = 1; i < 4; i++)
            {
                Assert.True(friends[i].IsOnline);
                Assert.False(friends[i].IsMlOnline);
                Assert.False(friends[i].CanInvite);
            }

            Assert.Equal(5, transport.Requests.Count);
            Assert.Equal("http://social.test/users/xuid(1234)/people?view=Friends", transport.Requests[0].Url);
            Assert.Equal("XBL3.0 x=uhs-1;xsts-1", transport.Requests[0].Headers["Authorization"]);
            Assert.Contains("/sessions/ml-1111", transport.Requests[1].Url);
            Assert.Contains(Scid, transport.Requests[1].Url);
        }

        [Fact]
        public async Task FriendsWithoutValidConfigFallBackToXboxOnlineState()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"people\":[{\"xuid\":\"1111\",\"gamertag\":\"Live\",\"presenceState\":\"Online\"},{\"xuid\":\"2222\",\"gamertag\":\"Gone\",\"presenceState\":\"Offline\"}]}");
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            IList<Friend> friends = await service.GetFriendsAsync(MicrosoftAccount(), new XboxInviteConfig(), CancellationToken.None);

            Assert.Equal(2, friends.Count);
            Assert.True(friends[0].IsOnline);
            Assert.False(friends[0].IsMlOnline);
            Assert.False(friends[0].CanInvite);
            Assert.False(friends[1].IsOnline);
            Assert.False(friends[1].IsMlOnline);
            Assert.Single(transport.Requests);
        }

        [Fact]
        public async Task TokenRotationInvokesPersistenceCallback()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            MicrosoftAccount saved = null;
            var provider = new XboxLiveTokenProvider(http, account => saved = account);

            await provider.GetTokenAsync(MicrosoftAccount(), CancellationToken.None);

            Assert.NotNull(saved);
            Assert.Equal("rt-2", saved.RefreshToken);
        }

        [Fact]
        public async Task FriendRequestsAreReadFromPeopleHubWithContractSeven()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"people\":[{\"xuid\":\"5555\",\"gamertag\":\"Requester\",\"presenceState\":\"Online\"}]}");
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            IList<FriendRequest> requests = await service.GetFriendRequestsAsync(MicrosoftAccount(), CancellationToken.None);

            FriendRequest request = Assert.Single(requests);
            Assert.Equal("5555", request.Xuid);
            Assert.Equal("Requester", request.Gamertag);
            Assert.True(request.IsOnline);
            Assert.Equal("GET", transport.Requests[0].Method);
            Assert.Equal("https://peoplehub.xboxlive.com/users/me/people/friendrequests(received)", transport.Requests[0].Url);
            Assert.Equal("7", transport.Requests[0].Headers["x-xbl-contract-version"]);
        }

        [Fact]
        public async Task FriendRequestsCanBeAcceptedAndDeclined()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"isFriend\":true}");
            transport.Enqueue(200, "{\"isFriend\":false}");
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            await service.RespondFriendRequestAsync(MicrosoftAccount(), "5555", true, CancellationToken.None);
            await service.RespondFriendRequestAsync(MicrosoftAccount(), "5555", false, CancellationToken.None);

            Assert.Equal("PUT", transport.Requests[0].Method);
            Assert.Equal("DELETE", transport.Requests[1].Method);
            Assert.Equal("http://social.test/users/me/people/friends/v2/xuid(5555)", transport.Requests[1].Url);
        }

        private static string PresenceJson(string client, int version, long lastSeen)
        {
            return "{\"properties\":{\"system\":{\"closed\":false},\"custom\":{\"client\":\"" + client +
                "\",\"protocolVersion\":" + version + ",\"lastSeen\":" + lastSeen + "}}}";
        }

        [Fact]
        public async Task SendInviteCarriesP2pRoomCodeAndReturnsHandle()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(201, SessionJson());
            transport.Enqueue(201, InviteJson("1234"));
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            MultiplayerInvite invite = await service.SendInviteAsync(MicrosoftAccount(), Config(), RoomCode, "1234", CancellationToken.None);

            Assert.Equal(HandleId, invite.HandleId);
            Assert.Equal(2, transport.Requests.Count);
            MultiplayerHttpRequest put = transport.Requests[0];
            Assert.Equal("PUT", put.Method);
            Assert.Equal(RoomCode, put.Body["properties"]["custom"]["code"].AsString());
            MultiplayerHttpRequest post = transport.Requests[1];
            Assert.Equal("POST", post.Method);
            Assert.StartsWith("http://mpsd.test/handles", post.Url);
            Assert.Equal("1234", post.Body["invitedXuid"].AsString());
            Assert.Equal(123456, post.Body["inviteAttributes"]["titleId"].AsNumber());
        }

        [Fact]
        public async Task SendInviteWithoutValidConfigStopsBeforeTokenOrNetwork()
        {
            var http = new FakeAccountHttp();
            var transport = new FakeMultiplayerHttp();
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(() => service.SendInviteAsync(
                MicrosoftAccount(), new XboxInviteConfig(), RoomCode, "1234", CancellationToken.None));

            Assert.Equal(L.Multiplayer.InviteConfigMissing, error.Message);
            Assert.Empty(http.RequestedUrls);
            Assert.Empty(transport.Requests);
        }

        [Fact]
        public async Task ResolveInviteWithoutScidConfigValidatesRecipientAndReturnsRoomCode()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, InviteJson("1234"));
            transport.Enqueue(200, SessionJson());
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            string code = await service.ResolveInviteRoomCodeAsync(MicrosoftAccount(), HandleId, CancellationToken.None);

            Assert.Equal(RoomCode, code);
            Assert.Equal(2, transport.Requests.Count);
            Assert.StartsWith("http://mpsd.test/handles/" + HandleId, transport.Requests[0].Url);
        }

        [Fact]
        public async Task ResolveInviteForAnotherUserIsRejected()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, InviteJson("9999"));
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => service.ResolveInviteRoomCodeAsync(MicrosoftAccount(), HandleId, CancellationToken.None));

            Assert.Equal(MultiplayerError.InviteWrongUser, error.Error);
            Assert.Single(transport.Requests);
        }

        [Fact]
        public async Task AddFriendByGamertagSearchesExactMatchAndPutsFriendEndpoint()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"people\":[{\"xuid\":\"9999\",\"gamertag\":\"Other\"},{\"xuid\":\"8888\",\"gamertag\":\"TargetGT\"}]}");
            transport.Enqueue(200, "{\"isFriend\":false}");
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            XboxFriendAddResult result = await service.AddFriendByGamertagAsync(MicrosoftAccount(), "targetgt", CancellationToken.None);

            Assert.Equal("8888", result.Xuid);
            Assert.Equal("TargetGT", result.Gamertag);
            Assert.False(result.IsFriend);
            Assert.Equal(2, transport.Requests.Count);
            Assert.StartsWith("https://peoplehub.xboxlive.com/users/me/people/search/", transport.Requests[0].Url);
            Assert.Equal("3", transport.Requests[0].Headers["x-xbl-contract-version"]);
            Assert.Equal("PUT", transport.Requests[1].Method);
            Assert.Equal("http://social.test/users/me/people/friends/v2/xuid(8888)", transport.Requests[1].Url);
            Assert.Null(transport.Requests[1].Body);
        }

        [Fact]
        public async Task AddFriendByGamertagWithoutExactMatchDoesNotSendFriendRequest()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"people\":[{\"xuid\":\"9999\",\"gamertag\":\"SomeoneElse\"}]}");
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => service.AddFriendByGamertagAsync(MicrosoftAccount(), "MissingGT", CancellationToken.None));

            Assert.Equal(MultiplayerError.NotFound, error.Error);
            Assert.Single(transport.Requests);
        }

        [Fact]
        public async Task AddFriendPutNotFoundUsesFriendErrorInsteadOfRoomError()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{\"people\":[{\"xuid\":\"8888\",\"gamertag\":\"TargetGT\"}]}");
            transport.Enqueue(404, "{}");
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => service.AddFriendByGamertagAsync(MicrosoftAccount(), "TargetGT", CancellationToken.None));

            Assert.Equal(MultiplayerError.NotFound, error.Error);
            Assert.Equal(404, error.HttpStatus);
            Assert.Equal(L.MultiplayerUi.FriendNotFound, error.Message);
        }

        [Fact]
        public async Task AddFriendTransportFailureUsesLocalizedRequestError()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(new System.Net.Http.HttpRequestException("socket closed"));
            var service = new XboxLiveFriendService(http, transport, "http://mpsd.test", "http://social.test");

            MultiplayerException error = await Assert.ThrowsAsync<MultiplayerException>(
                () => service.AddFriendByGamertagAsync(MicrosoftAccount(), "TargetGT", CancellationToken.None));

            Assert.Equal(MultiplayerError.RequestFailed, error.Error);
            Assert.Equal(L.Multiplayer.RequestFailed, error.Message);
            Assert.NotNull(error.InnerException);
        }

        [Fact]
        public void ConfigReadsNumericOrStringTitleIdFromSettings()
        {
            string path = Path.Combine(Path.GetTempPath(), "ml-xbox-invite-cfg-" + Guid.NewGuid().ToString("N") + ".json");
            using (var settings = new CoreSettings(path))
            {
                settings.Set(XboxInviteConfig.ScidSettingKey, Scid);
                settings.Set(XboxInviteConfig.TemplateNameSettingKey, "moonlauncher");
                settings.Set(XboxInviteConfig.TitleIdSettingKey, 123456);
                Assert.True(XboxInviteConfig.Load(settings).IsValid);

                settings.Set(XboxInviteConfig.TitleIdSettingKey, "3000000000");
                Assert.Equal(3000000000u, XboxInviteConfig.Load(settings).TitleId);
            }

            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
        }

        private static void EnqueueTokenChain(FakeAccountHttp http)
        {
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"at-1\",\"refresh_token\":\"rt-2\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-1\",\"Expiration\":\"2099-01-01T00:00:00Z\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\",\"xid\":\"1234\"}]}}");
        }

        private static MicrosoftAccount MicrosoftAccount()
        {
            return new MicrosoftAccount { Id = "acc-1", Xuid = "1234", RefreshToken = "rt-1", UserName = "Alex" };
        }

        private static XboxInviteConfig Config()
        {
            return new XboxInviteConfig { Scid = Scid, TemplateName = "moonlauncher", TitleId = 123456 };
        }

        private static string SessionJson()
        {
            return "{\"sessionRef\":{\"scid\":\"" + Scid + "\",\"templateName\":\"moonlauncher\",\"name\":\"room-1\"}," +
                "\"properties\":{\"system\":{\"joinRestriction\":\"followed\"}," +
                "\"custom\":{\"code\":\"" + RoomCode + "\",\"vip\":\"10.0.0.1\",\"port\":25565,\"world\":\"MoonLauncher\"}}}";
        }

        private static string InviteJson(string invitedXuid)
        {
            return "{\"id\":\"" + HandleId + "\",\"type\":\"invite\"," +
                "\"sessionRef\":{\"scid\":\"" + Scid + "\",\"templateName\":\"moonlauncher\",\"name\":\"room-1\"}," +
                "\"senderXuid\":\"5678\",\"invitedXuid\":\"" + invitedXuid + "\",\"expiration\":\"2099-01-01T00:00:00Z\"}";
        }
    }
}
