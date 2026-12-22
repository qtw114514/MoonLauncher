using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Logging;
using MoonLauncher.Core.Platform;

namespace MoonLauncher.Core.Multiplayer.Scaffolding
{
    internal sealed class ScaffoldingP2pOptions
    {
        public int PreferredScaffoldingPort { get; set; }

        public int ScanPollMilliseconds { get; set; }

        public int HostKeepaliveMilliseconds { get; set; }

        public int GuestTimeoutMilliseconds { get; set; }

        public int PeerDiscoveryAttempts { get; set; }

        public int PeerDiscoveryIntervalMilliseconds { get; set; }

        public int PingVerificationAttempts { get; set; }

        public int PingVerificationIntervalMilliseconds { get; set; }

        public int GuestHeartbeatMilliseconds { get; set; }

        public int ClientTimeoutMilliseconds { get; set; }

        public bool AdvertiseClientManifest { get; set; }

        public Func<int, int> LocalForwardPortAllocator { get; set; }

        public static ScaffoldingP2pOptions CreateDefault()
        {
            return new ScaffoldingP2pOptions
            {
                PreferredScaffoldingPort = ScaffoldingServer.DefaultPort,
                ScanPollMilliseconds = 200,
                HostKeepaliveMilliseconds = 5000,
                GuestTimeoutMilliseconds = 10000,
                PeerDiscoveryAttempts = 5,
                PeerDiscoveryIntervalMilliseconds = 3000,
                PingVerificationAttempts = 60,
                PingVerificationIntervalMilliseconds = 4000,
                GuestHeartbeatMilliseconds = 5000,
                ClientTimeoutMilliseconds = 64000,
                AdvertiseClientManifest = true,
            };
        }
    }

    public sealed class ScaffoldingP2pService : IScaffoldingP2pService
    {
        private const string DefaultHostName = "MoonLauncher Host";
        private const string DefaultGuestName = "MoonLauncher Guest";
        private const string LanBroadcastMotd = "\u00a76\u00a7lMoonLauncher P2P Room";
        private static readonly byte[] PingFingerprint =
        {
            0x41, 0x57, 0x48, 0x44, 0x86, 0x37, 0x40, 0x59,
            0x57, 0x44, 0x92, 0x43, 0x96, 0x99, 0x85, 0x01,
        };
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly IEasyTierRuntime _easyTier;
        private readonly IMinecraftLanBridgeFactory _lanBridge;
        private readonly ScaffoldingIdentityStore _identityStore;
        private readonly string _receivedManifestsDir;
        private readonly string _vendor;
        private readonly ScaffoldingP2pOptions _options;
        private readonly object _gate = new object();

        private long _stateIndex;
        private long _generation;
        private ScaffoldingStateSnapshot _currentState;
        private CancellationTokenSource _sessionCts;
        private Task _sessionTask;
        private ScaffoldingServer _activeServer;
        private IEasyTierInstance _activeEasyTier;
        private IMinecraftLanScanner _activeScanner;
        private IMinecraftLanBroadcaster _activeBroadcaster;
        private int _hostMinecraftPort;
        private readonly List<HostGuestEntry> _hostProfiles = new List<HostGuestEntry>();
        private readonly List<ScaffoldingManifestRecord> _hostManifests = new List<ScaffoldingManifestRecord>();
        private bool _disposed;

        public ScaffoldingP2pService(IEasyTierRuntime easyTier)
            : this(
                easyTier,
                new DefaultMinecraftLanBridgeFactory(),
                new ScaffoldingIdentityStore(Path.Combine(AppPaths.ConfigDir, "p2p")),
                Path.Combine(AppPaths.ConfigDir, "p2p", "received-manifests"),
                BuildVendorString(),
                ScaffoldingP2pOptions.CreateDefault())
        {
        }

        internal ScaffoldingP2pService(
            IEasyTierRuntime easyTier,
            IMinecraftLanBridgeFactory lanBridge,
            ScaffoldingIdentityStore identityStore,
            string receivedManifestsDir,
            string vendor,
            ScaffoldingP2pOptions options)
        {
            if (easyTier == null)
            {
                throw new ArgumentNullException("easyTier");
            }

            if (lanBridge == null)
            {
                throw new ArgumentNullException("lanBridge");
            }

            if (identityStore == null)
            {
                throw new ArgumentNullException("identityStore");
            }

            if (string.IsNullOrWhiteSpace(receivedManifestsDir))
            {
                throw new ArgumentNullException("receivedManifestsDir");
            }

            _easyTier = easyTier;
            _lanBridge = lanBridge;
            _identityStore = identityStore;
            _receivedManifestsDir = Path.GetFullPath(receivedManifestsDir);
            _vendor = string.IsNullOrWhiteSpace(vendor) ? "MoonLauncher Scaffolding" : vendor;
            _options = options ?? ScaffoldingP2pOptions.CreateDefault();
            _currentState = BuildSnapshotLocked(
                ScaffoldingSessionState.Waiting,
                null,
                null,
                ScaffoldingFailureKind.None,
                ScaffoldingConnectionDifficulty.Unknown,
                null,
                null);
        }

        public bool IsInstalled
        {
            get { return _easyTier.IsInstalled; }
        }

        public ScaffoldingStateSnapshot CurrentState
        {
            get
            {
                lock (_gate)
                {
                    return _currentState;
                }
            }
        }

        public event Action<ScaffoldingStateSnapshot> StateChanged;

        public Task InstallAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return _easyTier.InstallAsync(cancellationToken);
        }

        public Task CreateRoomAsync(string playerName, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            if (!_easyTier.IsInstalled)
            {
                throw new MultiplayerException(MultiplayerError.Unsupported, L.MultiplayerUi.BackendUnavailable);
            }

            ScaffoldingRoomCode roomCode = ScaffoldingRoomCode.Create();
            string resolvedName = string.IsNullOrWhiteSpace(playerName) ? DefaultHostName : playerName.Trim();
            CancellationToken sessionToken;
            long generation;
            ScaffoldingStateSnapshot snapshot;

            lock (_gate)
            {
                StopSessionLocked();
                _generation++;
                generation = _generation;
                _sessionCts = new CancellationTokenSource();
                sessionToken = _sessionCts.Token;
                snapshot = TransitionLocked(
                    ScaffoldingSessionState.HostScanning,
                    null,
                    null,
                    ScaffoldingFailureKind.None,
                    ScaffoldingConnectionDifficulty.Unknown,
                    null,
                    null);
                _sessionTask = Task.Run(() => RunHostAsync(generation, roomCode, resolvedName, sessionToken));
            }

            RaiseStateChanged(snapshot);
            return Task.CompletedTask;
        }

