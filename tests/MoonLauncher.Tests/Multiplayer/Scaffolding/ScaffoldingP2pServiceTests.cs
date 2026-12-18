using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public class ScaffoldingP2pServiceTests : IDisposable
    {
        private readonly string _dir;

        public ScaffoldingP2pServiceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-scaffolding-p2p-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [Fact]
        public async Task HostAndGuestConnectOverLoopbackAndExchangeClientManifest()
        {
            var network = new FakeLoopbackEasyTierRuntime();
            var hostLan = new FakeLanBridgeFactory(25565);
            var guestLan = new FakeLanBridgeFactory(25565);
            var hostIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "host"));
            var guestIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "guest"));

            using (var host = new ScaffoldingP2pService(network, hostLan, hostIds, Path.Combine(_dir, "host", "received"), "HostVendor", FastOptions(true)))
            using (var guest = new ScaffoldingP2pService(network, guestLan, guestIds, Path.Combine(_dir, "guest", "received"), "GuestVendor", FastOptions(true)))
            {
                await host.CreateRoomAsync("HostPlayer", CancellationToken.None);
                ScaffoldingStateSnapshot hostReady = await WaitForStateAsync(host, s => s.State == ScaffoldingSessionState.HostOk, 5000);
                Assert.False(string.IsNullOrWhiteSpace(hostReady.RoomCode));
                Assert.Single(hostReady.Profiles);
                Assert.Equal("HOST", hostReady.Profiles[0].Kind);

                byte[] manifestBytes = Encoding.UTF8.GetBytes("[{\"file_name\":\"sodium.jar\",\"name\":\"Sodium\",\"version\":\"0.6.0\"}]");
                var modList = new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = manifestBytes };
                await guest.JoinRoomAsync(hostReady.RoomCode, "GuestPlayer", modList, CancellationToken.None);

                ScaffoldingStateSnapshot guestReady = await WaitForStateAsync(guest, s => s.State == ScaffoldingSessionState.GuestOk, 5000);
                Assert.False(string.IsNullOrWhiteSpace(guestReady.DirectConnectAddress));
                Assert.Equal(ScaffoldingConnectionDifficulty.Simple, guestReady.Difficulty);

                ScaffoldingStateSnapshot hostWithManifest = await WaitForStateAsync(
                    host,
                    s => s.State == ScaffoldingSessionState.HostOk && s.Profiles.Count == 2 && s.Manifests.Count == 1,
                    5000);
                Assert.Equal("GuestPlayer", hostWithManifest.Profiles[1].Name);
                Assert.Equal("GUEST", hostWithManifest.Profiles[1].Kind);
                Assert.Equal("mod-list.json", hostWithManifest.Manifests[0].FileName);
                Assert.Equal(guestIds.GetOrCreateMachineId(), hostWithManifest.Manifests[0].MachineId);
                Assert.Equal(guestIds.GetOrCreateUserId(), hostWithManifest.Manifests[0].UserId);
                Assert.Equal(ScaffoldingManifestProtocol.ComputeSha256Hex(manifestBytes), hostWithManifest.Manifests[0].Sha256);

                string savedPath = Path.Combine(_dir, "host", "received", hostWithManifest.Manifests[0].SavedFile);
                Assert.True(File.Exists(savedPath));
                Assert.Equal(manifestBytes, File.ReadAllBytes(savedPath));

                ScaffoldingStateSnapshot guestWithHost = await WaitForStateAsync(
                    guest,
                    s => s.State == ScaffoldingSessionState.GuestOk && s.Profiles.Count == 2,
                    5000);
                Assert.Contains(guestWithHost.Profiles, p => p.Kind == "HOST" && p.Name == "HostPlayer");
                Assert.Contains(guestWithHost.Profiles, p => p.Kind == "LOCAL" && p.Name == "GuestPlayer");

                await guest.CloseRoomAsync(CancellationToken.None);
                await host.CloseRoomAsync(CancellationToken.None);
                Assert.Equal(ScaffoldingSessionState.Waiting, guest.CurrentState.State);
                Assert.Equal(ScaffoldingSessionState.Waiting, host.CurrentState.State);
            }
        }

        [Fact]
        public async Task GuestGracefullyDegradesWhenHostDoesNotAdvertiseClientManifest()
        {
            var network = new FakeLoopbackEasyTierRuntime();
            var hostLan = new FakeLanBridgeFactory(25565);
            var guestLan = new FakeLanBridgeFactory(25565);
            var hostIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "vanilla-host"));
            var guestIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "ml-guest"));

            using (var host = new ScaffoldingP2pService(network, hostLan, hostIds, Path.Combine(_dir, "vanilla-host", "received"), "Terracotta", FastOptions(false)))
            using (var guest = new ScaffoldingP2pService(network, guestLan, guestIds, Path.Combine(_dir, "ml-guest", "received"), "MoonLauncher", FastOptions(true)))
            {
                await host.CreateRoomAsync("VanillaHost", CancellationToken.None);
                ScaffoldingStateSnapshot hostReady = await WaitForStateAsync(host, s => s.State == ScaffoldingSessionState.HostOk, 5000);

                var modList = new ScaffoldingModListPayload
                {
                    FileName = "mod-list.json",
                    RawBytes = Encoding.UTF8.GetBytes("[{\"name\":\"Fabric API\"}]"),
                };
                await guest.JoinRoomAsync(hostReady.RoomCode, "Guest", modList, CancellationToken.None);

                ScaffoldingStateSnapshot guestReady = await WaitForStateAsync(
                    guest,
                    s => s.State == ScaffoldingSessionState.GuestOk && s.Profiles.Count == 2,
                    5000);
                Assert.Equal(ScaffoldingSessionState.GuestOk, guestReady.State);
                Assert.Empty(host.CurrentState.Manifests);
            }
        }

        [Fact]
        public async Task GuestReconnectsAfterTransientHeartbeatTimeout()
        {
            int pingCount = 0;
            var handlers = new List<KeyValuePair<string, ScaffoldingHandler>>
            {
                new KeyValuePair<string, ScaffoldingHandler>("c:ping", (body, ct) => Task.FromResult(ScaffoldingPacketResponse.Ok(body))),
                new KeyValuePair<string, ScaffoldingHandler>("c:player_ping", async (body, ct) =>
                {
                    int current = Interlocked.Increment(ref pingCount);
                    if (current == 2)
                    {
                        await Task.Delay(500, ct).ConfigureAwait(false);
                    }

                    return ScaffoldingPacketResponse.Ok(new byte[0]);
                }),
                new KeyValuePair<string, ScaffoldingHandler>("c:server_port", (body, ct) =>
                    Task.FromResult(ScaffoldingPacketResponse.Ok(new byte[] { 0x63, 0xDD }))),
                new KeyValuePair<string, ScaffoldingHandler>("c:player_profiles_list", (body, ct) =>
                    Task.FromResult(ScaffoldingPacketResponse.Ok(Encoding.UTF8.GetBytes(
                        "[{\"machine_id\":\"host-machine\",\"name\":\"Host\",\"vendor\":\"Test\",\"kind\":\"HOST\"}]")))),
            };

            using (var server = new ScaffoldingServer(handlers, 0))
            {
                var network = new FakeLoopbackEasyTierRuntime(server.Port);
                var options = FastOptions(false);
                options.GuestHeartbeatMilliseconds = 20;
                options.ClientTimeoutMilliseconds = 100;
                using (var guest = new ScaffoldingP2pService(
                    network,
                    new FakeLanBridgeFactory(25565),
                    new ScaffoldingIdentityStore(Path.Combine(_dir, "reconnect-guest")),
                    Path.Combine(_dir, "reconnect-guest", "received"),
                    "GuestVendor",
                    options))
                {
                    await guest.JoinRoomAsync(ScaffoldingRoomCode.Create().Code, "Guest", null, CancellationToken.None);
                    await WaitForStateAsync(guest, s => s.State == ScaffoldingSessionState.GuestOk, 5000);
                    await Task.Delay(800);

                    Assert.True(pingCount >= 3, "Guest did not reconnect after the heartbeat timeout.");
                    Assert.Equal(ScaffoldingSessionState.GuestOk, guest.CurrentState.State);
                }
            }
        }

        [Fact]
        public async Task HostRejectsUnregisteredGuestManifestAndEnforcesDeduplication()
        {
            var network = new FakeLoopbackEasyTierRuntime();
            var hostLan = new FakeLanBridgeFactory(25565);
            var hostIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "dedup-host"));

            using (var host = new ScaffoldingP2pService(network, hostLan, hostIds, Path.Combine(_dir, "dedup-host", "received"), "HostVendor", FastOptions(true)))
            {
                await host.CreateRoomAsync("Host", CancellationToken.None);
                await WaitForStateAsync(host, s => s.State == ScaffoldingSessionState.HostOk, 5000);

                string guestMachine = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
                string guestUser = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
                byte[] firstList = Encoding.UTF8.GetBytes("[{\"name\":\"ModA\"}]");
                byte[] secondList = Encoding.UTF8.GetBytes("[{\"name\":\"ModB\"}]");

                using (ScaffoldingClient client = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, network.HostScaffoldingPort, CancellationToken.None))
                {
                    byte[] unregisteredReq = ScaffoldingManifestProtocol.BuildRequest(
                        new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = firstList },
                        guestMachine,
                        guestUser);
                    ScaffoldingPacketResponse rejected = await client.SendRawAsync("moonlauncher", "client_manifest", unregisteredReq, CancellationToken.None);
                    Assert.False(rejected.IsOk);
                    Assert.Equal(ScaffoldingManifestProtocol.StatusUnregisteredGuest, rejected.Status);

                    byte[] pingBody = Encoding.UTF8.GetBytes("{\"machine_id\":\"" + guestMachine + "\",\"name\":\"Guest\",\"vendor\":\"Test\"}");
                    Assert.NotNull(await client.SendAsync("c", "player_ping", pingBody, CancellationToken.None));

                    ScaffoldingPacketResponse firstResp = await client.SendRawAsync("moonlauncher", "client_manifest", unregisteredReq, CancellationToken.None);
                    Assert.True(firstResp.IsOk);

                    byte[] secondReq = ScaffoldingManifestProtocol.BuildRequest(
                        new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = secondList },
                        guestMachine,
                        guestUser);
                    ScaffoldingPacketResponse secondResp = await client.SendRawAsync("moonlauncher", "client_manifest", secondReq, CancellationToken.None);
                    Assert.True(secondResp.IsOk);

                    Assert.Single(host.CurrentState.Manifests);
                    Assert.Equal(ScaffoldingManifestProtocol.ComputeSha256Hex(secondList), host.CurrentState.Manifests[0].Sha256);
                }
            }
        }

        [Fact]
        public async Task HostTransitionsToExceptionWhenMinecraftServerBecomesUnreachable()
        {
            var network = new FakeLoopbackEasyTierRuntime();
            var hostLan = new FakeLanBridgeFactory(25565);
            var hostIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "mc-lost-host"));

            using (var host = new ScaffoldingP2pService(network, hostLan, hostIds, Path.Combine(_dir, "mc-lost-host", "received"), "HostVendor", FastOptions(true)))
            {
                await host.CreateRoomAsync("Host", CancellationToken.None);
                await WaitForStateAsync(host, s => s.State == ScaffoldingSessionState.HostOk, 5000);

                hostLan.ServerReachable = false;
                ScaffoldingStateSnapshot failed = await WaitForStateAsync(host, s => s.State == ScaffoldingSessionState.Exception, 5000);
                Assert.Equal(ScaffoldingFailureKind.MinecraftServerLost, failed.FailureKind);
            }
        }

        [Fact]
        public void EasyTierHelpersParsePeersAndExtractZipBinaries()
        {
            string peersJson = "[{\"hostname\":\"local-node\",\"ipv4\":\"10.144.144.2/24\",\"cost\":\"Local\",\"nat_type\":\"FullCone\"},"
                + "{\"hostname\":\"scaffolding-mc-server-13448\",\"ipv4\":\"10.144.144.1\",\"cost\":\"p2p\",\"nat_type\":\"Restricted\"}]";
            IList<EasyTierPeer> peers = EasyTierProtocolHelpers.ParsePeersJson(peersJson);

            Assert.NotNull(peers);
            Assert.Equal(2, peers.Count);
            Assert.True(peers[0].IsLocal);
            Assert.Equal(EasyTierNatType.FullCone, peers[0].NatType);
            Assert.Equal(IPAddress.Parse("10.144.144.2"), peers[0].Ipv4);
            Assert.False(peers[1].IsLocal);
            int serverPort;
            Assert.True(EasyTierProtocolHelpers.TryParseScaffoldingServerPort(peers[1].Hostname, out serverPort));
            Assert.Equal(13448, serverPort);
            Assert.Equal(ScaffoldingConnectionDifficulty.Simple, EasyTierProtocolHelpers.CalculateDifficulty(peers[0].NatType, peers[1].NatType));

            string zipPath = Path.Combine(_dir, "easytier.zip");
            string extractDir = Path.Combine(_dir, "easytier-bin");
            string coreName = PlatformInfo.IsWindows ? "easytier-core.exe" : "easytier-core";
            string cliName = PlatformInfo.IsWindows ? "easytier-cli.exe" : "easytier-cli";
            using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                WriteZipEntry(zip, "easytier-nested/" + coreName, "core");
                WriteZipEntry(zip, "easytier-nested/" + cliName, "cli");
                WriteZipEntry(zip, "easytier-nested/Packet.dll", "packet");
                WriteZipEntry(zip, "easytier-nested/wintun.dll", "wintun");
                WriteZipEntry(zip, "easytier-nested/README.txt", "ignored");
            }

            EasyTierProcessRuntime.ExtractBinariesFromZip(zipPath, extractDir);
            Assert.True(File.Exists(Path.Combine(extractDir, coreName)));
            Assert.True(File.Exists(Path.Combine(extractDir, cliName)));
            if (PlatformInfo.IsWindows)
            {
                Assert.True(File.Exists(Path.Combine(extractDir, "Packet.dll")));
                Assert.True(File.Exists(Path.Combine(extractDir, "wintun.dll")));
            }

            Assert.False(File.Exists(Path.Combine(extractDir, "README.txt")));

            var runtime = new EasyTierProcessRuntime(null, null, extractDir);
            Assert.True(runtime.IsInstalled);

            string legacyDir = Path.Combine(_dir, "easytier-legacy");
            Directory.CreateDirectory(legacyDir);
            File.WriteAllText(Path.Combine(legacyDir, coreName), "core");
            File.WriteAllText(Path.Combine(legacyDir, cliName), "cli");
            var legacyRuntime = new EasyTierProcessRuntime(null, null, legacyDir);
            Assert.Equal(!PlatformInfo.IsWindows, legacyRuntime.IsInstalled);
        }

        [Fact]
        public void EasyTierConfigsSupportEditablePortForwards()
        {
            ScaffoldingRoomCode roomCode = ScaffoldingRoomCode.Create();
            string hostConfig = EasyTierProtocolHelpers.BuildHostConfig(new EasyTierHostConfig
            {
                RoomCode = roomCode,
                ScaffoldingPort = 13448,
                MinecraftPort = 25565,
            });
            string guestConfig = EasyTierProtocolHelpers.BuildGuestConfig(new EasyTierGuestConfig
            {
                RoomCode = roomCode,
                PublicNodes = new List<string> { "tcp://node.example:11010" },
            });

            Assert.Contains("hostname = \"scaffolding-mc-server-13448\"", hostConfig);
            Assert.Contains("ipv4 = \"10.144.144.1\"", hostConfig);
            Assert.Contains("tcp_whitelist = [\"13448\", \"25565\"]", hostConfig);
            Assert.Contains("network_name = \"" + roomCode.NetworkName + "\"", hostConfig);
            Assert.Contains("dhcp = true", guestConfig);
            Assert.Contains("tcp_whitelist = [\"0\"]", guestConfig);
            Assert.Contains("uri = \"tcp://node.example:11010\"", guestConfig);
            Assert.Contains("data_compress_algo = 1", guestConfig);
            Assert.DoesNotContain("--p2p-only", hostConfig);
            Assert.DoesNotContain("--p2p-only", guestConfig);
        }

        [Fact]
        public async Task HostRejectsOversizedPlayerPingAndDeletesReplacedManifestFile()
        {
            var network = new FakeLoopbackEasyTierRuntime();
            var hostLan = new FakeLanBridgeFactory(25565);
            var hostIds = new ScaffoldingIdentityStore(Path.Combine(_dir, "limit-host"));
            string receivedDir = Path.Combine(_dir, "limit-host", "received");

            using (var host = new ScaffoldingP2pService(network, hostLan, hostIds, receivedDir, "HostVendor", FastOptions(true)))
            {
                await host.CreateRoomAsync("Host", CancellationToken.None);
                await WaitForStateAsync(host, s => s.State == ScaffoldingSessionState.HostOk, 5000);

                using (ScaffoldingClient client = await ScaffoldingClient.ConnectAsync(IPAddress.Loopback, network.HostScaffoldingPort, CancellationToken.None))
                {
                    string longName = new string('a', 100);
                    byte[] badPing = Encoding.UTF8.GetBytes("{\"machine_id\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"name\":\"" + longName + "\",\"vendor\":\"Test\"}");
                    ScaffoldingPacketResponse badResp = await client.SendRawAsync("c", "player_ping", badPing, CancellationToken.None);
                    Assert.False(badResp.IsOk);

                    string guestMachine = "cccccccccccccccccccccccccccccccc";
                    string guestUser = "dddddddddddddddddddddddddddddddd";
                    byte[] okPing = Encoding.UTF8.GetBytes("{\"machine_id\":\"" + guestMachine + "\",\"name\":\"Guest\",\"vendor\":\"Test\"}");
                    Assert.NotNull(await client.SendAsync("c", "player_ping", okPing, CancellationToken.None));

                    byte[] firstReq = ScaffoldingManifestProtocol.BuildRequest(
                        new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[{\"name\":\"A\"}]") },
                        guestMachine,
                        guestUser);
                    Assert.True((await client.SendRawAsync("moonlauncher", "client_manifest", firstReq, CancellationToken.None)).IsOk);
                    string firstFile = host.CurrentState.Manifests[0].SavedFile;

                    byte[] secondReq = ScaffoldingManifestProtocol.BuildRequest(
                        new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[{\"name\":\"B\"}]") },
                        guestMachine,
                        guestUser);
                    Assert.True((await client.SendRawAsync("moonlauncher", "client_manifest", secondReq, CancellationToken.None)).IsOk);
                    string secondFile = host.CurrentState.Manifests[0].SavedFile;

                    Assert.NotEqual(firstFile, secondFile);
                    Assert.False(File.Exists(Path.Combine(receivedDir, firstFile)));
                    Assert.True(File.Exists(Path.Combine(receivedDir, secondFile)));
                }
            }
        }

        [Fact]
        public void EasyTierRejectsPlainHttpAndMismatchedSha256()
        {
            Assert.Throws<MultiplayerException>(() => EasyTierProcessRuntime.ValidateDownloadUrl("http://example.com/easytier.zip"));
            EasyTierProcessRuntime.ValidateDownloadUrl("https://github.com/EasyTier/EasyTier/releases/download/v2.4.5/easytier-windows-x86_64-v2.4.5.zip");

            string archive = Path.Combine(_dir, "check.zip");
            byte[] data = Encoding.UTF8.GetBytes("easytier-payload");
            File.WriteAllBytes(archive, data);
            string goodHash = ScaffoldingManifestProtocol.ComputeSha256Hex(data);
            EasyTierProcessRuntime.VerifyArchiveSha256(archive, goodHash);
            Assert.Throws<MultiplayerException>(() => EasyTierProcessRuntime.VerifyArchiveSha256(archive, new string('0', 64)));
        }

        private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName);
            using (var writer = new StreamWriter(entry.Open()))
            {
                writer.Write(content);
            }
        }

        private static ScaffoldingP2pOptions FastOptions(bool advertiseManifest)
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
                AdvertiseClientManifest = advertiseManifest,
                LocalForwardPortAllocator = preferred => preferred,
            };
        }

        private static async Task<ScaffoldingStateSnapshot> WaitForStateAsync(
            IScaffoldingP2pService service,
            Func<ScaffoldingStateSnapshot, bool> predicate,
            int timeoutMs)
        {
            var tcs = new TaskCompletionSource<ScaffoldingStateSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action<ScaffoldingStateSnapshot> handler = snapshot =>
            {
                if (predicate(snapshot))
                {
                    tcs.TrySetResult(snapshot);
                }
            };
            service.StateChanged += handler;
            try
            {
                ScaffoldingStateSnapshot current = service.CurrentState;
                if (predicate(current))
                {
                    return current;
                }

                Task completed = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false);
                Assert.True(completed == tcs.Task, "Timed out waiting for expected state; current state was " + service.CurrentState.State);
                return await tcs.Task.ConfigureAwait(false);
            }
            finally
            {
                service.StateChanged -= handler;
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private sealed class FakeLanBridgeFactory : IMinecraftLanBridgeFactory
        {
            private readonly int _port;

            public FakeLanBridgeFactory(int port)
            {
                _port = port;
                ServerReachable = true;
            }

            public volatile bool ServerReachable;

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
                return new FakeProbe(() => ServerReachable);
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
                private readonly Func<bool> _reachable;

                public FakeProbe(Func<bool> reachable)
                {
                    _reachable = reachable;
                }

                public Task<bool> IsReachableAsync(int port, CancellationToken cancellationToken)
                {
                    return Task.FromResult(_reachable());
                }
            }
        }

        private sealed class FakeLoopbackEasyTierRuntime : IEasyTierRuntime
        {
            public FakeLoopbackEasyTierRuntime(int hostScaffoldingPort = 0)
            {
                HostScaffoldingPort = hostScaffoldingPort;
            }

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
