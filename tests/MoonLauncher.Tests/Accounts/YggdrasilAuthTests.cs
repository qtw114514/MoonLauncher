using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class YggdrasilAuthTests
    {
        private const string Base = "https://littleskin.cn/api/yggdrasil";

        [Fact]
        public async Task LoginSendsCredentialsAndBuildsAccount()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(Base, "{\"meta\":{\"serverName\":\"LittleSkin\"},\"skinDomains\":[\"littleskin.cn\"]}");
            http.Enqueue(Base + "/authserver/authenticate", "{\"accessToken\":\"yg-access\",\"clientToken\":\"yg-client\","
                + "\"selectedProfile\":{\"id\":\"0123456789abcdef0123456789abcdef\",\"name\":\"SkinUser\"}}");

            YggdrasilAccount account = await new YggdrasilAuth(http).LoginAsync(
                Base + "/", "mail@example.com", "secret-password", CancellationToken.None);

            Assert.Equal("SkinUser", account.UserName);
            Assert.Equal("01234567-89ab-cdef-0123-456789abcdef", account.Uuid);
            Assert.Equal("yg-access", account.AccessToken);
            Assert.Equal("yg-client", account.ClientToken);
            Assert.Equal(Base, account.BaseUrl);
            Assert.Equal("LittleSkin", account.ServerName);

            var session = account.ToSession();
            Assert.Equal("yggdrasil", session.UserType);
            Assert.Equal("yg-access", session.AccessToken);
            Assert.Null(session.Xuid);

            Assert.Single(http.PostedJsons);
            Assert.Equal("mail@example.com", http.PostedJsons[0]["username"].AsString());
            Assert.Equal("secret-password", http.PostedJsons[0]["password"].AsString());
        }

        [Fact]
        public async Task LoginWithoutSelectedProfileIsRejected()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(Base, "{\"meta\":{}}");
            http.Enqueue(Base + "/authserver/authenticate", "{\"accessToken\":\"yg-access\",\"availableProfiles\":[]}");

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new YggdrasilAuth(http).LoginAsync(Base, "mail@example.com", "pw", CancellationToken.None));

            Assert.Equal(L.Accounts.Yggdrasil.NoProfile, ex.Message);
        }

        [Fact]
        public async Task LoginFailureSurfacesServerMessage()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(Base, "{\"meta\":{}}");
            http.Enqueue(Base + "/authserver/authenticate",
                new HttpStatusException(403, Base + "/authserver/authenticate", "{\"error\":\"ForbiddenOperationException\",\"errorMessage\":\"Invalid credentials.\"}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new YggdrasilAuth(http).LoginAsync(Base, "mail@example.com", "wrong", CancellationToken.None));

            Assert.Equal(string.Format(L.Accounts.Yggdrasil.LoginFailed, "Invalid credentials."), ex.Message);
        }

        [Fact]
        public async Task LoginWithEmptyInputIsRejectedBeforeNetwork()
        {
            var http = new FakeAccountHttp();

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new YggdrasilAuth(http).LoginAsync(" ", " ", " ", CancellationToken.None));

            Assert.Equal(L.Accounts.Yggdrasil.EmptyInput, ex.Message);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task RefreshUpdatesAccessToken()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(Base + "/authserver/refresh", "{\"accessToken\":\"yg-access-2\","
                + "\"selectedProfile\":{\"id\":\"0123456789abcdef0123456789abcdef\",\"name\":\"SkinUser\"}}");

            var account = new YggdrasilAccount
            {
                BaseUrl = Base,
                AccessToken = "yg-access-1",
                ClientToken = "yg-client",
                UserName = "SkinUser",
                Uuid = "01234567-89ab-cdef-0123-456789abcdef",
            };

            await new YggdrasilAuth(http).RefreshAsync(account, CancellationToken.None);

            Assert.Equal("yg-access-2", account.AccessToken);
        }

        [Fact]
        public async Task RefreshForbiddenMeansRelogin()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(Base + "/authserver/refresh",
                new HttpStatusException(403, Base + "/authserver/refresh", "{\"errorMessage\":\"Invalid token\"}"));

            var account = new YggdrasilAccount { BaseUrl = Base, AccessToken = "dead" };

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new YggdrasilAuth(http).RefreshAsync(account, CancellationToken.None));

            Assert.True(ex.NeedsRelogin);
            Assert.Equal(L.Accounts.Yggdrasil.Relogin, ex.Message);
        }

        [Fact]
        public async Task PlainHttpRemoteUrlIsRejectedBeforeNetwork()
        {
            var http = new FakeAccountHttp();

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new YggdrasilAuth(http).LoginAsync("http://skin.example.com/api/yggdrasil", "user", "secret", CancellationToken.None));

            Assert.Equal(L.Accounts.Yggdrasil.HttpsRequired, ex.Message);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task LoopbackHttpUrlIsAllowedForLocalDevelopment()
        {
            const string localBase = "http://127.0.0.1:8080/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(localBase, "{\"meta\":{\"serverName\":\"Local\"}}");
            http.Enqueue(localBase + "/authserver/authenticate",
                "{\"accessToken\":\"local-tok\",\"clientToken\":\"local-ct\",\"selectedProfile\":{\"id\":\"0123456789abcdef0123456789abcdef\",\"name\":\"LocalUser\"}}");

            YggdrasilAccount account = await new YggdrasilAuth(http).LoginAsync(localBase, "dev", "pw", CancellationToken.None);

            Assert.Equal("LocalUser", account.UserName);
        }

        [Fact]
        public async Task LoginRejectsNonHexProfileId()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl, "{\"meta\":{\"serverName\":\"LittleSkin\"}}");
            http.Enqueue(baseUrl + "/authserver/authenticate",
                "{\"accessToken\":\"tok\",\"selectedProfile\":{\"id\":\"not-a-valid-hex-uuid-1234567890\",\"name\":\"User\"}}");

            await Assert.ThrowsAsync<AccountAuthException>(
                () => new YggdrasilAuth(http).LoginAsync(baseUrl, "u", "p", CancellationToken.None));
        }
    }
}
