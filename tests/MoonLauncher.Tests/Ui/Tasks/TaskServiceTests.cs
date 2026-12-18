using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Ui.Tasks;
using Xunit;

namespace MoonLauncher.Tests.Ui.Tasks
{
    public class TaskServiceTests
    {
        [Fact]
        public async Task ReportedProgressAndSpeedReachCompletedSnapshot()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var reported = Signal();
            var release = Signal();
            int changed = 0;
            service.Changed += (sender, args) => Interlocked.Increment(ref changed);

            string id = service.Start("Download", async context =>
            {
                context.ReportProgress(42.5, 2048, "half", 512, 1024, "https://mirror.example/file");
                reported.TrySetResult(true);
                await release.Task;
                context.Checkpoint();
            });

            await reported.Task;
            TaskSnapshot active = Assert.Single(service.GetActiveTasks());
            Assert.Equal(TaskState.Running, active.State);
            Assert.Equal(42.5, active.Progress);
            Assert.Equal(2048, active.SpeedBytesPerSecond);
            Assert.Equal(512, active.ReceivedBytes);
            Assert.Equal(1024, active.TotalBytes);
            Assert.Equal("https://mirror.example/file", active.Source);
            Assert.Equal("half", active.Detail);
            Assert.Empty(service.GetHistory());

            release.TrySetResult(true);
            TaskSnapshot completed = await WaitForState(service, id, TaskState.Completed);
            Assert.Equal(100, completed.Progress);
            Assert.Equal(0, completed.SpeedBytesPerSecond);
            Assert.NotNull(completed.FinishedAt);
            Assert.Empty(service.GetActiveTasks());
            Assert.Single(service.GetHistory());
            Assert.Equal(42.5, active.Progress);
            Assert.True(changed >= 3);
        }

        [Fact]
        public async Task PauseBlocksCheckpointUntilResume()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var entered = Signal();
            var continueWork = Signal();
            var passedCheckpoint = Signal();

            string id = service.Start("Pause", async context =>
            {
                entered.TrySetResult(true);
                await continueWork.Task;
                context.Checkpoint();
                passedCheckpoint.TrySetResult(true);
            });

            await entered.Task;
            Assert.True(service.Pause(id));
            Assert.False(service.Pause(id));
            continueWork.TrySetResult(true);
            await Task.Delay(150);
            Assert.False(passedCheckpoint.Task.IsCompleted);
            TaskSnapshot paused = await WaitForState(service, id, TaskState.Paused);
            Assert.Equal(TaskState.Paused, paused.State);

