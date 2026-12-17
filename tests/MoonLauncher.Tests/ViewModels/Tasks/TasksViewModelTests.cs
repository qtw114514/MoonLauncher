using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels.Ui.Tasks;
using Xunit;

namespace MoonLauncher.Tests.ViewModels.Tasks
{
    public class TasksViewModelTests
    {
        [Fact]
        public async Task FiltersAndClearEndedUseServiceSnapshots()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            using (var viewModel = new TasksViewModel(new InlineDispatcher(), service))
            {
                var release = Signal();
                service.Start("Active", async context =>
                {
                    await release.Task;
                    context.Checkpoint();
                });
                string completedId = service.Start("Completed", context => Task.CompletedTask);
                await WaitForState(service, completedId, TaskState.Completed);
                await WaitUntil(() => viewModel.Tasks.Count == 2);

                viewModel.ShowActiveCommand.Execute(null);
                Assert.Equal(TaskListFilter.Active, viewModel.Filter);
                Assert.Equal("Active", Assert.Single(viewModel.Tasks).Title);
                Assert.Single(viewModel.ActiveTasks);

                viewModel.ShowHistoryCommand.Execute(null);
                Assert.Equal("Completed", Assert.Single(viewModel.Tasks).Title);
                Assert.True(viewModel.ClearEndedCommand.CanExecute(null));
                viewModel.ClearEndedCommand.Execute(null);
                await WaitUntil(() => viewModel.Tasks.Count == 0);
                Assert.True(viewModel.IsEmpty);

                viewModel.ShowAllCommand.Execute(null);
                Assert.Equal("Active", Assert.Single(viewModel.Tasks).Title);
                release.TrySetResult(true);
            }
        }

