using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    [Collection("MirrorHealth")]
    public class VersionListTests
    {
        public VersionListTests()
        {
            MirrorRules.ResetFailureCounts();
        }

        private const string BmclManifest = "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json";
        private const string OfficialManifest = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

        private const string ManifestJson = "{"
            + "\"versions\":["
            + "{\"id\":\"1.20.1\",\"type\":\"release\",\"url\":\"https://piston-meta.mojang.com/v1/packages/a/1.20.1.json\",\"sha1\":\"aaa\",\"releaseTime\":\"2023-06-12T17:00:00+00:00\"},"
            + "{\"id\":\"24w01a\",\"type\":\"snapshot\",\"url\":\"https://piston-meta.mojang.com/v1/packages/b/24w01a.json\",\"releaseTime\":\"2024-01-03T00:00:00+00:00\"}"
            + "]}";

        [Fact]
        public async Task ParsesEntriesFromManifest()
        {
            var http = new FakeHttpClient();
            http.Texts[BmclManifest] = ManifestJson;
            var list = new VersionList(http, null, null);

            var entries = await list.FetchAsync(CancellationToken.None);

            Assert.Equal(2, entries.Count);
            Assert.Equal("1.20.1", entries[0].Id);
            Assert.Equal("release", entries[0].Type);
            Assert.Equal("aaa", entries[0].Sha1);
            Assert.Equal(2023, entries[0].ReleaseTime.Year);
            Assert.Equal("snapshot", entries[1].Type);
            Assert.Equal(DateTime.MinValue, new VersionEntry().ReleaseTime);
        }

        [Fact]
        public async Task DegradesToNextMirrorWhenFirstFails()
        {
            var http = new FakeHttpClient();
            http.Texts[OfficialManifest] = ManifestJson;
            var list = new VersionList(http, null, null);

            var entries = await list.FetchAsync(CancellationToken.None);

            Assert.Equal(2, entries.Count);
            Assert.Equal(BmclManifest, http.RequestedUrls[0]);
            Assert.Contains(OfficialManifest, http.RequestedUrls);
        }

        [Fact]
        public async Task RacingPathUsesDownloaderStreams()
        {
            var http = new FakeHttpClient();
            var blobs = new System.Collections.Generic.Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                [OfficialManifest] = System.Text.Encoding.UTF8.GetBytes(ManifestJson),
            };
            var downloader = new RacingDownloader((url, ct) =>
                Task.FromResult<Stream>(new MemoryStream(blobs[url])));
            var list = new VersionList(http, null, downloader);

            var entries = await list.FetchAsync(CancellationToken.None);

            Assert.Equal(2, entries.Count);
            Assert.Equal("1.20.1", entries[0].Id);
        }

        [Fact]
        public async Task RacingFailureFallsBackToSequentialHttp()
        {
            var http = new FakeHttpClient();
            http.Texts[OfficialManifest] = ManifestJson;
            var downloader = new RacingDownloader((url, ct) =>
                Task.FromException<Stream>(new IOException("racer down")));
            var list = new VersionList(http, null, downloader);

            var entries = await list.FetchAsync(CancellationToken.None);

            Assert.Equal(2, entries.Count);
            Assert.Contains(OfficialManifest, http.RequestedUrls);
        }

        [Fact]
        public async Task InvalidManifestThrows()
        {
            var http = new FakeHttpClient();
            http.Texts[BmclManifest] = "{\"latest\":{}}";
            var list = new VersionList(http, null, null);

            await Assert.ThrowsAsync<FormatException>(() => list.FetchAsync(CancellationToken.None));
        }

        [Fact]
        public async Task AllSourcesDownThrowsLocalizedError()
        {
            var http = new FakeHttpClient();
            var list = new VersionList(http, null, null);

            var error = await Assert.ThrowsAsync<IOException>(() => list.FetchAsync(CancellationToken.None));
            Assert.Equal(MoonLauncher.Core.Localization.L.Http.AllSourcesFailed, error.Message);
        }

        [Fact]
        public void FindByIdMatchesExactly()
        {
            VersionEntry hit = VersionList.FindById(
                new System.Collections.Generic.List<VersionEntry>
                {
                    new VersionEntry { Id = "1.20.1" },
                    new VersionEntry { Id = "1.20.10" },
                },
                "1.20.1");

            Assert.NotNull(hit);
            Assert.Equal("1.20.1", hit.Id);
            Assert.Null(VersionList.FindById(null, "1.20.1"));
        }

        [Fact]
        public async Task FreshDiskCacheSkipsNetworkUnlessForceRefreshed()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vlist-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string cachePath = Path.Combine(dir, "manifest.json");
                var http = new FakeHttpClient();
                http.Texts[BmclManifest] = ManifestJson;
                var list = new VersionList(http, null, null, cachePath);

                var first = await list.FetchAsync(false, CancellationToken.None);
                Assert.Equal(2, first.Count);
                Assert.Single(http.RequestedUrls);

                var cached = await list.FetchAsync(false, CancellationToken.None);
                Assert.Equal(2, cached.Count);
                Assert.Single(http.RequestedUrls);

                var refreshed = await list.FetchAsync(true, CancellationToken.None);
                Assert.Equal(2, refreshed.Count);
                Assert.Equal(2, http.RequestedUrls.Count);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public async Task NetworkFailureFallsBackToStaleDiskCache()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vlist-stale-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string cachePath = Path.Combine(dir, "manifest.json");
                File.WriteAllText(cachePath, ManifestJson);
                File.SetLastWriteTimeUtc(cachePath, DateTime.UtcNow.AddHours(-2));

                var http = new FakeHttpClient();
                var list = new VersionList(http, null, null, cachePath);

                var entries = await list.FetchAsync(false, CancellationToken.None);
                Assert.Equal(2, entries.Count);
                Assert.Equal("1.20.1", entries[0].Id);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public async Task MalformedManifestFallsBackToStaleDiskCacheWithoutOverwritingIt()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-vlist-bad-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string cachePath = Path.Combine(dir, "manifest.json");
                File.WriteAllText(cachePath, ManifestJson);
                File.SetLastWriteTimeUtc(cachePath, DateTime.UtcNow.AddHours(-2));

                var http = new FakeHttpClient();
                http.Texts[BmclManifest] = "{\"versions\":[]}";
                http.Texts[OfficialManifest] = "{\"versions\":[]}";
                var list = new VersionList(http, null, null, cachePath);

                var entries = await list.FetchAsync(false, CancellationToken.None);
                Assert.Equal(2, entries.Count);
                Assert.Equal(ManifestJson, File.ReadAllText(cachePath));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