            Assert.True(service.Resume(id));
            await passedCheckpoint.Task;
            await WaitForState(service, id, TaskState.Completed);
        }

        [Fact]
        public async Task NonPausableTaskRejectsPause()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var gate = Signal();

            string id = service.Start("Install", async context => await gate.Task, null, false);

            TaskSnapshot snapshot = Assert.Single(service.GetTasks());
            Assert.False(snapshot.CanPause);
            Assert.False(service.Pause(id));

            gate.TrySetResult(true);
            await WaitForState(service, id, TaskState.Completed);
        }

        [Fact]
        public async Task CancelWakesPausedWorkAndMarksCancelled()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var entered = Signal();
            var continueWork = Signal();

            string id = service.Start("Cancel", async context =>
            {
                entered.TrySetResult(true);
                await continueWork.Task;
                context.Checkpoint();
            });

            await entered.Task;
            Assert.True(service.Pause(id));
            continueWork.TrySetResult(true);
            Assert.True(service.Cancel(id));
            Assert.False(service.Cancel(id));
            TaskSnapshot cancelled = await WaitForState(service, id, TaskState.Cancelled);
            Assert.True(cancelled.IsCancellationRequested);
            Assert.NotNull(cancelled.FinishedAt);
            Assert.False(service.Resume(id));
            Assert.True(service.Retry(id));
            TaskSnapshot completed = await WaitForState(service, id, TaskState.Completed);
            Assert.Equal(2, completed.Attempt);
        }

        [Fact]
        public async Task CompletedTaskReleasesWorkClosureAndKeepsHistory()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            string id;
            WeakReference captured = StartCompletedWork(service, out id);

            await WaitForState(service, id, TaskState.Completed);
            Assert.Single(service.GetHistory());
            for (int i = 0; i < 20 && captured.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(10);
            }

            Assert.False(captured.IsAlive);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference StartCompletedWork(TaskService service, out string id)
        {
            var captured = new object();
            id = service.Start("Release", context =>
            {
                GC.KeepAlive(captured);
                return Task.CompletedTask;
            });
            return new WeakReference(captured);
        }

        [Fact]
        public async Task FailedTaskRetriesSameWorkWithANewAttempt()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            int calls = 0;
            string id = service.Start("Retry", context =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    throw new InvalidOperationException("boom");
                }

                context.ReportProgress(75, 512);
                return Task.CompletedTask;
            });

            TaskSnapshot failed = await WaitForState(service, id, TaskState.Failed);
            Assert.Equal("boom", failed.Error);
            Assert.Equal(1, failed.Attempt);
            Assert.False(service.Pause(id));

            Assert.True(service.Retry(id));
            TaskSnapshot completed = await WaitForState(service, id, TaskState.Completed);
            Assert.Equal(2, completed.Attempt);
            Assert.Equal(2, calls);
            Assert.Null(completed.Error);
            Assert.Equal(100, completed.Progress);
            Assert.False(service.Retry(id));
        }

        [Fact]
        public async Task ClearEndedKeepsRunningTasks()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var release = Signal();
            string runningId = service.Start("Running", async context =>
            {
                await release.Task;
                context.Checkpoint();
            });
            string completedId = service.Start("Completed", context => Task.CompletedTask);
            await WaitForState(service, completedId, TaskState.Completed);

            Assert.Equal(1, service.ClearEnded());
            Assert.Equal(0, service.ClearEnded());
            Assert.Equal(runningId, Assert.Single(service.GetTasks()).Id);
            Assert.Single(service.GetActiveTasks());

            release.TrySetResult(true);
            await WaitForState(service, runningId, TaskState.Completed);
            Assert.Equal(1, service.ClearEnded());
            Assert.Empty(service.GetTasks());
        }

        [Fact]
        public async Task ConcurrentWorkersAndReadersKeepSnapshotsConsistent()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            var ids = new string[4];
            int changed = 0;
            service.Changed += (sender, args) => Interlocked.Increment(ref changed);
            for (int n = 0; n < ids.Length; n++)
            {
                ids[n] = service.Start("Concurrent " + n, async context =>
                {
                    for (int i = 1; i <= 200; i++)
                    {
                        context.ReportProgress(i / 2.0, i * 10);
                        if (i % 20 == 0)
                        {
                            context.Checkpoint();
                        }

                        await Task.Yield();
                    }
                });
            }

            Task reader = Task.Run(() =>
            {
                for (int i = 0; i < 1000; i++)
                {
                    TaskSnapshot[] snapshots = service.GetTasks().ToArray();
                    Assert.Equal(4, snapshots.Length);
                    foreach (TaskSnapshot snapshot in snapshots)
                    {
                        Assert.InRange(snapshot.Progress, 0, 100);
                        Assert.InRange(snapshot.SpeedBytesPerSecond, 0, double.MaxValue);
                    }

                    service.GetActiveTasks();
                    service.GetHistory();
                }
            });

            foreach (string id in ids)
            {
                await WaitForState(service, id, TaskState.Completed);
            }

            await reader;
            Assert.Equal(4, service.GetHistory().Count);
            Assert.Empty(service.GetActiveTasks());
            Assert.True(changed >= 800);
        }

        [Fact]
        public async Task QueuedTasksHonorLimitPauseResumeCancelAndStartAfterFailure()
        {
            string settingsPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ml-tasks-" + Guid.NewGuid().ToString("N") + ".json");
            var settings = new MoonLauncher.Core.Settings.Settings(settingsPath);
            settings.Set("download.maxTasks", 1);
            var release = Signal();
            try
            {
                var service = new TaskService(settings);
                var entered = Signal();
                string firstId = service.Start("First", async context =>
                {
                    entered.TrySetResult(true);
                    await release.Task;
                    throw new InvalidOperationException("stop");
                });
                await entered.Task;
                bool thirdRan = false;
                string secondId = service.Start("Second", context => Task.CompletedTask);
                string thirdId = service.Start("Third", context =>
                {
                    thirdRan = true;
                    return Task.CompletedTask;
                });

                Assert.Equal(TaskState.Queued, service.GetTasks().First(task => task.Id == secondId).State);
                Assert.True(service.Pause(secondId));
                Assert.Equal(TaskState.Paused, service.GetTasks().First(task => task.Id == secondId).State);
                Assert.True(service.Resume(secondId));
                Assert.Equal(TaskState.Queued, service.GetTasks().First(task => task.Id == secondId).State);
                Assert.True(service.Cancel(thirdId));
                Assert.Equal(TaskState.Cancelled, service.GetTasks().First(task => task.Id == thirdId).State);
                Assert.False(service.Cancel(thirdId));

                release.TrySetResult(true);
                await WaitForState(service, firstId, TaskState.Failed);
                await WaitForState(service, secondId, TaskState.Completed);
                Assert.False(thirdRan);
                Assert.Equal(3, service.GetHistory().Count);
            }
            finally
            {
                release.TrySetResult(true);
                settings.SaveNow();
                if (System.IO.File.Exists(settingsPath))
                {
                    System.IO.File.Delete(settingsPath);
                }
            }
        }

        [Fact]
        public async Task CancellingTaskInsideStartChangedCallbackReleasesSlot()
        {
            string settingsPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ml-tasks-cancel-" + Guid.NewGuid().ToString("N") + ".json");
            var settings = new MoonLauncher.Core.Settings.Settings(settingsPath);
            settings.Set("download.maxTasks", 1);
            try
            {
                var service = new TaskService(settings);
                bool cancelledOnce = false;
                service.Changed += (sender, args) =>
                {
                    if (cancelledOnce)
                    {
                        return;
                    }

                    TaskSnapshot first = service.GetTasks().FirstOrDefault(t => t.Title == "First");
                    if (first != null && first.State == TaskState.Running)
                    {
                        cancelledOnce = true;
                        service.Cancel(first.Id);
                    }
                };

                string firstId = service.Start("First", context => Task.CompletedTask);
                Assert.Equal(TaskState.Cancelled, service.GetTasks().First(t => t.Id == firstId).State);

                string secondId = service.Start("Second", context => Task.CompletedTask);
                TaskSnapshot second = await WaitForState(service, secondId, TaskState.Completed);
                Assert.Equal(TaskState.Completed, second.State);
            }
            finally
            {
                settings.SaveNow();
                if (System.IO.File.Exists(settingsPath))
                {
                    System.IO.File.Delete(settingsPath);
                }
            }
        }

        private static TaskCompletionSource<bool> Signal()
        {
            return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private static async Task<TaskSnapshot> WaitForState(TaskService service, string id, TaskState state)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                TaskSnapshot snapshot = service.GetTasks().FirstOrDefault(item => item.Id == id);
                if (snapshot != null && snapshot.State == state)
                {
                    return snapshot;
                }

                if (snapshot != null
                    && (snapshot.State == TaskState.Failed || snapshot.State == TaskState.Cancelled)
                    && snapshot.State != state)
                {
                    throw new Xunit.Sdk.XunitException("Unexpected terminal state: " + snapshot.State + ", error: " + snapshot.Error);
                }

                await Task.Delay(10);
            }

            throw new TimeoutException("Task did not reach " + state + ".");
        }
    }
}
