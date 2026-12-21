using System;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class UpdateSecurityTests : IDisposable
    {
        private static readonly UpdateIdentity Identity = new UpdateIdentity("windows", "x64", "wpf");
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-update-sec-" + Guid.NewGuid().ToString("N"));

        public UpdateSecurityTests()
        {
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
        public async Task VerifiedCheckPersistsHighWaterImmediatelyAndAllowsSameRevisionRecheck()
        {
            string path = Path.Combine(_dir, "revisions.json");
            var http = new UpdateHttp();
            http.Texts["https://feed.example"] = UpdateTestData.Envelope(UpdateTestData.Feed("1.5.0", revision: 10));

            var store = new UpdateRevisionStore(path);
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), store);
            await checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0");
            Assert.Equal(10L, new UpdateRevisionStore(path).GetRevision("stable"));

            http.Texts["https://feed.example"] = UpdateTestData.Envelope(UpdateTestData.Feed("9.0.0", revision: 5));
            var secondChecker = new UpdateChecker(http, new Downloader(http, null), Keys(), new UpdateRevisionStore(path));
            await Assert.ThrowsAsync<InvalidDataException>(() => secondChecker.CheckAsync(
                new[] { "https://feed.example" }, "stable", Identity, "1.0.0"));

            http.Texts["https://feed.example"] = UpdateTestData.Envelope(UpdateTestData.Feed("1.5.0", revision: 10));
            UpdateCheckResult repeated = await secondChecker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0");
            Assert.Equal(10L, repeated.Feed.Revision);
        }

        [Fact]
        public async Task FeedLowerThanRunningVersionIsNotOfferedEvenWhenMinSupportedIsSet()
        {
            UpdateFeed feed = UpdateTestData.Feed("0.9.0", revision: 20);
            feed.MinSupported = "0.8.0";
            var http = new UpdateHttp();
            http.Texts["https://feed.example"] = UpdateTestData.Envelope(feed);
            var checker = new UpdateChecker(http, new Downloader(http, null), Keys(), new MemoryRevisionStore());

            UpdateCheckResult result = await checker.CheckAsync(new[] { "https://feed.example" }, "stable", Identity, "1.0.0");
            Assert.Null(result.Artifact);
            Assert.False(result.HasUpdate);
            Assert.False(result.IsForced);
        }

        [Fact]
        public void CorruptedStoresFallBackToEmptyStateWithoutThrowing()
        {
            string revisionPath = Path.Combine(_dir, "revisions.json");
            File.WriteAllText(revisionPath, "{broken");
            Assert.Equal(0L, new UpdateRevisionStore(revisionPath).GetRevision("stable"));

            string keyPath = Path.Combine(_dir, "keys.json");
            File.WriteAllText(keyPath, "not json");
            var builtin = new System.Collections.Generic.List<UpdatePublicKey> { UpdateTestData.TrustedKey() };
            var keyStore = new TrustedKeyStore(keyPath, builtin);
            Assert.Single(keyStore.GetTrustedKeys());
        }

        [Fact]
        public void RevisionSaveFailureKeepsInMemoryHighWater()
        {
            string path = Path.Combine(_dir, "blocked.json");
            Directory.CreateDirectory(path);
            var store = new UpdateRevisionStore(path);
            store.Commit(UpdateTestData.Feed(revision: 12));
            Assert.Equal(12L, store.GetRevision("stable"));
            Assert.Throws<InvalidDataException>(() => store.Commit(UpdateTestData.Feed(revision: 11)));
        }

        private static MemoryTrustedKeys Keys()
        {
            var keys = new MemoryTrustedKeys();
            keys.Keys.Add(UpdateTestData.TrustedKey());
            return keys;
        }
    }
}
