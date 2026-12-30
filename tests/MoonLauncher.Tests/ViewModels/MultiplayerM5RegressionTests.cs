using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Servers;
using MoonLauncher.ViewModels.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class MultiplayerM5RegressionTests : IDisposable
    {
        private readonly string _dir;
        private readonly AccountService _accounts;
        private readonly GameRepo _gameRepo;
        private readonly MoonLauncher.Core.Settings.Settings _settings;

        public MultiplayerM5RegressionTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-mp-m5-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(_settings, new M5PlainCipher(), Path.Combine(_dir, "accounts.json"));
            store.Add(new OfflineAccount("Steve"));
            _accounts = new AccountService(store);
            _gameRepo = new GameRepo(Path.Combine(_dir, ".minecraft"));
        }

        [Fact]
        public void CustomServerStoreInstanceIsSharedWithNetworkServerListService()
        {
            using (MultiplayerViewModel vm = CreateViewModel(new M5FakeP2pService(), xboxFriends: null))
            {
                var store = typeof(MultiplayerViewModel).GetField("_customServerStore", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(vm);
                var listService = typeof(MultiplayerViewModel).GetField("_serverListService", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(vm);
                var innerStore = typeof(NetworkServerListService).GetField("_customStore", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(listService);

                Assert.NotNull(store);
                Assert.Same(store, innerStore);
            }
        }

        [Fact]
        public async Task LoadFriendsDoesNotOccupyIsBusyAndDropsStaleResultAfterAccountSwitch()
        {
            var ms = new MicrosoftAccount { UserName = "MsUser", Xuid = "1234", RefreshToken = "rt" };
            _accounts.SaveInteractiveLogin(ms);
            _accounts.SelectedAccount = ms;
            var tcs = new TaskCompletionSource<IList<Friend>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var fake = new M5FakeXboxFriendService { GetFriendsHandler = () => tcs.Task };
            var presence = new M5FakePresenceRegistrar();

            using (MultiplayerViewModel vm = CreateViewModel(
                new M5FakeP2pService(), xboxFriends: fake, presence: presence, settings: _settings))
            {
                for (int i = 0; i < 100 && fake.GetFriendsCalls == 0; i++)
                {
                    await Task.Delay(10);
                }

                Assert.Equal(1, fake.GetFriendsCalls);
                Assert.False(vm.IsBusy);

                var offline = new OfflineAccount("Alex");
                _accounts.Store.Add(offline);
                _accounts.SelectedAccount = offline;
                Assert.Same(offline, vm.CurrentAccount);

                tcs.SetResult(new List<Friend> { new Friend { Xuid = "5555", Gamertag = "StaleFriend" } });

                FieldInfo loadingField = typeof(MultiplayerViewModel).GetField("_isLoadingFriends", BindingFlags.Instance | BindingFlags.NonPublic);
                for (int i = 0; i < 200 && (bool)loadingField.GetValue(vm); i++)
                {
                    await Task.Delay(10);
                }

                Assert.False((bool)loadingField.GetValue(vm));
                Assert.Empty(vm.Friends);
                Assert.False(vm.IsBusy);
                Assert.False(vm.HasError);
            }
        }

        [Fact]
        public void P2pExceptionClearsRoomCodeAndDeactivatesSession()
        {
            var p2p = new M5FakeP2pService { IsInstalled = true };
            using (MultiplayerViewModel vm = CreateViewModel(p2p, xboxFriends: null))
            {
                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.HostOk,
                    Index = 1,
                    RoomCode = "U/YNZE-U61D-2206-HXRG",
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });

                Assert.True(vm.IsP2pSessionActive);
                Assert.True(vm.IsP2pHost);
                Assert.True(vm.HasP2pRoomCode);

                vm.ApplyP2pState(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.Exception,
                    Index = 2,
                    FailureKind = ScaffoldingFailureKind.HostUnreachable,
                });

                Assert.False(vm.IsP2pSessionActive);
                Assert.False(vm.IsP2pHost);
                Assert.False(vm.IsP2pGuest);
                Assert.True(vm.IsP2pWaiting);
                Assert.Equal(string.Empty, vm.P2pRoomCode);
                Assert.False(vm.HasP2pRoomCode);
                Assert.False(vm.CanInviteFriends);
                Assert.True(vm.CanCreateRoom);
            }
        }

        [Fact]
        public void ServerListTimerStopsOutsideLanAndRestartsOnReturn()
        {
            using (MultiplayerViewModel vm = CreateViewModel(new M5FakeP2pService(), xboxFriends: null))
            {
                FieldInfo timerField = typeof(MultiplayerViewModel).GetField("_serverListTimer", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo ticksField = typeof(MultiplayerViewModel).GetField("_lastServerRefreshTicks", BindingFlags.Instance | BindingFlags.NonPublic);
                ticksField.SetValue(vm, Environment.TickCount);

                vm.SelectSection(MultiplayerSection.Lan);
                Assert.NotNull(timerField.GetValue(vm));

                vm.SelectSection(MultiplayerSection.Server);
                Assert.Null(timerField.GetValue(vm));

                ticksField.SetValue(vm, Environment.TickCount);
                vm.SelectSection(MultiplayerSection.Lan);
                Assert.NotNull(timerField.GetValue(vm));

                vm.SelectSection(MultiplayerSection.Taoware);
                Assert.Null(timerField.GetValue(vm));
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private MultiplayerViewModel CreateViewModel(
            M5FakeP2pService p2p,
            IXboxLiveFriendService xboxFriends,
            IXboxLivePresenceRegistrar presence = null,
            MoonLauncher.Core.Settings.Settings settings = null)
        {
            var version = new InstalledVersion { Id = "1.21.1-fabric", Loader = VersionLoader.Fabric };
            return new MultiplayerViewModel(
                new M5InlineDispatcher(),
                _accounts,
                new MultiplayerBackendSelector(account => null, account => null),
                new M5FakeClipboard(),
                new M5FakeDialogs(),
                new M5FakeNotifications(),
                new M5FakeShell(),
                new M5FakeFilePicker(),
                p2p,
                new M5FakeModListExporter(),
                () => version,
                _ => "none",
                () => Task.CompletedTask,
                path => { },
                _gameRepo,
                settings,
                xboxFriends,
                presence);
        }

        private sealed class M5PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plaintext, out string ciphertext)
            {
                ciphertext = plaintext;
                return true;
            }

            public bool TryUnprotect(string ciphertext, out string plaintext)
            {
                plaintext = ciphertext;
                return true;
            }
        }

        private sealed class M5InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }

            public void Post(Action action) { action(); }

            public void Send(Action action) { action(); }
        }

        private sealed class M5FakeXboxFriendService : IXboxLiveFriendService
        {
            public Func<Task<IList<Friend>>> GetFriendsHandler { get; set; }

            public int GetFriendsCalls { get; private set; }

            public Task<XboxFriendAddResult> AddFriendByGamertagAsync(MicrosoftAccount account, string gamertag, CancellationToken cancellationToken)
            {
                return Task.FromResult(new XboxFriendAddResult());
            }

            public Task<IList<FriendRequest>> GetFriendRequestsAsync(MicrosoftAccount account, CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<FriendRequest>>(new List<FriendRequest>());
            }

            public Task RespondFriendRequestAsync(MicrosoftAccount account, string xuid, bool accept, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<IList<Friend>> GetFriendsAsync(MicrosoftAccount account, XboxInviteConfig config, CancellationToken cancellationToken)
            {
                GetFriendsCalls++;
                return GetFriendsHandler != null ? GetFriendsHandler() : Task.FromResult<IList<Friend>>(new List<Friend>());
            }

            public Task<MultiplayerInvite> SendInviteAsync(MicrosoftAccount account, XboxInviteConfig config, string roomCode, string invitedXuid, CancellationToken cancellationToken)
            {
                return Task.FromResult(new MultiplayerInvite());
            }

            public Task<string> ResolveInviteRoomCodeAsync(MicrosoftAccount account, string handleId, CancellationToken cancellationToken)
            {
                return Task.FromResult(string.Empty);
            }
        }

        private sealed class M5FakePresenceRegistrar : IXboxLivePresenceRegistrar
        {
            public Task UpdateAsync(MicrosoftAccount account, XboxInviteConfig config, bool enabled, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task StopAsync(CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void Dispose()
            {
            }
        }

        private sealed class M5FakeClipboard : IClipboardService
        {
            public void SetText(string text) { }
        }

        private sealed class M5FakeDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }

            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(true); }

            public Task<bool> ShowRetryAsync(string title, string message, string retryLabel) { return Task.FromResult(false); }

            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class M5FakeNotifications : INotificationService
        {
            public void Show(string title, string message) { }
        }

        private sealed class M5FakeShell : IShellService
        {
            public void OpenUrl(string url) { }

            public void OpenFolder(string path) { }

            public bool TryMoveToRecycle(string path) { return false; }

            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
        }

        private sealed class M5FakeFilePicker : IFilePickerService
        {
            public Task<string> PickFileAsync(string filter) { return Task.FromResult(string.Empty); }

            public Task<string> PickFolderAsync() { return Task.FromResult(string.Empty); }

            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult(string.Empty); }
        }

        private sealed class M5FakeModListExporter : IScaffoldingModListExporter
        {
            public ScaffoldingModListPayload Export(GameRepo repo, InstalledVersion version, string isolation)
            {
                return new ScaffoldingModListPayload
                {
                    FileName = "mod-list.json",
                    RawBytes = Encoding.UTF8.GetBytes("[]"),
                };
            }
        }

        private sealed class M5FakeP2pService : IScaffoldingP2pService
        {
            private ScaffoldingStateSnapshot _state = new ScaffoldingStateSnapshot
            {
                State = ScaffoldingSessionState.Waiting,
                Index = 0,
                Profiles = new List<ScaffoldingProfile>(),
                Manifests = new List<ScaffoldingManifestRecord>(),
            };

            public bool IsInstalled { get; set; }

            public ScaffoldingStateSnapshot CurrentState { get { return _state; } }

            public event Action<ScaffoldingStateSnapshot> StateChanged { add { } remove { } }

            public Task InstallAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }

            public Task CreateRoomAsync(string playerName, CancellationToken cancellationToken) { return Task.CompletedTask; }

            public Task JoinRoomAsync(string roomCode, string playerName, ScaffoldingModListPayload modList, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task CloseRoomAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }

            public Task ShutdownAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }

            public void Dispose() { }
        }
    }
}