        public Task JoinRoomAsync(string roomCode, string playerName, ScaffoldingModListPayload modList, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            if (!_easyTier.IsInstalled)
            {
                throw new MultiplayerException(MultiplayerError.Unsupported, L.MultiplayerUi.BackendUnavailable);
            }

            ScaffoldingRoomCode parsed;
            if (!ScaffoldingRoomCode.TryParse(roomCode, out parsed))
            {
                throw new MultiplayerException(MultiplayerError.InvalidRequest, L.MultiplayerUi.InvalidInvite);
            }

            string resolvedName = string.IsNullOrWhiteSpace(playerName) ? DefaultGuestName : playerName.Trim();
            CancellationToken sessionToken;
            long generation;
            ScaffoldingStateSnapshot snapshot;

            lock (_gate)
            {
                StopSessionLocked();
                _generation++;
                generation = _generation;
                _sessionCts = new CancellationTokenSource();
                sessionToken = _sessionCts.Token;
                snapshot = TransitionLocked(
                    ScaffoldingSessionState.GuestConnecting,
                    parsed.Code,
                    null,
                    ScaffoldingFailureKind.None,
                    ScaffoldingConnectionDifficulty.Unknown,
                    null,
                    null);
                _sessionTask = Task.Run(() => RunGuestAsync(generation, parsed, resolvedName, modList, sessionToken));
            }

            RaiseStateChanged(snapshot);
            return Task.CompletedTask;
        }

        public async Task CloseRoomAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            Task previous;
            ActiveSessionResources detached;
            ScaffoldingStateSnapshot snapshot;
            lock (_gate)
            {
                previous = _sessionTask;
                _generation++;
                detached = DetachSessionLocked();
                snapshot = TransitionLocked(
                    ScaffoldingSessionState.Waiting,
                    null,
                    null,
                    ScaffoldingFailureKind.None,
                    ScaffoldingConnectionDifficulty.Unknown,
                    null,
                    null);
            }

            RaiseStateChanged(snapshot);
            Task disposeTask = Task.Run(() => detached.Dispose());
            await AwaitSessionQuietlyAsync(disposeTask, cancellationToken).ConfigureAwait(false);
            await AwaitSessionQuietlyAsync(previous, cancellationToken).ConfigureAwait(false);
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            if (_disposed)
            {
                return Task.CompletedTask;
            }

