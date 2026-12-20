using System.Collections.Generic;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class NetworkServerManifestTests
    {
        [Fact]
        public void EmbeddedManifestParses()
        {
            List<NetworkServerSeed> seeds;
            Assert.True(NetworkServerManifest.TryParse(NetworkServerManifest.EmbeddedManifestJson, out seeds));
            Assert.True(seeds.Count >= 4);
            foreach (NetworkServerSeed seed in seeds)
            {
                Assert.Equal(NetworkServerSource.Network, seed.Source);
                Assert.True(seed.VerifiedOnlineMode.HasValue);
                Assert.True(seed.VerifiedOnlineMode.Value);
                Assert.False(string.IsNullOrWhiteSpace(seed.Name));
                Assert.False(string.IsNullOrWhiteSpace(seed.Host));
            }
        }

        [Fact]
        public void ParseSplitsAddressWithPort()
        {
            const string json = "{\"servers\":[{\"name\":\"A\",\"address\":\"mc.example.com:25599\"}]}";
            List<NetworkServerSeed> seeds;
            Assert.True(NetworkServerManifest.TryParse(json, out seeds));
            Assert.Single(seeds);
            Assert.Equal("mc.example.com", seeds[0].Host);
            Assert.Equal(25599, seeds[0].Port);
        }

        [Fact]
        public void ParseDefaultsPortAndKeepsUnknownFlag()
        {
            const string json = "{\"servers\":[{\"host\":\"mc.example.com\"}]}";
            List<NetworkServerSeed> seeds;
            Assert.True(NetworkServerManifest.TryParse(json, out seeds));
            Assert.Single(seeds);
            Assert.Equal(25565, seeds[0].Port);
            Assert.False(seeds[0].VerifiedOnlineMode.HasValue);
            Assert.Equal("mc.example.com", seeds[0].Name);
        }

        [Fact]
        public void ParseSkipsInvalidEntries()
        {
            const string json = "{\"servers\":[{\"name\":\"bad host\",\"host\":\"not a host\"},{\"name\":\"ok\",\"host\":\"ok.example.com\"}]}";
            List<NetworkServerSeed> seeds;
            Assert.True(NetworkServerManifest.TryParse(json, out seeds));
            Assert.Single(seeds);
            Assert.Equal("ok", seeds[0].Name);
        }

        [Fact]
        public void ParseRejectsGarbage()
        {
            List<NetworkServerSeed> seeds;
            Assert.False(NetworkServerManifest.TryParse(null, out seeds));
            Assert.False(NetworkServerManifest.TryParse("not json", out seeds));
            Assert.False(NetworkServerManifest.TryParse("{\"servers\":\"nope\"}", out seeds));
            Assert.False(NetworkServerManifest.TryParse("[1,2,3]", out seeds));
        }

        [Fact]
        public void AddressDisplayOmitsDefaultPort()
        {
            List<NetworkServerSeed> seeds;
            NetworkServerManifest.TryParse(NetworkServerManifest.EmbeddedManifestJson, out seeds);
            foreach (NetworkServerSeed seed in seeds)
            {
                Assert.Equal(seed.Host, seed.AddressDisplay);
            }
        }
    }
}
