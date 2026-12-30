using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class NetworkServerListServiceTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-netservers-" + Guid.NewGuid().ToString("N"));
        private readonly string _storePath;
        private readonly FakeLeaderboardSource _source = new FakeLeaderboardSource();
        private readonly FakePinger _pinger = new FakePinger();

        public NetworkServerListServiceTests()
        {
            _dir = Path.GetFullPath(_dir);
            Directory.CreateDirectory(_dir);
            _storePath = Path.Combine(_dir, "custom.json");
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public async Task RefreshFiltersNetworkServersBelowThresholdAndSorts()
        {
            _source.Seeds = new List<NetworkServerSeed>
            {
                Seed("small.example.com"),
                Seed("big.example.com"),
                Seed("mid.example.com"),
            };
            _pinger.Results["small.example.com:25565"] = Online(50);
            _pinger.Results["big.example.com:25565"] = Online(200);
            _pinger.Results["mid.example.com:25565"] = Online(150);
            var service = CreateService();

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.Equal(ServerLeaderboardOrigin.Live, result.Origin);
            Assert.False(result.SourceUnavailable);
            Assert.Equal(2, result.Items.Count);
            Assert.Equal("big.example.com", result.Items[0].Seed.Host);
            Assert.Equal(200, result.Items[0].Status.OnlinePlayers);
            Assert.Equal("mid.example.com", result.Items[1].Seed.Host);
        }

        [Fact]
        public async Task RefreshKeepsSmallOnlineMclistsServersAndDropsOffline()
        {
            var small = Seed("smallmc.example.cn");
            small.Source = NetworkServerSource.Mclists;
            var down = Seed("downmc.example.cn");
            down.Source = NetworkServerSource.Mclists;
            _source.Seeds = new List<NetworkServerSeed> { small, down };
            _pinger.Results["smallmc.example.cn:25565"] = Online(3);
            var service = CreateService();

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            NetworkServerListItem item = Assert.Single(result.Items);
            Assert.Equal("smallmc.example.cn", item.Seed.Host);
            Assert.Equal(3, item.Status.OnlinePlayers);
        }

        [Fact]
        public async Task RefreshKeepsOfflineCustomServersAndReportsUnavailableSource()
        {
            _source.Origin = ServerLeaderboardOrigin.Embedded;
            _source.Unavailable = true;
            _source.Seeds = new List<NetworkServerSeed>();
            var store = new CustomServerStore(_storePath);
            store.Add("Mine", "mine.example.com:25570");
            var service = CreateService(store);

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.Equal(ServerLeaderboardOrigin.Embedded, result.Origin);
            Assert.True(result.SourceUnavailable);
            Assert.Single(result.Items);
            Assert.Equal(NetworkServerSource.Custom, result.Items[0].Seed.Source);
            Assert.False(result.Items[0].Status.IsOnline);
            Assert.Equal("Mine", result.Items[0].Seed.Name);
            Assert.Equal("mine.example.com:25570", result.Items[0].Seed.AddressDisplay);
        }

        [Fact]
        public async Task RefreshDeduplicatesCustomEntryAgainstLeaderboard()
        {
            _source.Seeds = new List<NetworkServerSeed> { Seed("dup.example.com") };
            _pinger.Results["dup.example.com:25565"] = Online(300);
            var store = new CustomServerStore(_storePath);
            store.Add("Dup Custom", "dup.example.com");
            var service = CreateService(store);

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.Single(result.Items);
            Assert.Equal(NetworkServerSource.Custom, result.Items[0].Seed.Source);
            Assert.Equal("Dup Custom", result.Items[0].Seed.Name);
        }

        [Fact]
        public async Task RefreshDropsOfflineNetworkServers()
        {
            _source.Seeds = new List<NetworkServerSeed> { Seed("down.example.com") };
            var service = CreateService();

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.Empty(result.Items);
        }

        [Fact]
        public async Task RefreshPassesCancellationTokenThroughToPinger()
        {
            _source.Seeds = new List<NetworkServerSeed> { Seed("tok.example.com") };
            var pinger = new RecordingPinger();
            var service = new NetworkServerListService(_source, new CustomServerStore(_storePath), pinger);

            using (var cts = new CancellationTokenSource())
            {
                await service.RefreshAsync(cts.Token);
                Assert.Equal(cts.Token, pinger.LastToken);
            }
        }

        [Fact]
        public async Task RefreshPropagatesExternalCancellation()
        {
            _source.Seeds = new List<NetworkServerSeed> { Seed("hang.example.com") };
            var service = new NetworkServerListService(
                _source, new CustomServerStore(_storePath), new HangingPinger());

            using (var cts = new CancellationTokenSource())
            {
                Task<NetworkServerListRefreshResult> refresh = service.RefreshAsync(cts.Token);
                cts.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
            }
        }

        private NetworkServerListService CreateService()
        {
            return CreateService(new CustomServerStore(_storePath));
        }

        private NetworkServerListService CreateService(CustomServerStore store)
        {
            return new NetworkServerListService(_source, store, _pinger);
        }

        private static NetworkServerSeed Seed(string host)
        {
            return new NetworkServerSeed
            {
                Name = host,
                Host = host,
                Port = 25565,
                Description = string.Empty,
                VerifiedOnlineMode = null,
                Source = NetworkServerSource.Network,
            };
        }

        private static ServerPingResult Online(int players)
        {
            return ServerPingResult.Online("motd", "1.20.4", 765, players, players + 100, 10);
        }

        private sealed class FakeLeaderboardSource : IServerLeaderboardSource
        {
            public ServerLeaderboardOrigin Origin { get; set; } = ServerLeaderboardOrigin.Live;

            public bool Unavailable { get; set; }

            public List<NetworkServerSeed> Seeds { get; set; } = new List<NetworkServerSeed>();

            public ServerLeaderboardOrigin LastOrigin
            {
                get { return Origin; }
            }

            public bool LastSourceUnavailable
            {
                get { return Unavailable; }
            }

            public List<NetworkServerSeed> LoadSeeds()
            {
                return Seeds;
            }
        }

        private sealed class FakePinger : IMinecraftServerPinger
        {
            public Dictionary<string, ServerPingResult> Results { get; } = new Dictionary<string, ServerPingResult>(StringComparer.OrdinalIgnoreCase);

            public Task<ServerPingResult> QueryAsync(string host, int port, CancellationToken cancellationToken)
            {
                ServerPingResult result;
                if (Results.TryGetValue(host + ":" + port, out result))
                {
                    return Task.FromResult(result);
                }

                return Task.FromResult(ServerPingResult.Offline());
            }
        }

        private sealed class RecordingPinger : IMinecraftServerPinger
        {
            public CancellationToken LastToken { get; private set; }

            public Task<ServerPingResult> QueryAsync(string host, int port, CancellationToken cancellationToken)
            {
                LastToken = cancellationToken;
                return Task.FromResult(ServerPingResult.Offline());
            }
        }

        private sealed class HangingPinger : IMinecraftServerPinger
        {
            public async Task<ServerPingResult> QueryAsync(string host, int port, CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                return ServerPingResult.Offline();
            }
        }
    }
}
