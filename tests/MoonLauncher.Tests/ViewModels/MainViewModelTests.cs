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

        [Fact]
        public void GlobalSearchIncludesAllContentResourceSections()
        {
            var navigation = new FakeNavigation();
            var viewModel = new MainViewModel(new InlineDispatcher(), navigation);
            var download = new SectionViewModel();
            viewModel.RegisterPage(PageKeys.Download, () => download);

            string[] queries = new[]
            {
                L.ContentUi.SectionModpack,
                L.ContentUi.SectionResourcePack,
                L.ContentUi.SectionShader,
                L.ContentUi.SectionDataPack,
            };
            string[] expectedSections = new[] { "pack", "resource", "shader", "data" };

            for (int i = 0; i < queries.Length; i++)
            {
                viewModel.ToggleSearchCommand.Execute(null);
                viewModel.GlobalSearchText = queries[i];
                Assert.NotEmpty(viewModel.SearchResults);
                viewModel.ConfirmSearchCommand.Execute(null);

                Assert.Equal(PageKeys.Download, navigation.CurrentPageKey);
                Assert.Equal(expectedSections[i], download.SelectedSection);
            }
        }

        [Fact]
        public void CloseOverlaysClosesAddAccountDialogWithoutReopeningManager()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ml-main-ov-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempDir);
            try
            {
                var settings = new MoonLauncher.Core.Settings.Settings(System.IO.Path.Combine(tempDir, "settings.json"));
                var store = new MoonLauncher.Core.Accounts.AccountStore(
                    settings,
                    new MoonLauncher.Core.Accounts.PlatformAccountCipher(tempDir),
                    System.IO.Path.Combine(tempDir, "accounts.json"));
                var http = new MoonLauncher.Core.Http.NetHttpClient();
                var accounts = new MoonLauncher.ViewModels.Accounts.AccountsViewModel(
                    new InlineDispatcher(),
                    new MoonLauncher.Core.Accounts.AccountService(store),
                    new MoonLauncher.Core.Accounts.MicrosoftAuth(http),
                    new MoonLauncher.Core.Accounts.YggdrasilAuth(http),
                    new MoonLauncher.Core.Accounts.AvatarService(http, System.IO.Path.Combine(tempDir, "avatars")),
                    new StubImageDecoder(),
                    new StubShellService(),
                    new StubClipboardService(),
                    new StubDialogService());
                var viewModel = new MainViewModel(new InlineDispatcher(), new FakeNavigation());
                viewModel.AttachAccounts(accounts);

                accounts.OpenManager();
                accounts.OpenAddDialog();
                Assert.True(accounts.IsAddDialogOpen);
                Assert.False(accounts.IsManagerDialogOpen);

                viewModel.CloseOverlaysCommand.Execute(null);

                Assert.False(accounts.IsAddDialogOpen);
                Assert.False(accounts.IsManagerDialogOpen);
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }
        }

        private sealed class StubImageDecoder : IImageDecoder
        {
            public System.Threading.Tasks.Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
            {
                return System.Threading.Tasks.Task.FromResult(source);
            }

            public System.Threading.Tasks.Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
            {
                return System.Threading.Tasks.Task.FromResult(source);
            }
        }

        private sealed class StubShellService : IShellService
        {
            public void OpenUrl(string url) { }
            public void OpenFolder(string path) { }
            public System.Threading.Tasks.Task<bool> RegisterProtocolAsync(string scheme) { return System.Threading.Tasks.Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class StubClipboardService : IClipboardService
        {
            public void SetText(string text) { }
        }

        private sealed class StubDialogService : IDialogService
        {
            public System.Threading.Tasks.Task ShowMessageAsync(string title, string message) { return System.Threading.Tasks.Task.CompletedTask; }
            public System.Threading.Tasks.Task<bool> ShowConfirmAsync(string title, string message) { return System.Threading.Tasks.Task.FromResult(false); }
            public System.Threading.Tasks.Task<bool> ShowRetryAsync(string title, string message, string retryText) { return System.Threading.Tasks.Task.FromResult(false); }
            public System.Threading.Tasks.Task ShowCrashAsync(MoonLauncher.Abstractions.Game.CrashReport report) { return System.Threading.Tasks.Task.CompletedTask; }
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
