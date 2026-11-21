using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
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
        public void ClientIdUsesAccountServiceKey()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);

            viewModel.MicrosoftClientId = "abc";

            Assert.Equal("abc", settings.GetString(Core.Accounts.AccountService.MicrosoftClientIdKey, string.Empty));
        }


        [Fact]
        public void AccountDialogOpensAndClosesWithoutAccountService()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);

            viewModel.OpenAccountDialogCommand.Execute(null);

            Assert.True(viewModel.IsAccountDialogOpen);
            Assert.Empty(viewModel.AccountOptions);
            Assert.False(viewModel.HasAccountOptions);

            viewModel.CloseAccountDialogCommand.Execute(null);

            Assert.False(viewModel.IsAccountDialogOpen);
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

        private SettingsViewModel CreateViewModel(CoreSettings settings)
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
        public void MirrorDialogSavesCustomMirror()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var viewModel = CreateViewModel(settings);
            viewModel.OpenMirrorDialogCommand.Execute(null);
            viewModel.MirrorName = "Mine";
            viewModel.MirrorUrl = "https://mirror.example.com/";

            viewModel.ConfirmMirrorCommand.Execute(null);

            Assert.False(viewModel.IsMirrorDialogOpen);
            Assert.Single(viewModel.CustomMirrors);
            Assert.Equal("Mine", viewModel.CustomMirrors[0].Name);
            IList<CustomMirror> stored = CustomMirrorStore.Read(settings);
            Assert.Single(stored);
            Assert.Equal("https://mirror.example.com/", stored[0].Url);
        }


        [Fact]
        public void NewAccountDialogCreatesOfflineAccount()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            var service = new AccountService(store, settings);
            var viewModel = CreateViewModel(settings, service);
            viewModel.OpenNewAccountDialogCommand.Execute(null);
            viewModel.NewAccountName = "Steve";

            viewModel.ConfirmNewAccountCommand.Execute(null);

            Assert.False(viewModel.IsNewAccountDialogOpen);
            Assert.Single(store.List());
            Assert.Equal("Steve", service.SelectedAccount.UserName);
            Assert.Single(viewModel.AccountOptions);
        }

        [Fact]
        public void NewAccountDialogRejectsInvalidName()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            var service = new AccountService(store, settings);
            var viewModel = CreateViewModel(settings, service);
            viewModel.OpenNewAccountDialogCommand.Execute(null);
            viewModel.NewAccountName = "bad name";

            viewModel.ConfirmNewAccountCommand.Execute(null);

            Assert.True(viewModel.IsNewAccountDialogOpen);
            Assert.True(viewModel.HasNewAccountError);
            Assert.Empty(store.List());
        }

        private SettingsViewModel CreateViewModel(CoreSettings settings, AccountService accounts = null)
        {
            return new SettingsViewModel(new InlineDispatcher(), settings, new FakeShellService(), null, null, null, null, accounts);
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
