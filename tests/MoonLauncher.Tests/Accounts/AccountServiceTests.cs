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

            // 刷新结果已写回存储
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

            // 已标记的账户不再发请求，直接要求重新登录
            AccountAuthException again = await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(account, new MicrosoftAuth(http), CancellationToken.None));
            Assert.True(again.NeedsRelogin);
            Assert.Single(http.RequestedUrls);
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
