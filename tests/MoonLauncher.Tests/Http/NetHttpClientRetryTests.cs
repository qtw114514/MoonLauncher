using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class NetHttpClientRetryTests
    {
        [Fact]
        public async Task TransientFailureIsRetriedThenSucceeds()
        {
            using (var server = new FlakyServer(1, 200))
            {
                string text = await new NetHttpClient().GetStringAsync(server.Url + "text");

                Assert.Equal("hello", text);
                Assert.Equal(2, server.Attempts);
            }
        }

        [Fact]
        public async Task TransientFailureGivesUpAfterThreeAttempts()
        {
            using (var server = new FlakyServer(int.MaxValue, 200))
            {
                await Assert.ThrowsAsync<HttpRequestException>(
                    () => new NetHttpClient().GetStringAsync(server.Url + "text"));

                Assert.Equal(3, server.Attempts);
            }
        }

        [Fact]
        public async Task HttpStatusErrorIsNotRetried()
        {
            using (var server = new FlakyServer(0, 404))
            {
                await Assert.ThrowsAsync<HttpStatusException>(
                    () => new NetHttpClient().GetJsonAsync(server.Url + "missing", null));

                Assert.Equal(1, server.Attempts);
            }
        }

        [Fact]
        public async Task UserCancellationIsNotRetried()
        {
            using (var server = new FlakyServer(int.MaxValue, 200))
            {
                string dest = Path.Combine(Path.GetTempPath(), "ml-http-" + Guid.NewGuid().ToString("N") + ".bin");
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => new NetHttpClient().DownloadFileAsync(server.Url + "file", dest, null, new CancellationToken(true)));

                Assert.Equal(0, server.Attempts);
            }
        }

        // 裸 TCP 服务器：前 failures 次响应写到一半就断连，模拟传输中途被切
        private sealed class FlakyServer : IDisposable
        {
            private readonly TcpListener _listener;
            private readonly Task _loop;
            private readonly int _failures;
            private readonly int _status;
            private int _attempts;

            public FlakyServer(int failures, int status)
            {
                _failures = failures;
                _status = status;
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port + "/";
                _loop = Task.Run((Action)Serve);
            }

            public string Url { get; private set; }

            public int Attempts
            {
                get { return Interlocked.CompareExchange(ref _attempts, 0, 0); }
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
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = _listener.AcceptTcpClient();
                    }
                    catch
                    {
                        return;
                    }

                    int attempt = Interlocked.Increment(ref _attempts);
                    try
                    {
                        using (client)
                        {
                            NetworkStream stream = client.GetStream();
                            ReadRequestHead(stream);
                            if (attempt <= _failures)
                            {
                                // Content-Length 声明 100 却只写 5 字节就关连接，客户端读 body 时抛传输错误
                                byte[] cutHead = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100\r\nConnection: close\r\n\r\n");
                                stream.Write(cutHead, 0, cutHead.Length);
                                stream.Write(new byte[] { 104, 101, 108, 108, 111 }, 0, 5);
                                continue;
                            }

                            byte[] body = _status == 200 ? Encoding.UTF8.GetBytes("hello") : new byte[0];
                            string reason = _status == 200 ? "OK" : "Not Found";
                            string head = "HTTP/1.1 " + _status + " " + reason + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                            byte[] headBytes = Encoding.ASCII.GetBytes(head);
                            stream.Write(headBytes, 0, headBytes.Length);
                            stream.Write(body, 0, body.Length);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            private static void ReadRequestHead(NetworkStream stream)
            {
                stream.ReadTimeout = 5000;
                var buffer = new byte[1024];
                var tail = new StringBuilder();
                while (true)
                {
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                    {
                        return;
                    }

                    tail.Append(Encoding.ASCII.GetString(buffer, 0, read));
                    if (tail.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0)
                    {
                        return;
                    }
                }
            }
        }
    }
}
