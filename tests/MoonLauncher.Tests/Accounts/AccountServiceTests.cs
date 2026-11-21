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
            settings.Set(AccountService.MicrosoftClientIdKey, " client-id-1 ");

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

            var service = new AccountService(store, settings);
            Assert.Equal("client-id-1", service.MicrosoftClientId);

            IGameSession session = await service.OpenSessionAsync(
                account, new MicrosoftAuth(http), CancellationToken.None);

            Assert.Equal("Alex", session.PlayerName);
            Assert.Equal("mc-token-2", session.AccessToken);

            // 刷新结果已写回存储
            var reloaded = Assert.IsType<MicrosoftAccount>(NewStore(NewSettings()).Get(account.Id));
            Assert.Equal("ms-refresh-2", reloaded.RefreshToken);
        }

        [Fact]
        public async Task OpenSessionWithoutClientIdShowsGuidance()
        {
            var http = new FakeAccountHttp();
            Settings settings = NewSettings();
            AccountStore store = NewStore(settings);
            var account = new MicrosoftAccount
            {
                RefreshToken = "ms-refresh-1",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(1),
            };
            store.Add(account);

            var service = new AccountService(store, settings);

            await Assert.ThrowsAsync<AccountAuthException>(
                () => service.OpenSessionAsync(account, new MicrosoftAuth(http), CancellationToken.None));
            Assert.Empty(http.RequestedUrls);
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

            var service = new AccountService(store, settings);
            IGameSession session = await service.OpenSessionAsync(
                account, new MicrosoftAuth(http), CancellationToken.None);

            Assert.Equal("mc-token-fresh", session.AccessToken);
            Assert.Empty(http.RequestedUrls);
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
