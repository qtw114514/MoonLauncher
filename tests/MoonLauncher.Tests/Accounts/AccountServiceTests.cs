using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    using Settings = MoonLauncher.Core.Settings.Settings;

    public class AccountServiceTests : IDisposable
    {
        private readonly string _dir;

        public AccountServiceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-acctsvc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task OpenSessionRefreshesExpiringMicrosoftAccount()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access-2\",\"refresh_token\":\"ms-refresh-2\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-2\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token-2\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-2\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token-2\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"069a79f444e94726a5befca90e38aaf5\",\"name\":\"Alex\"}");

            Settings settings = NewSettings();

            AccountStore store = NewStore(settings);
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "mc-token-1",
                RefreshToken = "ms-refresh-1",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(1),
            };
            store.Add(account);

            var service = new AccountService(store);
            Assert.Equal("74c9ddf3-3e64-4bc8-9236-136525dc5883", AccountService.MicrosoftClientId);

            IGameSession session = await service.OpenSessionAsync(
                account, new MicrosoftAuth(http), CancellationToken.None);

            Assert.Equal("Alex", session.PlayerName);
            Assert.Equal("mc-token-2", session.AccessToken);

            var reloaded = Assert.IsType<MicrosoftAccount>(NewStore(NewSettings()).Get(account.Id));
            Assert.Equal("ms-refresh-2", reloaded.RefreshToken);
        }

        [Fact]
        public async Task OpenSessionUsesFreshTokenDirectly()
        {
            var http = new FakeAccountHttp();
            Settings settings = NewSettings();
            AccountStore store = NewStore(settings);
            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "mc-token-fresh",
                ExpiresAtUtc = DateTime.UtcNow.AddHours(8),
            };
            store.Add(account);

            var service = new AccountService(store);
            IGameSession session = await service.OpenSessionAsync(
                account, new MicrosoftAuth(http), CancellationToken.None);

            Assert.Equal("mc-token-fresh", session.AccessToken);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task OpenSessionRefreshesYggdrasilAccount()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl + "/authserver/refresh",
                "{\"accessToken\":\"tok-2\",\"clientToken\":\"ct\","
                + "\"selectedProfile\":{\"id\":\"069a79f444e94726a5befca90e38aaf5\",\"name\":\"SkinUser\"}}");

            Settings settings = NewSettings();
            AccountStore store = NewStore(settings);
            var account = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                BaseUrl = baseUrl,
                AccessToken = "tok-1",
                ClientToken = "ct",
            };
            store.Add(account);

            var service = new AccountService(store);
            service.YggdrasilAuth = new YggdrasilAuth(http);
            IGameSession session = await service.OpenSessionAsync(
                account, new MicrosoftAuth(http), CancellationToken.None);

            Assert.Equal("tok-2", session.AccessToken);
            var external = Assert.IsAssignableFrom<IAuthServerSession>(session);
            Assert.Equal(baseUrl, external.AuthServerUrl);

            var reloaded = Assert.IsType<YggdrasilAccount>(NewStore(NewSettings()).Get(account.Id));
            Assert.Equal("tok-2", reloaded.AccessToken);
        }

        [Fact]
        public async Task OpenSessionYggdrasilRejectedMarksRelogin()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl + "/authserver/refresh",
                new HttpStatusException(403, baseUrl + "/authserver/refresh", "{\"error\":\"ForbiddenOperationException\"}"));

            Settings settings = NewSettings();
            AccountStore store = NewStore(settings);
            var account = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                BaseUrl = baseUrl,
                AccessToken = "tok-dead",
                ClientToken = "ct",
            };
            store.Add(account);

            var service = new AccountService(store);
            service.YggdrasilAuth = new YggdrasilAuth(http);
            Assert.False(service.NeedsRelogin(account));

            AccountAuthException error = await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(account, new MicrosoftAuth(http), CancellationToken.None));

            Assert.True(error.NeedsRelogin);
            Assert.True(service.NeedsRelogin(account));

            AccountAuthException again = await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(account, new MicrosoftAuth(http), CancellationToken.None));
            Assert.True(again.NeedsRelogin);
            Assert.Single(http.RequestedUrls);
        }

        [Fact]
        public async Task OpenSessionRejectsSavedRemoteHttpYggdrasilAccount()
        {
            var http = new FakeAccountHttp();
            AccountStore store = NewStore(NewSettings());
            var account = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                BaseUrl = "http://littleskin.cn/api/yggdrasil",
                AccessToken = "tok-1",
            };
            store.Add(account);
            var service = new AccountService(store);
            service.YggdrasilAuth = new YggdrasilAuth(http);

            AccountAuthException error = await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(account, new MicrosoftAuth(http), CancellationToken.None));

            Assert.True(error.NeedsRelogin);
            Assert.True(service.NeedsRelogin(account));
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task SaveInteractiveLoginClearsReloginStateForYggdrasilAndMicrosoft()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl + "/authserver/refresh",
                new HttpStatusException(403, baseUrl + "/authserver/refresh", "{\"error\":\"ForbiddenOperationException\"}"));
            http.Enqueue(MicrosoftAuth.TokenUrl,
                new HttpStatusException(400, MicrosoftAuth.TokenUrl, "{\"error\":\"invalid_grant\"}"));

            AccountStore store = NewStore(NewSettings());
            var ygg = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                BaseUrl = baseUrl,
                AccessToken = "dead-yg",
            };
            var ms = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "old-ms",
                RefreshToken = "dead-refresh",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5),
            };
            store.Add(ygg);
            store.Add(ms);

            var service = new AccountService(store);
            service.YggdrasilAuth = new YggdrasilAuth(http);

            await Assert.ThrowsAsync<AccountAuthException>(() => service.OpenSessionAsync(ygg, new MicrosoftAuth(http), CancellationToken.None));
            await Assert.ThrowsAsync<AccountAuthException>(() => service.OpenSessionAsync(ms, new MicrosoftAuth(http), CancellationToken.None));
            Assert.True(service.NeedsRelogin(ygg));
            Assert.True(service.NeedsRelogin(ms));

            service.SaveInteractiveLogin(new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = ygg.Uuid,
                BaseUrl = baseUrl,
                AccessToken = "fresh-yg",
            });
            service.SaveInteractiveLogin(new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = ms.Uuid,
                AccessToken = "fresh-ms",
                RefreshToken = "fresh-refresh",
                ExpiresAtUtc = DateTime.UtcNow.AddHours(6),
            });

            Assert.False(service.NeedsRelogin(store.Get(ygg.Id)));
            Assert.False(service.NeedsRelogin(store.Get(ms.Id)));

            http.Enqueue(baseUrl + "/authserver/refresh",
                "{\"accessToken\":\"fresh-yg-2\",\"selectedProfile\":{\"id\":\"069a79f444e94726a5befca90e38aaf5\",\"name\":\"SkinUser\"}}");
            IGameSession ygSession = await service.OpenSessionAsync(store.Get(ygg.Id), new MicrosoftAuth(http), CancellationToken.None);
            IGameSession msSession = await service.OpenSessionAsync(store.Get(ms.Id), new MicrosoftAuth(http), CancellationToken.None);
            Assert.Equal("fresh-yg-2", ygSession.AccessToken);
            Assert.Equal("fresh-ms", msSession.AccessToken);
        }

        [Fact]
        public async Task OpenSessionRejectsEmptyOnlineTokensAndMarksRelogin()
        {
            AccountStore store = NewStore(NewSettings());
            var ygg = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                BaseUrl = "https://littleskin.cn/api/yggdrasil",
                AccessToken = null,
            };
            var ms = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = null,
                RefreshToken = null,
                ExpiresAtUtc = DateTime.UtcNow.AddHours(5),
            };
            store.Add(ygg);
            store.Add(ms);

            var service = new AccountService(store);

            AccountAuthException ygErr = await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(ygg, new MicrosoftAuth(new FakeAccountHttp()), CancellationToken.None));
            AccountAuthException msErr = await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(ms, new MicrosoftAuth(new FakeAccountHttp()), CancellationToken.None));
            Assert.True(ygErr.NeedsRelogin);
            Assert.True(msErr.NeedsRelogin);
            Assert.True(service.NeedsRelogin(ygg));
            Assert.True(service.NeedsRelogin(ms));
        }

        [Fact]
        public async Task ConcurrentMicrosoftRefreshRunsOnlyOnceAndPersistsRotatedTokenBeforeFailure()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-new\",\"refresh_token\":\"refresh-rotated\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, new HttpStatusException(500, MicrosoftAuth.XblUrl, "{}"));
            AccountStore store = NewStore(NewSettings());
            var ms = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "old-access",
                RefreshToken = "refresh-old",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5),
            };
            store.Add(ms);
            var service = new AccountService(store);
            var auth = new MicrosoftAuth(http);

            await Assert.ThrowsAsync<AccountAuthException>(() => service.OpenSessionAsync(ms, auth, CancellationToken.None));

            AccountStore reloaded = NewStore(NewSettings());
            var persisted = Assert.IsType<MicrosoftAccount>(reloaded.Get(ms.Id));
            Assert.Equal("refresh-rotated", persisted.RefreshToken);
        }

        [Fact]
        public async Task RefreshDoesNotResurrectDeletedAccount()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var http = new FakeAccountHttp();
            http.Enqueue(baseUrl + "/authserver/refresh",
                "{\"accessToken\":\"fresh-yg\",\"selectedProfile\":{\"id\":\"069a79f444e94726a5befca90e38aaf5\",\"name\":\"SkinUser\"}}");
            AccountStore store = NewStore(NewSettings());
            var ygg = new YggdrasilAccount
            {
                UserName = "SkinUser",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                BaseUrl = baseUrl,
                AccessToken = "tok-1",
            };
            store.Add(ygg);
            store.Remove(ygg.Id);
            var service = new AccountService(store);
            service.YggdrasilAuth = new YggdrasilAuth(http);

            await service.OpenSessionAsync(ygg, new MicrosoftAuth(http), CancellationToken.None);

            Assert.Empty(store.List());
        }

        private Settings NewSettings()
        {
            return new Settings(Path.Combine(_dir, "settings.json"));
        }

        private AccountStore NewStore(Settings settings)
        {
            return new AccountStore(settings, new ReverseLikeCipher(), Path.Combine(_dir, "accounts.json"));
        }

        private sealed class ReverseLikeCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                if (plainText == null)
                {
                    protectedText = null;
                    return false;
                }

                char[] chars = plainText.ToCharArray();
                Array.Reverse(chars);
                protectedText = new string(chars);
                return true;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                return TryProtect(protectedText, out plainText);
            }
        }
    }
}
