using System;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Ui.Tasks;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Ui.Tasks;
using MoonLauncher.ViewModels.Ui;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class MainViewModelTests
    {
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

        private sealed class FakeNavigation : INavigationService
        {
            public event Action CurrentPageChanged;

            public string CurrentPageKey { get; private set; }

            public bool CanGoBack
            {
                get { return false; }
            }

            public void NavigateTo(string pageKey)
            {
                CurrentPageKey = pageKey;
                var handler = CurrentPageChanged;
                if (handler != null)
                {
                    handler();
                }
            }

            public void Back()
            {
            }
        }

        private sealed class StubViewModel : ViewModelBase
        {
        }

        private sealed class SectionViewModel : ViewModelBase, ISectionAwareViewModel
        {
            public string SelectedSection { get; private set; }

            public void SelectSection(string section)
            {
                SelectedSection = section;
            }
        }

        [Fact]
        public void TitleComesFromLocalization()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

            Assert.Equal("MoonLauncher", viewModel.Title);
        }

        [Fact]
        public void StatusDefaultsToReadyEntry()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

            Assert.Equal("就绪", viewModel.Status);
        }

        [Fact]
        public void CultureChangeRefreshesBoundValues()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());
            var tracked = new PropertyChangedTracker(viewModel);

            try
            {
                L.UseCulture("en-US");

                Assert.Contains("Title", tracked.Changed);
                Assert.Contains("Status", tracked.Changed);
                Assert.Equal("Ready", viewModel.Status);
            }
            finally
            {
                L.UseCulture(L.FallbackCulture);
            }
        }

        [Fact]
        public void SelectingRegisteredEntryShowsPage()
        {
            var navigation = new FakeNavigation();
            var viewModel = new MainViewModel(new InlineDispatcher(), navigation);
            var page = new StubViewModel();
            viewModel.RegisterPage(PageKeys.Home, () => page);

            viewModel.NavItems[0].IsSelected = true;

            Assert.Equal(PageKeys.Home, navigation.CurrentPageKey);
            Assert.Same(page, viewModel.CurrentView);
        }

        [Fact]
        public void UnregisteredNavigationCommandDoesNotChangePage()
        {
            var navigation = new FakeNavigation();
            var viewModel = new MainViewModel(new InlineDispatcher(), navigation);

            viewModel.NavigateCommand.Execute(PageKeys.Versions);

            Assert.Null(navigation.CurrentPageKey);
            Assert.Null(viewModel.CurrentView);
        }

        [Fact]
        public void ShellHasFiveIndexNavigationEntries()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

            Assert.Equal(5, viewModel.NavItems.Count);
            Assert.Equal(PageKeys.Home, viewModel.NavItems[0].Key);
            Assert.Equal(PageKeys.Download, viewModel.NavItems[1].Key);
            Assert.Equal(PageKeys.Multiplayer, viewModel.NavItems[2].Key);
            Assert.Equal(PageKeys.Settings, viewModel.NavItems[3].Key);
            Assert.Equal(PageKeys.More, viewModel.NavItems[4].Key);
        }

        [Fact]
        public void SearchNavigatesToPageAndSection()
        {
            var navigation = new FakeNavigation();
            var viewModel = new MainViewModel(new InlineDispatcher(), navigation);
            var page = new SectionViewModel();
            viewModel.RegisterPage(PageKeys.Download, () => page);
            viewModel.GlobalSearchText = "下载";

            Assert.NotEmpty(viewModel.SearchResults);
            viewModel.ExecuteSearchResultCommand.Execute(viewModel.SearchResults[0]);

            Assert.Equal(PageKeys.Download, navigation.CurrentPageKey);
            Assert.Equal("game", page.SelectedSection);
            Assert.False(viewModel.IsSearchOpen);
        }

        [Fact]
        public void TaskDrawerAndActiveIndicatorAreIndependent()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

            viewModel.HasActiveTasks = true;
            viewModel.ShowTasksCommand.Execute(null);

            Assert.True(viewModel.HasActiveTasks);
            Assert.True(viewModel.IsTaskDrawerOpen);
            viewModel.CloseOverlaysCommand.Execute(null);
            Assert.False(viewModel.IsTaskDrawerOpen);
            Assert.True(viewModel.HasActiveTasks);
        }

        [Fact]
        public void AttachedTasksUseTheProvidedSharedViewModel()
        {
            var service = new TaskService((MoonLauncher.Core.Settings.Settings)null);
            using (var tasks = new TasksViewModel(new InlineDispatcher(), service))
            {
                var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

                viewModel.AttachTasks(tasks);

                Assert.Same(tasks, viewModel.Tasks);
                Assert.False(viewModel.HasActiveTasks);
            }
        }

        [Fact]
        public void VersionTextHasThreeSegments()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

            Assert.Matches(@"^v\d+\.\d+\.\d+$", viewModel.VersionText);
        }

        [Fact]
        public void ToggleSearchOpensClosesAndSupportsKeyboardSelection()
        {
            var navigation = new FakeNavigation();
            var viewModel = new MainViewModel(new InlineDispatcher(), navigation);
            var settings = new SectionViewModel();
            viewModel.RegisterPage(PageKeys.Settings, () => settings);

            viewModel.ToggleSearchCommand.Execute(null);
            Assert.True(viewModel.IsSearchOpen);
            Assert.NotEmpty(viewModel.SearchResults);
            Assert.Same(viewModel.SearchResults[0], viewModel.SelectedSearchResult);

            viewModel.MoveSearchSelection(1);
            Assert.Same(viewModel.SearchResults[1], viewModel.SelectedSearchResult);
            viewModel.MoveSearchSelection(-2);
            Assert.Same(viewModel.SearchResults[viewModel.SearchResults.Count - 1], viewModel.SelectedSearchResult);

            viewModel.GlobalSearchText = "Java";
            Assert.NotEmpty(viewModel.SearchResults);
            viewModel.ConfirmSearchCommand.Execute(null);

            Assert.Equal(PageKeys.Settings, navigation.CurrentPageKey);
            Assert.Equal("sec-java", settings.SelectedSection);
            Assert.False(viewModel.IsSearchOpen);
            Assert.Equal(string.Empty, viewModel.GlobalSearchText);
        }

        [Fact]
        public void ToggleTasksCommandOpensAndClosesDrawer()
        {
            var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());

            viewModel.ToggleTasksCommand.Execute(null);
            Assert.True(viewModel.IsTaskDrawerOpen);

            viewModel.ToggleTasksCommand.Execute(null);
            Assert.False(viewModel.IsTaskDrawerOpen);
        }

        private sealed class PropertyChangedTracker
        {
            public readonly System.Collections.Generic.List<string> Changed =
                new System.Collections.Generic.List<string>();

            public PropertyChangedTracker(object viewModel)
            {
                ((ViewModelBase)viewModel).PropertyChanged += (sender, args) => Changed.Add(args.PropertyName);
            }
        }
    }
}
