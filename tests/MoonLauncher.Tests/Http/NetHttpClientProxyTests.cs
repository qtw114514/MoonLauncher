using System;
using System.IO;
using System.Net;
using System.Net.Http;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class NetHttpClientProxyTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-proxy-" + Guid.NewGuid().ToString("N"));

        public NetHttpClientProxyTests()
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

        private MoonLauncher.Core.Settings.Settings NewSettings(string proxy)
        {
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json"));
            if (proxy != null)
            {
                settings.Set("network.proxy", proxy);
            }

            return settings;
        }

        [Fact]
        public void SystemModeKeepsDefaultProxyBehavior()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("system"));

            Assert.True(handler.UseProxy);
            Assert.Null(handler.Proxy);
        }

        [Fact]
        public void MissingSettingDefaultsToSystem()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings(null));

            Assert.True(handler.UseProxy);
            Assert.Null(handler.Proxy);
        }

        [Fact]
        public void DirectModeDisablesProxy()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("direct"));

            Assert.False(handler.UseProxy);
        }

        [Fact]
        public void CustomAddressBecomesWebProxy()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("http://127.0.0.1:7890"));

            Assert.True(handler.UseProxy);
            var proxy = Assert.IsType<WebProxy>(handler.Proxy);
            Assert.Equal(new Uri("http://127.0.0.1:7890"), proxy.Address);
        }

        [Fact]
        public void InvalidAddressFallsBackToSystem()
        {
            var handler = new HttpClientHandler();
            NetHttpClient.ApplyProxyMode(handler, NewSettings("not a uri"));

            Assert.True(handler.UseProxy);
            Assert.Null(handler.Proxy);
        }

        [Fact]
        public void DetectsTlsHandshakeEofFromInnerException()
        {
            var eof = new HttpRequestException(
                "The SSL connection could not be established, see inner exception.",
                new IOException("Received an unexpected EOF or 0 bytes from the transport stream."));
            var authEof = new HttpRequestException(
                "The SSL connection could not be established, see inner exception.",
                new System.Security.Authentication.AuthenticationException("auth failed",
                    new IOException("Received an unexpected EOF or 0 bytes from the transport stream.")));

            Assert.True(NetHttpClient.IsTlsHandshakeFailure(eof));
            Assert.True(NetHttpClient.IsTlsHandshakeFailure(authEof));
            Assert.False(NetHttpClient.IsTlsHandshakeFailure(new HttpStatusException(400, "https://example.com", "{}")));
            Assert.False(NetHttpClient.IsTlsHandshakeFailure(new TimeoutException()));
        }

        [Fact]
        public void DetectsProxyConnectionRefused()
        {
            var refused = new HttpRequestException(
                "由于目标计算机积极拒绝，无法连接。 (127.0.0.1:7897)",
                new System.Net.Sockets.SocketException(10061));

            Assert.True(NetHttpClient.IsConnectionRefused(refused));
            Assert.False(NetHttpClient.IsConnectionRefused(new TimeoutException()));
            Assert.False(NetHttpClient.IsConnectionRefused(new HttpStatusException(429, "https://example.com", null)));
        }

        [Fact]
        public async System.Threading.Tasks.Task OpenRangeStreamRetriesDirectAfterUnexpectedEof()
        {
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            byte[] payload = System.Text.Encoding.UTF8.GetBytes("java-runtime-binary");
            var server = System.Threading.Tasks.Task.Run(async () =>
            {
                using (var first = await listener.AcceptTcpClientAsync())
                {
                    var buffer = new byte[1024];
                    await first.GetStream().ReadAsync(buffer, 0, buffer.Length);
                }

                using (var second = await listener.AcceptTcpClientAsync())
                {
                    var buffer = new byte[4096];
                    var stream = second.GetStream();
                    int total = 0;
                    while (true)
                    {
                        int read = await stream.ReadAsync(buffer, total, buffer.Length - total);
                        if (read <= 0) break;
                        total += read;
                        if (System.Text.Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n")) break;
                    }

                    byte[] response = System.Text.Encoding.ASCII.GetBytes(
                        "HTTP/1.1 206 Partial Content\r\nAccept-Ranges: bytes\r\nContent-Range: bytes 0-" + (payload.Length - 1) + "/" + payload.Length
                        + "\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(response, 0, response.Length);
                    await stream.WriteAsync(payload, 0, payload.Length);
                }
            });

            try
            {
                var client = new NetHttpClient(TimeSpan.FromSeconds(5), NewSettings("system"));
                var result = await client.OpenRangeStreamAsync(
                    "http://127.0.0.1:" + port + "/v1/objects/java",
                    0,
                    -1,
                    System.Threading.CancellationToken.None);
                Assert.Equal(206, result.StatusCode);
                Assert.NotNull(result.Stream);
                using (result.Stream)
                using (var output = new MemoryStream())
                {
                    await result.Stream.CopyToAsync(output);
                    Assert.Equal(payload, output.ToArray());
                }

                await server;
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task PostFormRetriesOnceAfterUnexpectedEof()
        {
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = System.Threading.Tasks.Task.Run(async () =>
            {
                using (var first = await listener.AcceptTcpClientAsync())
                {
                    var buffer = new byte[512];
                    var stream = first.GetStream();
                    int read = await stream.ReadAsync(buffer, 0, buffer.Length);
                    Assert.True(read > 0);
                }

                using (var second = await listener.AcceptTcpClientAsync())
                {
                    var buffer = new byte[4096];
                    var stream = second.GetStream();
                    int total = 0;
                    while (true)
                    {
                        int read = await stream.ReadAsync(buffer, total, buffer.Length - total);
                        if (read <= 0) break;
                        total += read;
                        string headers = System.Text.Encoding.ASCII.GetString(buffer, 0, total);
                        if (headers.Contains("\r\n\r\n")) break;
                    }

                    byte[] payload = System.Text.Encoding.UTF8.GetBytes("{\"ok\":true}");
                    byte[] response = System.Text.Encoding.ASCII.GetBytes(
                        "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(response, 0, response.Length);
                    await stream.WriteAsync(payload, 0, payload.Length);
                }
            });

            try
            {
                var client = new NetHttpClient(TimeSpan.FromSeconds(5), NewSettings("system"));
                var result = await client.PostFormAsync(
                    "http://127.0.0.1:" + port + "/token",
                    new System.Collections.Generic.Dictionary<string, string> { { "a", "b" } },
                    null,
                    System.Threading.CancellationToken.None);
                Assert.True(result["ok"].AsBool());
                await server;
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
