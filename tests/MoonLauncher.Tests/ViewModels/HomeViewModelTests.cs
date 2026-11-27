using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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
        public async Task LaunchWhileInstallingShowsBusyMessage()
        {
            var dialogs = new FakeDialogService();
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: true);
            viewModel.IsInstallInProgress = () => true;

            await viewModel.LaunchAsync();

            var shown = Assert.Single(dialogs.Messages);
            Assert.Equal(L.Versions.InstallBusy, shown.Item2);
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

        [Fact]
        public void AccountManagerCommandClosesMenuAndRequestsDialog()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: false);
            bool requested = false;
            viewModel.OpenAccountManagerRequested = () => requested = true;
            viewModel.ToggleAccountMenuCommand.Execute(null);
            Assert.True(viewModel.IsAccountMenuOpen);

            viewModel.OpenAccountManagerCommand.Execute(null);

            Assert.False(viewModel.IsAccountMenuOpen);
            Assert.True(requested);
        }

        [Fact]
        public void RefreshKeepsSelectedVersion()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true);

            Assert.NotNull(viewModel.SelectedVersion);
            Assert.Equal("1.20", viewModel.SelectedVersion.Id);

            viewModel.SelectedVersion = null;
            viewModel.RefreshInstalledVersions();

            Assert.NotNull(viewModel.SelectedVersion);
            Assert.Equal("1.20", viewModel.SelectedVersion.Id);
        }

        [Fact]
        public void InstanceDialogShowsSelectedVersion()
        {
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(), installVersion: true);
            InstalledVersion version = Assert.Single(viewModel.Versions);

            viewModel.OpenInstanceDialogCommand.Execute(version);

            Assert.True(viewModel.IsInstanceDialogOpen);
            Assert.Equal("1.20", viewModel.InstanceName);
            Assert.Equal(L.Versions.LoaderVanilla, viewModel.InstanceLoaderText);
            Assert.Equal(L.Versions.StateIncomplete, viewModel.InstanceStateText);
            Assert.EndsWith(Path.Combine("versions", "1.20"), viewModel.InstancePath);

            viewModel.CloseInstanceDialogCommand.Execute(null);

            Assert.False(viewModel.IsInstanceDialogOpen);
        }

        [Fact]
        public async Task InstanceDialogDeleteCallsInstallService()
        {
            var installService = new FakeInstallService();
            var dialogs = new FakeDialogService { ConfirmResult = true };
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(), installVersion: true,
                installService: installService);
            string toast = null;
            viewModel.ToastRequested = message => toast = message;
            viewModel.OpenInstanceDialogCommand.Execute(viewModel.Versions[0]);

            await viewModel.DeleteInstanceAsync();

            Assert.Single(installService.DeleteCalls);
            Assert.Equal("1.20", installService.DeleteCalls[0]);
            Assert.False(viewModel.IsInstanceDialogOpen);
            Assert.Equal(string.Format(L.Versions.Deleted, "1.20"), toast);
        }

        [Fact]
        public void InstanceDialogOpenFolderUsesVersionDir()
        {
            var shell = new FakeShellService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), new FakeFilePickerService(),
                installVersion: true, shell: shell);
            viewModel.OpenInstanceDialogCommand.Execute(viewModel.Versions[0]);

            viewModel.OpenInstanceFolderCommand.Execute(null);

            Assert.Single(shell.OpenedFolders);
            Assert.EndsWith(Path.Combine("versions", "1.20"), shell.OpenedFolders[0]);
        }

        [Fact]
        public async Task LaunchFailureResetsStateThroughDispatcher()
        {
            var dialogs = new FakeDialogService();
            var dispatcher = new RecordingDispatcher();
            // 无可用 Java 且 FakeHttpClient 无路由，Java 解析必然失败
            HomeViewModel viewModel = CreateViewModel(dialogs, new FakeFilePickerService(),
                installVersion: true, addAccount: true, dispatcher: dispatcher);

            await viewModel.LaunchAsync();

            Assert.False(viewModel.IsPreparing);
            Assert.False(viewModel.IsLaunching);
            Assert.False(viewModel.IsGameRunning);
            Assert.Contains(dialogs.Messages, m => m.Item2 == L.Launch.StartFailed);
            Assert.True(dispatcher.PostCount > 0);
        }

        [Fact]
        public async Task ChangeAndResetVersionIconUpdatesRow()
        {
            var picker = new FakeFilePickerService();
            HomeViewModel viewModel = CreateViewModel(new FakeDialogService(), picker, installVersion: true);
            string source = Path.Combine(_dir, "icon.png");
            File.WriteAllBytes(source, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1 });
            picker.FileResult = source;
            HomeVersionItem row = viewModel.FilteredVersions[0];
            Assert.False(row.HasIcon);

            await viewModel.ChangeVersionIconAsync(row);

            Assert.True(viewModel.FilteredVersions[0].HasIcon);

            viewModel.ResetVersionIconCommand.Execute(viewModel.FilteredVersions[0]);

            Assert.False(viewModel.FilteredVersions[0].HasIcon);
        }

        private HomeViewModel CreateViewModel(FakeDialogService dialogs, FakeFilePickerService picker, bool installVersion,
            bool addAccount = false, IInstallService installService = null, IShellService shell = null, IUiDispatcher dispatcher = null)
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

            var accountService = new AccountService(store);
            var http = new FakeHttpClient();
            var viewModel = new HomeViewModel(
                dispatcher ?? new InlineDispatcher(),
                new GameRepo(gameDir),
                accountService,
                new MicrosoftAuth(http),
                new LaunchService(gameDir),
                new JavaManager(http, new Downloader(http, settings), Path.Combine(_dir, "java"), settings, null),
                new CrashAnalyzer(),
                settings,
                dialogs,
                picker,
                shell,
                null,
                installService);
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

        // 同步执行但记录 Post 次数，验证失败路径的状态复位经过 dispatcher
        private sealed class RecordingDispatcher : IUiDispatcher
        {
            public int PostCount { get; private set; }

            public bool IsUiThread
            {
                get { return true; }
            }

            public void Post(Action action)
            {
                PostCount++;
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

        private sealed class FakeInstallService : IInstallService
        {
            public readonly List<string> DeleteCalls = new List<string>();

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                return Task.FromResult<string>(null);
            }

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<string>());
            }

            public Task DeleteVersionAsync(string versionId)
            {
                DeleteCalls.Add(versionId);
                return Task.CompletedTask;
            }
        }

        private sealed class FakeShellService : IShellService
        {
            public readonly List<string> OpenedFolders = new List<string>();

            public void OpenUrl(string url)
            {
            }

            public void OpenFolder(string path)
            {
                OpenedFolders.Add(path);
            }

            public Task<bool> RegisterProtocolAsync(string scheme)
            {
                return Task.FromResult(false);
            }

            public bool TryMoveToRecycle(string path)
            {
                return false;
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

            public Task<bool> ShowRetryAsync(string title, string message, string retryText)
            {
                return Task.FromResult(false);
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
            public string FileResult;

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
                SavedDefaultName = defaultName;
                return Task.FromResult(SaveResult);
            }
        }
    }
}
