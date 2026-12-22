using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class M2ServerRegressionTests : IDisposable
    {
        private readonly string _dir;

        public M2ServerRegressionTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-m2-regression-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [Fact]
        public async Task DisposeClosesIdleConnectedClients()
        {
            var server = new ScaffoldingServer(PingHandlers(), 0);
            var clients = new List<TcpClient>();
            try
            {
                for (int i = 0; i < 8; i++)
                {
                    var client = new TcpClient();
                    await client.ConnectAsync(IPAddress.Loopback, server.Port);
                    clients.Add(client);
                }

                await Task.Delay(100);
                server.Dispose();

                foreach (TcpClient client in clients)
                {
                    using (client)
                    {
                        Assert.True(await WaitForDisconnectAsync(client, 3000));
                    }
                }
            }
            finally
            {
                server.Dispose();
                foreach (TcpClient client in clients)
                {
                    client.Dispose();
                }
            }
        }

        [Fact]
        public async Task MalformedKindWithoutColonClosesConnectionAndServerStillServesPing()
        {
            using (var server = new ScaffoldingServer(PingHandlers(), 0))
            {
                using (var raw = new TcpClient())
                {
                    await raw.ConnectAsync(IPAddress.Loopback, server.Port);
                    byte[] kind = Encoding.ASCII.GetBytes("nocolonkind");
                    var frame = new byte[1 + kind.Length + 4];
                    frame[0] = (byte)kind.Length;
                    Buffer.BlockCopy(kind, 0, frame, 1, kind.Length);
                    NetworkStream stream = raw.GetStream();
                    await stream.WriteAsync(frame, 0, frame.Length);
                    await stream.FlushAsync();
                    Assert.True(await WaitForDisconnectAsync(raw, 3000));
                }

                byte[] payload = Encoding.ASCII.GetBytes("hello-ping");
                using (ScaffoldingClient client = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, server.Port, CancellationToken.None))
                {
                    byte[] pong = await client.SendAsync("c", "ping", payload, CancellationToken.None);
                    Assert.Equal(payload, pong);
                }
            }
        }

        [Fact]
        public async Task IdleClientsAreDisconnectedAfterTimeoutAndReleaseSlots()
        {
            using (var server = new ScaffoldingServer(PingHandlers(), 0) { IdleTimeoutMilliseconds = 300 })
            {
                var clients = new List<TcpClient>();
                try
                {
                    for (int i = 0; i < 70; i++)
                    {
                        var client = new TcpClient();
                        await client.ConnectAsync(IPAddress.Loopback, server.Port);
                        clients.Add(client);
                    }

                    bool released = false;
                    for (int attempt = 0; attempt < 30 && !released; attempt++)
                    {
                        await Task.Delay(100);
                        try
                        {
                            using (ScaffoldingClient probe = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, server.Port, CancellationToken.None))
                            using (var cts = new CancellationTokenSource(500))
                            {
                                byte[] pong = await probe.SendAsync("c", "ping", Encoding.ASCII.GetBytes("ok"), cts.Token);
                                released = Encoding.ASCII.GetString(pong) == "ok";
                            }
                        }
                        catch (Exception)
                        {
                        }
                    }

                    Assert.True(released, "Server did not release idle client slots after idle timeout.");
                    int disconnected = 0;
                    foreach (TcpClient client in clients)
                    {
                        if (await WaitForDisconnectAsync(client, 2000))
                        {
                            disconnected++;
                        }
                    }

                    Assert.True(disconnected >= 64, "Expected idle clients to be disconnected, got " + disconnected);
                }
                finally
                {
                    foreach (TcpClient client in clients)
                    {
                        client.Dispose();
                    }
                }
            }
        }

        [Fact]
        public async Task ReplacingManifestDeletesBothJsonAndMetaFiles()
        {
            var network = new FakeLoopbackEasyTierRuntime();
            string receivedDir = Path.Combine(_dir, "received");
            using (var host = new ScaffoldingP2pService(
                network,
                new FakeLanBridgeFactory(25565),
                new ScaffoldingIdentityStore(Path.Combine(_dir, "host-ids")),
                receivedDir,
                "HostVendor",
                FastOptions()))
            {
                await host.CreateRoomAsync("Host", CancellationToken.None);
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while (host.CurrentState.State != ScaffoldingSessionState.HostOk && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(20);
                }

                Assert.Equal(ScaffoldingSessionState.HostOk, host.CurrentState.State);
                using (ScaffoldingClient client = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, network.HostScaffoldingPort, CancellationToken.None))
                {
                    string machine = "cccccccccccccccccccccccccccccccc";
                    string user = "dddddddddddddddddddddddddddddddd";
                    byte[] pingBody = Encoding.UTF8.GetBytes("{\"machine_id\":\"" + machine + "\",\"name\":\"Guest\",\"vendor\":\"Test\"}");
                    Assert.NotNull(await client.SendAsync("c", "player_ping", pingBody, CancellationToken.None));

                    byte[] req1 = ScaffoldingManifestProtocol.BuildRequest(
                        new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[{\"name\":\"A\"}]") },
                        machine,
                        user);
                    Assert.True((await client.SendRawAsync("moonlauncher", "client_manifest", req1, CancellationToken.None)).IsOk);
                    string firstFile = host.CurrentState.Manifests.Single().SavedFile;
                    string firstMeta = firstFile.Substring(0, firstFile.Length - ".json".Length) + ".meta.json";
                    Assert.True(File.Exists(Path.Combine(receivedDir, firstFile)));
                    Assert.True(File.Exists(Path.Combine(receivedDir, firstMeta)));

                    byte[] req2 = ScaffoldingManifestProtocol.BuildRequest(
                        new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[{\"name\":\"B\"}]") },
                        machine,
                        user);
                    Assert.True((await client.SendRawAsync("moonlauncher", "client_manifest", req2, CancellationToken.None)).IsOk);
                    string secondFile = host.CurrentState.Manifests.Single().SavedFile;
                    string secondMeta = secondFile.Substring(0, secondFile.Length - ".json".Length) + ".meta.json";

                    Assert.False(File.Exists(Path.Combine(receivedDir, firstFile)));
                    Assert.False(File.Exists(Path.Combine(receivedDir, firstMeta)));
                    Assert.True(File.Exists(Path.Combine(receivedDir, secondFile)));
                    Assert.True(File.Exists(Path.Combine(receivedDir, secondMeta)));
                }
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private static List<KeyValuePair<string, ScaffoldingHandler>> PingHandlers()
        {
            return new List<KeyValuePair<string, ScaffoldingHandler>>
            {
                new KeyValuePair<string, ScaffoldingHandler>("c:ping", (body, ct) => Task.FromResult(ScaffoldingPacketResponse.Ok(body))),
            };
        }

        private static async Task<bool> WaitForDisconnectAsync(TcpClient client, int timeoutMs)
        {
            using (var cts = new CancellationTokenSource(timeoutMs))
            {
                try
                {
                    byte[] buffer = new byte[16];
                    int read = await client.GetStream().ReadAsync(buffer, 0, buffer.Length, cts.Token);
                    return read == 0;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
                catch (IOException)
                {
                    return true;
                }
                catch (ObjectDisposedException)
                {
                    return true;
                }
            }
        }

        private static ScaffoldingP2pOptions FastOptions()
        {
            return new ScaffoldingP2pOptions
            {
                PreferredScaffoldingPort = 0,
                ScanPollMilliseconds = 15,
                HostKeepaliveMilliseconds = 40,
                GuestTimeoutMilliseconds = 5000,
                PeerDiscoveryAttempts = 5,
                PeerDiscoveryIntervalMilliseconds = 15,
                PingVerificationAttempts = 10,
                PingVerificationIntervalMilliseconds = 15,
                GuestHeartbeatMilliseconds = 40,
                ClientTimeoutMilliseconds = 5000,
                AdvertiseClientManifest = true,
                LocalForwardPortAllocator = preferred => preferred,
            };
        }

        private sealed class FakeLanBridgeFactory : IMinecraftLanBridgeFactory
        {
            private readonly int _port;

            public FakeLanBridgeFactory(int port)
            {
                _port = port;
            }

            public IMinecraftLanScanner CreateScanner(string excludedMotd)
            {
                return new FakeScanner(_port);
            }

            public IMinecraftLanBroadcaster CreateBroadcaster(int port, string motd)
            {
                return new FakeBroadcaster(port);
            }

            public IMinecraftServerProbe CreateProbe()
            {
                return new FakeProbe();
            }

            private sealed class FakeScanner : IMinecraftLanScanner
            {
                private readonly int _port;

                public FakeScanner(int port)
                {
                    _port = port;
                }

                public IList<int> GetDetectedPorts()
                {
                    return new List<int> { _port };
                }

                public void Dispose()
                {
                }
            }

            private sealed class FakeBroadcaster : IMinecraftLanBroadcaster
            {
                public FakeBroadcaster(int port)
                {
                    Port = port;
                }

                public int Port { get; private set; }

                public void Dispose()
                {
                }
            }

            private sealed class FakeProbe : IMinecraftServerProbe
            {
                public Task<bool> IsReachableAsync(int port, CancellationToken cancellationToken)
                {
                    return Task.FromResult(true);
                }
            }
        }

        private sealed class FakeLoopbackEasyTierRuntime : IEasyTierRuntime
        {
            public int HostScaffoldingPort { get; private set; }

            public bool IsInstalled
            {
                get { return true; }
            }

            public Task InstallAsync(CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<IEasyTierInstance> StartHostAsync(EasyTierHostConfig config, CancellationToken cancellationToken)
            {
                HostScaffoldingPort = config.ScaffoldingPort;
                return Task.FromResult<IEasyTierInstance>(new FakeInstance(this));
            }

            public Task<IEasyTierInstance> StartGuestAsync(EasyTierGuestConfig config, CancellationToken cancellationToken)
            {
                return Task.FromResult<IEasyTierInstance>(new FakeInstance(this));
            }

            private sealed class FakeInstance : IEasyTierInstance
            {
                private readonly FakeLoopbackEasyTierRuntime _owner;
                private bool _alive = true;

                public FakeInstance(FakeLoopbackEasyTierRuntime owner)
                {
                    _owner = owner;
                }

                public bool IsAlive
                {
                    get { return _alive; }
                }

                public Task<IList<EasyTierPeer>> GetPeersAsync(CancellationToken cancellationToken)
                {
                    IList<EasyTierPeer> peers = new List<EasyTierPeer>
                    {
                        new EasyTierPeer
                        {
                            Hostname = "guest-local",
                            Ipv4 = IPAddress.Parse("10.144.144.2"),
                            IsLocal = true,
                            NatType = EasyTierNatType.FullCone,
                        },
                        new EasyTierPeer
                        {
                            Hostname = EasyTierProtocolHelpers.HostnamePrefix + _owner.HostScaffoldingPort,
                            Ipv4 = IPAddress.Parse("10.144.144.1"),
                            IsLocal = false,
                            NatType = EasyTierNatType.Restricted,
                        },
                    };
                    return Task.FromResult(peers);
                }

                public Task<bool> AddPortForwardsAsync(IList<EasyTierPortForward> forwards, CancellationToken cancellationToken)
                {
                    return Task.FromResult(true);
                }

                public void Dispose()
                {
                    _alive = false;
                }
            }
        }
    }
}
