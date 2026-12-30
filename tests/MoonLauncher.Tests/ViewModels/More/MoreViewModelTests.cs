using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Game;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Ui.Maintenance;
using MoonLauncher.Core.Updates;
using MoonLauncher.ViewModels.Ui.More;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.More
{
    public sealed class MoreViewModelTests
    {
        [Fact]
        public async Task AnalyzeCrashOpensDialogWithRecentReports()
        {
            var harness = new Harness();
            harness.Maintenance.CrashReports = new List<string> { "crash-a.txt", "crash-b.txt" };

            await harness.ViewModel.AnalyzeCrashAsync();

            Assert.True(harness.ViewModel.IsCrashDialogOpen);
            Assert.Equal(2, harness.ViewModel.CrashReports.Count);
            Assert.Equal("crash-a.txt", harness.ViewModel.SelectedCrashReport.Path);
            Assert.Null(harness.Maintenance.AnalyzedPath);
        }

        [Fact]
        public async Task ConfirmCrashAnalysisAnalyzesSelectedReport()
        {
            var harness = new Harness();
            var report = new CrashReport();
            harness.Maintenance.CrashReports = new List<string> { "crash-a.txt" };
            harness.Maintenance.CrashReport = report;
            await harness.ViewModel.AnalyzeCrashAsync();

            await harness.ViewModel.ConfirmCrashAnalysisAsync();

            Assert.False(harness.ViewModel.IsCrashDialogOpen);
            Assert.Equal("crash-a.txt", harness.Maintenance.AnalyzedPath);
            Assert.Same(report, Assert.Single(harness.Dialogs.CrashReports));
        }

        [Fact]
        public async Task ConfirmWithoutReportsFallsBackToFilePicker()
        {
            var harness = new Harness();
            var report = new CrashReport();
            harness.Picker.Result = "manual.log";
            harness.Maintenance.CrashReport = report;
            await harness.ViewModel.AnalyzeCrashAsync();

            await harness.ViewModel.ConfirmCrashAnalysisAsync();

            Assert.Equal("manual.log", harness.Maintenance.AnalyzedPath);
            Assert.Same(report, Assert.Single(harness.Dialogs.CrashReports));
        }

        [Fact]
        public async Task LauncherLogIsReadFromMaintenanceService()
        {
            var harness = new Harness();
            harness.Maintenance.LogText = "recent log";

            await harness.ViewModel.ViewLauncherLogAsync();

            Assert.Equal(1, harness.Maintenance.LogReadCount);
            Assert.Equal("recent log", harness.ViewModel.LauncherLogText);
            Assert.True(harness.ViewModel.IsLogDialogOpen);
            Assert.Empty(harness.Dialogs.Messages);

            harness.ViewModel.CloseLogDialogCommand.Execute(null);

            Assert.False(harness.ViewModel.IsLogDialogOpen);
        }

        [Fact]
        public async Task CopyDiagnosticsPutsLauncherLogOnClipboard()
        {
            var harness = new Harness();
            harness.Maintenance.LogText = "recent log";
            await harness.ViewModel.ViewLauncherLogAsync();

            harness.ViewModel.CopyLogCommand.Execute(null);

            Assert.Equal("recent log", harness.Clipboard.Text);
            Assert.Single(harness.Notifications.Messages);
        }

        private sealed class FakeClipboardService : IClipboardService
        {
            public string Text { get; private set; }

            public void SetText(string text)
            {
                Text = text;
            }
        }

        [Fact]
        public async Task CacheCleanupPublishesResultAndNotification()
        {
            var harness = new Harness();
            harness.Maintenance.CleanupResult = new CacheCleanupResult { DeletedFileCount = 4 };

            await harness.ViewModel.CleanCacheAsync();

            Assert.Same(harness.Maintenance.CleanupResult, harness.ViewModel.CleanupResult);
            Assert.Single(harness.Notifications.Messages);
            Assert.Equal(string.Empty, harness.ViewModel.UpdateStatusText);
        }

        [Fact]
        public async Task SourceDiagnosticsPublishStructuredResults()
        {
            var harness = new Harness();
            harness.Maintenance.SourceResults = new List<SourceConnectivityResult>
            {
                new SourceConnectivityResult { SourceName = "Official", IsReachable = true },
                new SourceConnectivityResult { SourceName = "BMCLAPI", IsReachable = false },
            };

            await harness.ViewModel.TestSourcesAsync();

            Assert.Equal(2, harness.ViewModel.SourceResults.Count);
            Assert.True(harness.ViewModel.HasSourceResults);
            Assert.True(harness.ViewModel.IsSourcesDialogOpen);

            harness.ViewModel.CloseSourcesDialogCommand.Execute(null);

            Assert.False(harness.ViewModel.IsSourcesDialogOpen);
        }

        [Fact]
        public async Task UpdateCheckUsesFacadeAndPublishesResult()
        {
            var harness = new Harness();
            var result = new UpdateCheckResult
            {
                CurrentVersion = SemanticVersion.Parse("0.1.0"),
                Artifact = new UpdateArtifact { Version = "0.2.0" },
            };
            harness.Updates.Result = result;

            await harness.ViewModel.CheckUpdateAsync();

            Assert.Equal(1, harness.Updates.CallCount);
            Assert.Same(result, harness.ViewModel.UpdateResult);
            Assert.True(harness.ViewModel.HasAvailableUpdate);
            Assert.Single(harness.Notifications.Messages);
            Assert.NotEqual(string.Empty, harness.ViewModel.UpdateStatusText);
        }

        [Fact]
        public async Task UpdateCheckCanBeCancelled()
        {
            var harness = new Harness();
            harness.Updates.CheckGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            Task checking = harness.ViewModel.CheckUpdateAsync();
            Assert.True(harness.ViewModel.CancelUpdateCheckCommand.CanExecute(null));
            harness.ViewModel.CancelUpdateCheckCommand.Execute(null);
            await checking;

            Assert.True(harness.Updates.LastCancellationToken.IsCancellationRequested);
            Assert.False(harness.ViewModel.CancelUpdateCheckCommand.CanExecute(null));
            Assert.True(harness.ViewModel.CheckUpdateCommand.CanExecute(null));
            Assert.Equal(MoonLauncher.Core.Localization.L.Tasks.StatusCancelled, harness.ViewModel.UpdateStatusText);
            Assert.Empty(harness.Dialogs.Messages);
        }

        [Fact]
        public void ProjectAndDataCommandsUseShell()
        {
            var harness = new Harness();

            harness.ViewModel.OpenProjectCommand.Execute(null);
            harness.ViewModel.OpenDataDirectoryCommand.Execute(null);

            Assert.Equal(MoreViewModel.ProjectUrl, harness.Shell.OpenedUrl);
            Assert.Equal(harness.Maintenance.DataDirectory, harness.Shell.OpenedFolder);
        }

        [Fact]
        public void TasksSectionCanBeSelectedAndClosed()
        {
            var harness = new Harness();

            harness.ViewModel.SelectSection("tasks");
            Assert.True(harness.ViewModel.IsTasksVisible);
            Assert.False(harness.ViewModel.IsMoreHomeVisible);

            harness.ViewModel.BackToMoreCommand.Execute(null);
            Assert.False(harness.ViewModel.IsTasksVisible);
            Assert.True(harness.ViewModel.IsMoreHomeVisible);
        }

        [Fact]
        public void VersionUsesThreeAssemblyVersionSegments()
        {
            var harness = new Harness();
            Version version = typeof(MoreViewModel).Assembly.GetName().Version;

            Assert.Equal(string.Format("{0}.{1}.{2}", version.Major, version.Minor, version.Build), harness.ViewModel.VersionText);
            Assert.Equal(3, harness.ViewModel.VersionText.Split('.').Length);
        }

        [Fact]
        public async Task ApplyUpdateShowsChangelogConfirmAndStopsWhenCancelled()
        {
            var harness = new Harness();
            harness.Dialogs.ConfirmResult = false;
            harness.Updates.PublishResult(new UpdateCheckResult
            {
                CurrentVersion = SemanticVersion.Parse("0.1.0"),
                Feed = new UpdateFeed { Notes = "- 新功能说明" },
                Artifact = new UpdateArtifact { Version = "0.2.0", Size = 1024 * 1024 },
            });

            Assert.True(harness.ViewModel.HasAvailableUpdate);
            Assert.True(harness.ViewModel.ApplyUpdateCommand.CanExecute(null));

            await harness.ViewModel.ApplyUpdateAsync();

            Assert.Single(harness.Dialogs.Confirms);
            Assert.Contains("新功能说明", harness.Dialogs.Confirms[0].Item2);
            Assert.Equal(0, harness.Updates.ApplyCount);
        }

        private sealed class Harness
        {
            public Harness()
            {
                Maintenance = new FakeMaintenanceService();
                Updates = new FakeUpdateFacade();
                Picker = new FakeFilePickerService();
                Dialogs = new FakeDialogService();
                Notifications = new FakeNotificationService();
                Shell = new FakeShellService();
                Clipboard = new FakeClipboardService();
                ViewModel = new MoreViewModel(
                    new InlineDispatcher(), Maintenance, Updates, Picker, Dialogs, Notifications, Shell, Clipboard);
            }

            public MoreViewModel ViewModel { get; private set; }
            public FakeMaintenanceService Maintenance { get; private set; }
            public FakeUpdateFacade Updates { get; private set; }
            public FakeFilePickerService Picker { get; private set; }
            public FakeDialogService Dialogs { get; private set; }
            public FakeNotificationService Notifications { get; private set; }
            public FakeShellService Shell { get; private set; }
            public FakeClipboardService Clipboard { get; private set; }
        }

        private sealed class FakeMaintenanceService : IMaintenanceService
        {
            public FakeMaintenanceService()
            {
                CleanupResult = new CacheCleanupResult();
                SourceResults = new List<SourceConnectivityResult>();
                CrashReports = new List<string>();
            }

            public List<string> CrashReports { get; set; }

            public IList<string> ListCrashReports()
            {
                return CrashReports;
            }

            public string DataDirectory { get { return "data-dir"; } }
            public string LogText { get; set; }
            public int LogReadCount { get; private set; }
            public string AnalyzedPath { get; private set; }
            public CrashReport CrashReport { get; set; }
            public CacheCleanupResult CleanupResult { get; set; }
            public IList<SourceConnectivityResult> SourceResults { get; set; }

            public Task<string> ReadLauncherLogAsync()
            {
                LogReadCount++;
                return Task.FromResult(LogText ?? string.Empty);
            }

            public Task<string> ReadLatestGameLogAsync()
            {
                return Task.FromResult(LogText ?? string.Empty);
            }

            public Task<CrashReport> AnalyzeCrashAsync(string filePath)
            {
                AnalyzedPath = filePath;
                return Task.FromResult(CrashReport ?? new CrashReport());
            }

            public Task<CacheCleanupResult> CleanCacheAsync()
            {
                return Task.FromResult(CleanupResult);
            }

            public Task<IList<SourceConnectivityResult>> TestSourcesAsync()
            {
                return Task.FromResult(SourceResults);
            }
        }

        private sealed class FakeUpdateFacade : IUpdateFacade
        {
            public UpdateCheckResult Result { get; set; }
            public UpdateCheckResult LatestResult { get; private set; }
            public event Action<UpdateCheckResult> CheckCompleted;
            public int CallCount { get; private set; }
            public int ApplyCount { get; private set; }
            public TaskCompletionSource<bool> CheckGate { get; set; }
            public System.Threading.CancellationToken LastCancellationToken { get; private set; }

            public Task<UpdateCheckResult> CheckForUpdateAsync()
            {
                return CheckForUpdateAsync(System.Threading.CancellationToken.None);
            }

            public async Task<UpdateCheckResult> CheckForUpdateAsync(System.Threading.CancellationToken cancellationToken)
            {
                CallCount++;
                LastCancellationToken = cancellationToken;
                if (CheckGate != null)
                {
                    await Task.WhenAny(CheckGate.Task, Task.Delay(System.Threading.Timeout.Infinite, cancellationToken));
                }

                cancellationToken.ThrowIfCancellationRequested();
                LatestResult = Result ?? new UpdateCheckResult();
                CheckCompleted?.Invoke(LatestResult);
                return LatestResult;
            }

            public void PublishResult(UpdateCheckResult result)
            {
                LatestResult = result;
                CheckCompleted?.Invoke(result);
            }

            public Task<bool> DownloadAndApplyAsync(UpdateCheckResult result, IProgress<double> progress, System.Threading.CancellationToken cancellationToken)
            {
                ApplyCount++;
                return Task.FromResult(false);
            }
        }

        private sealed class FakeFilePickerService : IFilePickerService
        {
            public string Result { get; set; }

            public Task<string> PickFileAsync(string filters)
            {
                return Task.FromResult(Result);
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

        private sealed class FakeDialogService : IDialogService
        {
            public readonly List<CrashReport> CrashReports = new List<CrashReport>();
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();
            public readonly List<Tuple<string, string>> Confirms = new List<Tuple<string, string>>();
            public bool ConfirmResult { get; set; } = true;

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
                CrashReports.Add(report);
                return Task.CompletedTask;
            }
        }

        private sealed class FakeNotificationService : INotificationService
        {
            public readonly List<Tuple<string, string>> Messages = new List<Tuple<string, string>>();

            public void Show(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
            }
        }

        private sealed class FakeShellService : IShellService
        {
            public string OpenedUrl { get; private set; }
            public string OpenedFolder { get; private set; }

            public void OpenUrl(string url)
            {
                OpenedUrl = url;
            }

            public void OpenFolder(string path)
            {
                OpenedFolder = path;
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

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }
    }
}
