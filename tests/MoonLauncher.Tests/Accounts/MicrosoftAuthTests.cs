using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class MicrosoftAuthTests
    {
        private const string ProfileId = "069a79f444e94726a5befca90e38aaf5";

        private static FakeAccountHttp HttpWithChain()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, "{\"device_code\":\"dc-1\",\"user_code\":\"ABCD-EFGH\","
                + "\"verification_uri\":\"https://www.microsoft.com/link\",\"message\":\"go\","
                + "\"interval\":0,\"expires_in\":900}");
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_pending\"}"));
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_pending\"}"));
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"ms-refresh\","
                + "\"token_type\":\"Bearer\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\","
                + "\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token\","
                + "\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\",\"xid\":\"253327479\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Notch\"}");
            return http;
        }

        [Fact]
        public async Task FullDeviceCodeFlowBuildsAccount()
        {
            var http = HttpWithChain();
            var auth = new MicrosoftAuth(http);

            DeviceCode code = await auth.BeginAsync("client-id-1", CancellationToken.None);

            Assert.Equal("ABCD-EFGH", code.UserCode);
            Assert.Equal("https://www.microsoft.com/link", code.VerificationUri);
            Assert.Equal("client-id-1", code.ClientId);

            MicrosoftAccount account = await auth.CompleteAsync(code, null, CancellationToken.None);

            Assert.Equal("Notch", account.UserName);
            Assert.Equal("mc-token", account.AccessToken);
            Assert.Equal("ms-refresh", account.RefreshToken);
            Assert.Equal("xsts-token", account.XstsToken);
            Assert.Equal("uhs-1", account.XstsUhs);
            Assert.Equal("253327479", account.Xuid);
            Assert.True(account.ExpiresAtUtc > DateTime.UtcNow.AddHours(20));

            IGameSession session = account.ToSession();
            Assert.Equal("Notch", session.PlayerName);
            Assert.Equal("msa", session.UserType);
            Assert.Equal("069a79f4-44e9-4726-a5be-fca90e38aaf5", session.Uuid);
            Assert.Equal("mc-token", session.AccessToken);
            Assert.Equal("253327479", session.Xuid);
        }

        [Fact]
        public async Task SlowDownExtendsPollingInterval()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"slow_down\"}"));
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"ms-refresh\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Alex\"}");

            var code = new DeviceCode
            {
                Code = "dc-1",
                ClientId = "client-id-1",
                IntervalSeconds = 0,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
            };

            MicrosoftAccount account = await new MicrosoftAuth(http).CompleteAsync(code, null, CancellationToken.None);

            Assert.Equal("Alex", account.UserName);
        }

        [Fact]
        public async Task DeclinedStopsPolling()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"authorization_declined\"}"));

            var code = NewCode();
            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(code, null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.Declined, ex.Message);
            Assert.False(ex.NeedsRelogin);
            Assert.Single(http.RequestedUrls.FindAll(u => u == MicrosoftAuth.TokenUrl));
        }

        [Fact]
        public async Task ExpiredTokenStopsPolling()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"expired_token\"}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.Expired, ex.Message);
        }

        [Fact]
        public async Task DeviceCodeDeadlineStopsBeforeAnyPoll()
        {
            var http = new FakeAccountHttp();
            DeviceCode code = NewCode();
            code.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(code, null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.Expired, ex.Message);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task XstsErrorWithoutXboxProfileMapsMessage()
        {
            var http = HttpThroughXbl();
            http.Enqueue(MicrosoftAuth.XstsUrl, new HttpStatusException(401, MicrosoftAuth.XstsUrl, "{\"XErr\":2148916233}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.NoXboxProfile, ex.Message);
        }

        [Fact]
        public async Task XstsErrorRegionUnavailableMapsMessage()
        {
            var http = HttpThroughXbl();
            http.Enqueue(MicrosoftAuth.XstsUrl, new HttpStatusException(401, MicrosoftAuth.XstsUrl, "{\"XErr\":2148916235}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.RegionUnavailable, ex.Message);
        }

        [Theory]
        [InlineData(2148916236)]
        [InlineData(2148916237)]
        public async Task XstsErrorAdultVerificationMapsMessage(long code)
        {
            var http = HttpThroughXbl();
            http.Enqueue(MicrosoftAuth.XstsUrl, new HttpStatusException(401, MicrosoftAuth.XstsUrl, "{\"XErr\":" + code + "}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.AdultVerification, ex.Message);
        }

        [Fact]
        public async Task XstsErrorChildAccountMapsMessage()
        {
            var http = HttpThroughXbl();
            http.Enqueue(MicrosoftAuth.XstsUrl, new HttpStatusException(401, MicrosoftAuth.XstsUrl, "{\"XErr\":2148916238}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.ChildAccount, ex.Message);
        }

        [Fact]
        public async Task ProfileHttp404MapsToNotOwnedWhileServerErrorMapsToRequestFailed()
        {
            var http404 = HttpThroughXsts();
            http404.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http404.Enqueue(MicrosoftAuth.ProfileUrl, new HttpStatusException(404, MicrosoftAuth.ProfileUrl, "{}"));
            AccountAuthException notOwned = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http404).CompleteAsync(NewCode(), null, CancellationToken.None));
            Assert.Equal(L.Accounts.Microsoft.NotOwned, notOwned.Message);

            var http401 = HttpThroughXsts();
            http401.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http401.Enqueue(MicrosoftAuth.ProfileUrl, new HttpStatusException(401, MicrosoftAuth.ProfileUrl, "{}"));
            AccountAuthException relogin = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http401).CompleteAsync(NewCode(), null, CancellationToken.None));
            Assert.True(relogin.NeedsRelogin);
            Assert.Equal(L.Accounts.Microsoft.Relogin, relogin.Message);

            var http500 = HttpThroughXsts();
            http500.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http500.Enqueue(MicrosoftAuth.ProfileUrl, new HttpStatusException(500, MicrosoftAuth.ProfileUrl, "{}"));
            AccountAuthException serviceError = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http500).CompleteAsync(NewCode(), null, CancellationToken.None));
            Assert.False(serviceError.NeedsRelogin);
            Assert.NotEqual(L.Accounts.Microsoft.NotOwned, serviceError.Message);
            Assert.Contains("500", serviceError.Message);
        }

        [Fact]
        public async Task UnknownXstsErrorMentionsCode()
        {
            var http = HttpThroughXbl();
            http.Enqueue(MicrosoftAuth.XstsUrl, new HttpStatusException(401, MicrosoftAuth.XstsUrl, "{\"XErr\":2148916227}"));

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(string.Format(L.Accounts.Microsoft.XstsRejected, "XErr 2148916227"), ex.Message);
        }

        [Fact]
        public async Task EmptyEntitlementsMeansNotOwned()
        {
            var http = HttpThroughXsts();
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[]}");

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.NotOwned, ex.Message);
        }

        [Fact]
        public async Task RefreshFailureWithInvalidGrantNeedsRelogin()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, new HttpStatusException(400, MicrosoftAuth.TokenUrl,
                "{\"error\":\"invalid_grant\"}"));

            var account = new MicrosoftAccount { RefreshToken = "old-refresh" };
            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).RefreshAsync(account, "client-id-1", CancellationToken.None));

            Assert.True(ex.NeedsRelogin);
            Assert.Equal(L.Accounts.Microsoft.Relogin, ex.Message);
        }

        [Fact]
        public async Task CancellationDuringPostXblExchangeAbortsLogin()
        {
            var http = HttpThroughXbl();
            using (var cts = new CancellationTokenSource())
            {
                http.OnRequest = url =>
                {
                    if (url == MicrosoftAuth.XblUrl)
                    {
                        cts.Cancel();
                    }
                };

                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, cts.Token));
                Assert.DoesNotContain(MicrosoftAuth.XstsUrl, http.RequestedUrls);
            }
        }

        [Fact]
        public async Task CancellationDuringDeviceCodeFormAbortsBegin()
        {
            var http = HttpWithChain();
            using (var cts = new CancellationTokenSource())
            {
                http.OnRequest = url =>
                {
                    if (url == MicrosoftAuth.DeviceCodeUrl)
                    {
                        cts.Cancel();
                    }
                };

                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => new MicrosoftAuth(http).BeginAsync("client-id-1", cts.Token));
            }
        }

        [Fact]
        public async Task CancellationDuringTokenFormAbortsPolling()
        {
            var http = HttpWithChain();
            using (var cts = new CancellationTokenSource())
            {
                http.OnRequest = url =>
                {
                    if (url == MicrosoftAuth.TokenUrl)
                    {
                        cts.Cancel();
                    }
                };

                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => new MicrosoftAuth(http).CompleteAsync(NewCode(), null, cts.Token));
                Assert.DoesNotContain(MicrosoftAuth.XblUrl, http.RequestedUrls);
            }
        }

        [Fact]
        public async Task CancellationDuringTokenFormAbortsRefresh()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"ms-refresh\"}");
            using (var cts = new CancellationTokenSource())
            {
                http.OnRequest = url => cts.Cancel();

                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => new MicrosoftAuth(http).RefreshAsync(
                        new MicrosoftAccount { RefreshToken = "old-refresh" }, "client-id-1", cts.Token));
                Assert.DoesNotContain(MicrosoftAuth.XblUrl, http.RequestedUrls);
            }
        }

        [Fact]
        public async Task RefreshWithoutRefreshTokenNeedsRelogin()
        {
            var http = new FakeAccountHttp();

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).RefreshAsync(new MicrosoftAccount(), "client-id-1", CancellationToken.None));

            Assert.True(ex.NeedsRelogin);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task RefreshRewritesTokensOnlyAfterWholeChainSucceeds()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access-2\",\"refresh_token\":\"ms-refresh-2\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-9\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, new HttpStatusException(401, MicrosoftAuth.XstsUrl, "{\"XErr\":2148916233}"));

            var account = new MicrosoftAccount
            {
                UserName = "Notch",
                Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                AccessToken = "mc-token-1",
                RefreshToken = "ms-refresh-1",
                XstsToken = "xsts-1",
                XstsUhs = "uhs-1",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(1),
            };

            await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).RefreshAsync(account, "client-id-1", CancellationToken.None));

            // 整条链失败，旧令牌原样保留
            Assert.Equal("mc-token-1", account.AccessToken);
            Assert.Equal("ms-refresh-1", account.RefreshToken);
            Assert.Equal("xsts-1", account.XstsToken);
            Assert.Equal("uhs-1", account.XstsUhs);
        }

        [Fact]
        public async Task RefreshSuccessUpdatesAccount()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access-2\",\"refresh_token\":\"ms-refresh-2\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-2\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token-2\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-2\",\"xid\":\"42\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token-2\",\"expires_in\":86400}");
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Alex\"}");

            var account = new MicrosoftAccount
            {
                Id = "keep-this-id",
                RefreshToken = "ms-refresh-1",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(1),
            };

            await new MicrosoftAuth(http).RefreshAsync(account, "client-id-1", CancellationToken.None);

            Assert.Equal("keep-this-id", account.Id);
            Assert.Equal("Alex", account.UserName);
            Assert.Equal("mc-token-2", account.AccessToken);
            Assert.Equal("ms-refresh-2", account.RefreshToken);
            Assert.Equal("xsts-token-2", account.XstsToken);
            Assert.Equal("uhs-2", account.XstsUhs);
            Assert.Equal("42", account.Xuid);
            Assert.True(account.ExpiresAtUtc > DateTime.UtcNow.AddHours(20));
        }

        [Fact]
        public async Task BeginWithoutClientIdShowsGuidanceAndSkipsNetwork()
        {
            var http = new FakeAccountHttp();

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).BeginAsync("   ", CancellationToken.None));

            Assert.Equal(L.Accounts.Microsoft.ClientIdMissing, ex.Message);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public void UsesCurrentMinecraftXboxLoginEndpoint()
        {
            Assert.Equal("https://api.minecraftservices.com/authentication/login_with_xbox", MicrosoftAuth.McLoginUrl);
        }

        [Fact]
        public async Task BeginRetriesTransientSslErrorAndSucceeds()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, new System.Net.Http.HttpRequestException(
                "The SSL connection could not be established, see inner exception."));
            http.Enqueue(MicrosoftAuth.DeviceCodeUrl, "{\"device_code\":\"dc-1\",\"user_code\":\"ABCD-EFGH\","
                + "\"verification_uri\":\"https://www.microsoft.com/link\",\"interval\":0,\"expires_in\":900}");

            DeviceCode code = await new MicrosoftAuth(http).BeginAsync("client-id-1", CancellationToken.None);

            Assert.Equal("ABCD-EFGH", code.UserCode);
            Assert.Equal(2, http.RequestedUrls.Count);
        }

        [Fact]
        public async Task PersistentSslCertificateErrorReturnsReadableCause()
        {
            var http = new FakeAccountHttp();
            for (int i = 0; i < 3; i++)
            {
                http.Enqueue(MicrosoftAuth.DeviceCodeUrl, new System.Net.Http.HttpRequestException(
                    "The SSL connection could not be established, see inner exception.",
                    new System.Security.Authentication.AuthenticationException("The remote certificate is invalid")));
            }

            AccountAuthException ex = await Assert.ThrowsAsync<AccountAuthException>(
                () => new MicrosoftAuth(http).BeginAsync("client-id-1", CancellationToken.None));

            Assert.Contains(L.Accounts.Microsoft.SslCertificateError, ex.Message);
            Assert.DoesNotContain("see inner exception", ex.Message);
            Assert.Equal(3, http.RequestedUrls.Count);
        }

        [Fact]
        public async Task CompleteContinuesPollingAfterTransientNetworkError()
        {
            var http = HttpThroughXsts();
            http.Enqueue(MicrosoftAuth.EntitlementsUrl, "{\"items\":[{}]}");
            http.Enqueue(MicrosoftAuth.ProfileUrl, "{\"id\":\"" + ProfileId + "\",\"name\":\"Notch\"}");
            http.Enqueue(MicrosoftAuth.TokenUrl, new System.Net.Http.HttpRequestException("TLS handshake reset"));
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"ms-refresh\"}");
            var auth = new MicrosoftAuth(http);

            MicrosoftAccount account = await auth.CompleteAsync(NewCode(), null, CancellationToken.None);

            Assert.Equal("Notch", account.UserName);
        }

        private static DeviceCode NewCode()
        {
            return new DeviceCode
            {
                Code = "dc-1",
                ClientId = "client-id-1",
                IntervalSeconds = 0,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
            };
        }

        // 编排到 XBL 之前的公共前缀：token 成功 + XBL 成功
        private static FakeAccountHttp HttpThroughXbl()
        {
            var http = new FakeAccountHttp();
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"ms-access\",\"refresh_token\":\"ms-refresh\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            return http;
        }

        private static FakeAccountHttp HttpThroughXsts()
        {
            FakeAccountHttp http = HttpThroughXbl();
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.McLoginUrl, "{\"access_token\":\"mc-token\",\"expires_in\":86400}");
            return http;
        }
    }
}
