using System;
using System.Linq;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.Plugins;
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

        [Fact]
        public void PluginPageKeyHomeCannotReplaceOrRemoveBuiltinHome()
        {
            var navigation = new DrawerRegressionNavigation();
            using (var viewModel = new MainViewModel(new DrawerRegressionDispatcher(), navigation))
            {
                var builtinHome = new DrawerRegressionPage();
                var externalPage = new DrawerRegressionPage();
                var pluginPage = new WidgetPageViewModel { Key = "plugin-regression-page", Title = "Plugin" };
                viewModel.RegisterPage(PageKeys.Home, () => builtinHome);
                viewModel.RegisterPage("external-regression-page", () => externalPage);

                var collidingNav = new WidgetPageViewModel { Key = PageKeys.Home, Title = "Fake home" };
                var validNav = new WidgetPageViewModel { Key = pluginPage.Key, Title = pluginPage.Title };
                viewModel.SyncPluginPages(
                    new[] { collidingNav, validNav },
                    new[]
                    {
                        new WidgetPageViewModel { Key = PageKeys.Home, Title = "Fake home" },
                        new WidgetPageViewModel { Key = "external-regression-page", Title = "Occupied" },
                        pluginPage,
                    });

                Assert.Same(builtinHome, viewModel.GetOrCreatePage(PageKeys.Home));
                Assert.Same(externalPage, viewModel.GetOrCreatePage("external-regression-page"));
                Assert.Same(pluginPage, viewModel.GetOrCreatePage(pluginPage.Key));
                Assert.Single(viewModel.NavItems, item => item.Key == PageKeys.Home);

                viewModel.NavigateCommand.Execute(PageKeys.Home);
                Assert.Equal(PageKeys.Home, navigation.CurrentPageKey);
                Assert.Same(builtinHome, viewModel.CurrentView);

                viewModel.SyncPluginPages(new WidgetPageViewModel[0], new WidgetPageViewModel[0]);

                Assert.Same(builtinHome, viewModel.GetOrCreatePage(PageKeys.Home));
                Assert.Same(externalPage, viewModel.GetOrCreatePage("external-regression-page"));
                Assert.Null(viewModel.GetOrCreatePage(pluginPage.Key));
                Assert.Equal(5, viewModel.NavItems.Count);
                Assert.Single(viewModel.NavItems, item => item.Key == PageKeys.Home);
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

        private sealed class DrawerRegressionPage : ViewModelBase
        {
        }

        private sealed class DrawerRegressionNavigation : INavigationService
        {
            public event Action CurrentPageChanged;
            public string CurrentPageKey { get; private set; }
            public bool CanGoBack { get { return false; } }

            public void NavigateTo(string pageKey)
            {
                CurrentPageKey = pageKey;
                Action handler = CurrentPageChanged;
                if (handler != null)
                {
                    handler();
                }
            }

            public void Back()
            {
            }
        }
    }
}
