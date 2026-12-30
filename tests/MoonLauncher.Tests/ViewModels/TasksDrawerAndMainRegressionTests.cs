using System;
using System.Linq;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.Tasks;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class TasksDrawerAndMainRegressionTests
    {
        [Fact]
        public async Task DrawerTasksRetainsEndedTasksUntilClearEnded()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            using (var viewModel = new TasksViewModel(new DrawerRegressionDispatcher(), service))
            {
                string completedId = service.Start("Completed task", context => Task.CompletedTask);
                string failedId = service.Start("Failed task", context => Task.FromException(new InvalidOperationException("boom")));

                await WaitUntil(() =>
                {
                    TaskSnapshot completed = service.GetTasks().FirstOrDefault(item => item.Id == completedId);
                    TaskSnapshot failed = service.GetTasks().FirstOrDefault(item => item.Id == failedId);
                    return completed != null && failed != null
                        && completed.State == TaskState.Completed
                        && failed.State == TaskState.Failed
                        && viewModel.DrawerTasks.Count == 2;
                });

                Assert.Empty(viewModel.ActiveTasks);
                Assert.False(viewModel.HasActiveTasks);
                Assert.Equal(2, viewModel.DrawerTasks.Count);
                Assert.Contains(viewModel.DrawerTasks, row => row.CanRetry);

                viewModel.ClearEndedCommand.Execute(null);

                Assert.Empty(viewModel.DrawerTasks);
                Assert.Empty(viewModel.Tasks);
            }
        }

        private static async Task WaitUntil(Func<bool> condition)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline)
                {
                    throw new TimeoutException("Condition was not reached.");
                }

                await Task.Delay(10);
            }
        }

        private sealed class DrawerRegressionDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }
    }
}
