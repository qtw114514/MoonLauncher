using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ContentDownloadServiceTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();
        private readonly GameRepo _repo;

        public ContentDownloadServiceTests()
        {
            _repo = new GameRepo(Path.Combine(_dir, "game"));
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
        public async Task InstallsModWithVerifiedFileNameAndHash()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("mod.jar", bytes, ContentTestFiles.Sha1Hex(bytes)),
                ContentProjectType.Mod,
                "1.20.1-fabric",
                VersionLoader.Fabric,
                null,
                null,
                CancellationToken.None);

            Assert.Equal(Path.Combine(_repo.GameDir, "mods", "mod.jar"), installed);
            Assert.Equal(bytes, File.ReadAllBytes(installed));
        }

        [Fact]
        public async Task InstallsResourcePackInSharedDirectory()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("resource");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.zip"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("pack.zip", bytes, null),
                ContentProjectType.ResourcePack,
                null,
                VersionLoader.Vanilla,
                null,
                null,
                CancellationToken.None);

            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_repo.GameDir, "resourcepacks", "pack.zip")));
            Assert.Equal(Path.Combine(_repo.GameDir, "resourcepacks", "pack.zip"), installed);
        }

        [Fact]
        public async Task InstallsOnlyValidDatapackIntoSelectedWorld()
        {
            string source = Path.Combine(_dir, "source.zip");
            ContentTestFiles.WriteZip(source, new KeyValuePair<string, string>("pack.mcmeta", "{}"));
            byte[] bytes = File.ReadAllBytes(source);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/data.zip"] = bytes;
            string world = Path.Combine(_repo.GameDir, "saves", "world");
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("data.zip", bytes, ContentTestFiles.Sha1Hex(bytes)),
                ContentProjectType.DataPack,
                null,
                VersionLoader.Vanilla,
                world,
                null,
                CancellationToken.None);

            Assert.Equal(bytes, File.ReadAllBytes(installed));
            Assert.Equal(Path.Combine(world, "datapacks", "data.zip"), installed);
        }

        [Theory]
        [InlineData("../escape.jar")]
        [InlineData("folder/mod.jar")]
        [InlineData("/absolute.jar")]
        public async Task RejectsUnsafeFileNameBeforeDownload(string fileName)
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            ProjectFileEntry entry = Entry("mod.jar", bytes, null);
            entry.FileName = fileName;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(_repo.GameDir, "escape.jar")));
        }

        [Fact]
        public async Task ConflictKeepsExistingFile()
        {
            string mods = Path.Combine(_repo.GameDir, "mods");
            Directory.CreateDirectory(mods);
            string target = Path.Combine(mods, "mod.jar");
            File.WriteAllText(target, "original");
            byte[] bytes = Encoding.UTF8.GetBytes("replacement");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                Entry("mod.jar", bytes, null), ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None));

            Assert.Equal("original", File.ReadAllText(target));
        }

        [Fact]
        public async Task HashMismatchDeletesTemporaryDownload()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            ProjectFileEntry entry = Entry("mod.jar", bytes, new string('0', 40));
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None));

            string mods = Path.Combine(_repo.GameDir, "mods");
            Assert.False(File.Exists(Path.Combine(mods, "mod.jar")));
            Assert.Empty(Directory.GetFiles(mods, "*.download"));
        }

        [Fact]
        public async Task CancellationDeletesTemporaryDownload()
        {
            var fake = new CancelAfterDownloadHttpClient(Encoding.UTF8.GetBytes("mod"));
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.InstallAsync(
                Entry("mod.jar", fake.Bytes, null), ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, fake.Token));

            string mods = Path.Combine(_repo.GameDir, "mods");
            Assert.False(File.Exists(Path.Combine(mods, "mod.jar")));
            Assert.Empty(Directory.GetFiles(mods));
        }

        [Fact]
        public async Task RejectsDatapackOutsideSaves()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("data");
            var http = new FakeHttpClient();
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                Entry("data.zip", bytes, null), ContentProjectType.DataPack, null, VersionLoader.Vanilla,
                Path.Combine(_dir, "outside"), null, CancellationToken.None));

            Assert.False(Directory.Exists(Path.Combine(_dir, "outside", "datapacks")));
        }

        private static ProjectFileEntry Entry(string fileName, byte[] bytes, string sha1)
        {
            return new ProjectFileEntry
            {
                FileName = fileName,
                Url = "https://cdn.test/" + fileName,
                Size = bytes.Length,
                Sha1 = sha1,
            };
        }

        private sealed class CancelAfterDownloadHttpClient : IHttpClient
        {
            private readonly CancellationTokenSource _source = new CancellationTokenSource();

            internal CancelAfterDownloadHttpClient(byte[] bytes)
            {
                Bytes = bytes;
            }

            internal byte[] Bytes { get; private set; }

            internal CancellationToken Token
            {
                get { return _source.Token; }
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                _source.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                throw new OperationCanceledException(cancellationToken);
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
        }
    }
}
