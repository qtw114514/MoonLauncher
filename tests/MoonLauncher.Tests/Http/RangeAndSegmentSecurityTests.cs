using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public sealed class RangeAndSegmentSecurityTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-range-sec-" + Guid.NewGuid().ToString("N"));

        public RangeAndSegmentSecurityTests()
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
        public async Task NetHttpClientRejectsMismatchedContentRangeOffset()
        {
            await AssertRangeRejectedAsync("HTTP/1.1 206 Partial Content\r\nContent-Range: bytes 10-19/100\r\nContent-Length: 10\r\nConnection: close\r\n\r\n0123456789");
        }

        [Fact]
        public async Task NetHttpClientRejectsMissingContentRangeOnPartialResponse()
        {
            await AssertRangeRejectedAsync("HTTP/1.1 206 Partial Content\r\nContent-Length: 10\r\nConnection: close\r\n\r\n0123456789");
        }

        [Fact]
        public async Task UnhashedSegmentsAreRestartedWhenSwitchingSource()
        {
            const int length = 10 * 1024 * 1024;
            byte[] good = RandomBytes(length, 11);
            byte[] bad = RandomBytes(length, 12);
            var http = new StubRangeHttp();
            http.Routes["https://bad.example/file"] = new StubRoute { Content = bad, FailFrom = 2L * 1024 * 1024 };
            http.Routes["https://good.example/file"] = new StubRoute { Content = good };
            var item = new DownloadItem { LocalPath = Path.Combine(_dir, "mixed.bin"), Size = length };
            item.Urls.Add("https://bad.example/file");
            item.Urls.Add("https://good.example/file");

            string used = await new Downloader(http, null).DownloadFileAsync(item, new DownloadOptions(), CancellationToken.None);
            Assert.Equal("https://good.example/file", used);
            Assert.Equal(good, File.ReadAllBytes(item.LocalPath));
            Assert.Contains(0L, http.Routes["https://good.example/file"].Froms);
        }

        [Fact]
        public async Task RangeResultWithExplicitMismatchedOffsetIsRejectedByDownloader()
        {
            byte[] good = RandomBytes(1024, 13);
            var http = new StubRangeHttp();
            http.Routes["u"] = new StubRoute { Content = good, ReportedFrom = 999 };
            var item = new DownloadItem { LocalPath = Path.Combine(_dir, "offset.bin"), Size = good.Length };
            item.Urls.Add("u");

            await Assert.ThrowsAsync<IOException>(() => new Downloader(http, null).DownloadFileAsync(item, new DownloadOptions(), CancellationToken.None));
        }

        private async Task AssertRangeRejectedAsync(string response)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Task server = Task.Run(async () =>
            {
                using (TcpClient client = await listener.AcceptTcpClientAsync())
                {
                    NetworkStream stream = client.GetStream();
                    byte[] buffer = new byte[1024];
                    int total = 0;
                    while (total < buffer.Length)
                    {
                        int read = await stream.ReadAsync(buffer, total, buffer.Length - total);
                        if (read <= 0) break;
                        total += read;
                        if (Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n")) break;
                    }

                    byte[] bytes = Encoding.ASCII.GetBytes(response);
                    await stream.WriteAsync(bytes, 0, bytes.Length);
                }
            });
            try
            {
                var client = new NetHttpClient(TimeSpan.FromSeconds(5), new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, Guid.NewGuid() + ".json")));
                await Assert.ThrowsAsync<InvalidDataException>(() => client.OpenRangeStreamAsync("http://127.0.0.1:" + port + "/file", 0, 9, CancellationToken.None));
                await server;
            }
            finally
            {
                listener.Stop();
            }
        }

        private static byte[] RandomBytes(int length, int seed)
        {
            byte[] data = new byte[length];
            new Random(seed).NextBytes(data);
            return data;
        }

        private sealed class StubRoute
        {
            public byte[] Content;
            public long? FailFrom;
            public long? ReportedFrom;
            public readonly List<long> Froms = new List<long>();
        }

        private sealed class StubRangeHttp : IHttpClient
        {
            public readonly Dictionary<string, StubRoute> Routes = new Dictionary<string, StubRoute>(StringComparer.Ordinal);

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                StubRoute route = Routes[url];
                route.Froms.Add(from);
                if (route.FailFrom.HasValue && from == route.FailFrom.Value) return Task.FromException<RangeStreamResult>(new HttpRequestException("segment failed"));
                long end = to < 0 || to >= route.Content.Length ? route.Content.Length - 1 : to;
                byte[] slice = route.Content.Skip((int)from).Take((int)(end - from + 1)).ToArray();
                return Task.FromResult(new RangeStreamResult(new MemoryStream(slice), 206, route.Content.Length, true, "application/octet-stream", route.ReportedFrom ?? from, end, null));
            }

            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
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
