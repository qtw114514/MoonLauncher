using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class DownloadThreadsTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-threads-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task LibraryDownloadsHonorConfiguredThreadLimit()
        {
            Directory.CreateDirectory(_dir);
            var http = new FakeHttpClient();
            var blobs = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            const string versionUrl = "https://piston-meta.mojang.com/v1/packages/test/version.json";
            const string clientUrl = "https://piston-data.mojang.com/v1/packages/test/client.jar";
            byte[] client = Encoding.UTF8.GetBytes("client");
            var libraries = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) libraries.Append(',');
                string path = "example/lib" + i + "/1.0/lib" + i + "-1.0.jar";
                string url = "https://libraries.minecraft.net/" + path;
                byte[] bytes = Encoding.UTF8.GetBytes("lib" + i);
                libraries.Append("{\"name\":\"example:lib" + i + ":1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + path + "\",\"url\":\"" + url + "\",\"sha1\":\"" + FileHash.Sha1Hex(bytes) + "\",\"size\":" + bytes.Length + "}}}");
                blobs["https://bmclapi2.bangbang93.com/maven/" + path] = bytes;
                blobs[url] = bytes;
            }

            string version = "{\"id\":\"test\",\"mainClass\":\"Main\",\"downloads\":{\"client\":{\"url\":\"" + clientUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(client) + "\",\"size\":" + client.Length + "}},\"libraries\":[" + libraries + "]}";
            string manifest = "{\"versions\":[{\"id\":\"test\",\"url\":\"" + versionUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(Encoding.UTF8.GetBytes(version)) + "\"}]}";
            http.Texts["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = manifest;
            blobs["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifest);
            blobs["https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifest);
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/test/version.json"] = version;
            blobs["https://bmclapi2.bangbang93.com/v1/packages/test/client.jar"] = client;
            blobs[clientUrl] = client;

            int active = 0;
            int maximum = 0;
            var downloader = new RacingDownloader(async (url, ct) =>
            {
                int now = Interlocked.Increment(ref active);
                int observed;
                do
                {
                    observed = maximum;
                    if (now <= observed) break;
                } while (Interlocked.CompareExchange(ref maximum, now, observed) != observed);
                await Task.Delay(120, ct);
                return new CallbackStream(blobs[url], () => Interlocked.Decrement(ref active));
            });
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            settings.Set("download.threads", 2);
            var installer = new GameInstaller(http, downloader, _dir, settings);

            await installer.InstallAsync("test", null, CancellationToken.None);

            Assert.Equal(2, maximum);
        }

        private sealed class CallbackStream : MemoryStream
        {
            private readonly Action _closed;

            public CallbackStream(byte[] bytes, Action closed) : base(bytes, false)
            {
                _closed = closed;
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                _closed();
            }
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }
    }
}
