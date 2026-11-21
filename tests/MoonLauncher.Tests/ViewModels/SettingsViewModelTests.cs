using System;
using System.IO;
using MoonLauncher.Abstractions.Ui;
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
        public void AccountCardRefreshesAfterSwitch()
        {
            var settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            var service = new AccountService(store, settings);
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
        public void MirrorDialogRejectsInvalidUrl()
        {
            return new SettingsViewModel(new InlineDispatcher(), settings, new FakeShellService());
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
