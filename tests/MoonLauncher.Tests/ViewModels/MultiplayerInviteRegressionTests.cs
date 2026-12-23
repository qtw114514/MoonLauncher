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
using MoonLauncher.Core.Multiplayer;
using MoonLauncher.Core.Multiplayer.Scaffolding;
using MoonLauncher.Core.Settings;
using MoonLauncher.ViewModels.Multiplayer;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class MultiplayerInviteRegressionTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public MultiplayerInviteRegressionTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        [Fact]
        public void XboxInviteConfigMissingReflectsSettingsValidity()
        {
            using (var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json")))
            using (MultiplayerViewModel vm = CreateViewModel(settings))
            {
                Assert.False(vm.IsXboxInviteConfigValid);
                Assert.True(vm.IsXboxInviteConfigMissing);
                Assert.False(vm.CanInviteFriends);

                int notifications = 0;
                vm.PropertyChanged += (sender, args) =>
                {
                    if (args.PropertyName == "IsXboxInviteConfigMissing")
                    {
                        notifications++;
                    }
                };

                settings.Set(XboxInviteConfig.ScidSettingKey, "00112233-4455-6677-8899-aabbccddeeff");
                Assert.True(vm.IsXboxInviteConfigMissing);

                settings.Set(XboxInviteConfig.TemplateNameSettingKey, "moonlauncher");
                settings.Set(XboxInviteConfig.TitleIdSettingKey, 123456);

                Assert.True(vm.IsXboxInviteConfigValid);
                Assert.False(vm.IsXboxInviteConfigMissing);
                Assert.False(vm.CanInviteFriends);
                Assert.True(notifications >= 3);

                settings.Set(XboxInviteConfig.ScidSettingKey, string.Empty);
                Assert.True(vm.IsXboxInviteConfigMissing);
            }
        }

        [Fact]
        public void XboxInviteConfigMissingIsTrueWhenSettingsInstanceIsNull()
        {
            using (MultiplayerViewModel vm = CreateViewModel(null))
            {
                Assert.False(vm.IsXboxInviteConfigValid);
                Assert.True(vm.IsXboxInviteConfigMissing);
                Assert.False(vm.CanInviteFriends);
            }
        }

        private MultiplayerViewModel CreateViewModel(MoonLauncher.Core.Settings.Settings settings)
        {
            var accountSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".json"));
            var store = new AccountStore(accountSettings, new PlainCipher(), Path.Combine(_dir, Guid.NewGuid().ToString("N") + "-accounts.json"));
            store.Add(new OfflineAccount("Steve"));
            var accounts = new AccountService(store);
            var gameRepo = new GameRepo(Path.Combine(_dir, ".minecraft"));
            var version = new InstalledVersion { Id = "1.21.1-fabric", Loader = VersionLoader.Fabric };
            return new MultiplayerViewModel(
                new InlineDispatcher(),
                accounts,
                new MultiplayerBackendSelector(account => null, account => null),
                new FakeClipboard(),
                new FakeDialogs(),
                new FakeNotifications(),
                new FakeShell(),
                new FakeFilePicker(),
                new FakeP2pService(),
                new FakeModListExporter(),
                () => version,
                _ => "none",
                () => Task.CompletedTask,
                _ => { },
                gameRepo,
                settings,
                null);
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
            public void SetText(string text) { }
        }

        private sealed class FakeDialogs : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(true); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryLabel) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class FakeNotifications : INotificationService
        {
            public void Show(string title, string message) { }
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
            public Task<string> PickFileAsync(string filter) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }

        private sealed class FakeModListExporter : IScaffoldingModListExporter
        {
            public ScaffoldingModListPayload Export(GameRepo repo, InstalledVersion version, string isolation)
            {
                return new ScaffoldingModListPayload { FileName = "mod-list.json", RawBytes = Encoding.UTF8.GetBytes("[]") };
            }
        }

        private sealed class FakeP2pService : IScaffoldingP2pService
        {
            public bool IsInstalled { get; set; }
            public ScaffoldingStateSnapshot CurrentState { get { return new ScaffoldingStateSnapshot { State = ScaffoldingSessionState.Waiting, Profiles = new List<ScaffoldingProfile>(), Manifests = new List<ScaffoldingManifestRecord>() }; } }
            public event Action<ScaffoldingStateSnapshot> StateChanged { add { } remove { } }
            public Task InstallAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }
            public Task CreateRoomAsync(string playerName, CancellationToken cancellationToken) { return Task.CompletedTask; }
            public Task JoinRoomAsync(string roomCode, string playerName, ScaffoldingModListPayload modList, CancellationToken cancellationToken) { return Task.CompletedTask; }
            public Task CloseRoomAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }
            public Task ShutdownAsync(CancellationToken cancellationToken) { return Task.CompletedTask; }
            public void Dispose() { }
        }
    }
}
