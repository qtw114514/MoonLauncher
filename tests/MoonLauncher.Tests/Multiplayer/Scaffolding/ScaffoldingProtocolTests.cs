using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class ScaffoldingProtocolTests
    {
        [Fact]
        public async Task ServerEchoesPingAdvertisesProtocolsAndReturnsFailStatus()
        {
            var handlers = new List<KeyValuePair<string, ScaffoldingHandler>>
            {
                new KeyValuePair<string, ScaffoldingHandler>("c:ping", (body, ct) => Task.FromResult(ScaffoldingPacketResponse.Ok(body))),
                new KeyValuePair<string, ScaffoldingHandler>("test:fail", (body, ct) => Task.FromResult(ScaffoldingPacketResponse.FailText(42, "business failure"))),
            };

            using (var server = new ScaffoldingServer(handlers, 0))
            using (ScaffoldingClient client = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, server.Port, CancellationToken.None))
            {
                byte[] pingData = Encoding.ASCII.GetBytes("hello-scaffolding");
                byte[] pong = await client.SendAsync("c", "ping", pingData, CancellationToken.None);
                Assert.Equal(pingData, pong);

                byte[] protocols = await client.SendAsync("c", "protocols", new byte[0], CancellationToken.None);
                string[] list = Encoding.ASCII.GetString(protocols).Split('\0');
                Assert.Contains("c:ping", list);
                Assert.Contains("c:protocols", list);
                Assert.Contains("test:fail", list);

                ScaffoldingPacketResponse fail = await client.SendRawAsync("test", "fail", new byte[0], CancellationToken.None);
                Assert.NotNull(fail);
                Assert.False(fail.IsOk);
                Assert.Equal((byte)42, fail.Status);
                Assert.Equal("business failure", Encoding.UTF8.GetString(fail.Data));

                ScaffoldingPacketResponse unknown = await client.SendRawAsync("c", "missing", new byte[0], CancellationToken.None);
                Assert.NotNull(unknown);
                Assert.False(unknown.IsOk);
                Assert.Equal((byte)255, unknown.Status);
            }
        }

        [Fact]
        public async Task OversizedRequestIsRejectedBeforeReadingBody()
        {
            using (var server = new ScaffoldingServer(new List<KeyValuePair<string, ScaffoldingHandler>>(), 0))
            using (var tcp = new TcpClient())
            {
                await tcp.ConnectAsync(IPAddress.Loopback, server.Port);
                using (NetworkStream stream = tcp.GetStream())
                {
                    var header = new byte[8];
                    header[0] = 3;
                    header[1] = (byte)'t';
                    header[2] = (byte)':';
                    header[3] = (byte)'x';
                    ScaffoldingFrameCodec.WriteUInt32BigEndian(header, 4, ScaffoldingFrameCodec.MaxBodySizeBytes + 1);
                    await stream.WriteAsync(header, 0, header.Length);
                    await stream.FlushAsync();

                    ScaffoldingPacketResponse response = await ScaffoldingFrameCodec.ReadResponseAsync(stream, CancellationToken.None);
                    Assert.False(response.IsOk);
                    Assert.Equal(ScaffoldingFrameCodec.StatusPayloadTooLarge, response.Status);
                    Assert.Contains("too large", Encoding.UTF8.GetString(response.Data));
                }
            }
        }

        [Fact]
        public async Task OversizedResponseClosesClientCleanly()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Task serverTask = Task.Run(async () =>
            {
                using (TcpClient accepted = await listener.AcceptTcpClientAsync())
                using (NetworkStream stream = accepted.GetStream())
                {
                    await ScaffoldingFrameCodec.ReadRequestAsync(stream, CancellationToken.None);
                    var badHeader = new byte[5];
                    badHeader[0] = 0;
                    ScaffoldingFrameCodec.WriteUInt32BigEndian(badHeader, 1, ScaffoldingFrameCodec.MaxBodySizeBytes + 1);
                    await stream.WriteAsync(badHeader, 0, badHeader.Length);
                    await stream.FlushAsync();
                }
            });

            try
            {
                using (ScaffoldingClient client = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, port, CancellationToken.None))
                {
                    ScaffoldingPacketResponse response = await client.SendRawAsync("test", "oversized", new byte[0], CancellationToken.None);
                    Assert.Null(response);
                    Assert.False(client.IsAlive);
                }

                await serverTask;
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async Task SlowHandlerDoesNotBlockConcurrentHeartbeatSession()
        {
            var slowStarted = new TaskCompletionSource<bool>();
            var slowRelease = new TaskCompletionSource<bool>();
            var handlers = new List<KeyValuePair<string, ScaffoldingHandler>>
            {
                new KeyValuePair<string, ScaffoldingHandler>("c:player_ping", (body, ct) => Task.FromResult(ScaffoldingPacketResponse.Ok(new byte[0]))),
                new KeyValuePair<string, ScaffoldingHandler>("test:slow", async (body, ct) =>
                {
                    slowStarted.TrySetResult(true);
                    await slowRelease.Task.ConfigureAwait(false);
                    return ScaffoldingPacketResponse.Ok(new byte[0]);
                }),
            };

            using (var server = new ScaffoldingServer(handlers, 0))
            using (ScaffoldingClient slowClient = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, server.Port, CancellationToken.None))
            using (ScaffoldingClient heartbeatClient = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, server.Port, CancellationToken.None))
            {
                Task<ScaffoldingPacketResponse> slowCall = slowClient.SendRawAsync("test", "slow", new byte[0], CancellationToken.None);
                await slowStarted.Task;

                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
                {
                    ScaffoldingPacketResponse heartbeat = await heartbeatClient.SendRawAsync("c", "player_ping", new byte[0], timeout.Token);
                    Assert.NotNull(heartbeat);
                    Assert.True(heartbeat.IsOk);
                }

                slowRelease.TrySetResult(true);
                ScaffoldingPacketResponse slowResult = await slowCall;
                Assert.NotNull(slowResult);
                Assert.True(slowResult.IsOk);
            }
        }
    }
}
