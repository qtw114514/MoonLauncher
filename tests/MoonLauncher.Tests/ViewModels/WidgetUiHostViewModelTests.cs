using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetUiHostViewModelTests
    {
        [Fact]
        public async Task HomeCardMergesFetchedFieldsDownloadsBackgroundAndOpensLink()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(new InstalledWidget(
                "news",
                "top",
                "1.0.0",
                "News",
                "Headlines",
                string.Empty,
                true,
                "l0",
                new[] { "api.example.com" },
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    CacheSeconds = 30,
                    Defaults = new Dictionary<string, string>
                    {
                        { "title", "Default title" },
                        { "summary", "Default summary" },
                        { "cover", "https://img.example.com/default.png" },
                        { "link", "https://example.com/default" },
                    },
                    StartupActions = new List<WidgetFetchActionDefinition>
                    {
                        new WidgetFetchActionDefinition
                        {
                            Type = "fetchJson",
                            Url = "https://api.example.com/news",
                            Extract = new Dictionary<string, string> { { "title", "name" } },
                        },
                    },
                    Layout = new WidgetLayoutNodeDefinition
                    {
                        Type = "box",
                        BackgroundImage = "%cover",
                        Overlay = "true",
                        Padding = "md",
                        Child = new WidgetLayoutNodeDefinition
                        {
                            Type = "stack",
                            Direction = "vertical",
                            Spacing = "lg",
                            Children = new List<WidgetLayoutNodeDefinition>
                            {
                                new WidgetLayoutNodeDefinition { Type = "text", Content = "%title: %summary", Role = "title" },
                                new WidgetLayoutNodeDefinition
                                {
                                    Type = "button",
                                    Label = "Read %title",
                                    Action = new WidgetActionDefinition { Type = "openUrl", Url = "%link" },
                                },
                            },
                        },
                    },
                }));

            var resources = new FakeWidgetResourceService();
            resources.Fields = new Dictionary<string, string>
            {
                { "title", "Fetched title" },
                { "summary", "Fetched summary" },
                { "cover", "https://img.example.com/fetched.png" },
                { "link", "https://example.com/open-me" },
            };
            resources.ImageBytes = new byte[] { 1, 2, 3 };
            var shell = new FakeShellService();
            var host = new WidgetUiHostViewModel(manager, resources, shell, new InlineDispatcher());

            await host.ReloadAsync();

            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            Assert.Equal("News", card.Title);
            Assert.Equal("Headlines", card.Description);
            var box = Assert.IsType<WidgetBoxNodeViewModel>(card.Root);
            Assert.Equal("md", box.Padding);
            Assert.True(box.HasBackgroundImage);
            Assert.True(box.ShowOverlay);
            Assert.Equal(resources.ImageBytes, box.BackgroundImageBytes);
            Assert.Contains("https://img.example.com/fetched.png", resources.ImageUrls);
            var stack = Assert.IsType<WidgetStackNodeViewModel>(box.Child);
            Assert.Equal(20, stack.SpacingValue);
            var text = Assert.IsType<WidgetTextNodeViewModel>(stack.Children[0]);
            Assert.Equal("Fetched title: Fetched summary", text.Text);
            Assert.Equal(20, text.FontSize);
            Assert.True(text.IsBold);
            Assert.Equal(4, text.MaxLines);
            var button = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[1]);
            Assert.Equal("Read Fetched title", button.Label);
            button.ClickCommand.Execute(null);
            Assert.Equal(new[] { "https://example.com/open-me" }, shell.OpenedUrls);
            Assert.Equal(new[] { "api.example.com" }, resources.AllowedDomainsCalls[0]);
        }

        [Fact]
        public async Task InvalidButtonUrlsNeverCallShellOpenUrl()
        {
            string[] urls = { "javascript:alert(1)", "file:///tmp/a", "ftp://example.com/a", "/relative", "" };
            var manager = new FakeWidgetManager();
            var children = new List<WidgetLayoutNodeDefinition>();
            foreach (string url in urls)
            {
                children.Add(new WidgetLayoutNodeDefinition
                {
                    Type = "button",
                    Label = "go",
                    Action = new WidgetActionDefinition { Type = "openUrl", Url = url },
                });
            }

            manager.Items.Add(CreateWidget("home.right", new WidgetLayoutNodeDefinition { Type = "stack", Children = children }));
            var shell = new FakeShellService();
            var host = new WidgetUiHostViewModel(manager, new FakeWidgetResourceService(), shell, new InlineDispatcher());

            await host.ReloadAsync();
            var stack = Assert.IsType<WidgetStackNodeViewModel>(Assert.Single(host.HomeCards).Root);
            foreach (WidgetNodeViewModel child in stack.Children)
            {
                ((WidgetButtonNodeViewModel)child).ClickCommand.Execute(null);
            }

            Assert.Empty(shell.OpenedUrls);
        }

        [Fact]
        public async Task RemovingWidgetClearsHostOutputsAndStaleLoadDoesNotOverwriteNewerLoad()
        {
            var manager = new FakeWidgetManager();
            var widget = new InstalledWidget(
                "p",
                "w",
                "1",
                "Styled",
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "theme.tokens",
                    Tokens = new Dictionary<string, string> { { "accent", "#ff0000" } },
                });
            manager.Items.Add(widget);
            manager.Items.Add(new InstalledWidget(
                "p",
                "bg",
                "1",
                "Bg",
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "app.background",
                    Layout = new WidgetLayoutNodeDefinition { Type = "box", BackgroundImage = "https://img.example.com/bg.png" },
                }));
            manager.Items.Add(CreateWidget("home.right", new WidgetLayoutNodeDefinition { Type = "text", Content = "Card" }));

            var resources = new FakeWidgetResourceService { ImageBytes = new byte[] { 9, 8 } };
            var host = new WidgetUiHostViewModel(manager, resources, new FakeShellService(), new InlineDispatcher());
            await host.ReloadAsync();

            Assert.NotEmpty(host.HomeCards);
            Assert.Equal("#ff0000", host.ThemeTokens["accent"]);
            Assert.True(host.HasBackgroundImage);

            manager.Items.Clear();
            manager.RaiseChanged();
            await host.LastLoadTask;

            Assert.Empty(host.HomeCards);
            Assert.Empty(host.ThemeTokens);
            Assert.Empty(host.Pages);
            Assert.Empty(host.NavPages);
            Assert.Null(host.BackgroundImageBytes);
            Assert.False(host.HasBackgroundImage);

            var gate = new TaskCompletionSource<IDictionary<string, string>>();
            manager.Items.Add(new InstalledWidget(
                "p",
                "fetch",
                "1",
                "Fetch",
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    Defaults = new Dictionary<string, string> { { "text", "default" } },
                    StartupActions = new List<WidgetFetchActionDefinition>
                    {
                        new WidgetFetchActionDefinition { Type = "fetchJson", Url = "https://slow.example.com" },
                    },
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "%text" },
                }));
            resources.StalledFields = gate;
            Task oldLoad = host.ReloadAsync();
            resources.StalledFields = null;
            await host.ReloadAsync();
            gate.SetResult(new Dictionary<string, string> { { "text", "stale" } });
            await oldLoad;

            WidgetCardViewModel current = Assert.Single(host.HomeCards);
            Assert.Equal("default", ((WidgetTextNodeViewModel)current.Root).Text);
        }

        [Fact]
        public async Task NavPagesExplicitPagesSettingsAndThemeTokensFollowPrecedenceRules()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(new InstalledWidget(
                "l1",
                "nav1",
                "1",
                "Nav One",
                string.Empty,
                string.Empty,
                true,
                "l1",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "nav.items",
                    PageKey = "shared-page",
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "Nav layout" },
                }));
            manager.Items.Add(new InstalledWidget(
                "l1",
                "nav2",
                "1",
                "Nav Two",
                string.Empty,
                string.Empty,
                true,
                "l1",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "nav.items",
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "Second nav layout" },
                }));
            manager.Items.Add(new InstalledWidget(
                "l1",
                "page",
                "1",
                "Explicit",
                string.Empty,
                string.Empty,
                true,
                "l1",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "app.page",
                    PageKey = "shared-page",
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "Explicit layout" },
                }));
            manager.Items.Add(new InstalledWidget(
                "l0",
                "cfg",
                "1",
                "Config",
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "settings.section",
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "Setting" },
                }));
            manager.Items.Add(CreateTokenWidget("t1", new Dictionary<string, string> { { "a", "1" }, { "shared", "first" } }));
            manager.Items.Add(CreateTokenWidget("t2", new Dictionary<string, string> { { "shared", "second" } }));

            var host = new WidgetUiHostViewModel(manager, new FakeWidgetResourceService(), null, new InlineDispatcher());
            await host.ReloadAsync();

            Assert.Equal(2, host.NavPages.Count);
            Assert.Equal(2, host.Pages.Count);
            WidgetPageViewModel shared = host.Pages.Single(page => page.Key == "shared-page");
            Assert.Equal("Explicit", shared.Title);
            Assert.Equal("Explicit layout", ((WidgetTextNodeViewModel)shared.Root).Text);
            Assert.Contains(host.Pages, page => page.Key == "plugin-l1-nav2");
            Assert.Single(host.NavPages, page => page.Key == "shared-page");
            Assert.Equal("sec-plugin-cfg", Assert.Single(host.SettingsSections).Key);
            Assert.Equal("1", host.ThemeTokens["a"]);
            Assert.Equal("second", host.ThemeTokens["shared"]);
        }

        [Fact]
        public async Task HomeCardsAreDistributedAcrossFourQuadrantsInOrder()
        {
            var manager = new FakeWidgetManager();
            for (int i = 0; i < 6; i++)
            {
                manager.Items.Add(new InstalledWidget(
                    "p" + i,
                    "w" + i,
                    "1",
                    "Card " + i,
                    string.Empty,
                    string.Empty,
                    true,
                    "l0",
                    null,
                    new WidgetContributionDefinition
                    {
                        Slot = "home.right",
                        Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "card-" + i },
                    }));
            }

            var host = new WidgetUiHostViewModel(manager, new FakeWidgetResourceService(), null, new InlineDispatcher());
            await host.ReloadAsync();

            Assert.True(host.HasHomeCards);
            Assert.Equal(6, host.HomeCards.Count);
            Assert.Equal(new[] { "card-0", "card-4" }, host.HomeCardsTopLeft.Select(card => ((WidgetTextNodeViewModel)card.Root).Text));
            Assert.Equal(new[] { "card-1", "card-5" }, host.HomeCardsTopRight.Select(card => ((WidgetTextNodeViewModel)card.Root).Text));
            Assert.Equal("card-2", Assert.Single(host.HomeCardsBottomLeft).Root is WidgetTextNodeViewModel bottomLeft ? bottomLeft.Text : null);
            Assert.Equal("card-3", Assert.Single(host.HomeCardsBottomRight).Root is WidgetTextNodeViewModel bottomRight ? bottomRight.Text : null);

            manager.Items.Clear();
            await host.ReloadAsync();

            Assert.False(host.HasHomeCards);
            Assert.Empty(host.HomeCardsTopLeft);
            Assert.Empty(host.HomeCardsTopRight);
            Assert.Empty(host.HomeCardsBottomLeft);
            Assert.Empty(host.HomeCardsBottomRight);
        }

        private static InstalledWidget CreateTokenWidget(string id, IDictionary<string, string> tokens)
        {
            return new InstalledWidget(
                "theme",
                id,
                "1",
                id,
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition { Slot = "theme.tokens", Tokens = tokens });
        }

        private static InstalledWidget CreateWidget(string slot, WidgetLayoutNodeDefinition layout)
        {
            return new InstalledWidget(
                "p",
                "w" + slot,
                "1",
                "Title",
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition { Slot = slot, Layout = layout });
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }

        private sealed class FakeShellService : IShellService
        {
            public readonly List<string> OpenedUrls = new List<string>();
            public void OpenUrl(string url) { OpenedUrls.Add(url); }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class FakeWidgetResourceService : IWidgetResourceService
        {
            public IDictionary<string, string> Fields = new Dictionary<string, string>();
            public TaskCompletionSource<IDictionary<string, string>> StalledFields;
            public byte[] ImageBytes = new byte[] { 1 };
            public readonly List<string> ImageUrls = new List<string>();
            public readonly List<IList<string>> AllowedDomainsCalls = new List<IList<string>>();

            public Task<IDictionary<string, string>> FetchFieldsAsync(string url, IDictionary<string, string> extract, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                AllowedDomainsCalls.Add(allowedDomains);
                if (StalledFields != null)
                {
                    return StalledFields.Task;
                }

                return Task.FromResult(Fields);
            }

            public Task<byte[]> FetchImageAsync(string url, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                ImageUrls.Add(url);
                return Task.FromResult(ImageBytes);
            }
        }

        private sealed class FakeWidgetManager : IWidgetManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public event EventHandler Changed;
            public void RaiseChanged()
            {
                EventHandler handler = Changed;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }

            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<InstalledWidget>>(new List<InstalledWidget>(Items));
            }

            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken)
            {
                return Task.FromResult(new WidgetInstallResult("p", "1", Items));
            }

            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken)
            {
                return Task.FromResult(InstalledWidgetRef);
            }

            private static readonly InstalledWidget InstalledWidgetRef = new InstalledWidget("p", "w", "1", "w", "", "", true);

            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken) { return Task.FromResult(0); }
        }
    }
}
