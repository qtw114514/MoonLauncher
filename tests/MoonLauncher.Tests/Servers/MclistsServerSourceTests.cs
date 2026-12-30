using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class MclistsServerSourceTests
    {
        [Fact]
        public void ParseSeedsFiltersOfflineInvalidHostsAndDeduplicates()
        {
            const string json = "{\"data\":[" +
                "{\"name\":\"§aGood§r 服\",\"description\":\"纯净 §7生存\",\"address\":\"mc.example.cn\",\"port\":25565,\"edition\":\"java\",\"status\":\"online\",\"category\":{\"name\":\"生存\"},\"players\":{\"online\":12,\"maximum\":50},\"version\":\"§f1.20\",\"url\":\"https://www.mclists.cn/server/1.html\"}," +
                "{\"name\":\"Dup\",\"address\":\"mc.example.cn\",\"port\":25565,\"status\":\"online\"}," +
                "{\"name\":\"Down\",\"address\":\"down.example.cn\",\"port\":25565,\"status\":\"offline\"}," +
                "{\"name\":\"BadHost\",\"address\":\"点击下载启动器\",\"port\":25565,\"status\":\"online\"}," +
                "{\"name\":\"BadPort\",\"address\":\"port.example.cn\",\"port\":0,\"status\":\"online\"}" +
                "]}";

            List<NetworkServerSeed> seeds = MclistsServerSource.ParseSeeds(JNode.Parse(json));

            NetworkServerSeed seed = Assert.Single(seeds);
            Assert.Equal("Good 服", seed.Name);
            Assert.Equal("纯净 生存", seed.Description);
            Assert.Equal("mc.example.cn", seed.Host);
            Assert.Equal(25565, seed.Port);
            Assert.Equal("生存", seed.Category);
            Assert.Equal("1.20", seed.ListedVersion);
            Assert.Equal(12, seed.SitePlayers);
            Assert.Equal(NetworkServerSource.Mclists, seed.Source);
            Assert.Equal("https://www.mclists.cn/server/1.html", seed.SourceUrl);
        }

        [Fact]
        public void LoadSeedsCachesLiveResultWithinWindow()
        {
            var http = new StubHttp();
            http.Enqueue("{\"data\":[{\"name\":\"A\",\"address\":\"a.example.com\",\"port\":25565,\"status\":\"online\"}]}");
            var source = new MclistsServerSource(http, "http://mclists.test", 1, 300000);

            List<NetworkServerSeed> first = source.LoadSeeds();
            Assert.Equal(ServerLeaderboardOrigin.Live, source.LastOrigin);
            List<NetworkServerSeed> second = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Cached, source.LastOrigin);
            Assert.Single(first);
            Assert.Single(second);
            Assert.Equal(1, http.Calls);
        }

        [Fact]
        public void LoadSeedsFallsBackToEmbeddedWhenFetchFails()
        {
            var http = new StubHttp();
            http.Enqueue(new InvalidOperationException("network down"));
            var source = new MclistsServerSource(http, "http://mclists.test", 1, 300000);

            List<NetworkServerSeed> seeds = source.LoadSeeds();

            Assert.Equal(ServerLeaderboardOrigin.Embedded, source.LastOrigin);
            Assert.True(source.LastSourceUnavailable);
            Assert.NotEmpty(seeds);
        }

        private sealed class StubHttp : IHttpClient
        {
            private readonly Queue<object> _results = new Queue<object>();
            public int Calls { get; private set; }

            public void Enqueue(object result)
            {
                _results.Enqueue(result);
            }

            public Task<JNode> GetJsonAsync(string url)
            {
                Calls++;
                object next = _results.Dequeue();
                Exception error = next as Exception;
                if (error != null)
                {
                    throw error;
                }

                return Task.FromResult(JNode.Parse((string)next));
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return GetJsonAsync(url); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { return GetJsonAsync(url); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { return GetJsonAsync(url); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }
    }
}
