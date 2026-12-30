using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Multiplayer;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Tests.Accounts;
using MoonLauncher.ViewModels.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class MultiplayerViewModelTests : IDisposable
    {
        private readonly string _dir;
        private readonly AccountService _accounts;
        private readonly GameRepo _gameRepo;

        public MultiplayerViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-mp-vm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            store.Add(new OfflineAccount("Steve"));
            _accounts = new AccountService(store);
            _gameRepo = new GameRepo(Path.Combine(_dir, ".minecraft"));
        }

        [Fact]
        public async Task InstallCoreFallsBackToFilePickerWhenDownloadUnavailable()
        {
            var p2p = new FakeP2pService { IsInstalled = false, InstallException = new MultiplayerException(MultiplayerError.Unsupported, "unsupported") };
            var picker = new FakeFilePicker { SelectedPath = "/tmp/easytier-core" };
            string selectedPath = null;
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), picker, path =>
            {
                selectedPath = path;
                p2p.IsInstalled = true;
            }))
            {
                Assert.False(vm.IsCoreInstalled);
                await vm.InstallCoreAsync();
                Assert.Equal("/tmp/easytier-core", selectedPath);
                Assert.True(vm.IsCoreInstalled);
            }
        }

        [Fact]
        public async Task InstallCoreDownloadFailureOffersFilePicker()
        {
            var p2p = new FakeP2pService { IsInstalled = false, InstallException = new InvalidOperationException("network down") };
            var picker = new FakeFilePicker { SelectedPath = "/tmp/easytier-core" };
            var dialogs = new FakeDialogs { RetryResult = true };
            string selectedPath = null;
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), picker, path =>
            {
                selectedPath = path;
                p2p.IsInstalled = true;
            }, dialogs: dialogs))
            {
                await vm.InstallCoreAsync();

                Assert.Equal(1, dialogs.RetryCount);
                Assert.Contains("network down", dialogs.LastMessage);
                Assert.Equal(L.MultiplayerUi.CoreSelectFile, dialogs.LastRetryText);
                Assert.Equal(1, picker.PickCount);
                Assert.Equal("/tmp/easytier-core", selectedPath);
                Assert.True(vm.IsCoreInstalled);
            }
        }

        [Fact]
        public async Task InstallCoreDownloadFailureCanCloseWithoutFilePicker()
        {
            var p2p = new FakeP2pService { IsInstalled = false, InstallException = new InvalidOperationException("network down") };
            var picker = new FakeFilePicker { SelectedPath = "/tmp/easytier-core" };
            var dialogs = new FakeDialogs { RetryResult = false };
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), picker, path => { }, dialogs: dialogs))
            {
                await vm.InstallCoreAsync();

                Assert.Equal(1, dialogs.RetryCount);
                Assert.Equal(0, picker.PickCount);
                Assert.False(vm.IsCoreInstalled);
                Assert.True(vm.HasError);
                Assert.Contains("network down", vm.StatusText);
                Assert.False(vm.IsBusy);
            }
        }

        [Fact]
        public void P2pRolePropertiesTrackHostGuestAndWaiting()
        {
            var p2p = new FakeP2pService { IsInstalled = true };
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), new FakeFilePicker(), path => { }))
            {
                Assert.True(vm.IsP2pWaiting);
                Assert.False(vm.IsP2pHost);
                Assert.False(vm.IsP2pGuest);

                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.HostScanning, Index = 1 });
                Assert.False(vm.IsP2pWaiting);
                Assert.True(vm.IsP2pHost);
                Assert.False(vm.IsP2pGuest);

                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.HostStarting, Index = 2 });
                Assert.True(vm.IsP2pHost);
                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.HostOk, Index = 3 });
                Assert.True(vm.IsP2pHost);

                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.GuestConnecting, Index = 4 });
                Assert.False(vm.IsP2pWaiting);
                Assert.False(vm.IsP2pHost);
                Assert.True(vm.IsP2pGuest);

                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.GuestStarting, Index = 5 });
                Assert.True(vm.IsP2pGuest);
                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.GuestOk, Index = 6 });
                Assert.True(vm.IsP2pGuest);

                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.Exception, Index = 7 });
                Assert.True(vm.IsP2pWaiting);
                Assert.False(vm.IsP2pHost);
                Assert.False(vm.IsP2pGuest);
            }
        }

        [Fact]
        public async Task HostStatePopulatesRoomCodeProfilesManifestsAndCopiesRoomCode()
        {
            var p2p = new FakeP2pService { IsInstalled = true };
            var clipboard = new FakeClipboard();
            var notifications = new FakeNotifications();
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), new FakeFilePicker(), path => { }, clipboard, notifications))
            {
                Assert.True(vm.CreateRoomCommand.CanExecute(null));
                vm.CreateRoomCommand.Execute(null);
                await Task.Delay(20);
                Assert.Equal("Steve", p2p.LastHostPlayer);

                p2p.Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.HostOk,
                    Index = 2,
                    RoomCode = "U/YNZE-U61D-2206-HXRG",
                    Profiles = new List<ScaffoldingProfile>
                    {
                        new ScaffoldingProfile { MachineId = "11111111111111111111111111111111", Name = "Steve", Kind = "HOST", Vendor = "ML" },
                        new ScaffoldingProfile { MachineId = "22222222222222222222222222222222", Name = "Alex", Kind = "GUEST", Vendor = "ML" },
                    },
                    Manifests = new List<ScaffoldingManifestRecord>
                    {
                        new ScaffoldingManifestRecord
                        {
                            ProtocolVersion = 1,
                            MachineId = "22222222222222222222222222222222",
                            UserId = "33333333333333333333333333333333",
                            FileName = "mod-list.json",
                            Sha256 = new string('a', 64),
                            ReceivedAt = 1767225600,
                            SavedFile = "saved.json",
                        },
                    },
                });

                Assert.Equal("U/YNZE-U61D-2206-HXRG", vm.P2pRoomCode);
                Assert.True(vm.HasP2pRoomCode);
                Assert.Equal(2, vm.RoomProfiles.Count);
                Assert.Single(vm.ReceivedManifests);
                Assert.Equal("Alex", vm.ReceivedManifests[0].PlayerName);
                Assert.Equal("mod-list.json", vm.ReceivedManifests[0].FileName);
                Assert.Equal("U/YNZE-U61D-2206-HXRG", clipboard.Text);
                Assert.Single(notifications.Items);

                int writeCount = clipboard.WriteCount;
                p2p.Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.HostOk,
                    Index = 3,
                    RoomCode = "U/YNZE-U61D-2206-HXRG",
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });
                Assert.Equal(writeCount, clipboard.WriteCount);
                Assert.Single(notifications.Items);

                vm.CopyInviteCommand.Execute(null);
                Assert.Equal(writeCount + 1, clipboard.WriteCount);
                Assert.Equal(2, notifications.Items.Count);

                await vm.CloseRoomAsync();
                Assert.Equal(ScaffoldingSessionState.Waiting, p2p.CurrentState.State);
                Assert.False(vm.IsP2pSessionActive);
                Assert.Empty(vm.ReceivedManifests);
            }
        }

        [Fact]
        public async Task AutoCopyRoomCodeFailureDoesNotBreakHosting()
        {
            var p2p = new FakeP2pService { IsInstalled = true };
            var clipboard = new FakeClipboard { ThrowOnSet = true };
            var notifications = new FakeNotifications();
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), new FakeFilePicker(), path => { }, clipboard, notifications))
            {
                vm.CreateRoomCommand.Execute(null);
                await Task.Delay(20);
                p2p.Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.HostOk,
                    Index = 2,
                    RoomCode = "U/YNZE-U61D-2206-HXRG",
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });

                Assert.True(vm.IsP2pHost);
                Assert.Equal("U/YNZE-U61D-2206-HXRG", vm.P2pRoomCode);
                Assert.Empty(notifications.Items);
            }
        }

        [Fact]
        public async Task RecreatedRoomAutoCopiesNewRoomCode()
        {
            var p2p = new FakeP2pService { IsInstalled = true };
            var clipboard = new FakeClipboard();
            using (MultiplayerViewModel vm = CreateViewModel(p2p, new FakeModListExporter(), new FakeFilePicker(), path => { }, clipboard))
            {
                vm.CreateRoomCommand.Execute(null);
                await Task.Delay(20);
                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.HostOk, Index = 2, RoomCode = "FIRST" });
                await vm.CloseRoomAsync();

                vm.CreateRoomCommand.Execute(null);
                await Task.Delay(20);
                p2p.Emit(new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.HostOk, Index = 5, RoomCode = "SECOND" });

                Assert.Equal("SECOND", clipboard.Text);
                Assert.Equal(2, clipboard.WriteCount);
            }
        }

        [Fact]
        public async Task JoinRoomExportsModListAndDisplaysDirectConnectAddress()
        {
            var p2p = new FakeP2pService { IsInstalled = true };
            var exporter = new FakeModListExporter();
            using (MultiplayerViewModel vm = CreateViewModel(p2p, exporter, new FakeFilePicker(), path => { }))
            {
                vm.ActivationUri = "U/YNZE-U61D-2206-HXRG";
                Assert.True(vm.CanActivateInvite);
                await vm.ActivateInviteAsync();

                Assert.Equal(1, exporter.ExportCount);
                Assert.Equal("U/YNZE-U61D-2206-HXRG", p2p.LastJoinCode);
                Assert.NotNull(p2p.LastJoinModList);

                p2p.Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.GuestOk,
                    Index = 3,
                    RoomCode = "U/YNZE-U61D-2206-HXRG",
                    DirectConnectAddress = "127.0.0.1:25565",
                    Profiles = new List<ScaffoldingProfile>
                    {
                        new ScaffoldingProfile { MachineId = "22222222222222222222222222222222", Name = "Steve", Kind = "LOCAL", Vendor = "ML" },
                    },
                });

                Assert.Equal("127.0.0.1:25565", vm.DirectConnectAddress);
                Assert.True(vm.HasDirectConnectAddress);
            }
        }

        private MultiplayerViewModel CreateViewModel(
            FakeP2pService p2p,
            IScaffoldingModListExporter exporter,
            IFilePickerService picker,
            Action<string> corePathSelected,
            FakeClipboard clipboard = null,
            FakeNotifications notifications = null,
            FakeDialogs dialogs = null,
            MoonLauncher.Core.Settings.Settings settings = null,
            IXboxLiveFriendService xboxFriends = null)
        {
            var version = new InstalledVersion { Id = "1.21.1-fabric", Loader = VersionLoader.Fabric };
            return new MultiplayerViewModel(
                new InlineDispatcher(),
                _accounts,
                new MultiplayerBackendSelector(account => null, account => null),
                clipboard ?? new FakeClipboard(),
                dialogs ?? new FakeDialogs(),
                notifications ?? new FakeNotifications(),
                new FakeShell(),
                picker,
                p2p,
                exporter,
                () => version,
                _ => "none",
                () => Task.CompletedTask,
                corePathSelected,
                _gameRepo,
                settings,
                xboxFriends);
        }

        [Fact]
        public async Task OfflineAccountGetsEmptyFriendsWithoutCallingServiceOrLocalStore()
        {
            var fake = new FakeXboxFriendService();
            using (MultiplayerViewModel vm = CreateViewModel(
                new FakeP2pService(), new FakeModListExporter(), new FakeFilePicker(), path => { }, xboxFriends: fake))
            {
                Assert.Empty(vm.Friends);
                Assert.False(vm.CanManageFriends);
                Assert.False(vm.CanInviteFriends);
                Assert.Equal(L.MultiplayerUi.XboxFriendsRequireMicrosoft, vm.EmptyFriendsText);
                Assert.Equal(0, fake.GetFriendsCalls);
            }

            await Task.CompletedTask;
        }

        [Fact]
        public void MicrosoftAccountLoadsOnlyRealFriendsFromService()
        {
            var ms = new MicrosoftAccount { UserName = "MsUser", Xuid = "1234", RefreshToken = "rt" };
            _accounts.SaveInteractiveLogin(ms);
            _accounts.SelectedAccount = ms;
            var fake = new FakeXboxFriendService();
            fake.Friends.Add(new Friend { Xuid = "5555", Gamertag = "RealFriend", IsOnline = true, CanInvite = true });
            var p2p = new FakeP2pService { IsInstalled = true };

            using (MultiplayerViewModel vm = CreateViewModel(
                p2p, new FakeModListExporter(), new FakeFilePicker(), path => { }, xboxFriends: fake))
            {
                Friend loaded = Assert.Single(vm.Friends);
                Assert.Equal("RealFriend", loaded.Gamertag);
                Assert.Equal(1, fake.GetFriendsCalls);
                Assert.False(vm.CanManageFriends);
                Assert.Equal(L.MultiplayerUi.EmptyFriends, vm.EmptyFriendsText);
            }
        }

        [Fact]
        public async Task AddXboxFriendCallsXboxServiceAndRequiresMicrosoftAccount()
        {
            var fake = new FakeXboxFriendService();
            using (MultiplayerViewModel offlineVm = CreateViewModel(
                new FakeP2pService(), new FakeModListExporter(), new FakeFilePicker(), path => { }, xboxFriends: fake))
            {
                Assert.False(offlineVm.CanAddXboxFriend);
                Assert.False(offlineVm.AddFriendCommand.CanExecute(null));
            }

            var ms = new MicrosoftAccount { UserName = "MsUser", Xuid = "1234", RefreshToken = "rt" };
            _accounts.SaveInteractiveLogin(ms);
            _accounts.SelectedAccount = ms;
            fake.AddFriendResult = new XboxFriendAddResult { IsFriend = false };
            using (MultiplayerViewModel vm = CreateViewModel(
                new FakeP2pService(), new FakeModListExporter(), new FakeFilePicker(), path => { }, xboxFriends: fake))
            {
                Assert.True(vm.CanAddXboxFriend);
                vm.NewFriendGamertag = "NewBuddy";
                Assert.True(vm.AddFriendCommand.CanExecute(null));
                vm.AddFriendCommand.Execute(null);
                for (int i = 0; i < 50 && vm.IsBusy; i++)
                {
                    await Task.Delay(20);
                }
                await Task.Delay(20);

                Assert.Equal(1, fake.AddFriendCalls);
                Assert.Equal("NewBuddy", fake.LastAddedGamertag);
                Assert.Equal(string.Empty, vm.NewFriendGamertag);
                Assert.Equal(L.MultiplayerUi.FriendRequestSent, vm.StatusText);
            }
        }

        [Fact]
        public async Task AddXboxFriendKeepsRefreshErrorInsteadOfSuccessStatus()
        {
            var ms = new MicrosoftAccount { UserName = "MsUser", Xuid = "1234", RefreshToken = "rt" };
            _accounts.SaveInteractiveLogin(ms);
            _accounts.SelectedAccount = ms;
            var fake = new FakeXboxFriendService { AddFriendResult = new XboxFriendAddResult { IsFriend = false } };
            using (MultiplayerViewModel vm = CreateViewModel(
                new FakeP2pService(), new FakeModListExporter(), new FakeFilePicker(), path => { }, xboxFriends: fake))
            {
                fake.GetFriendsException = new InvalidOperationException("friend refresh failed");
                vm.NewFriendGamertag = "NewBuddy";
                vm.AddFriendCommand.Execute(null);
                for (int i = 0; i < 50 && vm.IsBusy; i++)
                {
                    await Task.Delay(20);
                }
                await Task.Delay(20);

                Assert.Equal(1, fake.AddFriendCalls);
                Assert.Equal("friend refresh failed", vm.StatusText);
            }
        }

        [Fact]
        public async Task InviteSendsP2pRoomCodeAndRequiresExplicitConfig()
        {
            var ms = new MicrosoftAccount { UserName = "MsUser", Xuid = "1234", RefreshToken = "rt" };
            _accounts.SaveInteractiveLogin(ms);
            _accounts.SelectedAccount = ms;
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "xbox-invite-settings.json"));
            settings.Set(XboxInviteConfig.ScidSettingKey, "00112233-4455-6677-8899-aabbccddeeff");
            settings.Set(XboxInviteConfig.TemplateNameSettingKey, "moonlauncher");
            settings.Set(XboxInviteConfig.TitleIdSettingKey, 123456);
            var fake = new FakeXboxFriendService();
            var p2p = new FakeP2pService { IsInstalled = true };
            using (settings)
            using (MultiplayerViewModel vm = CreateViewModel(
                p2p, new FakeModListExporter(), new FakeFilePicker(), path => { }, settings: settings, xboxFriends: fake))
            {
                p2p.Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.HostOk,
                    Index = 2,
                    RoomCode = "U/YNZE-U61D-2206-HXRG",
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });
                var friend = new Friend { Xuid = "5555", Gamertag = "RealFriend", CanInvite = true };
                Assert.True(vm.CanInviteFriends);
                Assert.False(vm.HasRoom);

                await vm.InviteFriendAsync(friend);

                Assert.Equal(1, fake.InviteCalls);
                Assert.Equal("U/YNZE-U61D-2206-HXRG", fake.LastRoomCode);
                Assert.Equal("5555", fake.LastInvitedXuid);
                Assert.Equal(fake.InviteHandleId, vm.InviteHandleId);
                Assert.True(vm.HasInviteHandleId);
                Assert.Equal(L.MultiplayerUi.InviteSent, vm.StatusText);

                settings.Set(XboxInviteConfig.ScidSettingKey, string.Empty);
                Assert.False(vm.IsXboxInviteConfigValid);
                Assert.False(vm.CanInviteFriends);
                await vm.InviteFriendAsync(friend);
                Assert.Equal(1, fake.InviteCalls);
                Assert.True(vm.HasError);
            }
        }

        [Fact]
        public async Task PullInviteFillsActivationUriWithoutScidConfig()
        {
            var ms = new MicrosoftAccount { UserName = "MsUser", Xuid = "1234", RefreshToken = "rt" };
            _accounts.SaveInteractiveLogin(ms);
            _accounts.SelectedAccount = ms;
            var fake = new FakeXboxFriendService { ResolveRoomCode = "U/YNZE-U61D-2206-HXRG" };
            using (MultiplayerViewModel vm = CreateViewModel(
                new FakeP2pService { IsInstalled = true }, new FakeModListExporter(), new FakeFilePicker(), path => { }, xboxFriends: fake))
            {
                vm.InviteHandleInput = fake.InviteHandleId;
                Assert.True(vm.CanPullInvite);

                await vm.PullInviteAsync();

                Assert.Equal(1, fake.ResolveCalls);
                Assert.Equal("U/YNZE-U61D-2206-HXRG", vm.ActivationUri);
                Assert.Equal(L.MultiplayerUi.InviteCodeLoaded, vm.StatusText);
            }
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private sealed class FakeXboxFriendService : IXboxLiveFriendService
        {
            public List<Friend> Friends { get; } = new List<Friend>();
            public int GetFriendsCalls { get; private set; }
            public int InviteCalls { get; private set; }
            public int ResolveCalls { get; private set; }
            public string LastRoomCode { get; private set; }
            public string LastInvitedXuid { get; private set; }
            public string InviteHandleId { get; } = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
            public string ResolveRoomCode { get; set; } = "U/YNZE-U61D-2206-HXRG";

            public int AddFriendCalls { get; private set; }
            public string LastAddedGamertag { get; private set; }
            public XboxFriendAddResult AddFriendResult { get; set; } = new XboxFriendAddResult { IsFriend = true };
            public Exception GetFriendsException { get; set; }

            public Task<XboxFriendAddResult> AddFriendByGamertagAsync(MicrosoftAccount account, string gamertag, CancellationToken cancellationToken)
            {
                AddFriendCalls++;
                LastAddedGamertag = gamertag;
                return Task.FromResult(AddFriendResult);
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
                if (GetFriendsException != null)
                {
                    return Task.FromException<IList<Friend>>(GetFriendsException);
                }

                IList<Friend> result = new List<Friend>(Friends);
                return Task.FromResult(result);
            }

            public Task<MultiplayerInvite> SendInviteAsync(MicrosoftAccount account, XboxInviteConfig config, string roomCode, string invitedXuid, CancellationToken cancellationToken)
            {
                InviteCalls++;
                LastRoomCode = roomCode;
                LastInvitedXuid = invitedXuid;
                return Task.FromResult(new MultiplayerInvite { HandleId = InviteHandleId, InvitedXuid = invitedXuid });
            }

            public Task<string> ResolveInviteRoomCodeAsync(MicrosoftAccount account, string handleId, CancellationToken cancellationToken)
            {
                ResolveCalls++;
                return Task.FromResult(ResolveRoomCode);
            }
        }

        private sealed class PlainCipher : IAccountCipher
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

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }

            public void Post(Action action) { action(); }

            public void Send(Action action) { action(); }
        }

        private sealed class FakeClipboard : IClipboardService
        {
            public string Text { get; private set; }

            public int WriteCount { get; private set; }

            public bool ThrowOnSet { get; set; }

            public void SetText(string text)
            {
                if (ThrowOnSet)
                {
                    throw new InvalidOperationException("Clipboard unavailable");
                }

                Text = text;
                WriteCount++;
            }
        }

        private sealed class FakeDialogs : IDialogService
        {
            public bool RetryResult { get; set; }

            public int RetryCount { get; private set; }

            public string LastMessage { get; private set; }

            public string LastRetryText { get; private set; }

            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }

            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(true); }

            public Task<bool> ShowRetryAsync(string title, string message, string retryLabel)
            {
                RetryCount++;
                LastMessage = message;
                LastRetryText = retryLabel;
                return Task.FromResult(RetryResult);
            }

            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class FakeNotifications : INotificationService
        {
            public readonly List<string> Items = new List<string>();

            public void Show(string title, string message) { Items.Add(title + ":" + message); }
        }

        private sealed class FakeShell : IShellService
        {
            public void OpenUrl(string url) { }

            public void OpenFolder(string path) { }

            public bool TryMoveToRecycle(string path) { return false; }

            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
        }

        private sealed class FakeFilePicker : IFilePickerService
        {
            public string SelectedPath { get; set; }

            public int PickCount { get; private set; }

            public Task<string> PickFileAsync(string filter)
            {
                PickCount++;
                return Task.FromResult(SelectedPath);
            }

            public Task<string> PickFolderAsync() { return Task.FromResult(SelectedPath); }

            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult(SelectedPath); }
        }

        private sealed class FakeModListExporter : IScaffoldingModListExporter
        {
            public int ExportCount { get; private set; }

            public ScaffoldingModListPayload Export(GameRepo repo, InstalledVersion version, string isolation)
            {
                ExportCount++;
                return new ScaffoldingModListPayload
                {
                    FileName = "mod-list.json",
                    RawBytes = Encoding.UTF8.GetBytes("[]"),
                };
            }
        }

        private sealed class FakeP2pService : IScaffoldingP2pService
        {
            private ScaffoldingStateSnapshot _state = new ScaffoldingStateSnapshot
            {
                State = ScaffoldingSessionState.Waiting,
                Index = 0,
                Profiles = new List<ScaffoldingProfile>(),
                Manifests = new List<ScaffoldingManifestRecord>(),
            };

            public bool IsInstalled { get; set; }

            public Exception InstallException { get; set; }

            public string LastHostPlayer { get; private set; }

            public string LastJoinCode { get; private set; }

            public ScaffoldingModListPayload LastJoinModList { get; private set; }

            public ScaffoldingStateSnapshot CurrentState { get { return _state; } }

            public event Action<ScaffoldingStateSnapshot> StateChanged;

            public void Emit(ScaffoldingStateSnapshot snapshot)
            {
                _state = snapshot;
                Action<ScaffoldingStateSnapshot> handler = StateChanged;
                if (handler != null)
                {
                    handler(snapshot);
                }
            }

            public Task InstallAsync(CancellationToken cancellationToken)
            {
                if (InstallException != null)
                {
                    throw InstallException;
                }

                IsInstalled = true;
                return Task.CompletedTask;
            }

            public Task CreateRoomAsync(string playerName, CancellationToken cancellationToken)
            {
                LastHostPlayer = playerName;
                Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.HostScanning,
                    Index = _state.Index + 1,
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });
                return Task.CompletedTask;
            }

            public Task JoinRoomAsync(string roomCode, string playerName, ScaffoldingModListPayload modList, CancellationToken cancellationToken)
            {
                LastJoinCode = roomCode;
                LastJoinModList = modList;
                Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.GuestConnecting,
                    Index = _state.Index + 1,
                    RoomCode = roomCode,
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });
                return Task.CompletedTask;
            }

            public Task CloseRoomAsync(CancellationToken cancellationToken)
            {
                Emit(new ScaffoldingStateSnapshot
                {
                    State = ScaffoldingSessionState.Waiting,
                    Index = _state.Index + 1,
                    Profiles = new List<ScaffoldingProfile>(),
                    Manifests = new List<ScaffoldingManifestRecord>(),
                });
                return Task.CompletedTask;
            }

            public Task ShutdownAsync(CancellationToken cancellationToken)
            {
                return CloseRoomAsync(cancellationToken);
            }

            public void Dispose()
            {
            }
        }
    }
}
