using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class VerifiedDownloadTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-verified-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task HashMismatchFallsThroughToNextSource()
        {
            Directory.CreateDirectory(_dir);
            byte[] good = Encoding.UTF8.GetBytes("good");
            var downloader = new RacingDownloader((url, ct) => Task.FromResult<Stream>(
                new MemoryStream(Encoding.UTF8.GetBytes(url == "bad" ? "bad" : "good"))));
            string target = Path.Combine(_dir, "file.bin");

            await downloader.DownloadAsync(new[] { "bad", "good" }, target, FileHash.Sha1Hex(good), good.Length, null, CancellationToken.None);

            Assert.Equal(good, File.ReadAllBytes(target));
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }
    }
}
