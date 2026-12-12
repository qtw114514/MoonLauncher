using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class NetHttpClientTests : IDisposable
    {
        private readonly LoopbackServer _server = new LoopbackServer();
        private readonly NetHttpClient _client = new NetHttpClient();

        public void Dispose()
        {
            _server.Dispose();
        }

        [Fact]
        public async Task GetStringReturnsBody()
        {
            Assert.Equal("hello", await _client.GetStringAsync(_server.Url + "text"));
        }

        [Fact]
        public async Task GetJsonParsesBody()
        {
            JNode node = await _client.GetJsonAsync(_server.Url + "json");

            Assert.Equal(JNodeType.Object, node.Type);
            Assert.Equal(1, node["a"].AsNumber());
        }

        [Fact]
        public async Task PostJsonSendsBodyAndParsesReply()
        {
            var body = JNode.CreateObject();
            body["x"] = JNode.CreateNumber(2);

            var headers = new System.Collections.Generic.Dictionary<string, string> { { "X-Test", "1" } };
            JNode reply = await _client.PostJsonAsync(_server.Url + "post", body, headers);

            Assert.Equal(2, reply["x"].AsNumber());
            Assert.True(_server.LastHeaderXTestPresent);
        }

        [Fact]
        public async Task AuthenticationPostDoesNotFollowRedirect()
        {
            var body = JNode.CreateObject();
            body["password"] = JNode.CreateString("secret");

            await Assert.ThrowsAsync<HttpStatusException>(
                () => _client.PostJsonAsync(_server.Url + "redirect", body, null));

            Assert.Equal(0, _server.PostRequestCount);
        }

        [Fact]
        public async Task ProxyChangesApplyToExistingClient()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ml-http-proxy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(dir, "settings.json"));
                settings.Set("network.proxy", "direct");
                var client = new NetHttpClient(TimeSpan.FromMilliseconds(500), settings);
                Assert.Equal("hello", await client.GetStringAsync(_server.Url + "text"));
                settings.Set("network.proxy", "http://127.0.0.1:1");

                await Assert.ThrowsAnyAsync<Exception>(() => client.GetStringAsync(_server.Url + "text"));

                settings.Set("network.proxy", "direct");
                Assert.Equal("hello", await client.GetStringAsync(_server.Url + "text"));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public async Task NonSuccessStatusThrows()
        {
            await Assert.ThrowsAsync<HttpStatusException>(
                () => _client.GetStringAsync(_server.Url + "missing"));
        }

        [Fact]
        public async Task DownloadFileWritesAllBytesAndReportsProgress()
        {
            long lastProgress = -1;
            var progress = new SynchronousProgress<long>(value => Interlocked.Exchange(ref lastProgress, value));

            string dest = Path.Combine(Path.GetTempPath(), "ml-http-" + Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                await _client.DownloadFileAsync(_server.Url + "file", dest, progress, default);

                byte[] written = File.ReadAllBytes(dest);
                Assert.Equal(LoopbackServer.FileBytes, written);
                Assert.Equal(LoopbackServer.FileBytes.Length, Interlocked.Read(ref lastProgress));
                Assert.False(File.Exists(dest + ".mltmp"));
            }
            finally
            {
                if (File.Exists(dest))
                {
                    File.Delete(dest);
                }
            }
        }

        [Fact]
        public async Task SendsProductUserAgent()
        {
            await _client.GetStringAsync(_server.Url + "text");

            Assert.True(_server.SawUserAgent(NetHttpClient.UserAgent));
        }

        [Fact]
        public async Task PartialContentWithoutAcceptRangesHeaderStillReportsAcceptsRanges()
        {
            RangeStreamResult result = await _client.OpenRangeStreamAsync(_server.Url + "partial-no-header", 0, 9, CancellationToken.None);
            using (result.Stream)
            {
                Assert.Equal(206, result.StatusCode);
                Assert.Equal(100, result.TotalLength);
                Assert.True(result.AcceptsRanges);
            }
        }

        [Fact]
        public void ConnectionLimitIsRaisedAboveLegacyDefault()
        {
            Assert.True(ServicePointManager.DefaultConnectionLimit >= 128);
        }

        private sealed class LoopbackServer : IDisposable
        {
            public const int FileLength = 300000;
            public static readonly byte[] FileBytes = new byte[FileLength];

            private readonly HttpListener _listener;
            private readonly Task _loop;
            private volatile string _lastUserAgent;
            private volatile bool _lastHeaderXTestPresent;

            static LoopbackServer()
            {
                for (int i = 0; i < FileLength; i++)
                {
                    FileBytes[i] = (byte)(i % 251);
                }
            }

            public LoopbackServer()
            {
                int port;
                var probe = new TcpListener(IPAddress.Loopback, 0);
                probe.Start();
                port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();

                Url = "http://127.0.0.1:" + port + "/";
                _listener = new HttpListener();
                _listener.Prefixes.Add(Url);
                _listener.Start();
                _loop = Task.Run((Action)Serve);
            }

            public string Url { get; private set; }

            public int PostRequestCount { get; private set; }

            public bool LastHeaderXTestPresent
            {
                get { return _lastHeaderXTestPresent; }
            }

            public bool SawUserAgent(string expected)
            {
                return string.Equals(_lastUserAgent, expected, StringComparison.Ordinal);
            }

            public void Dispose()
            {
                _listener.Stop();
                try
                {
                    _loop.Wait(2000);
                }
                catch
                {
                }
            }

            private void Serve()
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = _listener.GetContext();
                    }
                    catch
                    {
                        return;
                    }

                    try
                    {
                        Handle(context);
                    }
                    catch
                    {
                    }

                    try
                    {
                        context.Response.Close();
                    }
                    catch
                    {
                    }
                }
            }

            private void Handle(HttpListenerContext context)
            {
                HttpListenerRequest request = context.Request;
                HttpListenerResponse response = context.Response;
                _lastUserAgent = request.UserAgent;
                _lastHeaderXTestPresent = request.Headers["X-Test"] == "1";

                string path = request.Url.AbsolutePath;
                if (path == "/text")
                {
                    Write(response, "hello", "text/plain");
                }
                else if (path == "/json")
                {
                    Write(response, "{\"a\":1}", "application/json");
                }
                else if (path == "/post")
                {
                    PostRequestCount++;
                    string body;
                    using (var reader = new StreamReader(request.InputStream))
                    {
                        body = reader.ReadToEnd();
                    }

                    Write(response, body, "application/json");
                }
                else if (path == "/redirect")
                {
                    response.StatusCode = 307;
                    response.RedirectLocation = Url + "post";
                }
                else if (path == "/file")
                {
                    response.ContentType = "application/octet-stream";
                    response.OutputStream.Write(FileBytes, 0, FileBytes.Length);
                }
                else if (path == "/partial-no-header")
                {
                    response.StatusCode = 206;
                    response.ContentType = "application/octet-stream";
                    response.AddHeader("Content-Range", "bytes 0-9/100");
                    response.OutputStream.Write(FileBytes, 0, 10);
                }
                else
                {
                    response.StatusCode = 404;
                }
            }

            private static void Write(HttpListenerResponse response, string body, string contentType)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                response.ContentType = contentType;
                response.OutputStream.Write(bytes, 0, bytes.Length);
            }
        }

        private sealed class SynchronousProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;

            public SynchronousProgress(Action<T> handler)
            {
                _handler = handler;
            }

            public void Report(T value)
            {
                _handler(value);
            }
        }
    }
}
