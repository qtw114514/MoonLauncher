using System;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Tests.Accounts;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer
{
    public sealed class XboxLivePresenceRegistrarTests
    {
        private const string Scid = "00112233-4455-6677-8899-aabbccddeeff";

        [Fact]
        public async Task RegisterWritesClientProtocolAndStopDeletesSession()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{}");
            transport.Enqueue(204, string.Empty);
            var registrar = new XboxLivePresenceRegistrar(http, transport, sessionBaseUrl: "http://mpsd.test");
            var account = Account();
            var config = Config();

            await registrar.UpdateAsync(account, config, true, CancellationToken.None);

            Assert.Single(transport.Requests);
            var put = transport.Requests[0];
            Assert.Equal("PUT", put.Method);
            Assert.Contains("/serviceconfigs/" + Scid + "/sessionTemplates/moonlauncher/sessions/ml-1234", put.Url);
            Assert.Equal("MoonLauncher", put.Body["properties"]["custom"]["client"].AsString());
            Assert.Equal(1, put.Body["properties"]["custom"]["protocolVersion"].AsNumber());
            Assert.True(put.Body["properties"]["custom"]["lastSeen"].AsNumber() > 0);

            await registrar.StopAsync(CancellationToken.None);

            Assert.Equal(2, transport.Requests.Count);
            Assert.Equal("DELETE", transport.Requests[1].Method);
            Assert.Contains("/sessions/ml-1234", transport.Requests[1].Url);
            await registrar.StopAsync(CancellationToken.None);
            Assert.Equal(2, transport.Requests.Count);
            registrar.Dispose();
        }

        [Fact]
        public async Task MissingConfigDoesNotRegisterAndStopsExistingSession()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            transport.Enqueue(200, "{}");
            transport.Enqueue(204, string.Empty);
            var registrar = new XboxLivePresenceRegistrar(http, transport, sessionBaseUrl: "http://mpsd.test");
            var account = Account();

            await registrar.UpdateAsync(account, new XboxInviteConfig(), true, CancellationToken.None);
            Assert.Empty(transport.Requests);

            await registrar.UpdateAsync(account, Config(), true, CancellationToken.None);
            Assert.Single(transport.Requests);

            await registrar.UpdateAsync(account, new XboxInviteConfig(), true, CancellationToken.None);
            Assert.Equal(2, transport.Requests.Count);
            Assert.Equal("DELETE", transport.Requests[1].Method);
            registrar.Dispose();
        }

        [Fact]
        public async Task PeriodicRefreshPublishesAgainUntilDisposed()
        {
            var http = new FakeAccountHttp();
            EnqueueTokenChain(http);
            var transport = new FakeMultiplayerHttp();
            for (int i = 0; i < 6; i++)
            {
                transport.Enqueue(200, "{}");
            }

            transport.Enqueue(204, string.Empty);
            var registrar = new XboxLivePresenceRegistrar(http, transport, sessionBaseUrl: "http://mpsd.test", refreshIntervalSeconds: 1);

            await registrar.UpdateAsync(account: Account(), config: Config(), enabled: true, cancellationToken: CancellationToken.None);
            await Task.Delay(1400);
            Assert.True(transport.Requests.Count >= 2);
            registrar.Dispose();

            Assert.Equal("DELETE", transport.Requests[transport.Requests.Count - 1].Method);
        }

        private static void EnqueueTokenChain(FakeAccountHttp http)
        {
            http.Enqueue(MicrosoftAuth.TokenUrl, "{\"access_token\":\"at-1\",\"refresh_token\":\"rt-2\"}");
            http.Enqueue(MicrosoftAuth.XblUrl, "{\"Token\":\"xbl-token\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\"}]}}");
            http.Enqueue(MicrosoftAuth.XstsUrl, "{\"Token\":\"xsts-1\",\"Expiration\":\"2099-01-01T00:00:00Z\",\"DisplayClaims\":{\"xui\":[{\"uhs\":\"uhs-1\",\"xid\":\"1234\"}]}}");
        }

        private static MicrosoftAccount Account()
        {
            return new MicrosoftAccount { Id = "acc-1", Xuid = "1234", RefreshToken = "rt-1" };
        }

        private static XboxInviteConfig Config()
        {
            return new XboxInviteConfig { Scid = Scid, TemplateName = "moonlauncher", TitleId = 123456 };
        }
    }
}
