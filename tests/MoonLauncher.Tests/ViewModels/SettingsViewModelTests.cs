using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels.Settings;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels
{
    public class SettingsViewModelTests : IDisposable
    {
        private readonly string _dir;

        public SettingsViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-settings-vm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            L.UseCulture(L.FallbackCulture);
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void LanguageChangePersistsAndSwitchesCulture()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);

            try
            {
                viewModel.Language = "en-US";

                Assert.Equal("en-US", L.Culture);
                Assert.Equal("en-US", settings.GetString("ui.language", string.Empty));
            }
            finally
            {
                L.UseCulture(L.FallbackCulture);
            }
        }

        [Fact]
        public void IsolationRoundTripsThroughSettings()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);

            viewModel.Isolation = "all";

            Assert.Equal("all", settings.GetString("launch.isolation", string.Empty));
            Assert.Equal("all", viewModel.Isolation);
        }

        [Fact]
        public void CurseForgeApiKeySupportsCustomValueAndFallsBackToBuiltIn()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            settings.Set("content.curseforgeApiKey", "external-key");
            var viewModel = CreateViewModel(settings);
            string builtInKey = MoonLauncher.Core.Content.CurseForgeProvider.BuiltInApiKey;

            Assert.False(string.IsNullOrWhiteSpace(builtInKey));
            Assert.Equal("external-key", viewModel.CurseForgeApiKey);

            viewModel.CurseForgeApiKey = "changed-key";

            Assert.Equal("changed-key", viewModel.CurseForgeApiKey);
            Assert.Equal("changed-key", settings.GetString("content.curseforgeApiKey", string.Empty));

            viewModel.CurseForgeApiKey = "   ";

            Assert.Equal(builtInKey, viewModel.CurseForgeApiKey);
            Assert.Equal(string.Empty, settings.GetString("content.curseforgeApiKey", "non-empty"));

            var freshViewModel = CreateViewModel(new CoreSettings(Path.Combine(_dir, "fresh-settings.json")));
            Assert.Equal(builtInKey, freshViewModel.CurseForgeApiKey);
        }

        [Fact]
        public void AccountCardRefreshesAfterSwitch()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            var service = new AccountService(store);
            store.Add(new OfflineAccount("Steve"));
            store.Add(new OfflineAccount("Alex"));
            var viewModel = CreateViewModel(settings, service);
            var changed = new List<string>();
            viewModel.PropertyChanged += (sender, args) => changed.Add(args.PropertyName);

            service.SelectedAccount = store.List()[1];

            Assert.Equal("Alex", viewModel.AccountName);
            Assert.Contains("AccountName", changed);
        }

        [Fact]
        public async Task CustomAvatarChangeAndResetUpdateAccountCard()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            var accounts = new AccountService(store);
            store.Add(new OfflineAccount("Steve"));
            var avatarService = new AvatarService(new FakeHttpClient(), Path.Combine(_dir, "avatars"));
            string source = Path.Combine(_dir, "avatar.png");
            byte[] custom = { 40, 41, 42 };
            File.WriteAllBytes(source, custom);
            var picker = new FakeFilePickerService { FileResult = source };
            var viewModel = CreateViewModel(settings, accounts, picker, avatarService, new FakeImageDecoder());
            string toast = null;
            viewModel.ToastRequested = message => toast = message;

            await viewModel.ChangeAccountAvatarAsync();

            Assert.Equal(custom, viewModel.AccountAvatar);
            Assert.Equal(custom, avatarService.GetCustomAvatar(accounts.SelectedAccount));
            Assert.True(viewModel.HasCustomAvatar);
            Assert.Equal(L.AccountsUi.AvatarUpdated, toast);

            viewModel.ResetAccountAvatarCommand.Execute(null);

            Assert.False(viewModel.HasCustomAvatar);
            Assert.Equal(new byte[] { 1 }, viewModel.AccountAvatar);
            Assert.Equal(L.AccountsUi.AvatarReset, toast);
        }

        [Fact]
        public void MirrorDialogRejectsInvalidUrl()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);
            viewModel.OpenMirrorDialogCommand.Execute(null);
            viewModel.MirrorUrl = "ftp://mirror.example.com";

            viewModel.ConfirmMirrorCommand.Execute(null);

            Assert.True(viewModel.IsMirrorDialogOpen);
            Assert.True(viewModel.HasMirrorUrlError);
            Assert.Empty(CustomMirrorStore.Read(settings));
        }


        [Fact]
        public void AddingTwoCustomMirrorsKeepsBoth()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            var viewModel = CreateViewModel(settings);

            viewModel.OpenMirrorDialogCommand.Execute(null);
            viewModel.MirrorName = "First";
            viewModel.MirrorUrl = "https://first.example.com/";
            viewModel.ConfirmMirrorCommand.Execute(null);
            viewModel.OpenMirrorDialogCommand.Execute(null);
            viewModel.MirrorName = "Second";
            viewModel.MirrorUrl = "https://second.example.com/";
            viewModel.ConfirmMirrorCommand.Execute(null);

            Assert.Equal(2, viewModel.CustomMirrors.Count);
            Assert.Equal(2, CustomMirrorStore.Read(settings).Count);
        }

        [Fact]
        public void MirrorDialogSavesCustomMirror()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);
            string toast = null;
            viewModel.ToastRequested = message => toast = message;
            viewModel.OpenMirrorDialogCommand.Execute(null);
            viewModel.MirrorName = "Mine";
            viewModel.MirrorUrl = "https://mirror.example.com/";

            viewModel.ConfirmMirrorCommand.Execute(null);

            Assert.False(viewModel.IsMirrorDialogOpen);
            Assert.Single(viewModel.CustomMirrors);
            Assert.Equal("Mine", viewModel.CustomMirrors[0].Name);
            Assert.Contains("Mine", toast);
            IList<CustomMirror> stored = CustomMirrorStore.Read(settings);
            Assert.Single(stored);
            Assert.Equal("https://mirror.example.com/", stored[0].Url);

            viewModel.CustomMirrors[0].Enabled = false;

            Assert.False(CustomMirrorStore.Read(settings)[0].Enabled);
        }


        [Fact]
        public void DownloadThreadsDefaultToThirtyTwoAndClampToCoreRange()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);
            Assert.Equal(32, viewModel.DownloadThreads);

            viewModel.DownloadThreads = 512;
            Assert.Equal(128, viewModel.DownloadThreads);
            Assert.Equal(128, settings.GetInt("download.threads", 0));
            viewModel.DownloadThreads = 0;
            Assert.Equal(1, viewModel.DownloadThreads);
            Assert.Equal(1, settings.GetInt("download.threads", 0));
        }

        private SettingsViewModel CreateViewModel(
            CoreSettings settings,
            AccountService accounts = null,
            IFilePickerService filePicker = null,
            IAvatarService avatarService = null,
            IImageDecoder imageDecoder = null)
        {
            return new SettingsViewModel(
                new InlineDispatcher(),
                settings,
                new FakeShellService(),
                filePicker,
                null,
                null,
                null,
                accounts,
                avatarService,
                imageDecoder);
        }

        private sealed class FakeFilePickerService : IFilePickerService
        {
            public string FileResult { get; set; }

            public Task<string> PickFileAsync(string filters)
            {
                return Task.FromResult(FileResult);
            }

            public Task<string> PickFolderAsync()
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> SaveFileAsync(string defaultName)
            {
                return Task.FromResult<string>(null);
            }
        }

        private sealed class FakeImageDecoder : IImageDecoder
        {
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                return Task.FromResult(source);
            }

            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                return Task.FromResult(source ?? new byte[] { 1 });
            }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                action();
            }

            public void Send(Action action)
            {
                action();
            }
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                protectedText = plainText;
                return true;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                plainText = protectedText;
                return true;
            }
        }

        private sealed class FakeShellService : IShellService
        {
            public void OpenUrl(string url)
            {
            }

            public void OpenFolder(string path)
            {
            }

            public System.Threading.Tasks.Task<bool> RegisterProtocolAsync(string scheme)
            {
                return System.Threading.Tasks.Task.FromResult(false);
            }

            public bool TryMoveToRecycle(string path)
            {
                return false;
            }
        }
    }
}
