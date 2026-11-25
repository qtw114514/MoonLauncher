using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class UpdateDownloaderTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-download-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task BadHashAndSizeFallBackToNextSource()
        {
            byte[] good = { 1, 2, 3, 4 };
            UpdateArtifact artifact = Artifact(good);
            artifact.Urls.Add("https://bad-hash.example");
            artifact.Urls.Add("https://bad-size.example");
            artifact.Urls.Add("https://good.example");
            var http = new UpdateHttp();
            http.Blobs["https://bad-hash.example"] = new byte[] { 9, 9, 9, 9 };
            http.Blobs["https://bad-size.example"] = new byte[] { 1, 2 };
            http.Blobs["https://good.example"] = good;
            string destination = Path.Combine(_directory, "update.exe");

            await new UpdateDownloader(new Downloader(http, null)).DownloadAsync(artifact, destination, null, CancellationToken.None);

            Assert.Equal(good, File.ReadAllBytes(destination));
            Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        }

        [Fact]
        public async Task EveryInvalidSourceFailsWithoutProducingDestination()
        {
            UpdateArtifact artifact = Artifact(new byte[] { 1, 2, 3 });
            artifact.Urls.Add("https://bad.example");
            var http = new UpdateHttp();
            http.Blobs["https://bad.example"] = new byte[] { 3, 2, 1 };
            string destination = Path.Combine(_directory, "update.exe");

            await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateDownloader(new Downloader(http, null)).DownloadAsync(artifact, destination, null, CancellationToken.None));

            Assert.False(File.Exists(destination));
        }

        [Fact]
        public async Task RevisionCommitsOnlyAfterValidDownload()
        {
            byte[] good = { 4, 5, 6 };
            UpdateArtifact artifact = Artifact(good);
            artifact.Urls.Add("https://good.example");
            var http = new UpdateHttp();
            http.Blobs["https://good.example"] = good;
            UpdateFeed feed = UpdateTestData.Feed(revision: 8);
            var revisions = new MemoryRevisionStore();
            var checker = new UpdateChecker(http, new Downloader(http, null), new MemoryTrustedKeys(), revisions);
            var result = new UpdateCheckResult { Feed = feed, Artifact = artifact };

            await checker.DownloadAndCommitAsync(result, Path.Combine(_directory, "ok.exe"), revisions);
            Assert.Equal(8, revisions.GetRevision("stable"));

            artifact.Sha256 = new string('0', 64);
            await Assert.ThrowsAsync<InvalidDataException>(() => checker.DownloadAndCommitAsync(result, Path.Combine(_directory, "bad.exe"), revisions));
            Assert.Equal(8, revisions.GetRevision("stable"));
        }

        private static UpdateArtifact Artifact(byte[] expected)
        {
            UpdateArtifact artifact = UpdateTestData.Artifact();
            artifact.Size = expected.Length;
            using (var sha = SHA256.Create()) artifact.Sha256 = FeedSignature.Hex(sha.ComputeHash(expected));
            artifact.Urls.Clear();
            return artifact;
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }
    }
}