        [Fact]
        public async Task RowCommandsPauseResumeCancelAndRetry()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            using (var viewModel = new TasksViewModel(new InlineDispatcher(), service))
            {
                var entered = Signal();
                var continueWork = Signal();
                int activeChanges = 0;
                viewModel.HasActiveTasksChanged += (sender, args) => activeChanges++;
                string id = service.Start("Controlled", async context =>
                {
                    if (context.Attempt == 1)
                    {
                        entered.TrySetResult(true);
                        await continueWork.Task;
                        context.Checkpoint();
                        await Task.Delay(Timeout.Infinite, context.CancellationToken);
                    }
                    else
                    {
                        context.ReportProgress(80, 1024);
                    }
                });
                await entered.Task;
                await WaitUntil(() => viewModel.ActiveTasks.Count == 1);
                TaskRowViewModel row = viewModel.ActiveTasks[0];
                Assert.True(viewModel.HasActiveTasks);

                row.PauseCommand.Execute(null);
                await WaitForState(service, id, TaskState.Paused);
                continueWork.TrySetResult(true);
                Assert.True(row.CanResume);
                row.ResumeCommand.Execute(null);
                await WaitForState(service, id, TaskState.Running);
                row.CancelCommand.Execute(null);
                await WaitForState(service, id, TaskState.Cancelled);
                await WaitUntil(() => !viewModel.HasActiveTasks && viewModel.Tasks[0].CanRetry);
                Assert.False(viewModel.HasActiveTasks);

                viewModel.Tasks[0].RetryCommand.Execute(null);
                await WaitForState(service, id, TaskState.Completed);
                await WaitUntil(() => viewModel.Tasks[0].State == TaskState.Completed);
                Assert.Equal(2, viewModel.Tasks[0].Attempt);
                Assert.True(activeChanges >= 3);
            }
        }

        [Fact]
        public async Task BackgroundChangesArePostedAndRowsKeepIdentity()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var dispatcher = new RecordingDispatcher();
            using (var viewModel = new TasksViewModel(dispatcher, service))
            {
                var release = Signal();
                string id = service.Start("Background", async context =>
                {
                    context.ReportProgress(33, 4096);
                    await release.Task;
                    context.Checkpoint();
                });
                await WaitUntil(() => viewModel.Tasks.Count == 1 && viewModel.Tasks[0].Progress == 33);
                TaskRowViewModel row = viewModel.Tasks[0];
                Assert.Equal(33, row.Progress);
                Assert.Equal(4096, row.SpeedBytesPerSecond);
                Assert.True(dispatcher.PostCount > 0);

                release.TrySetResult(true);
                await WaitForState(service, id, TaskState.Completed);
                await WaitUntil(() => viewModel.Tasks[0].State == TaskState.Completed);
                Assert.Same(row, viewModel.Tasks[0]);
                Assert.Equal(100, row.Progress);
            }
        }

        [Fact]
        public async Task RowMapsStageSpeedBytesAndSource()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            using (var viewModel = new TasksViewModel(new InlineDispatcher(), service))
            {
                var report = Signal();
                var release = Signal();
                service.Start("Download", async context =>
                {
                    await report.Task;
                    context.ReportProgress(50, 2048, "stage", 512, 1024, "https://mirror.example/file");
                    await release.Task;
                });
                await WaitUntil(() => viewModel.ActiveTasks.Count == 1);
                TaskRowViewModel row = viewModel.ActiveTasks[0];
                Assert.False(row.HasSpeed);
                Assert.False(row.HasBytes);
                Assert.False(row.HasSource);

                report.TrySetResult(true);
                await WaitUntil(() => row.HasBytes);
                Assert.Equal("stage", row.Detail);
                Assert.Equal(string.Format(L.Tasks.ProgressFormat, 50), row.ProgressText);
                Assert.True(row.HasSpeed);
                Assert.Equal(string.Format(L.Tasks.ByteTransferFormat, "512 B", "1.0 KB"), row.BytesText);
                Assert.Equal(string.Format(L.Tasks.SourceFormat, "https://mirror.example/file"), row.SourceText);

                release.TrySetResult(true);
            }
        }

        [Fact]
        public async Task SpeedTextUsesOneDecimalAndHoldsBriefZeroSamples()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            using (var viewModel = new TasksViewModel(new InlineDispatcher(), service))
            {
                var gate = new SemaphoreSlim(0);
                var release = Signal();
                int speed = 0;
                int reported = 0;
                service.Start("Speed", async context =>
                {
                    while (true)
                    {
                        await gate.WaitAsync();
                        if (speed < 0)
                        {
                            break;
                        }

                        context.ReportProgress(10, speed);
                        Interlocked.Increment(ref reported);
                    }

                    await release.Task;
                });
                TaskRowViewModel row = viewModel.ActiveTasks[0];

                speed = 1536;
                gate.Release();
                await WaitUntil(() => Volatile.Read(ref reported) >= 1);
                Assert.Equal(string.Format(L.Tasks.KilobytesPerSecond, 1.5), row.SpeedText);

                speed = 7 * 1024 * 1024;
                gate.Release();
                await WaitUntil(() => Volatile.Read(ref reported) >= 2);
                Assert.Equal(string.Format(L.Tasks.MegabytesPerSecond, (1536 + speed / 2.0) / (1024 * 1024)), row.SpeedText);

                speed = 0;
                gate.Release(2);
                await WaitUntil(() => Volatile.Read(ref reported) >= 4);
                Assert.True(row.HasSpeed);

                gate.Release();
                await WaitUntil(() => Volatile.Read(ref reported) >= 5 && !row.HasSpeed);
                Assert.False(row.HasSpeed);

                speed = -1;
                gate.Release();
                release.TrySetResult(true);
            }
        }

        [Fact]
        public async Task FailedRowViewErrorCommandShowsFullError()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var dialogs = new RecordingDialogService();
            using (var viewModel = new TasksViewModel(new InlineDispatcher(), service, dialogs))
            {
                string id = service.Start("Install 1.20.1", context => Task.FromException(new InvalidOperationException("SSL handshake failed")));
                await WaitForState(service, id, TaskState.Failed);
                await WaitUntil(() => viewModel.Tasks.Count == 1 && viewModel.Tasks[0].CanViewError);

                TaskRowViewModel row = viewModel.Tasks[0];
                Assert.Equal("SSL handshake failed", row.Error);
                row.ViewErrorCommand.Execute(null);

                Assert.Equal(Tuple.Create("Install 1.20.1", "SSL handshake failed"), Assert.Single(dialogs.Messages));
            }
        }

        private sealed class RecordingDialogService : IDialogService
        {
            public readonly System.Collections.Generic.List<Tuple<string, string>> Messages =
                new System.Collections.Generic.List<Tuple<string, string>>();

            public Task ShowMessageAsync(string title, string message)
            {
                Messages.Add(Tuple.Create(title, message));
                return Task.CompletedTask;
            }

            public Task<bool> ShowConfirmAsync(string title, string message) { return Task.FromResult(false); }
            public Task<bool> ShowRetryAsync(string title, string message, string retryText) { return Task.FromResult(false); }
            public Task ShowCrashAsync(MoonLauncher.Abstractions.Game.CrashReport report) { return Task.CompletedTask; }
        }

        private static TaskCompletionSource<bool> Signal()
        {
            return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private static async Task<TaskSnapshot> WaitForState(TaskService service, string id, TaskState state)
        {
            await WaitUntil(() => service.GetTasks().Any(item => item.Id == id && item.State == state));
            return service.GetTasks().Single(item => item.Id == id);
        }

        private static async Task WaitUntil(Func<bool> condition)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline)
                {
                    throw new TimeoutException("View model did not reach the expected state.");
                }

                await Task.Delay(10);
            }
        }

        private class InlineDispatcher : IUiDispatcher
        {
            public virtual bool IsUiThread
            {
                get { return true; }
            }

            public virtual void Post(Action action)
            {
                action();
            }

            public void Send(Action action)
            {
                action();
            }
        }

        private sealed class RecordingDispatcher : InlineDispatcher
        {
            private int _postCount;

            public override bool IsUiThread
            {
                get { return false; }
            }

            public int PostCount
            {
                get { return Volatile.Read(ref _postCount); }
            }

            public override void Post(Action action)
            {
                Interlocked.Increment(ref _postCount);
                action();
            }
        }
    }
}
