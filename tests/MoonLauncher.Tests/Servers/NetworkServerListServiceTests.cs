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
        private readonly FakeManifestProvider _provider = new FakeManifestProvider();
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
            _provider.Seeds = new List<NetworkServerSeed>
            {
                Seed("small.example.com", 50),
                Seed("big.example.com", 200),
                Seed("mid.example.com", 150),
            };
            _pinger.Results["small.example.com:25565"] = Online(50);
            _pinger.Results["big.example.com:25565"] = Online(200);
            _pinger.Results["mid.example.com:25565"] = Online(150);
            var service = CreateService();

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.False(result.UsedFallbackManifest);
            Assert.Equal(2, result.Items.Count);
            Assert.Equal("big.example.com", result.Items[0].Seed.Host);
            Assert.Equal(200, result.Items[0].Status.OnlinePlayers);
            Assert.Equal("mid.example.com", result.Items[1].Seed.Host);
        }

        [Fact]
        public async Task RefreshKeepsOfflineCustomServersAndReportsFallback()
        {
            _provider.Succeeds = false;
            _provider.Seeds = new List<NetworkServerSeed>();
            var store = new CustomServerStore(_storePath);
            store.Add("Mine", "mine.example.com:25570");
            var service = CreateService(store);

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.True(result.UsedFallbackManifest);
            Assert.Single(result.Items);
            Assert.Equal(NetworkServerSource.Custom, result.Items[0].Seed.Source);
            Assert.False(result.Items[0].Status.IsOnline);
            Assert.Equal("Mine", result.Items[0].Seed.Name);
            Assert.Equal("mine.example.com:25570", result.Items[0].Seed.AddressDisplay);
        }

        [Fact]
        public async Task RefreshDeduplicatesCustomEntryAgainstManifest()
        {
            _provider.Seeds = new List<NetworkServerSeed> { Seed("dup.example.com", 300) };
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
            _provider.Seeds = new List<NetworkServerSeed> { Seed("down.example.com", 500) };
            var service = CreateService();

            NetworkServerListRefreshResult result = await service.RefreshAsync(CancellationToken.None);

            Assert.Empty(result.Items);
        }

        private NetworkServerListService CreateService()
        {
            return CreateService(new CustomServerStore(_storePath));
        }

        private NetworkServerListService CreateService(CustomServerStore store)
        {
            return new NetworkServerListService(_provider, store, _pinger);
        }

        private static NetworkServerSeed Seed(string host, int players)
        {
            return new NetworkServerSeed
            {
                Name = host,
                Host = host,
                Port = 25565,
                Description = string.Empty,
                VerifiedOnlineMode = true,
                Source = NetworkServerSource.Network,
            };
        }

        private static ServerPingResult Online(int players)
        {
            return ServerPingResult.Online("motd", "1.20.4", 765, players, players + 100, 10);
        }

        private sealed class FakeManifestProvider : INetworkServerManifestProvider
        {
            public bool Succeeds { get; set; } = true;

            public List<NetworkServerSeed> Seeds { get; set; } = new List<NetworkServerSeed>();

            public bool LastFetchSucceeded { get; private set; }

            public List<NetworkServerSeed> LoadSeeds()
            {
                LastFetchSucceeded = Succeeds;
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
    }
}
