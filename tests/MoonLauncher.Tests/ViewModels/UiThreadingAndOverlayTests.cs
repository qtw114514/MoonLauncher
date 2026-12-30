using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Ui.Maintenance;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Accounts;
using MoonLauncher.ViewModels.Settings;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.More;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;
using JavaRuntimeOption = MoonLauncher.ViewModels.Settings.JavaRuntimeOption;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class UiThreadingAndOverlayTests
    {
        [Fact]
        public async Task MoreCheckUpdateRaisesFinalNotificationsOnUiThread()
        {
            var dispatcher = new QueuedUiDispatcher();
            var updates = new FakeUpdateFacade
            {
                Result = new UpdateCheckResult { CurrentVersion = MoonLauncher.Core.Updates.SemanticVersion.Parse("0.1.0") }
            };
            var viewModel = new MoreViewModel(
                dispatcher,
                new StubMaintenanceService(),
                updates,
                new StubFilePickerService(),
                new StubDialogService(),
                new StubNotificationService(),
                new StubShellService());
            var offThreadNames = new List<string>();
            viewModel.PropertyChanged += (sender, args) =>
            {
                if (!dispatcher.IsUiThread)
                {
                    lock (offThreadNames) { offThreadNames.Add(args.PropertyName); }
                }
            };

            Task task = dispatcher.InvokeOnUi(() => viewModel.CheckUpdateAsync());
            await PumpUntilAsync(dispatcher, () => task.IsCompleted);
            await task;

            Assert.True(offThreadNames.Count == 0, string.Join(",", offThreadNames));
            Assert.False(viewModel.IsCheckingUpdate);
        }

        [Fact]
        public async Task SettingsCheckUpdateAndJavaScanMarshalNotificationsToUiThread()
        {
            string directory = NewTempDirectory();
            try
            {
                var dispatcher = new QueuedUiDispatcher();
                var updates = new FakeUpdateFacade
                {
                    Result = new UpdateCheckResult { CurrentVersion = MoonLauncher.Core.Updates.SemanticVersion.Parse("0.1.0") }
                };
                var java = new FakeJavaFacade();
                var viewModel = new SettingsViewModel(
                    dispatcher,
                    new CoreSettings(Path.Combine(directory, "settings.json")),
                    new StubShellService(),
                    null,
                    updates,
                    java);
                var offThreadNames = new List<string>();
                viewModel.PropertyChanged += (sender, args) =>
                {
                    if (!dispatcher.IsUiThread)
                    {
                        lock (offThreadNames) { offThreadNames.Add(args.PropertyName); }
                    }
                };

                Task checkTask = dispatcher.InvokeOnUi(() => viewModel.CheckUpdateAsync());
                await PumpUntilAsync(dispatcher, () => checkTask.IsCompleted);
                await checkTask;
                Task scanTask = dispatcher.InvokeOnUi(() => viewModel.ScanJavaAsync());
                await PumpUntilAsync(dispatcher, () => scanTask.IsCompleted);
                await scanTask;

                Assert.True(offThreadNames.Count == 0, string.Join(",", offThreadNames));
                Assert.False(viewModel.IsCheckingUpdate);
                Assert.Contains(viewModel.JavaRuntimes, option => option.Path == "scanned-java.exe");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        [Fact]
        public async Task ReloginMicrosoftOpensAddDialogInMicrosoftMode()
        {
            string directory = NewTempDirectory();
            try
            {
                var settings = new CoreSettings(Path.Combine(directory, "settings.json"));
                var store = new AccountStore(settings, new PlainCipher(), Path.Combine(directory, "accounts.json"));
                store.Add(new MicrosoftAccount { UserName = "OldUser", Uuid = Guid.NewGuid().ToString() });
                var http = new PendingHttpClient();
                var viewModel = new AccountsViewModel(
                    new InlineDispatcher(),
                    new AccountService(store),
                    new MicrosoftAuth(http),
                    new YggdrasilAuth(http),
                    new AvatarService(http, Path.Combine(directory, "avatars")),
                    new StubImageDecoder(),
                    new StubShellService(),
                    new StubClipboardService(),
                    new StubDialogService());
                AccountsViewModel.AccountRow row = Assert.Single(viewModel.Accounts);

                Task relogin = viewModel.ReloginAccountAsync(row);

                Assert.True(viewModel.IsAddDialogOpen);
                Assert.True(viewModel.IsMicrosoftKind);
                Assert.Equal("microsoft", viewModel.AddKind);

                viewModel.CloseAddDialog();
                await relogin;
                Assert.False(viewModel.IsAddDialogOpen);
            }
            finally
            {
                TryDelete(directory);
            }
        }

        [Fact]
        public void CloseOverlaysClosesSkinBeforeManagerAndOnlyOnePerCall()
        {
            string directory = NewTempDirectory();
            try
            {
                var settings = new CoreSettings(Path.Combine(directory, "settings.json"));
                var store = new AccountStore(settings, new PlainCipher(), Path.Combine(directory, "accounts.json"));
                store.Add(new OfflineAccount("Player"));
                var http = new MoonLauncher.Core.Http.NetHttpClient();
                var accounts = new AccountsViewModel(
                    new InlineDispatcher(),
                    new AccountService(store),
                    new MicrosoftAuth(http),
                    new YggdrasilAuth(http),
                    new AvatarService(http, Path.Combine(directory, "avatars")),
                    new StubImageDecoder(),
                    new StubShellService(),
                    new StubClipboardService(),
                    new StubDialogService());
                var main = new MainViewModel(new InlineDispatcher(), new StubNavigationService());
                main.AttachAccounts(accounts);

                accounts.OpenManager();
                accounts.OpenSkinCommand.Execute(Assert.Single(accounts.Accounts));
                Assert.True(accounts.IsManagerDialogOpen);
                Assert.True(accounts.IsSkinDialogOpen);

                main.CloseOverlaysCommand.Execute(null);
                Assert.False(accounts.IsSkinDialogOpen);
                Assert.True(accounts.IsManagerDialogOpen);

                main.CloseOverlaysCommand.Execute(null);
                Assert.False(accounts.IsManagerDialogOpen);

                main.OpenSearchCommand.Execute(null);
                accounts.OpenManager();
                Assert.True(main.IsSearchOpen);

                main.CloseOverlaysCommand.Execute(null);
                Assert.False(main.IsSearchOpen);
                Assert.True(accounts.IsManagerDialogOpen);
                main.Dispose();
            }
            finally
            {
                TryDelete(directory);
            }
        }

        [Fact]
        public async Task ShowToastAsyncFromBackgroundThreadSetsStateOnDispatcher()
        {
            var dispatcher = new QueuedUiDispatcher();
            var main = new MainViewModel(dispatcher, new StubNavigationService());
            bool offThread = false;
            main.PropertyChanged += (sender, args) =>
            {
                if (!dispatcher.IsUiThread)
                {
                    offThread = true;
                }
            };

            Task toast = Task.Run(() => main.ShowToastAsync("done", true));
            await PumpUntilAsync(dispatcher, () => main.IsToastVisible || toast.IsCompleted);

            Assert.True(main.IsToastVisible);
            Assert.True(main.IsToastWarning);
            Assert.Equal("done", main.ToastText);
            Assert.False(offThread);
            main.Dispose();
        }

        private static async Task PumpUntilAsync(QueuedUiDispatcher dispatcher, Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition() && DateTime.UtcNow < deadline)
            {
                dispatcher.Drain();
                await Task.Delay(10).ConfigureAwait(false);
            }

            dispatcher.Drain();
            Assert.True(condition(), "Condition was not met before timeout.");
        }

        private static string NewTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "ml-ui-thread-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (IOException)
            {
            }
        }

        private sealed class RecordingSynchronizationContext : SynchronizationContext
        {
            private readonly Queue<SendOrPostCallback> _callbacks = new Queue<SendOrPostCallback>();

            public int PendingCount { get { return _callbacks.Count; } }

            public override void Post(SendOrPostCallback d, object state)
            {
                lock (_callbacks)
                {
                    _callbacks.Enqueue(ignored => d(state));
                }
            }

            public void Drain()
            {
                while (true)
                {
                    SendOrPostCallback next;
                    lock (_callbacks)
                    {
                        if (_callbacks.Count == 0)
                        {
                            return;
                        }

                        next = _callbacks.Dequeue();
                    }

                    next(null);
                }
            }
        }

        private sealed class QueuedUiDispatcher : IUiDispatcher
        {
            private readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();
            private int _uiThreadId;

            public bool IsUiThread { get { return _uiThreadId != 0 && _uiThreadId == Thread.CurrentThread.ManagedThreadId; } }

            public void Post(Action action)
            {
                _queue.Enqueue(action);
            }

            public void Send(Action action)
            {
                if (IsUiThread)
                {
                    action();
                    return;
                }

                var done = new ManualResetEventSlim(false);
                _queue.Enqueue(() =>
                {
                    try
                    {
                        action();
                    }
                    finally
                    {
                        done.Set();
                    }
                });
                done.Wait();
            }

            public Task InvokeOnUi(Func<Task> func)
            {
                _uiThreadId = Thread.CurrentThread.ManagedThreadId;
                try
                {
                    return func();
                }
                finally
                {
                    _uiThreadId = 0;
                }
            }

            public void Drain()
            {
                Action action;
                _uiThreadId = Thread.CurrentThread.ManagedThreadId;
                try
                {
                    while (_queue.TryDequeue(out action))
                    {
                        action();
                    }
                }
                finally
                {
                    _uiThreadId = 0;
                }
            }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeUpdateFacade : IUpdateFacade
        {
            public UpdateCheckResult Result { get; set; }
            public UpdateCheckResult LatestResult { get; private set; }
            public event Action<UpdateCheckResult> CheckCompleted;

            public Task<UpdateCheckResult> CheckForUpdateAsync()
            {
                return CheckForUpdateAsync(CancellationToken.None);
            }

            public Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken)
            {
                return Task.Run<UpdateCheckResult>(async () =>
                {
                    await Task.Delay(30).ConfigureAwait(false);
                    LatestResult = Result ?? new UpdateCheckResult();
                    CheckCompleted?.Invoke(LatestResult);
                    return LatestResult;
                }, cancellationToken);
            }

            public Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, CancellationToken cancellationToken)
            {
                return Task.FromResult(false);
            }
        }

        private sealed class FakeJavaFacade : MoonLauncher.ViewModels.Settings.IJavaSettingsFacade
        {
            public Task<IList<JavaRuntimeOption>> ScanJavaAsync()
            {
                return Task.Run<IList<JavaRuntimeOption>>(async () =>
                {
                    await Task.Delay(30).ConfigureAwait(false);
                    return new List<JavaRuntimeOption>
                    {
                        new JavaRuntimeOption("Java 21", "scanned-java.exe")
                    };
                });
            }

            public Task<JavaRuntimeOption> DownloadJavaAsync()
            {
                return DownloadJavaAsync("zulu", 21);
            }

            public Task<JavaRuntimeOption> DownloadJavaAsync(string vendor, int major)
            {
                return Task.FromResult(new JavaRuntimeOption("Java " + major, "downloaded-java.exe"));
            }
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText) { protectedText = plainText; return true; }
            public bool TryUnprotect(string protectedText, out string plainText) { plainText = protectedText; return true; }
        }

        private sealed class PendingHttpClient : MoonLauncher.Core.Http.IHttpClient
        {
            public Task<MoonLauncher.Core.Http.RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { return Pending(CancellationToken.None); }
            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { return Pending(cancellationToken); }

            private static Task<MoonLauncher.Core.Json.JNode> Pending(CancellationToken cancellationToken)
            {
                var tcs = new TaskCompletionSource<MoonLauncher.Core.Json.JNode>();
                cancellationToken.Register(() => tcs.TrySetCanceled());
                return tcs.Task;
            }
        }

        private sealed class StubMaintenanceService : IMaintenanceService
        {
            public string DataDirectory { get { return string.Empty; } }
            public Task<string> ReadLauncherLogAsync() { return Task.FromResult(string.Empty); }
            public Task<string> ReadLatestGameLogAsync() { return Task.FromResult(string.Empty); }
            public IList<string> ListCrashReports() { return new List<string>(); }
            public Task<CrashReport> AnalyzeCrashAsync(string filePath) { return Task.FromResult<CrashReport>(null); }
            public Task<CacheCleanupResult> CleanCacheAsync() { return Task.FromResult(new CacheCleanupResult()); }
            public Task<IList<SourceConnectivityResult>> TestSourcesAsync() { return Task.FromResult<IList<SourceConnectivityResult>>(new List<SourceConnectivityResult>()); }
        }

        private sealed class StubFilePickerService : IFilePickerService
        {
            public Task<string> PickFileAsync(string filters) { return Task.FromResult<string>(null); }
            public Task<string> PickFolderAsync() { return Task.FromResult<string>(null); }
            public Task<string> SaveFileAsync(string defaultName) { return Task.FromResult<string>(null); }
        }

        private sealed class StubNotificationService : INotificationService
        {
            public void Show(string title, string message) { }
        }

        private sealed class StubImageDecoder : IImageDecoder
        {
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth) { return Task.FromResult(source); }
            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex) { return Task.FromResult(source); }
        }

        private sealed class StubShellService : IShellService
        {
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class StubClipboardService : IClipboardService
        {
            public void SetText(string text) { }
        }

        private sealed class StubDialogService : IDialogService
        {
            public Task ShowMessageAsync(string title, string message) { return Task.CompletedTask; }
            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(false); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(CrashReport report) { return Task.CompletedTask; }
        }

        private sealed class StubNavigationService : INavigationService
        {
            public event Action CurrentPageChanged;
            public string CurrentPageKey { get; private set; }
            public bool CanGoBack { get { return false; } }
            public void NavigateTo(string pageKey) { CurrentPageKey = pageKey; CurrentPageChanged?.Invoke(); }
            public void Back() { }
        }
    }
}
