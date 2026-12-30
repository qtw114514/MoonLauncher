using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Platform;
using MoonLauncher.ViewModels.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.Multiplayer.Scaffolding
{
    public sealed class MultiplayerDefectFixTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-mp-fix-" + Guid.NewGuid().ToString("N"));

        public MultiplayerDefectFixTests()
        {
            Directory.CreateDirectory(_dir);
        }

        [Fact]
        public async Task GuestRemoteScaffoldingPortSurvivesNonHostPeerListedAfterHost()
        {
            const int hostScaffoldingPort = 23456;
            var runtime = new ThreePeerEasyTierRuntime(hostScaffoldingPort);
            var options = new ScaffoldingP2pOptions
            {
                PreferredScaffoldingPort = 0,
                PeerDiscoveryAttempts = 5,
                PeerDiscoveryIntervalMilliseconds = 10,
                PingVerificationAttempts = 1,
                PingVerificationIntervalMilliseconds = 10,
                ClientTimeoutMilliseconds = 200,
                LocalForwardPortAllocator = _ => EasyTierProtocolHelpers.AllocateFreeTcpPort(),
            };
            string guestDir = Path.Combine(_dir, "guest-p2p");
            var ids = new ScaffoldingIdentityStore(Path.Combine(guestDir, "ids"));
            using (var service = new ScaffoldingP2pService(runtime, new StubLanBridgeFactory(), ids, Path.Combine(guestDir, "received"), "ML", options))
            {
                string roomCode = ScaffoldingRoomCode.Create().Code;
                var modList = new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[]") };
                await service.JoinRoomAsync(roomCode, "Guest", modList, CancellationToken.None);

                Task completed = await Task.WhenAny(runtime.Instance.ForwardAdded.Task, Task.Delay(5000));
                Assert.Same(runtime.Instance.ForwardAdded.Task, completed);
                string remoteEndpoint = await runtime.Instance.ForwardAdded.Task;
                Assert.Equal("10.144.144.1:" + hostScaffoldingPort, remoteEndpoint);
                await service.CloseRoomAsync(CancellationToken.None);
            }
        }

        [Fact]
        public void ManualCoreSelectionRejectsCliAndCoreWithoutCli()
        {
            string cliName = PlatformInfo.IsWindows ? "easytier-cli.exe" : "easytier-cli";
            string coreName = PlatformInfo.IsWindows ? "easytier-core.exe" : "easytier-core";
            string binDir = Path.Combine(_dir, "manual-bin");
            Directory.CreateDirectory(binDir);
            string cliPath = Path.Combine(binDir, cliName);
            string corePath = Path.Combine(binDir, coreName);
            File.WriteAllBytes(cliPath, new byte[] { 1 });
            File.WriteAllBytes(corePath, new byte[] { 2 });

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "core-settings.json"));
            settings.Set(EasyTierProcessRuntime.PathSettingKey, cliPath);
            var runtime = new EasyTierProcessRuntime(settings, null, Path.Combine(_dir, "install-bin"));

            var cliError = Assert.Throws<MultiplayerException>(() => runtime.TryResolveBinaries(out _, out _));
            Assert.Equal(L.Multiplayer.CoreBinaryInvalid, cliError.Message);
            Assert.False(runtime.IsInstalled);

            settings.Set(EasyTierProcessRuntime.PathSettingKey, corePath);
            var missingCliDir = Path.Combine(_dir, "core-without-cli");
            Directory.CreateDirectory(missingCliDir);
            string loneCore = Path.Combine(missingCliDir, coreName);
            File.WriteAllBytes(loneCore, new byte[] { 3 });
            settings.Set(EasyTierProcessRuntime.PathSettingKey, loneCore);

            var missingCliError = Assert.Throws<MultiplayerException>(() => runtime.TryResolveBinaries(out _, out _));
            Assert.Equal(L.Multiplayer.CoreBinaryInvalid, missingCliError.Message);
            Assert.False(runtime.IsInstalled);

            File.Copy(cliPath, Path.Combine(missingCliDir, cliName));
            if (PlatformInfo.IsWindows)
            {
                File.WriteAllBytes(Path.Combine(missingCliDir, "Packet.dll"), new byte[] { 1 });
                File.WriteAllBytes(Path.Combine(missingCliDir, "wintun.dll"), new byte[] { 1 });
            }

            settings.Set(EasyTierProcessRuntime.PathSettingKey, loneCore);
            string resolvedCore;
            string resolvedCli;
            Assert.True(runtime.TryResolveBinaries(out resolvedCore, out resolvedCli));
            Assert.Equal(loneCore, resolvedCore);
            Assert.True(runtime.IsInstalled);
        }

        [Fact]
        public async Task CustomUrlWithoutHashAndHashMismatchUseSpecificMessages()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "hash-settings.json"));
            settings.Set(EasyTierProcessRuntime.DownloadUrlSettingKey, "https://example.com/easytier.zip");
            var runtime = new EasyTierProcessRuntime(settings, new Downloader(new NeverHttp(), null), Path.Combine(_dir, "hash-bin"));

            var missing = await Assert.ThrowsAsync<MultiplayerException>(() => runtime.InstallAsync(CancellationToken.None));
            Assert.Equal(L.Multiplayer.EasyTierHashMissing, missing.Message);

            string archive = Path.Combine(_dir, "archive.zip");
            File.WriteAllBytes(archive, Encoding.UTF8.GetBytes("not the expected content"));
            var mismatch = Assert.Throws<MultiplayerException>(() => EasyTierProcessRuntime.VerifyArchiveSha256(archive, new string('a', 64)));
            Assert.Equal(L.Multiplayer.EasyTierHashMismatch, mismatch.Message);
        }

        [Fact]
        public void ExceptionStateClearsDirectConnectAddressAndSetsLocalizedFailureDetail()
        {
            using (MultiplayerViewModel vm = CreateViewModel(out StubP2pService p2p))
            {
                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.GuestOk,
                    Index = 1,
                    DirectConnectAddress = "127.0.0.1:25565",
                });
                Assert.True(vm.HasDirectConnectAddress);

                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.Exception,
                    Index = 2,
                    FailureKind = ScaffoldingFailureKind.MinecraftServerLost,
                });
                Assert.False(vm.HasDirectConnectAddress);
                Assert.Equal(string.Empty, vm.DirectConnectAddress);
                Assert.Equal(L.MultiplayerUi.P2pFailureWorldClosed, vm.P2pFailureDetail);
                Assert.True(vm.HasP2pFailureDetail);
                Assert.Equal(L.MultiplayerUi.P2pException, vm.P2pStatusText);
                Assert.Equal(vm.P2pFailureDetail, vm.StatusText);

                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.Exception,
                    Index = 3,
                    FailureKind = ScaffoldingFailureKind.HostUnreachable,
                });
                Assert.Equal(L.MultiplayerUi.P2pFailureHostUnreachable, vm.P2pFailureDetail);

                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.Exception,
                    Index = 4,
                    FailureKind = ScaffoldingFailureKind.GuestNetworkCrash,
                });
                Assert.Equal(L.MultiplayerUi.P2pFailureNetwork, vm.P2pFailureDetail);

                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.Waiting,
                    Index = 5,
                });
                Assert.False(vm.HasP2pFailureDetail);
            }
        }

        [Fact]
        public async Task GuestConnectingCanBeCancelledAndCreateWithoutAccountUsesDefaultName()
        {
            using (MultiplayerViewModel vm = CreateViewModel(out StubP2pService p2p, withoutAccount: true))
            {
                Assert.True(vm.CanCreateRoom);
                vm.CreateRoomCommand.Execute(null);
                for (int i = 0; i < 50 && !p2p.CreateRoomCalled; i++)
                {
                    await Task.Delay(10);
                }
                Assert.True(p2p.CreateRoomCalled);
                Assert.False(string.IsNullOrWhiteSpace(p2p.LastPlayerName));
                Assert.True(vm.IsP2pHost);
                Assert.NotEqual(L.MultiplayerUi.StatusReady, vm.StatusText);
                Assert.False(string.IsNullOrWhiteSpace(vm.P2pScanHintText));

                await vm.CloseRoomAsync();
                Assert.True(vm.IsP2pWaiting);

                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.GuestConnecting, Index = 50 });
                Assert.True(vm.IsP2pGuest);
                Assert.True(vm.CanCloseRoom);
                await vm.CloseRoomAsync();
                Assert.True(vm.IsP2pWaiting);
                Assert.False(vm.IsP2pSessionActive);
            }
        }

        private MultiplayerViewModel CreateViewModel(out StubP2pService p2p, bool withoutAccount = false)
        {
            string settingsPath = Path.Combine(_dir, "vm-settings-" + Guid.NewGuid().ToString("N") + ".json");
            var settings = new MoonLauncher.Core.Settings.Settings(settingsPath);
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts-" + Guid.NewGuid().ToString("N") + ".json"));
            if (!withoutAccount)
            {
                store.Add(new OfflineAccount("Steve"));
            }
            var accounts = new AccountService(store);
            p2p = new StubP2pService { IsInstalled = true };
            var version = new InstalledVersion { Id = "1.21.1-fabric", Loader = VersionLoader.Fabric };
            return new MultiplayerViewModel(
                new InlineDispatcher(),
                accounts,
                new MultiplayerBackendSelector(a => null, a => null),
                new StubClipboard(),
                new StubDialogs(),
                new StubNotifications(),
                new StubShell(),
                new StubFilePicker(),
                p2p,
                new StubModListExporter(),
                () => version,
                _ => "none",
                () => Task.CompletedTask,
                _ => { },
                new GameRepo(Path.Combine(_dir, ".minecraft")));
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                if (Directory.Exists(_dir))
                {
                    Directory.Delete(_dir, true);
                }
            }
            catch
            {
            }
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText) { protectedText = plainText; return true; }
            public bool TryUnprotect(string protectedText, out string plainText) { plainText = protectedText; return true; }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class StubClipboard : IClipboardService
        {
            public void SetText(string text) { }
        }

        private sealed class StubDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(true); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class StubNotifications : INotificationService
        {
            public void Show(string title, string message) { }
        }

        private sealed class StubShell : IShellService
        {
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class StubFilePicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }

        private sealed class StubModListExporter : IScaffoldingModListExporter
        {
            public ScaffoldingModListPayload Export(GameRepo repo, InstalledVersion version, string isolation)
            {
                return new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[]") };
            }
        }

        private sealed class StubP2pService : IScaffoldingP2pService
        {
            private ScaffoldingStateSnapshot _state = new ScaffoldingStateSnapshot
            {
                State = ScaffoldingSessionState.Waiting,
                Index = 0,
                Profiles = new List<ScaffoldingProfile>(),
            };

            public bool IsInstalled { get; set; }
            public bool CreateRoomCalled { get; private set; }
            public string LastPlayerName { get; private set; }
            public ScaffoldingStateSnapshot CurrentState { get { return _state; } }
            public event Action<ScaffoldingStateSnapshot> StateChanged;

            public void Emit(ScaffoldingStateSnapshot snapshot)
            {
                _state = snapshot;
                StateChanged?.Invoke(snapshot);
            }

            public Task InstallAsync(CancellationToken cancellationToken) { IsInstalled = true; return Task.CompletedTask; }

            public Task CreateRoomAsync(string playerName, CancellationToken cancellationToken)
            {
                CreateRoomCalled = true;
                LastPlayerName = playerName;
                Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.HostScanning, Index = _state.Index + 1 });
                return Task.CompletedTask;
            }

            public Task JoinRoomAsync(string roomCode, string playerName, ScaffoldingModListPayload modList, CancellationToken cancellationToken)
            {
                Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.GuestConnecting, Index = _state.Index + 1 });
                return Task.CompletedTask;
            }

            public Task CloseRoomAsync(CancellationToken cancellationToken)
            {
                Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.Waiting, Index = _state.Index + 1 });
                return Task.CompletedTask;
            }

            public Task ShutdownAsync(CancellationToken cancellationToken) { return CloseRoomAsync(cancellationToken); }
            public void Dispose() { }
        }

        private sealed class NeverHttp : IHttpClient
        {
            private Task<T> Fail<T>() { return Task.FromException<T>(new InvalidOperationException("network disabled")); }
            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken) { return Fail<RangeStreamResult>(); }
            public Task<JNode> GetJsonAsync(string url) { return Fail<JNode>(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return Fail<JNode>(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { return Fail<JNode>(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Fail<JNode>(); }
            public Task<string> GetStringAsync(string url) { return Fail<string>(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { return Fail<string>(); }
            public Task<byte[]> GetBytesAsync(string url) { return Fail<byte[]>(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { return Fail<byte[]>(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { return Fail<bool>(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { return Fail<JNode>(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Fail<JNode>(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { return Fail<JNode>(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Fail<JNode>(); }
        }

        private sealed class StubLanBridgeFactory : IMinecraftLanBridgeFactory
        {
            public IMinecraftLanScanner CreateScanner(string excludedMotd) { return new StubScanner(); }
            public IMinecraftLanBroadcaster CreateBroadcaster(int port, string motd) { return new StubBroadcaster(); }
            public IMinecraftServerProbe CreateProbe() { return new StubProbe(); }

            private sealed class StubScanner : IMinecraftLanScanner
            {
                public IList<int> GetDetectedPorts() { return new List<int>(); }
                public void Dispose() { }
            }

            private sealed class StubBroadcaster : IMinecraftLanBroadcaster
            {
                public int Port { get { return 0; } }
                public void Dispose() { }
            }

            private sealed class StubProbe : IMinecraftServerProbe
            {
                public Task<bool> IsReachableAsync(int port, CancellationToken cancellationToken) { return Task.FromResult(false); }
            }
        }

        private sealed class ThreePeerEasyTierRuntime : IEasyTierRuntime
        {
            private readonly int _hostScaffoldingPort;

            public ThreePeerEasyTierRuntime(int hostScaffoldingPort)
            {
                _hostScaffoldingPort = hostScaffoldingPort;
                Instance = new ThreePeerInstance(hostScaffoldingPort);
            }

            public ThreePeerInstance Instance { get; }
            public bool IsInstalled { get { return true; } }

            public Task InstallAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }

            public Task<IEasyTierInstance> StartHostAsync(EasyTierHostConfig config, CancellationToken cancellationToken)
            {
                return Task.FromResult<IEasyTierInstance>(Instance);
            }

            public Task<IEasyTierInstance> StartGuestAsync(EasyTierGuestConfig config, CancellationToken cancellationToken)
            {
                return Task.FromResult<IEasyTierInstance>(Instance);
            }

            public sealed class ThreePeerInstance : IEasyTierInstance
            {
                private readonly int _hostScaffoldingPort;
                private bool _alive = true;

                public ThreePeerInstance(int hostScaffoldingPort)
                {
                    _hostScaffoldingPort = hostScaffoldingPort;
                    ForwardAdded = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                public TaskCompletionSource<string> ForwardAdded { get; }
                public bool IsAlive { get { return _alive; } }

                public Task<IList<EasyTierPeer>> GetPeersAsync(CancellationToken cancellationToken)
                {
                    IList<EasyTierPeer> peers = new List<EasyTierPeer>
                    {
                        new EasyTierPeer { Hostname = "guest-local", Ipv4 = IPAddress.Parse("10.144.144.2"), IsLocal = true, NatType = EasyTierNatType.FullCone },
                        new EasyTierPeer { Hostname = EasyTierProtocolHelpers.HostnamePrefix + _hostScaffoldingPort, Ipv4 = IPAddress.Parse("10.144.144.1"), IsLocal = false, NatType = EasyTierNatType.Restricted },
                        new EasyTierPeer { Hostname = "guest-other-roommate", Ipv4 = IPAddress.Parse("10.144.144.3"), IsLocal = false, NatType = EasyTierNatType.FullCone },
                    };
                    return Task.FromResult(peers);
                }

                public Task<bool> AddPortForwardsAsync(IList<EasyTierPortForward> forwards, CancellationToken cancellationToken)
                {
                    if (forwards != null && forwards.Count > 0 && forwards[0].Protocol == "tcp")
                    {
                        ForwardAdded.TrySetResult(forwards[0].RemoteEndpoint);
                    }
                    return Task.FromResult(true);
                }

                public void Dispose() { _alive = false; }
            }
        }
    }
}
