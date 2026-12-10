using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    // 文件并发已委托给统一 Downloader；这里验证 download.threads 经安装器端到端生效
    public class DownloadThreadsTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-threads-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task LibraryDownloadsHonorConfiguredThreadLimit()
        {
            Directory.CreateDirectory(_dir);
            const string versionUrl = "https://piston-meta.mojang.com/v1/packages/test/version.json";
            const string clientUrl = "https://piston-data.mojang.com/v1/packages/test/client.jar";
            byte[] client = Encoding.UTF8.GetBytes("client");
            var http = new SlowHttp(120);
            http.Blobs["https://bmclapi2.bangbang93.com/v1/packages/test/client.jar"] = client;
            http.Blobs[clientUrl] = client;
            var libraries = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) libraries.Append(',');
                string path = "example/lib" + i + "/1.0/lib" + i + "-1.0.jar";
                string url = "https://libraries.minecraft.net/" + path;
                byte[] bytes = Encoding.UTF8.GetBytes("lib" + i);
                libraries.Append("{\"name\":\"example:lib" + i + ":1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + path + "\",\"url\":\"" + url + "\",\"sha1\":\"" + FileHash.Sha1Hex(bytes) + "\",\"size\":" + bytes.Length + "}}}");
                http.Blobs["https://bmclapi2.bangbang93.com/maven/" + path] = bytes;
                http.Blobs[url] = bytes;
            }

            string version = "{\"id\":\"test\",\"mainClass\":\"Main\",\"downloads\":{\"client\":{\"url\":\"" + clientUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(client) + "\",\"size\":" + client.Length + "}},\"libraries\":[" + libraries + "]}";
            string manifest = "{\"versions\":[{\"id\":\"test\",\"url\":\"" + versionUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(Encoding.UTF8.GetBytes(version)) + "\"}]}";
            http.Texts["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = manifest;
            http.Blobs["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifest);
            http.Blobs["https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifest);
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/test/version.json"] = version;
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            settings.Set("download.threads", 2);
            var racing = new RacingDownloader((url, ct) =>
            {
                byte[] blob;
                return http.Blobs.TryGetValue(url, out blob)
                    ? Task.FromResult<Stream>(new MemoryStream(blob))
                    : Task.FromException<Stream>(new System.Net.Http.HttpRequestException("no blob for " + url));
            });
            var installer = new GameInstaller(http, racing, new Downloader(http, settings), _dir, settings);

            await installer.InstallAsync("test", null, CancellationToken.None);

            Assert.Equal(2, http.MaxActive);
        }

        // 每次开流延迟 delayMs 毫秒，统计并发峰值
        private sealed class SlowHttp : IHttpClient
        {
            private readonly int _delayMs;
            private int _active;
            private int _maxActive;

            public SlowHttp(int delayMs)
            {
                _delayMs = delayMs;
            }

            public Dictionary<string, string> Texts { get; private set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, byte[]> Blobs { get; private set; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

            public int MaxActive
            {
                get { return _maxActive; }
            }

            public async Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                int now = Interlocked.Increment(ref _active);
                int observed;
                do
                {
                    observed = _maxActive;
                    if (now <= observed) break;
                } while (Interlocked.CompareExchange(ref _maxActive, now, observed) != observed);
                try
                {
                    await Task.Delay(_delayMs, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Decrement(ref _active);
                }

                byte[] blob;
                if (!Blobs.TryGetValue(url, out blob))
                {
                    throw new System.Net.Http.HttpRequestException("no blob for " + url);
                }

                long total = blob.LongLength;
                if (from >= total)
                {
                    return new RangeStreamResult(null, 416, total, true, "application/octet-stream");
                }

                long end = to < 0 || to >= total ? total - 1 : to;
                var slice = new byte[end - from + 1];
                Array.Copy(blob, from, slice, 0, slice.Length);
                return new RangeStreamResult(new MemoryStream(slice), 206, total, true, "application/octet-stream");
            }

            public Task<string> GetStringAsync(string url)
            {
                string text;
                return Texts.TryGetValue(url, out text)
                    ? Task.FromResult(text)
                    : Task.FromException<string>(new System.Net.Http.HttpRequestException("no text for " + url));
            }

            public async Task<JNode> GetJsonAsync(string url)
            {
                return JNode.Parse(await GetStringAsync(url).ConfigureAwait(false));
            }

            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return GetJsonAsync(url); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { return GetStringAsync(url); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }
    }
}
