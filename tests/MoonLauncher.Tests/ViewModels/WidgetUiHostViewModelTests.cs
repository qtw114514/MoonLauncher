using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Plugins;
using MoonLauncher.ViewModels.Ui;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public sealed class WidgetUiHostViewModelTests
    {
        [Fact]
        public async Task HomeCardRendersAllSevenNodeTypesDecodesImagesDispatchesCommandsAndRefreshes()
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
                new[] { "api.example.com", "img.example.com" },
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    Size = "lg",
                    CacheSeconds = 1800,
                    Slots = new Dictionary<string, WidgetSlotDefinition>
                    {
                        { "title", new WidgetSlotDefinition { Type = "text", DefaultValue = "Default title" } },
                        { "summary", new WidgetSlotDefinition { Type = "text", DefaultValue = "" } },
                        { "empty", new WidgetSlotDefinition { Type = "text", DefaultValue = "" } },
                        { "cover", new WidgetSlotDefinition { Type = "image" } },
                        { "link", new WidgetSlotDefinition { Type = "url" } },
                        { "items", new WidgetSlotDefinition { Type = "list", MaxItems = 3 } },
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
                        Overlay = "scrim",
                        Padding = "md",
                        Child = new WidgetLayoutNodeDefinition
                        {
                            Type = "stack",
                            Direction = "vertical",
                            Spacing = "lg",
                            Children = new List<WidgetLayoutNodeDefinition>
                            {
                                new WidgetLayoutNodeDefinition { Type = "badge", Content = "Hot", Tone = "accent" },
                                new WidgetLayoutNodeDefinition { Type = "text", Content = "Latest: {title}", Role = "title" },
                                new WidgetLayoutNodeDefinition { Type = "text", Content = "Hidden", Role = "body", VisibleWhen = "%empty" },
                                new WidgetLayoutNodeDefinition { Type = "image", Source = "%cover", Height = "sm", Alt = "Cover" },
                                new WidgetLayoutNodeDefinition
                                {
                                    Type = "list",
                                    Source = "%items",
                                    MaxItems = 2,
                                    ItemTemplate = new WidgetLayoutNodeDefinition { Type = "text", Content = "{item.label}", Role = "caption" },
                                },
                                new WidgetLayoutNodeDefinition
                                {
                                    Type = "button",
                                    Label = "Read %title",
                                    Style = "primary",
                                    Action = new WidgetActionDefinition { Type = "openUrl", Url = "%link" },
                                },
                                new WidgetLayoutNodeDefinition
                                {
                                    Type = "button",
                                    Label = "Go home",
                                    Style = "ghost",
                                    Action = new WidgetActionDefinition { Type = "runCommand", Id = "navigation.home" },
                                },
                            },
                        },
                    },
                }));

            var resources = new FakeWidgetResourceService
            {
                Result = new WidgetFetchResult(
                    new Dictionary<string, string>
                    {
                        { "title", "Fetched title" },
                        { "summary", "Fetched summary" },
                        { "cover", "https://img.example.com/fetched.png" },
                        { "link", "https://api.example.com/open-me" },
                    },
                    new Dictionary<string, IList<IDictionary<string, string>>>
                    {
                        {
                            "items",
                            new List<IDictionary<string, string>>
                            {
                                new Dictionary<string, string> { { "label", "One" } },
                                new Dictionary<string, string> { { "label", "Two" } },
                                new Dictionary<string, string> { { "label", "Three" } },
                            }
                        },
                    }),
                ImageBytes = new byte[] { 1, 2, 3 },
            };
            var shell = new FakeShellService();
            var decoder = new FakeImageDecoder();
            var commands = new FakeCommandDispatcher();
            var host = new WidgetUiHostViewModel(manager, resources, shell, new InlineDispatcher(), decoder, commands);

            await host.ReloadAsync();

            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            Assert.Equal("News", card.Title);
            Assert.Equal("Headlines", card.Description);
            Assert.Equal("lg", card.Size);
            Assert.Equal(2, card.ColumnSpan);
            Assert.Equal(2, card.RowSpan);
            Assert.True(card.HasRefreshAction);
            var box = Assert.IsType<WidgetBoxNodeViewModel>(card.Root);
            Assert.Equal("md", box.Padding);
            Assert.True(box.HasBackgroundImage);
            Assert.True(box.ShowOverlay);
            Assert.Equal(512, decoder.LastMaxWidth);

            var stack = Assert.IsType<WidgetStackNodeViewModel>(box.Child);
            Assert.Equal(ThemeTokens.SpacingPage, stack.SpacingValue);
            Assert.Equal(6, stack.Children.Count);

            var badge = Assert.IsType<WidgetBadgeNodeViewModel>(stack.Children[0]);
            Assert.True(badge.IsAccent);
            Assert.Equal("Hot", badge.Content);

            var text = Assert.IsType<WidgetTextNodeViewModel>(stack.Children[1]);
            Assert.Equal("Latest: Fetched title", text.Text);
            Assert.Equal(ThemeTokens.FontSizeTitle, text.FontSize);
            Assert.True(text.IsBold);

            var image = Assert.IsType<WidgetImageNodeViewModel>(stack.Children[2]);
            Assert.True(image.HasImage);
            Assert.Equal("Cover", image.Alt);

            var list = Assert.IsType<WidgetListNodeViewModel>(stack.Children[3]);
            Assert.Equal(2, list.Items.Count);
            Assert.Equal("One", ((WidgetTextNodeViewModel)list.Items[0]).Text);
            Assert.Equal("Two", ((WidgetTextNodeViewModel)list.Items[1]).Text);

            var openButton = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[4]);
            Assert.True(openButton.IsPrimary);
            Assert.Equal("Read Fetched title", openButton.Label);
            openButton.ClickCommand.Execute(null);
            Assert.Equal(new[] { "https://api.example.com/open-me" }, shell.OpenedUrls);

            var cmdButton = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[5]);
            Assert.False(cmdButton.IsPrimary);
            cmdButton.ClickCommand.Execute(null);
            Assert.Equal(new[] { "navigation.home" }, commands.Dispatched);

            await host.RefreshCardAsync("news", "top", CancellationToken.None);
            Assert.False(resources.BypassCalls[0]);
            Assert.True(resources.BypassCalls[1]);
        }

        [Fact]
        public async Task InvalidAndHttpButtonUrlsNeverCallShellOpenUrl()
        {
            string[] urls = { "http://example.com/a", "javascript:alert(1)", "file:///tmp/a", "ftp://example.com/a", "/relative", "" };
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

            manager.Items.Add(CreateWidget("w1", new WidgetLayoutNodeDefinition { Type = "stack", Children = children }));
            var shell = new FakeShellService();
            var host = new WidgetUiHostViewModel(manager, new FakeWidgetResourceService(), shell, new InlineDispatcher());

            await host.ReloadAsync();
            WidgetCardViewModel card = Assert.Single(host.HomeCards);
            Assert.Equal("md", card.Size);
            Assert.Equal(2, card.ColumnSpan);
            Assert.Equal(1, card.RowSpan);
            Assert.False(card.HasRefreshAction);
            var stack = Assert.IsType<WidgetStackNodeViewModel>(card.Root);
            foreach (WidgetNodeViewModel child in stack.Children)
            {
                ((WidgetButtonNodeViewModel)child).ClickCommand.Execute(null);
            }

            Assert.Empty(shell.OpenedUrls);
        }

        [Fact]
        public async Task FailingStartupActionKeepsDefaultAndStaleLoadDoesNotOverwrite()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(new InstalledWidget(
                "p",
                "fetch",
                "1.0.0",
                "Fetch",
                string.Empty,
                string.Empty,
                true,
                "l0",
                new[] { "slow.example.com" },
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    CacheSeconds = 60,
                    Slots = new Dictionary<string, WidgetSlotDefinition>
                    {
                        { "text", new WidgetSlotDefinition { Type = "text", DefaultValue = "default" } },
                    },
                    StartupActions = new List<WidgetFetchActionDefinition>
                    {
                        new WidgetFetchActionDefinition { Type = "fetchJson", Url = "https://slow.example.com/a" },
                    },
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = "%text" },
                }));

            var resources = new FakeWidgetResourceService { ThrowOnFetch = true };
            var host = new WidgetUiHostViewModel(manager, resources, new FakeShellService(), new InlineDispatcher());
            await host.ReloadAsync();
            Assert.Equal("default", ((WidgetTextNodeViewModel)Assert.Single(host.HomeCards).Root).Text);

            resources.ThrowOnFetch = false;
            var gate = new TaskCompletionSource<WidgetFetchResult>();
            resources.StalledResult = gate;
            Task oldLoad = host.ReloadAsync();
            resources.StalledResult = null;
            await host.ReloadAsync();
            gate.SetResult(new WidgetFetchResult(new Dictionary<string, string> { { "text", "stale" } }));
            await oldLoad;

            Assert.Equal("default", ((WidgetTextNodeViewModel)Assert.Single(host.HomeCards).Root).Text);

            manager.Items.Clear();
            manager.RaiseChanged();
            await host.LastLoadTask;
            Assert.Empty(host.HomeCards);
        }

        [Fact]
        public async Task ReordersResizesPersistsHidesAndResetsHomeCards()
        {
            var manager = new FakeWidgetManager();
            manager.Items.Add(CreateSizedWidget("p1", "a", "md", new[] { "sm", "md", "lg" }));
            manager.Items.Add(CreateSizedWidget("p2", "b", "sm", new[] { "sm" }));
            manager.Items.Add(CreateSizedWidget("p3", "c", "lg", new[] { "md", "lg" }));

            var layoutStore = new InMemoryLayoutStore();
            layoutStore.Save(new HomeWidgetLayoutSnapshot(
                new[] { "p3/c", "p1/a" },
                new Dictionary<string, string>
                {
                    { "p1/a", "sm" },
                    { "p2/b", "lg" },
                }));

            var host = new WidgetUiHostViewModel(manager, new FakeWidgetResourceService(), new FakeShellService(), new InlineDispatcher(), null, null, layoutStore);
            await host.ReloadAsync();

            Assert.Equal(3, host.HomeCards.Count);
            Assert.Equal("c", host.HomeCards[0].WidgetId);
            Assert.Equal("a", host.HomeCards[1].WidgetId);
            Assert.Equal("b", host.HomeCards[2].WidgetId);

            Assert.Equal("sm", host.HomeCards[1].Size);
            Assert.Equal(1, host.HomeCards[1].ColumnSpan);
            Assert.Equal(1, host.HomeCards[1].RowSpan);
            Assert.True(host.HomeCards[1].IsSmall);
            Assert.True(host.HomeCards[1].CanResize);

            Assert.Equal("sm", host.HomeCards[2].Size);
            Assert.False(host.HomeCards[2].CanResize);

            Assert.False(host.HomeCards[0].CanMoveEarlier);
            Assert.True(host.HomeCards[0].CanMoveLater);
            Assert.True(host.HomeCards[1].CanMoveEarlier);
            Assert.True(host.HomeCards[1].CanMoveLater);
            Assert.True(host.HomeCards[2].CanMoveEarlier);
            Assert.False(host.HomeCards[2].CanMoveLater);

            host.ReorderCommand.Execute(new WidgetReorderRequest(2, 0));
            Assert.Equal(new[] { "b", "c", "a" }, new[] { host.HomeCards[0].WidgetId, host.HomeCards[1].WidgetId, host.HomeCards[2].WidgetId });
            Assert.Equal(new[] { "p2/b", "p3/c", "p1/a" }, layoutStore.Load().Order);

            host.HomeCards[2].MoveEarlierCommand.Execute(null);
            Assert.Equal(new[] { "b", "a", "c" }, new[] { host.HomeCards[0].WidgetId, host.HomeCards[1].WidgetId, host.HomeCards[2].WidgetId });

            host.HomeCards[1].SetLargeCommand.Execute(null);
            Assert.Equal("lg", host.HomeCards[1].Size);
            Assert.Equal(2, host.HomeCards[1].ColumnSpan);
            Assert.Equal(2, host.HomeCards[1].RowSpan);
            Assert.True(host.HomeCards[1].IsLarge);
            Assert.Equal("lg", layoutStore.Load().Sizes["p1/a"]);

            host.SetCardSize("p2", "b", "lg");
            Assert.Equal("sm", host.HomeCards[0].Size);

            host.HomeCards[2].CycleSizeCommand.Execute(null);
            Assert.Equal("md", host.HomeCards[2].Size);

            await host.HideCardAsync("p2", "b");
            Assert.Equal(new[] { "p2/b:False" }, manager.EnabledCalls);

            host.ResetLayoutCommand.Execute(null);
            await host.LastLoadTask;
            Assert.Empty(layoutStore.Load().Order);
            Assert.Empty(layoutStore.Load().Sizes);
            Assert.Equal(new[] { "a", "b", "c" }, new[] { host.HomeCards[0].WidgetId, host.HomeCards[1].WidgetId, host.HomeCards[2].WidgetId });
            Assert.Equal("md", host.HomeCards[0].Size);
            Assert.Equal("lg", host.HomeCards[2].Size);
        }

        private static InstalledWidget CreateSizedWidget(string pluginId, string widgetId, string size, IList<string> supportedSizes)
        {
            return new InstalledWidget(
                pluginId,
                widgetId,
                "1.0.0",
                widgetId,
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition
                {
                    Slot = "home.right",
                    Size = size,
                    SupportedSizes = supportedSizes,
                    Layout = new WidgetLayoutNodeDefinition { Type = "text", Content = widgetId },
                });
        }

        private static InstalledWidget CreateWidget(string id, WidgetLayoutNodeDefinition layout)
        {
            return new InstalledWidget(
                "p",
                id,
                "1.0.0",
                "Title",
                string.Empty,
                string.Empty,
                true,
                "l0",
                null,
                new WidgetContributionDefinition { Slot = "home.right", Layout = layout });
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

        private sealed class FakeImageDecoder : IImageDecoder
        {
            public int LastMaxWidth;
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth) { LastMaxWidth = maxWidth; return Task.FromResult(source); }
            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex) { return Task.FromResult(source); }
        }

        private sealed class FakeCommandDispatcher : IWidgetCommandDispatcher
        {
            public readonly List<string> Dispatched = new List<string>();
            public void Register(string id, Func<Task> handler) { }
            public Task DispatchAsync(string id) { Dispatched.Add(id); return Task.CompletedTask; }
        }

        private sealed class FakeWidgetResourceService : IWidgetResourceService
        {
            public WidgetFetchResult Result = new WidgetFetchResult();
            public TaskCompletionSource<WidgetFetchResult> StalledResult;
            public bool ThrowOnFetch;
            public byte[] ImageBytes = new byte[] { 1 };
            public readonly List<bool> BypassCalls = new List<bool>();

            public Task<WidgetFetchResult> FetchJsonAsync(
                string url,
                IDictionary<string, string> scalarExtract,
                IDictionary<string, WidgetListExtractDefinition> listExtract,
                IList<string> allowedHosts,
                int cacheSeconds,
                bool bypassCache,
                CancellationToken cancellationToken)
            {
                BypassCalls.Add(bypassCache);
                if (ThrowOnFetch)
                {
                    throw new InvalidOperationException("network error");
                }

                if (StalledResult != null)
                {
                    return StalledResult.Task;
                }

                return Task.FromResult(Result);
            }

            public Task<WidgetFetchResult> FetchTextAsync(
                string url,
                IDictionary<string, WidgetRegexExtractDefinition> regexExtract,
                IList<string> allowedHosts,
                int cacheSeconds,
                bool bypassCache,
                CancellationToken cancellationToken)
            {
                BypassCalls.Add(bypassCache);
                return Task.FromResult(Result);
            }

            public Task<byte[]> FetchImageAsync(string url, IList<string> allowedHosts, int cacheSeconds, bool bypassCache, CancellationToken cancellationToken)
            {
                return Task.FromResult(ImageBytes);
            }
        }

        private sealed class FakeWidgetManager : IWidgetManager
        {
            public readonly List<InstalledWidget> Items = new List<InstalledWidget>();
            public readonly List<string> EnabledCalls = new List<string>();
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
                return Task.FromResult(new WidgetInstallResult("p", "1.0.0", Items));
            }

            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken)
            {
                EnabledCalls.Add(pluginId + "/" + widgetId + ":" + enabled);
                return Task.FromResult(new InstalledWidget(pluginId, widgetId, "1.0.0", widgetId, "", "", enabled));
            }

            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken)
            {
                return Task.FromResult(0);
            }
        }

        private sealed class InMemoryLayoutStore : IWidgetHomeLayoutStore
        {
            private HomeWidgetLayoutSnapshot _snapshot = new HomeWidgetLayoutSnapshot();

            public HomeWidgetLayoutSnapshot Load()
            {
                return new HomeWidgetLayoutSnapshot(
                    new List<string>(_snapshot.Order),
                    new Dictionary<string, string>(_snapshot.Sizes, StringComparer.Ordinal));
            }

            public void Save(HomeWidgetLayoutSnapshot snapshot)
            {
                _snapshot = snapshot == null
                    ? new HomeWidgetLayoutSnapshot()
                    : new HomeWidgetLayoutSnapshot(
                        new List<string>(snapshot.Order),
                        new Dictionary<string, string>(snapshot.Sizes, StringComparer.Ordinal));
            }

            public void Reset()
            {
                _snapshot = new HomeWidgetLayoutSnapshot();
            }
        }
    }
}