            return CloseRoomAsync(cancellationToken);
        }

        private async Task RunHostAsync(long generation, ScaffoldingRoomCode roomCode, string playerName, CancellationToken ct)
        {
            try
            {
                IMinecraftLanScanner scanner = _lanBridge.CreateScanner(LanBroadcastMotd);
                lock (_gate)
                {
                    if (!IsCurrentLocked(generation, ct))
                    {
                        scanner.Dispose();
                        return;
                    }

                    _activeScanner = scanner;
                }

                int mcPort = 0;
                while (!ct.IsCancellationRequested)
                {
                    IList<int> detected = scanner.GetDetectedPorts();
                    if (detected != null && detected.Count > 0)
                    {
                        mcPort = detected[0];
                        break;
                    }

                    await Task.Delay(_options.ScanPollMilliseconds, ct).ConfigureAwait(false);
                }

                if (mcPort <= 0 || ct.IsCancellationRequested)
                {
                    return;
                }

                lock (_gate)
                {
                    if (_activeScanner == scanner)
                    {
                        _activeScanner = null;
                    }
                }

                scanner.Dispose();

                UpdateIfCurrent(
                    generation,
                    ScaffoldingSessionState.HostStarting,
                    roomCode.Code,
                    null,
                    ScaffoldingFailureKind.None,
                    ScaffoldingConnectionDifficulty.Unknown,
                    null,
                    null);

                string hostMachineId = _identityStore.GetOrCreateMachineId();
                var handlers = BuildHostHandlers(generation, hostMachineId);
                var server = new ScaffoldingServer(handlers, _options.PreferredScaffoldingPort);
                IEasyTierInstance easytier;
                try
                {
                    easytier = await _easyTier.StartHostAsync(new EasyTierHostConfig
                    {
                        RoomCode = roomCode,
                        ScaffoldingPort = server.Port,
                        MinecraftPort = mcPort,
                    }, ct).ConfigureAwait(false);
                }
                catch
                {
                    server.Dispose();
                    throw;
                }

                ScaffoldingStateSnapshot readySnapshot = null;
                lock (_gate)
                {
                    if (!IsCurrentLocked(generation, ct))
                    {
                        easytier.Dispose();
                        server.Dispose();
                        return;
                    }

                    _activeServer = server;
                    _activeEasyTier = easytier;
                    _hostMinecraftPort = mcPort;
                    _hostProfiles.Clear();
                    _hostManifests.Clear();
                    _hostProfiles.Add(new HostGuestEntry
                    {
                        LastSeenUtc = DateTime.UtcNow,
                        Profile = new ScaffoldingProfile
                        {
                            MachineId = hostMachineId,
                            Name = playerName,
                            Vendor = _vendor,
                            Kind = "HOST",
                        },
                    });
                    readySnapshot = TransitionLocked(
                        ScaffoldingSessionState.HostOk,
                        roomCode.Code,
                        null,
                        ScaffoldingFailureKind.None,
                        ScaffoldingConnectionDifficulty.Unknown,
                        CopyHostProfilesLocked(),
                        CopyHostManifestsLocked());
                }

                RaiseStateChanged(readySnapshot);

                IMinecraftServerProbe probe = _lanBridge.CreateProbe();
                int failedChecks = 0;
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(_options.HostKeepaliveMilliseconds, ct).ConfigureAwait(false);
                    bool reachable = await probe.IsReachableAsync(mcPort, ct).ConfigureAwait(false);
                    if (reachable)
                    {
                        failedChecks = 0;
                    }
                    else
                    {
                        failedChecks++;
                        if (failedChecks >= 3)
                        {
                            FailSession(generation, ScaffoldingFailureKind.MinecraftServerLost);
                            return;
                        }
                    }

                    ScaffoldingStateSnapshot updated = null;
                    bool crashed = false;
                    lock (_gate)
                    {
                        if (!IsCurrentLocked(generation, ct))
                        {
                            return;
                        }

                        if (_activeEasyTier == null || !_activeEasyTier.IsAlive)
                        {
                            crashed = true;
                        }
                        else
                        {
                            DateTime cutoff = DateTime.UtcNow.AddMilliseconds(-_options.GuestTimeoutMilliseconds);
                            bool removed = false;
                            List<string> filesToDelete = null;
                            for (int i = _hostProfiles.Count - 1; i >= 1; i--)
                            {
                                if (_hostProfiles[i].LastSeenUtc <= cutoff)
                                {
                                    string evictedMachineId = _hostProfiles[i].Profile.MachineId;
                                    _hostProfiles.RemoveAt(i);
                                    RemoveHostManifestLocked(evictedMachineId, ref filesToDelete);
                                    removed = true;
                                }
                            }

                            if (removed)
                            {
                                updated = TransitionLocked(
                                    ScaffoldingSessionState.HostOk,
                                    roomCode.Code,
                                    null,
                                    ScaffoldingFailureKind.None,
                                    ScaffoldingConnectionDifficulty.Unknown,
                                    CopyHostProfilesLocked(),
                                    CopyHostManifestsLocked());
                            }

                            if (filesToDelete != null)
                            {
                                DeleteManifestFiles(filesToDelete);
                            }
                        }
                    }

                    if (crashed)
                    {
                        FailSession(generation, ScaffoldingFailureKind.HostNetworkCrash);
                        return;
                    }

                    if (updated != null)
                    {
                        RaiseStateChanged(updated);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("scaffolding host failed: " + ex.Message);
                FailSession(generation, ScaffoldingFailureKind.HostNetworkCrash);
            }
        }

        private async Task RunGuestAsync(
            long generation,
            ScaffoldingRoomCode roomCode,
            string playerName,
            ScaffoldingModListPayload modList,
            CancellationToken ct)
        {
            ScaffoldingClient session = null;
            try
            {
                IEasyTierInstance easytier = await _easyTier.StartGuestAsync(new EasyTierGuestConfig
                {
                    RoomCode = roomCode,
                }, ct).ConfigureAwait(false);

                ScaffoldingStateSnapshot startingSnapshot = null;
                lock (_gate)
                {
                    if (!IsCurrentLocked(generation, ct))
                    {
                        easytier.Dispose();
                        return;
                    }

                    _activeEasyTier = easytier;
                    startingSnapshot = TransitionLocked(
                        ScaffoldingSessionState.GuestStarting,
                        roomCode.Code,
                        null,
                        ScaffoldingFailureKind.None,
                        ScaffoldingConnectionDifficulty.Unknown,
                        null,
                        null);
                }

                RaiseStateChanged(startingSnapshot);

                IPAddress hostIp = null;
                int localScaffoldingPort = 0;
                ScaffoldingConnectionDifficulty difficulty = ScaffoldingConnectionDifficulty.Unknown;
                for (int attempt = 0; attempt < _options.PeerDiscoveryAttempts; attempt++)
                {
                    await Task.Delay(_options.PeerDiscoveryIntervalMilliseconds, ct).ConfigureAwait(false);
                    if (!easytier.IsAlive)
                    {
                        FailSession(generation, ScaffoldingFailureKind.GuestNetworkCrash);
                        return;
                    }

                    IList<EasyTierPeer> peers = await easytier.GetPeersAsync(ct).ConfigureAwait(false);
                    if (peers == null || peers.Count == 0)
                    {
                        continue;
                    }

                    EasyTierPeer localPeer = null;
                    EasyTierPeer hostPeer = null;
                    int remoteScaffoldingPort = 0;
                    for (int i = 0; i < peers.Count; i++)
                    {
                        EasyTierPeer peer = peers[i];
                        if (peer.IsLocal)
                        {
                            localPeer = peer;
                        }
                        else if (peer.Ipv4 != null)
                        {
                            int candidatePort;
                            if (EasyTierProtocolHelpers.TryParseScaffoldingServerPort(peer.Hostname, out candidatePort))
                            {
                                hostPeer = peer;
                                remoteScaffoldingPort = candidatePort;
                            }
                        }
                    }

                    if (localPeer == null || hostPeer == null)
                    {
                        continue;
                    }

                    localScaffoldingPort = AllocateLocalPort(remoteScaffoldingPort, false);
                    bool forwarded = await easytier.AddPortForwardsAsync(new List<EasyTierPortForward>
                    {
                        new EasyTierPortForward
                        {
                            Protocol = "tcp",
                            LocalEndpoint = "127.0.0.1:" + localScaffoldingPort.ToString(CultureInfo.InvariantCulture),
                            RemoteEndpoint = hostPeer.Ipv4.ToString() + ":" + remoteScaffoldingPort.ToString(CultureInfo.InvariantCulture),
                        },
                    }, ct).ConfigureAwait(false);
                    if (!forwarded)
                    {
                        FailSession(generation, ScaffoldingFailureKind.GuestNetworkCrash);
                        return;
                    }

                    hostIp = hostPeer.Ipv4;
                    difficulty = EasyTierProtocolHelpers.CalculateDifficulty(localPeer.NatType, hostPeer.NatType);
                    UpdateIfCurrent(
                        generation,
                        ScaffoldingSessionState.GuestStarting,
                        roomCode.Code,
                        null,
                        ScaffoldingFailureKind.None,
                        difficulty,
                        null,
                        null);
                    break;
                }

                if (hostIp == null || localScaffoldingPort == 0)
                {
                    FailSession(generation, ScaffoldingFailureKind.HostUnreachable);
                    return;
                }

                for (int attempt = 0; attempt < _options.PingVerificationAttempts; attempt++)
                {
                    await Task.Delay(_options.PingVerificationIntervalMilliseconds, ct).ConfigureAwait(false);
                    if (!easytier.IsAlive)
                    {
                        FailSession(generation, ScaffoldingFailureKind.GuestNetworkCrash);
                        return;
                    }

                    ScaffoldingClient candidate = null;
                    try
                    {
                        candidate = await ScaffoldingClient.ConnectAsync(
                            IPAddress.Loopback,
                            localScaffoldingPort,
                            ct,
                            _options.ClientTimeoutMilliseconds).ConfigureAwait(false);
                        byte[] pong = await candidate.SendAsync("c", "ping", PingFingerprint, ct).ConfigureAwait(false);
                        if (BytesEqual(pong, PingFingerprint))
                        {
                            session = candidate;
                            candidate = null;
                            break;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                    }
                    finally
                    {
                        if (candidate != null)
                        {
                            candidate.Dispose();
                        }
                    }
                }

                if (session == null)
                {
                    FailSession(generation, ScaffoldingFailureKind.HostUnreachable);
                    return;
                }

                string localMachineId = _identityStore.GetOrCreateMachineId();
                string localUserId = _identityStore.GetOrCreateUserId();
                var localProfile = new ScaffoldingProfile
                {
                    MachineId = localMachineId,
                    Name = playerName,
                    Vendor = _vendor,
                    Kind = "LOCAL",
                };

                byte[] pingBody = EncodePlayerPing(localProfile);
                byte[] pingResult = await session.SendAsync("c", "player_ping", pingBody, ct).ConfigureAwait(false);
                if (pingResult == null)
                {
                    FailSession(generation, ScaffoldingFailureKind.HostUnreachable);
                    return;
                }

                byte[] protocolsData = await session.SendAsync("c", "protocols", new byte[0], ct).ConfigureAwait(false);
                if (protocolsData == null)
                {
                    FailSession(generation, ScaffoldingFailureKind.HostUnreachable);
                    return;
                }

                bool supportsManifest = ScaffoldingManifestProtocol.ProtocolsContainClientManifest(protocolsData);
                byte[] portData = await session.SendAsync("c", "server_port", new byte[0], ct).ConfigureAwait(false);
                if (portData == null || portData.Length != 2)
                {
                    FailSession(generation, ScaffoldingFailureKind.HostUnreachable);
                    return;
                }

                int remoteMcPort = ScaffoldingFrameCodec.ReadUInt16BigEndian(portData, 0);
                int localMcPort = AllocateLocalPort(remoteMcPort, true);
                string remoteMcEndpoint = hostIp.ToString() + ":" + remoteMcPort.ToString(CultureInfo.InvariantCulture);
                string localV4 = "127.0.0.1:" + localMcPort.ToString(CultureInfo.InvariantCulture);
                string localV6 = "[::1]:" + localMcPort.ToString(CultureInfo.InvariantCulture);
                bool mcForwarded = await easytier.AddPortForwardsAsync(new List<EasyTierPortForward>
                {
                    new EasyTierPortForward { Protocol = "tcp", LocalEndpoint = localV4, RemoteEndpoint = remoteMcEndpoint },
                    new EasyTierPortForward { Protocol = "udp", LocalEndpoint = localV4, RemoteEndpoint = remoteMcEndpoint },
                    new EasyTierPortForward { Protocol = "tcp", LocalEndpoint = localV6, RemoteEndpoint = remoteMcEndpoint },
                    new EasyTierPortForward { Protocol = "udp", LocalEndpoint = localV6, RemoteEndpoint = remoteMcEndpoint },
                }, ct).ConfigureAwait(false);
                if (!mcForwarded)
                {
                    FailSession(generation, ScaffoldingFailureKind.GuestNetworkCrash);
                    return;
                }

                IMinecraftServerProbe probe = _lanBridge.CreateProbe();
                for (int i = 0; i < 8; i++)
                {
                    if (await probe.IsReachableAsync(localMcPort, ct).ConfigureAwait(false))
                    {
                        break;
                    }
                }

                IMinecraftLanBroadcaster broadcaster = _lanBridge.CreateBroadcaster(localMcPort, LanBroadcastMotd);
                string directAddress = localMcPort == 25565
                    ? "127.0.0.1"
                    : "127.0.0.1:" + localMcPort.ToString(CultureInfo.InvariantCulture);

                var guestProfiles = new List<ScaffoldingProfile> { localProfile };
                ScaffoldingStateSnapshot guestReady = null;
                lock (_gate)
                {
                    if (!IsCurrentLocked(generation, ct))
                    {
                        broadcaster.Dispose();
                        return;
                    }

                    _activeBroadcaster = broadcaster;
                    guestReady = TransitionLocked(
                        ScaffoldingSessionState.GuestOk,
                        roomCode.Code,
                        directAddress,
                        ScaffoldingFailureKind.None,
                        difficulty,
                        CloneProfiles(guestProfiles),
                        null);
                }

                RaiseStateChanged(guestReady);

                if (supportsManifest && modList != null)
                {
                    Task ignoredUpload = Task.Run(() => UploadManifestAsync(localScaffoldingPort, modList, localMachineId, localUserId, ct));
                }

                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(_options.GuestHeartbeatMilliseconds, ct).ConfigureAwait(false);
                    byte[] heartbeatResult = await session.SendAsync("c", "player_ping", pingBody, ct).ConfigureAwait(false);
                    byte[] profilesPayload = heartbeatResult == null
                        ? null
                        : await session.SendAsync("c", "player_profiles_list", new byte[0], ct).ConfigureAwait(false);
                    if (heartbeatResult == null || profilesPayload == null)
                    {
                        session.Dispose();
                        session = await ReconnectGuestSessionAsync(localScaffoldingPort, pingBody, ct).ConfigureAwait(false);
                        if (session == null)
                        {
                            FailSession(generation, ScaffoldingFailureKind.HostDisconnected);
                            return;
                        }

                        continue;
                    }

                    if (!easytier.IsAlive)
                    {
                        FailSession(generation, ScaffoldingFailureKind.GuestNetworkCrash);
                        return;
                    }

                    List<ScaffoldingProfile> parsedProfiles = ParseServerProfiles(profilesPayload, localMachineId, localProfile);
                    if (parsedProfiles == null)
                    {
                        FailSession(generation, ScaffoldingFailureKind.InvalidProtocolResponse);
                        return;
                    }

                    if (!ProfilesEqual(guestProfiles, parsedProfiles))
                    {
                        guestProfiles = parsedProfiles;
                        UpdateIfCurrent(
                            generation,
                            ScaffoldingSessionState.GuestOk,
                            roomCode.Code,
                            directAddress,
                            ScaffoldingFailureKind.None,
                            difficulty,
                            CloneProfiles(guestProfiles),
                            null);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("scaffolding guest failed: " + ex.Message);
                FailSession(generation, ScaffoldingFailureKind.HostUnreachable);
            }
            finally
            {
                if (session != null)
                {
                    session.Dispose();
                }
            }
        }

        private async Task<ScaffoldingClient> ReconnectGuestSessionAsync(
            int localScaffoldingPort,
            byte[] pingBody,
            CancellationToken ct)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                ScaffoldingClient candidate = null;
                try
                {
                    candidate = await ScaffoldingClient.ConnectAsync(
                        IPAddress.Loopback,
                        localScaffoldingPort,
                        ct,
                        _options.ClientTimeoutMilliseconds).ConfigureAwait(false);
                    byte[] pong = await candidate.SendAsync("c", "ping", PingFingerprint, ct).ConfigureAwait(false);
                    byte[] pingResult = BytesEqual(pong, PingFingerprint)
                        ? await candidate.SendAsync("c", "player_ping", pingBody, ct).ConfigureAwait(false)
                        : null;
                    if (pingResult != null)
                    {
                        ScaffoldingClient connected = candidate;
                        candidate = null;
                        return connected;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                }
                finally
                {
                    if (candidate != null)
                    {
                        candidate.Dispose();
                    }
                }

                if (attempt < 2)
                {
                    await Task.Delay(500, ct).ConfigureAwait(false);
                }
            }

            return null;
        }

        private async Task UploadManifestAsync(
            int localScaffoldingPort,
            ScaffoldingModListPayload modList,
            string machineId,
            string userId,
            CancellationToken ct)
        {
            try
            {
                byte[] request = ScaffoldingManifestProtocol.BuildRequest(modList, machineId, userId);
                using (ScaffoldingClient uploadClient = await ScaffoldingClient.ConnectAsync(
                    IPAddress.Loopback,
                    localScaffoldingPort,
                    ct,
                    _options.ClientTimeoutMilliseconds).ConfigureAwait(false))
                {
                    ScaffoldingPacketResponse response = await uploadClient.SendRawAsync(
                        ScaffoldingManifestProtocol.Namespace,
                        ScaffoldingManifestProtocol.PathName,
                        request,
                        ct).ConfigureAwait(false);
                    if (response == null)
                    {
                        Log.Warn("manifest upload session closed before receiving response");
                    }
                    else if (response.IsOk)
                    {
                        Log.Info("manifest uploaded successfully");
                    }
                    else
                    {
                        string reason = Encoding.UTF8.GetString(response.Data);
                        Log.Warn("manifest upload rejected (" + response.Status.ToString(CultureInfo.InvariantCulture) + "): " + reason);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.Warn("manifest upload failed: " + ex.Message);
            }
        }

        private List<KeyValuePair<string, ScaffoldingHandler>> BuildHostHandlers(long generation, string hostMachineId)
        {
            var handlers = new List<KeyValuePair<string, ScaffoldingHandler>>
            {
                new KeyValuePair<string, ScaffoldingHandler>(
                    "c:ping",
                    (body, ct) => Task.FromResult(ScaffoldingPacketResponse.Ok(body))),
                new KeyValuePair<string, ScaffoldingHandler>(
                    "c:server_port",
                    (body, ct) => Task.FromResult(HandleServerPort(generation))),
                new KeyValuePair<string, ScaffoldingHandler>(
                    "c:player_ping",
                    (body, ct) => Task.FromResult(HandlePlayerPing(generation, hostMachineId, body))),
                new KeyValuePair<string, ScaffoldingHandler>(
                    "c:player_profiles_list",
                    (body, ct) => Task.FromResult(HandlePlayerProfilesList(generation))),
            };

            if (_options.AdvertiseClientManifest)
            {
                handlers.Add(new KeyValuePair<string, ScaffoldingHandler>(
                    ScaffoldingManifestProtocol.FullName,
                    (body, ct) => Task.FromResult(HandleClientManifest(generation, body))));
            }

            return handlers;
        }

        private ScaffoldingPacketResponse HandleServerPort(long generation)
        {
            lock (_gate)
            {
                if (_generation != generation
                    || _currentState.State != ScaffoldingSessionState.HostOk
                    || _hostMinecraftPort <= 0)
                {
                    return ScaffoldingPacketResponse.Fail(32, new byte[0]);
                }

                return ScaffoldingPacketResponse.Ok(ScaffoldingFrameCodec.WriteUInt16BigEndian((ushort)_hostMinecraftPort));
            }
        }

        private ScaffoldingPacketResponse HandlePlayerPing(long generation, string hostMachineId, byte[] body)
        {
            JNode parsed;
            try
            {
                parsed = JNode.Parse(Encoding.UTF8.GetString(body ?? new byte[0]));
            }
            catch (FormatException)
            {
                return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "Invalid player_ping JSON.");
            }

            if (parsed == null || parsed.Type != JNodeType.Object)
            {
                return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "Invalid player_ping payload.");
            }

            string name = OptionalString(parsed["name"]);
            string machineId = OptionalString(parsed["machine_id"]);
            string vendor = OptionalString(parsed["vendor"]);
            if (name == null || machineId == null || vendor == null)
            {
                return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "Missing player_ping fields.");
            }

            if (name.Length > MaxProfileNameChars || machineId.Length > MaxMachineIdChars || vendor.Length > MaxVendorChars)
            {
                return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "player_ping field exceeds length limit.");
            }

            ScaffoldingStateSnapshot snapshot = null;
            lock (_gate)
            {
                if (_generation != generation || _currentState.State != ScaffoldingSessionState.HostOk)
                {
                    return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "Host is not ready.");
                }

                if (string.Equals(machineId, hostMachineId, StringComparison.Ordinal))
                {
                    return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "machine_id conflicts with host.");
                }

                int existing = -1;
                for (int i = 1; i < _hostProfiles.Count; i++)
                {
                    if (string.Equals(_hostProfiles[i].Profile.MachineId, machineId, StringComparison.Ordinal))
                    {
                        existing = i;
                        break;
                    }
                }

                if (existing >= 1)
                {
                    _hostProfiles[existing].LastSeenUtc = DateTime.UtcNow;
                    if (!string.Equals(_hostProfiles[existing].Profile.Name, name, StringComparison.Ordinal))
                    {
                        _hostProfiles[existing].Profile.Name = name;
                        snapshot = TransitionLocked(
                            ScaffoldingSessionState.HostOk,
                            _currentState.RoomCode,
                            null,
                            ScaffoldingFailureKind.None,
                            ScaffoldingConnectionDifficulty.Unknown,
                            CopyHostProfilesLocked(),
                            CopyHostManifestsLocked());
                    }
                }
                else
                {
                    if (_hostProfiles.Count - 1 >= MaxGuestsPerRoom)
                    {
                        return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "Room player limit reached.");
                    }

                    _hostProfiles.Add(new HostGuestEntry
                    {
                        LastSeenUtc = DateTime.UtcNow,
                        Profile = new ScaffoldingProfile
                        {
                            MachineId = machineId,
                            Name = name,
                            Vendor = vendor,
                            Kind = "GUEST",
                        },
                    });
                    snapshot = TransitionLocked(
                        ScaffoldingSessionState.HostOk,
                        _currentState.RoomCode,
                        null,
                        ScaffoldingFailureKind.None,
                        ScaffoldingConnectionDifficulty.Unknown,
                        CopyHostProfilesLocked(),
                        CopyHostManifestsLocked());
                }
            }

            if (snapshot != null)
            {
                RaiseStateChanged(snapshot);
            }

            return ScaffoldingPacketResponse.Ok(new byte[0]);
        }

        private ScaffoldingPacketResponse HandlePlayerProfilesList(long generation)
        {
            JNode array = JNode.CreateArray();
            lock (_gate)
            {
                if (_generation != generation || _currentState.State != ScaffoldingSessionState.HostOk)
                {
                    return ScaffoldingPacketResponse.FailText(ScaffoldingFrameCodec.StatusUnknownError, "Host is not ready.");
                }

                for (int i = 0; i < _hostProfiles.Count; i++)
                {
                    ScaffoldingProfile profile = _hostProfiles[i].Profile;
                    JNode item = JNode.CreateObject();
                    item["name"] = JNode.CreateString(profile.Name);
                    item["machine_id"] = JNode.CreateString(profile.MachineId);
                    item["vendor"] = JNode.CreateString(profile.Vendor);
                    item["kind"] = JNode.CreateString(profile.Kind);
                    array.Add(item);
                }
            }

            return ScaffoldingPacketResponse.Ok(Utf8NoBom.GetBytes(array.Serialize()));
        }

        private ScaffoldingPacketResponse HandleClientManifest(long generation, byte[] body)
        {
            ManifestParseResult parsed = ScaffoldingManifestProtocol.ParseRequest(body);
            if (!parsed.IsSuccess)
            {
                return ScaffoldingPacketResponse.FailText(parsed.ErrorStatus, parsed.ErrorMessage);
            }

            bool isRegisteredGuest;
            lock (_gate)
            {
                isRegisteredGuest = _generation == generation
                    && _currentState.State == ScaffoldingSessionState.HostOk
                    && IsRegisteredGuestLocked(parsed.Manifest.MachineId);
            }

            if (!isRegisteredGuest)
            {
                return ScaffoldingPacketResponse.FailText(
                    ScaffoldingManifestProtocol.StatusUnregisteredGuest,
                    "machine_id is not a registered guest.");
            }

            ScaffoldingManifestRecord saved;
            try
            {
                saved = ScaffoldingManifestProtocol.SaveManifest(parsed.Manifest, _receivedManifestsDir);
            }
            catch (Exception ex)
            {
                Log.Warn("save received manifest failed: " + ex.Message);
                return ScaffoldingPacketResponse.FailText(
                    ScaffoldingFrameCodec.StatusUnknownError,
                    "Unable to save client manifest.");
            }

            ScaffoldingStateSnapshot snapshot;
            lock (_gate)
            {
                if (_generation != generation || _currentState.State != ScaffoldingSessionState.HostOk)
                {
                    TryDeleteManifestFile(saved.SavedFile);
                    return ScaffoldingPacketResponse.FailText(
                        ScaffoldingFrameCodec.StatusUnknownError,
                        "Host is no longer available.");
                }

                UpsertHostManifestLocked(saved);
                snapshot = TransitionLocked(
                    ScaffoldingSessionState.HostOk,
                    _currentState.RoomCode,
                    null,
                    ScaffoldingFailureKind.None,
                    ScaffoldingConnectionDifficulty.Unknown,
                    CopyHostProfilesLocked(),
                    CopyHostManifestsLocked());
            }

            RaiseStateChanged(snapshot);
            return ScaffoldingPacketResponse.Ok(Encoding.UTF8.GetBytes("Manifest received."));
        }

        private bool IsRegisteredGuestLocked(string machineId)
        {
            for (int i = 1; i < _hostProfiles.Count; i++)
            {
                if (string.Equals(_hostProfiles[i].Profile.MachineId, machineId, StringComparison.Ordinal)
                    && string.Equals(_hostProfiles[i].Profile.Kind, "GUEST", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private const int MaxGuestsPerRoom = 64;
        private const int MaxProfileNameChars = 64;
        private const int MaxMachineIdChars = 128;
        private const int MaxVendorChars = 128;

        private void UpsertHostManifestLocked(ScaffoldingManifestRecord record)
        {
            for (int i = 0; i < _hostManifests.Count; i++)
            {
                if (string.Equals(_hostManifests[i].MachineId, record.MachineId, StringComparison.Ordinal))
                {
                    string replacedFile = _hostManifests[i].SavedFile;
                    _hostManifests[i] = record;
                    if (!string.Equals(replacedFile, record.SavedFile, StringComparison.Ordinal))
                    {
                        TryDeleteManifestFile(replacedFile);
                    }

                    return;
                }
            }

            if (_hostManifests.Count >= ScaffoldingManifestProtocol.MaxStoredManifestsPerRoom)
            {
                string evictedFile = _hostManifests[0].SavedFile;
                _hostManifests.RemoveAt(0);
                TryDeleteManifestFile(evictedFile);
            }

            _hostManifests.Add(record);
        }

        private void RemoveHostManifestLocked(string machineId, ref List<string> filesToDelete)
        {
            for (int i = _hostManifests.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_hostManifests[i].MachineId, machineId, StringComparison.Ordinal))
                {
                    if (filesToDelete == null)
                    {
                        filesToDelete = new List<string>();
                    }

                    filesToDelete.Add(_hostManifests[i].SavedFile);
                    _hostManifests.RemoveAt(i);
                }
            }
        }

        private void DeleteManifestFiles(List<string> savedFiles)
        {
            for (int i = 0; i < savedFiles.Count; i++)
            {
                TryDeleteManifestFile(savedFiles[i]);
            }
        }

        private void TryDeleteManifestFile(string savedFile)
        {
            if (string.IsNullOrEmpty(savedFile)
                || string.IsNullOrEmpty(_receivedManifestsDir)
                || savedFile.IndexOf('/') >= 0
                || savedFile.IndexOf('\\') >= 0
                || savedFile.IndexOf("..", StringComparison.Ordinal) >= 0)
            {
                return;
            }

            TryDeleteFileInDirectory(savedFile);
            if (savedFile.EndsWith(".json", StringComparison.Ordinal))
            {
                string metaFile = savedFile.Substring(0, savedFile.Length - ".json".Length) + ".meta.json";
                TryDeleteFileInDirectory(metaFile);
            }
        }

        private void TryDeleteFileInDirectory(string fileName)
        {
            try
            {
                string path = Path.Combine(_receivedManifestsDir, fileName);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private int AllocateLocalPort(int preferredPort, bool allowShadowPort)
        {
            if (_options.LocalForwardPortAllocator != null)
            {
                return _options.LocalForwardPortAllocator(preferredPort);
            }

            if (allowShadowPort && EasyTierProtocolHelpers.CanBindPort(preferredPort))
            {
                return preferredPort;
            }

            return EasyTierProtocolHelpers.AllocateFreeTcpPort();
        }

        private void UpdateIfCurrent(
            long generation,
            ScaffoldingSessionState state,
            string roomCode,
            string directAddress,
            ScaffoldingFailureKind failureKind,
            ScaffoldingConnectionDifficulty difficulty,
            IList<ScaffoldingProfile> profiles,
            IList<ScaffoldingManifestRecord> manifests)
        {
            ScaffoldingStateSnapshot snapshot = null;
            lock (_gate)
            {
                if (_generation != generation)
                {
                    return;
                }

                snapshot = TransitionLocked(state, roomCode, directAddress, failureKind, difficulty, profiles, manifests);
            }

            RaiseStateChanged(snapshot);
        }

        private void FailSession(long generation, ScaffoldingFailureKind failureKind)
        {
            ScaffoldingStateSnapshot snapshot = null;
            lock (_gate)
            {
                if (_generation != generation)
                {
                    return;
                }

                DisposeActiveResourcesLocked();
                snapshot = TransitionLocked(
                    ScaffoldingSessionState.Exception,
                    null,
                    null,
                    failureKind,
                    ScaffoldingConnectionDifficulty.Unknown,
                    null,
                    null);
            }

            RaiseStateChanged(snapshot);
        }

        private bool IsCurrentLocked(long generation, CancellationToken ct)
        {
            return !_disposed && _generation == generation && !ct.IsCancellationRequested;
        }

        private ScaffoldingStateSnapshot TransitionLocked(
            ScaffoldingSessionState state,
            string roomCode,
            string directAddress,
            ScaffoldingFailureKind failureKind,
            ScaffoldingConnectionDifficulty difficulty,
            IList<ScaffoldingProfile> profiles,
            IList<ScaffoldingManifestRecord> manifests)
        {
            _stateIndex++;
            _currentState = BuildSnapshotLocked(state, roomCode, directAddress, failureKind, difficulty, profiles, manifests);
            return _currentState;
        }

        private ScaffoldingStateSnapshot BuildSnapshotLocked(
            ScaffoldingSessionState state,
            string roomCode,
            string directAddress,
            ScaffoldingFailureKind failureKind,
            ScaffoldingConnectionDifficulty difficulty,
            IList<ScaffoldingProfile> profiles,
            IList<ScaffoldingManifestRecord> manifests)
        {
            return new ScaffoldingStateSnapshot
            {
                State = state,
                Index = _stateIndex,
                RoomCode = roomCode,
                DirectConnectAddress = directAddress,
                FailureKind = failureKind,
                Difficulty = difficulty,
                Profiles = profiles ?? new List<ScaffoldingProfile>(),
                Manifests = manifests ?? new List<ScaffoldingManifestRecord>(),
            };
        }

        private void RaiseStateChanged(ScaffoldingStateSnapshot snapshot)
        {
            Action<ScaffoldingStateSnapshot> handler = StateChanged;
            if (handler != null && snapshot != null)
            {
                handler(snapshot);
            }
        }

        private IList<ScaffoldingProfile> CopyHostProfilesLocked()
        {
            var list = new List<ScaffoldingProfile>(_hostProfiles.Count);
            for (int i = 0; i < _hostProfiles.Count; i++)
            {
                ScaffoldingProfile source = _hostProfiles[i].Profile;
                list.Add(new ScaffoldingProfile
                {
                    MachineId = source.MachineId,
                    Name = source.Name,
                    Vendor = source.Vendor,
                    Kind = source.Kind,
                });
            }

            return list;
        }

        private IList<ScaffoldingManifestRecord> CopyHostManifestsLocked()
        {
            var list = new List<ScaffoldingManifestRecord>(_hostManifests.Count);
            for (int i = 0; i < _hostManifests.Count; i++)
            {
                ScaffoldingManifestRecord source = _hostManifests[i];
                list.Add(new ScaffoldingManifestRecord
                {
                    ProtocolVersion = source.ProtocolVersion,
                    MachineId = source.MachineId,
                    UserId = source.UserId,
                    FileName = source.FileName,
                    Sha256 = source.Sha256,
                    ReceivedAt = source.ReceivedAt,
                    SavedFile = source.SavedFile,
                });
            }

            return list;
        }

        private void StopSessionLocked()
        {
            DetachSessionLocked().Dispose();
        }

        private ActiveSessionResources DetachSessionLocked()
        {
            var resources = new ActiveSessionResources
            {
                SessionCts = _sessionCts,
                Scanner = _activeScanner,
                Broadcaster = _activeBroadcaster,
                EasyTier = _activeEasyTier,
                Server = _activeServer,
            };
            _sessionCts = null;
            _sessionTask = null;
            _activeScanner = null;
            _activeBroadcaster = null;
            _activeEasyTier = null;
            _activeServer = null;
            _hostMinecraftPort = 0;
            _hostProfiles.Clear();
            _hostManifests.Clear();
            return resources;
        }

        private void DisposeActiveResourcesLocked()
        {
            var resources = new ActiveSessionResources
            {
                Scanner = _activeScanner,
                Broadcaster = _activeBroadcaster,
                EasyTier = _activeEasyTier,
                Server = _activeServer,
            };
            _activeScanner = null;
            _activeBroadcaster = null;
            _activeEasyTier = null;
            _activeServer = null;
            _hostMinecraftPort = 0;
            _hostProfiles.Clear();
            _hostManifests.Clear();
            resources.Dispose();
        }

        private sealed class ActiveSessionResources
        {
            public CancellationTokenSource SessionCts { get; set; }
            public IMinecraftLanScanner Scanner { get; set; }
            public IMinecraftLanBroadcaster Broadcaster { get; set; }
            public IEasyTierInstance EasyTier { get; set; }
            public ScaffoldingServer Server { get; set; }

            public void Dispose()
            {
                if (SessionCts != null)
                {
                    try
                    {
                        SessionCts.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }

                    SessionCts.Dispose();
                }

                if (Scanner != null)
                {
                    Scanner.Dispose();
                }

                if (Broadcaster != null)
                {
                    Broadcaster.Dispose();
                }

                if (EasyTier != null)
                {
                    EasyTier.Dispose();
                }

                if (Server != null)
                {
                    Server.Dispose();
                }
            }
        }

        private static async Task AwaitSessionQuietlyAsync(Task task, CancellationToken cancellationToken)
        {
            if (task == null)
            {
                return;
            }

            try
            {
                Task timeout = Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                await Task.WhenAny(task, timeout).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        private static byte[] EncodePlayerPing(ScaffoldingProfile profile)
        {
            JNode node = JNode.CreateObject();
            node["machine_id"] = JNode.CreateString(profile.MachineId);
            node["name"] = JNode.CreateString(profile.Name);
            node["vendor"] = JNode.CreateString(profile.Vendor);
            return Utf8NoBom.GetBytes(node.Serialize());
        }

        private static List<ScaffoldingProfile> ParseServerProfiles(byte[] data, string localMachineId, ScaffoldingProfile localProfile)
        {
            JNode array;
            try
            {
                array = JNode.Parse(Encoding.UTF8.GetString(data));
            }
            catch (FormatException)
            {
                return null;
            }

            if (array == null || array.Type != JNodeType.Array)
            {
                return null;
            }

            var list = new List<ScaffoldingProfile>(array.Count);
            var seenMachineIds = new HashSet<string>(StringComparer.Ordinal);
            bool hasHost = false;
            bool hasLocal = false;

            for (int i = 0; i < array.Count; i++)
            {
                JNode item = array.Get(i);
                if (item == null || item.Type != JNodeType.Object)
                {
                    return null;
                }

                string name = OptionalString(item["name"]);
                string machineId = OptionalString(item["machine_id"]);
                string vendor = OptionalString(item["vendor"]);
                string rawKind = OptionalString(item["kind"]);
                if (name == null || machineId == null || vendor == null || rawKind == null)
                {
                    return null;
                }

                if (!seenMachineIds.Add(machineId))
                {
                    return null;
                }

                string kind;
                if (string.Equals(machineId, localMachineId, StringComparison.Ordinal))
                {
                    if (hasLocal)
                    {
                        return null;
                    }

                    hasLocal = true;
                    kind = "LOCAL";
                }
                else if (string.Equals(rawKind, "HOST", StringComparison.Ordinal))
                {
                    if (hasHost)
                    {
                        return null;
                    }

                    hasHost = true;
                    kind = "HOST";
                }
                else if (string.Equals(rawKind, "GUEST", StringComparison.Ordinal))
                {
                    kind = "GUEST";
                }
                else
                {
                    return null;
                }

                list.Add(new ScaffoldingProfile
                {
                    MachineId = machineId,
                    Name = name,
                    Vendor = vendor,
                    Kind = kind,
                });
            }

            if (!hasHost)
            {
                return null;
            }

            if (!hasLocal)
            {
                list.Add(new ScaffoldingProfile
                {
                    MachineId = localProfile.MachineId,
                    Name = localProfile.Name,
                    Vendor = localProfile.Vendor,
                    Kind = "LOCAL",
                });
            }

            list.Sort((a, b) => string.Compare(a.MachineId, b.MachineId, StringComparison.Ordinal));
            return list;
        }

        private static bool ProfilesEqual(IList<ScaffoldingProfile> left, IList<ScaffoldingProfile> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }

            for (int i = 0; i < left.Count; i++)
            {
                if (!string.Equals(left[i].MachineId, right[i].MachineId, StringComparison.Ordinal)
                    || !string.Equals(left[i].Name, right[i].Name, StringComparison.Ordinal)
                    || !string.Equals(left[i].Kind, right[i].Kind, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private static List<ScaffoldingProfile> CloneProfiles(IList<ScaffoldingProfile> source)
        {
            var copy = new List<ScaffoldingProfile>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                copy.Add(new ScaffoldingProfile
                {
                    MachineId = source[i].MachineId,
                    Name = source[i].Name,
                    Vendor = source[i].Vendor,
                    Kind = source[i].Kind,
                });
            }

            return copy;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static string OptionalString(JNode node)
        {
            return node != null && node.Type == JNodeType.String ? node.AsString() : null;
        }

        private static string BuildVendorString()
        {
            return "MoonLauncher Scaffolding, EasyTier " + EasyTierProtocolHelpers.DefaultReleaseVersion;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("ScaffoldingP2pService");
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _generation++;
                StopSessionLocked();
            }
        }

        private sealed class HostGuestEntry
        {
            public DateTime LastSeenUtc { get; set; }

            public ScaffoldingProfile Profile { get; set; }
        }
    }
}
