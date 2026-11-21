using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Tests.Game;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class HomeViewModelTests : IDisposable
    {
        private readonly string _dir;

        public HomeViewModelTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-home-vm-" + Guid.NewGuid().ToString("N"));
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
        public void StartsWithoutStatusLine()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);

            Assert.False(viewModel.HasStatusText);
            Assert.Equal(string.Empty, viewModel.StatusText);
        }

        [Fact]
        public async Task LaunchWithoutVersionShowsEntry()
        {
            var dialogs = new FakeDialogService();
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: false);

            await viewModel.LaunchAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Ui.HomeNoVersion, shown.Item2);
            Assert.False(viewModel.IsLaunching);
        }

        [Fact]
        public async Task LaunchWithoutAccountShowsEntry()
        {
            var dialogs = new FakeDialogService();
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: true);

            await viewModel.LaunchAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Ui.HomeNoAccount, shown.Item2);
            Assert.False(viewModel.IsLaunching);
        }

        [Fact]
        public async Task ExportScriptWithoutVersionSkipsConfirm()
        {
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var picker = new FakeFilePickerService { SaveResult = Path.Combine(_dir, "launch.bat") };
            HomeViewModel viewModel = CreateViewModel(dialogs, picker, installVersion: false);

            await viewModel.ExportScriptAsync();

            Assert.Empty(dialogs.Confirms);
            Assert.Null(picker.SavedDefaultName);
        }

        [Fact]
        public async Task ExportScriptCancelSaveWritesNothing()
        {
            var dialogs = new FakeDialogService { ConfirmResult = true };
            var picker = new FakeFilePickerService { SaveResult = null };
            HomeViewModel viewModel = CreateViewModel(dialogs, picker, installVersion: true, addAccount: true);

            await viewModel.ExportScriptAsync();

            var confirmed = Assert.Single(dialogs.Confirms);
            Assert.Equal(L.Ui.ScriptExportTitle, confirmed.Item1);
            Assert.Equal(L.Ui.ScriptExportWarning, confirmed.Item2);
            Assert.NotNull(picker.SavedDefaultName);
            Assert.Empty(dialogs.Messages);
        }

        private HomeViewModel CreateViewModel(FakeDialogService dialogs, FakeFilePickerService picker, bool installVersion, bool addAccount = false)
        {
            string gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(gameDir);
            if (installVersion)
            {
                string versionDir = Path.Combine(gameDir, "versions", "1.20");
                Directory.CreateDirectory(versionDir);
                File.WriteAllText(Path.Combine(versionDir, "1.20.json"), "{}");
            }

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), Path.Combine(_dir, "accounts.json"));
            if (addAccount)
            {
                store.Add(new OfflineAccount("Steve"));
            }

            var accountService = new AccountService(store, settings);
            var http = new FakeHttpClient();
            var viewModel = new HomeViewModel(
                new InlineDispatcher(),
                new GameRepo(gameDir),
                accountService,
                new MicrosoftAuth(http),
                new LaunchService(gameDir),
                new JavaManager(http, Path.Combine(_dir, "java"), settings, null),
                new CrashAnalyzer(),
                settings,
                dialogs,
                picker);
            return viewModel;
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

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();
            public readonly List<Tuple<string, string>> Confirms = new List<Tuple<string, string>>();
            public bool ConfirmResult;

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
                return Task.CompletedTask;
            }

            public Task<bool> ShowConfirmAsync(string title, string message)
            {
                Confirms.Add(Tuple.Create(title, message));
                return Task.FromResult(ConfirmResult);
            }

            public Task ShowCrashAsync(CrashReport report)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class FakeFilePickerService : IFilePickerService
        {
            public string SaveResult;
            public string SavedDefaultName;

            public Task<string> PickFileAsync(string filters)
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> PickFolderAsync()
            {
                return Task.FromResult<string>(null);
            }

            public Task<string> SaveFileAsync(string defaultName)
            {
                SavedDefaultName = defaultName;
                return Task.FromResult(SaveResult);
            }
        }
    }
}
