using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public sealed class MicrosoftAuthExtraTests
    {
        private const string ProfileId = "069a79f444e94726a5befca90e38aaf5";

        [Fact]
        public async Task CompleteRetriesTransient503WithoutOAuthErrorAndSucceeds()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(503, MicrosoftAuth.TokenUrl, "Service Unavailable"));
            EnqueueLoginChain(http, "ms-refresh");

            var code = new DeviceCode
            {
                Code = "dc-1",
                ClientId = "client-id-1",
                IntervalSeconds = 0,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
            };

            MicrosoftAccount account = await new MicrosoftAuth(http).CompleteAsync(code, null, CancellationToken.None);

            Assert.Equal("Notch", account.UserName);
            Assert.Equal(2, http.RequestedUrls.FindAll(u => u == MicrosoftAuth.TokenUrl).Count);
        }

        [Fact]
        public async Task CompleteRetriesHttp429AndSucceeds()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(429, MicrosoftAuth.TokenUrl, string.Empty));
            EnqueueLoginChain(http, "ms-refresh");

            var code = new DeviceCode
            {
                Code = "dc-1",
                ClientId = "client-id-1",
                IntervalSeconds = 0,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
            };

            MicrosoftAccount account = await new MicrosoftAuth(http).CompleteAsync(code, null, CancellationToken.None);

            Assert.Equal("mc-token", account.AccessToken);
            Assert.Equal(2, http.RequestedUrls.FindAll(u => u == MicrosoftAuth.TokenUrl).Count);
        }

        [Fact]
        public async Task CompleteStopsImmediatelyOnInvalidGrant400()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"invalid_grant\"}"));

            var code = new DeviceCode
            {
                Code = "dc-1",
                ClientId = "client-id-1",
                IntervalSeconds = 0,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
            };

            await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(code, null, CancellationToken.None));

            Assert.Single(http.RequestedUrls.FindAll(u => u == MicrosoftAuth.TokenUrl));
        }

        [Fact]
        public async Task RefreshWithEmptyRotatedRefreshTokenKeepsOldTokenAndSkipsCallback()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Notch\"}");

            var account = new MicrosoftAccount { RefreshToken = "old-refresh" };
            string rotatedCallback = null;

            await new MicrosoftAuth(http).RefreshAsync(account, "client-id-1", CancellationToken.None,
                token => rotatedCallback = token);

            Assert.Equal("old-refresh", account.RefreshToken);
            Assert.Null(rotatedCallback);
        }

        private static void EnqueueLoginChain(FakeAccountHttp http, string refreshToken)
        {
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"" + refreshToken + "\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Notch\"}");
        }
    }
}
