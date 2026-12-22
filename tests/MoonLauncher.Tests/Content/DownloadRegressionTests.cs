using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class DownloadRegressionTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-download-reg-" + Guid.NewGuid().ToString("N"));

        public DownloadRegressionTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public async Task UnhashedResumeDiscardsExistingTempPrefix()
        {
            byte[] content = Enumerable.Repeat((byte)0x42, 50000).ToArray();
            byte[] prefixA = Enumerable.Repeat((byte)0x41, 10000).ToArray();
            const string url = "https://cdn.test/payload.bin";
            var http = new RegressionHttpClient();
            http.Blobs[url] = content;

            string dest = Path.Combine(_dir, "resume.bin");
            File.WriteAllBytes(dest + ".mltmp", prefixA);

            var item = new DownloadItem { LocalPath = dest, Size = content.LongLength, UseMirror = false };
            item.Urls.Add(url);

            await new Downloader(http, null).DownloadFileAsync(item, null, CancellationToken.None);

            Assert.Equal(content, File.ReadAllBytes(dest));
            Assert.NotEmpty(http.RangeFroms);
            Assert.Equal(0L, http.RangeFroms[0]);
            Assert.False(File.Exists(dest + ".mltmp"));
        }

        [Fact]
        public async Task ModpackSha512OnlyMismatchFallsBackToSecondUrl()
        {
            byte[] good = Enumerable.Repeat((byte)0x67, 4096).ToArray();
            byte[] bad = Enumerable.Repeat((byte)0x62, 4096).ToArray();
            string sha512;
            using (var sha = SHA512.Create())
            {
                sha512 = BitConverter.ToString(sha.ComputeHash(good)).Replace("-", string.Empty).ToLowerInvariant();
            }

            const string badUrl = "https://cdn.test/bad-sodium.jar";
            const string goodUrl = "https://cdn.test/good-sodium.jar";
            string gameDir = Path.Combine(_dir, "game");
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", ",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]");

            string index =
                "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"Sha512Pack\",\"versionId\":\"1.0.0\","
                + "\"summary\":\"s\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.15.0\"},"
                + "\"files\":[{\"path\":\"mods/sodium.jar\",\"hashes\":{\"sha512\":\"" + sha512 + "\"},"
                + "\"fileSize\":" + good.Length + ",\"downloads\":[\"" + badUrl + "\",\"" + goodUrl + "\"],"
                + "\"env\":{\"client\":\"required\",\"server\":\"required\"}}]}";
            string packPath = Path.Combine(_dir, "sha512.mrpack");
            ContentTestFiles.WriteZip(packPath, new KeyValuePair<string, string>("modrinth.index.json", index));

            var http = new RegressionHttpClient();
            http.Blobs[badUrl] = bad;
            http.Blobs[goodUrl] = good;
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var importer = new ModpackImporter(repo, new Downloader(http, null), new CurseForgeProvider(http, "k"), settings);

            await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.Equal(good, File.ReadAllBytes(Path.Combine(repo.VersionDir("1.20.1"), "mods", "sodium.jar")));
            Assert.Contains(goodUrl, http.RequestedUrls);
        }

        [Fact]
        public async Task UpdateFailureCleansInnerMltmpAndSegmentFiles()
        {
            const string url = "https://update.test/package.bin";
            byte[] content = new byte[65536];
            var http = new RegressionHttpClient { ThrowMidStream = true };
            http.Blobs[url] = content;

            var artifact = new UpdateArtifact { Size = content.LongLength, Sha256 = new string('0', 64) };
            artifact.Urls.Add(url);
            string destination = Path.Combine(_dir, "update.exe");

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                new UpdateDownloader(new Downloader(http, null)).DownloadAsync(artifact, destination, null, CancellationToken.None));

            Assert.False(File.Exists(destination));
            Assert.Empty(Directory.GetFiles(_dir, "*.mltmp"));
            Assert.Empty(Directory.GetFiles(_dir, "*.seg"));
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
            Assert.Empty(Directory.GetFiles(_dir));
        }

        private sealed class RegressionHttpClient : IHttpClient
        {
            public readonly Dictionary<string, byte[]> Blobs = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> RequestedUrls = new List<string>();
            public readonly List<long> RangeFroms = new List<long>();
            public bool ThrowMidStream { get; set; }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                byte[] content;
                if (!Blobs.TryGetValue(url, out content))
                {
                    return Task.FromException<RangeStreamResult>(new IOException("no fake route for " + url));
                }

                lock (RequestedUrls)
                {
                    RequestedUrls.Add(url);
                    RangeFroms.Add(from);
                }

                if (ThrowMidStream)
                {
                    return Task.FromResult(new RangeStreamResult(new ThrowingPrefixStream(1024), 200, content.LongLength, false, "application/octet-stream", null, null, null));
                }

                if (from > 0 && from < content.LongLength)
                {
                    Stream slice = new MemoryStream(content, (int)from, (int)(content.LongLength - from), false);
                    return Task.FromResult(new RangeStreamResult(slice, 206, content.LongLength, true, "application/octet-stream", from, content.LongLength - 1, null));
                }

                return Task.FromResult(new RangeStreamResult(new MemoryStream(content, false), 200, content.LongLength, true, "application/octet-stream", null, null, null));
            }

            public Task<JNode> GetJsonAsync(string url) { return Task.FromResult<JNode>(null); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return Task.FromResult<JNode>(null); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { return Task.FromResult<JNode>(null); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Task.FromResult<JNode>(null); }
            public Task<string> GetStringAsync(string url) { return Task.FromResult<string>(null); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { return Task.FromResult<string>(null); }
            public Task<byte[]> GetBytesAsync(string url) { return Task.FromResult(Blobs[url]); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { return Task.FromResult(Blobs[url]); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { return Task.CompletedTask; }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }

        private sealed class ThrowingPrefixStream : Stream
        {
            private readonly int _prefixBytes;
            private int _served;

            public ThrowingPrefixStream(int prefixBytes)
            {
                _prefixBytes = prefixBytes;
            }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { return _served; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (_served >= _prefixBytes) throw new IOException("simulated connection drop");
                int n = Math.Min(count, _prefixBytes - _served);
                Array.Clear(buffer, offset, n);
                _served += n;
                return n;
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                try
                {
                    return Task.FromResult(Read(buffer, offset, count));
                }
                catch (Exception ex)
                {
                    return Task.FromException<int>(ex);
                }
            }
        }
    }
}
