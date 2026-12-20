using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.ViewModels;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class RootDeclarativeTemplatesTests : IDisposable
    {
        private const string L0Fixture = @"{ // 纯文本模板注释
  ""schema"": 1, ""id"": ""my-cover-card"", ""version"": ""0.1.0"", ""kind"": ""l0"",
  ""primitives"": [
    { ""type"": ""locale"", ""culture"": ""zh-CN"", ""entries"": { ""meta.name"": ""我的封面"", ""card.title"": ""默认标题"" } },
    { ""type"": ""widget"", ""id"": ""main-card"", ""title"": ""@meta.name"", ""slot"": ""home.right"", ""cacheSeconds"": 1800,
      ""slots"": { ""title"": { ""type"": ""text"", ""default"": ""@card.title"" } },
      ""layout"": { ""type"": ""box"", ""padding"": ""md"", ""child"": { ""type"": ""text"", ""content"": ""%title"", ""role"": ""title"" } } },
  ],
}";

        private const string L1Fixture = @"{
  ""schema"": 1, ""id"": ""my-l1-decoration"", ""version"": ""0.1.0"", ""kind"": ""l1"",
  ""primitives"": [
    { ""type"": ""widget"", ""id"": ""home-banner"", ""title"": ""L1 首页卡"", ""slot"": ""home.right"",
      ""layout"": { ""type"": ""box"", ""padding"": ""md"", ""child"": { ""type"": ""text"", ""content"": ""首页标题"" } } },
    { ""type"": ""widget"", ""id"": ""accent-theme"", ""title"": ""主题色"", ""slot"": ""theme.tokens"",
      ""tokens"": { ""Brush.Accent"": ""#4F8CFF"" } }
  ]
}";

        private const string NewsFixture = @"{
  ""schema"": 1, ""id"": ""minecraft-news"", ""version"": ""0.1.0"", ""kind"": ""l0"",
  ""permissions"": [
    { ""type"": ""network"", ""domain"": ""launchercontent.mojang.com"" },
    { ""type"": ""network"", ""domain"": ""www.minecraft.net"" }
  ],
  ""primitives"": [
    { ""type"": ""locale"", ""culture"": ""zh-CN"", ""entries"": {
      ""meta.name"": ""Minecraft 新闻"", ""meta.description"": ""获取最新的 Minecraft 新闻"",
      ""widget.loading"": ""正在获取最新资讯…"", ""widget.readMore"": ""查看详情"" } },
    { ""type"": ""locale"", ""culture"": ""en-US"", ""entries"": {
      ""meta.name"": ""Minecraft News"", ""meta.description"": ""Fetch the latest Minecraft news"",
      ""widget.loading"": ""Loading latest news..."", ""widget.readMore"": ""Read more"" } },
    { ""type"": ""widget"", ""id"": ""latest-news"", ""title"": ""@meta.name"", ""description"": ""@meta.description"",
      ""slot"": ""home.right"", ""cacheSeconds"": 1800,
      ""slots"": {
        ""title"": { ""type"": ""text"", ""default"": ""@widget.loading"" },
        ""summary"": { ""type"": ""text"", ""default"": """" },
        ""cover"": { ""type"": ""image"" }, ""link"": { ""type"": ""url"" }
      },
      ""actions"": { ""startup"": [ {
        ""type"": ""fetchJson"", ""url"": ""https://launchercontent.mojang.com/news.json"",
        ""extract"": { ""title"": ""entries[0].title"", ""summary"": ""entries[0].text"",
          ""cover"": ""entries[0].playPageImage.url"", ""link"": ""entries[0].readMoreLink"" }
      } ] },
      ""layout"": {
        ""type"": ""box"", ""backgroundImage"": ""%cover"", ""overlay"": ""scrim"", ""padding"": ""md"",
        ""child"": { ""type"": ""stack"", ""direction"": ""vertical"", ""spacing"": ""sm"", ""children"": [
          { ""type"": ""text"", ""content"": ""%title"", ""role"": ""title"", ""maxLines"": 2 },
          { ""type"": ""text"", ""content"": ""%summary"", ""role"": ""body"", ""maxLines"": 3 },
          { ""type"": ""button"", ""label"": ""@widget.readMore"", ""style"": ""ghost"",
            ""action"": { ""type"": ""openUrl"", ""url"": ""%link"" } }
        ] }
      }
    }
  ]
}";

        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-root-mlp-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task L0AndL1TemplatesParseAndInstallWithExpectedPermissionRules()
        {
            string l0Source = WriteFixture("l0-widget-template.mlp", L0Fixture);
            string l1Source = WriteFixture("l1-widget-template.mlp", L1Fixture);

            using (var manager = CreateManager())
            {
                WidgetInstallResult l0Result = await manager.InstallAsync(l0Source, CancellationToken.None);
                Assert.True(Assert.Single(l0Result.Widgets).IsEnabled);

                WidgetPackageException scopeError = await Assert.ThrowsAsync<WidgetPackageException>(() =>
                    manager.InstallAsync(l1Source, CancellationToken.None));
                Assert.Contains("ui-scope:l1", scopeError.MissingPermissions);

                WidgetInstallResult l1Result = await manager.InstallAsync(l1Source, new[] { "ui-scope:l1" }, CancellationToken.None);
                Assert.Equal(2, l1Result.Widgets.Count);
                Assert.All(l1Result.Widgets, widget => Assert.True(widget.IsEnabled));
                IList<InstalledWidget> all = await manager.GetWidgetsAsync(CancellationToken.None);
                InstalledWidget accent = all.Single(widget => widget.WidgetId == "accent-theme");
                Assert.Equal("#4F8CFF", accent.Contribution.Tokens["Brush.Accent"]);
                InstalledWidget banner = all.Single(widget => widget.WidgetId == "home-banner");
                Assert.False(string.IsNullOrEmpty(banner.Contribution.Layout.Child.Content));
            }
        }

        [Fact]
        public async Task NewsManifestInstallsAndRendersFetchedFieldsCoverAndLink()
        {
            CultureInfo previous = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            try
            {
                string source = WriteFixture("minecraft-news.mlp", NewsFixture);
                using (var manager = CreateManager())
                {
                    WidgetPackageException permissionError = await Assert.ThrowsAsync<WidgetPackageException>(() =>
                        manager.InstallAsync(source, CancellationToken.None));
                    Assert.Equal(2, permissionError.MissingPermissions.Count);

                    await manager.InstallAsync(source, new[] { "launchercontent.mojang.com", "www.minecraft.net" }, CancellationToken.None);
                    IList<InstalledWidget> installed = await manager.GetWidgetsAsync(CancellationToken.None);
                    InstalledWidget news = Assert.Single(installed);
                    Assert.True(news.IsEnabled);
                    Assert.Equal("Minecraft News", news.Title);
                    Assert.Equal("Loading latest news...", news.Contribution.Defaults["title"]);

                    var widgetManager = new SingleWidgetManager(new[] { news });
                    var resources = new StubResourceService
                    {
                        Fields = new Dictionary<string, string>
                        {
                            ["title"] = "Fetched headline",
                            ["summary"] = "Fetched body",
                            ["cover"] = "https://launchercontent.mojang.com/images/cover.jpeg",
                            ["link"] = "https://www.minecraft.net/article/fetched"
                        }
                    };
                    var shell = new RecordingShell();
                    var host = new WidgetUiHostViewModel(widgetManager, resources, shell, new InlineDispatcher());
                    await host.ReloadAsync();

                    WidgetCardViewModel card = Assert.Single(host.HomeCards);
                    var box = Assert.IsType<WidgetBoxNodeViewModel>(card.Root);
                    Assert.True(box.HasBackgroundImage);
                    Assert.True(box.ShowOverlay);
                    Assert.Equal(new byte[] { 9, 8, 7 }, box.BackgroundImageBytes);
                    Assert.Equal("https://launchercontent.mojang.com/images/cover.jpeg", Assert.Single(resources.ImageUrls));
                    var stack = Assert.IsType<WidgetStackNodeViewModel>(box.Child);
                    Assert.Equal("Fetched headline", ((WidgetTextNodeViewModel)stack.Children[0]).Text);
                    Assert.Equal("Fetched body", ((WidgetTextNodeViewModel)stack.Children[1]).Text);
                    var button = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[2]);
                    Assert.Equal("Read more", button.Label);
                    button.ClickCommand.Execute(null);
                    Assert.Equal("https://www.minecraft.net/article/fetched", Assert.Single(shell.OpenedUrls));
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        }

        private string WriteFixture(string name, string content)
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, name);
            File.WriteAllText(path, content);
            return path;
        }

        private WidgetManager CreateManager()
        {
            return new WidgetManager(Path.Combine(_directory, "installed"), new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "settings.json")));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch
            {
            }
        }

        private sealed class SingleWidgetManager : IWidgetManager
        {
            private readonly IList<InstalledWidget> _items;
            public SingleWidgetManager(IList<InstalledWidget> items) { _items = items; }
            public event EventHandler Changed { add { } remove { } }
            public Task<IList<InstalledWidget>> GetWidgetsAsync(CancellationToken cancellationToken) { return Task.FromResult(_items); }
            public Task<WidgetInstallResult> InstallAsync(string sourcePath, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<InstalledWidget> SetEnabledAsync(string pluginId, string widgetId, bool enabled, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task UninstallAsync(string pluginId, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }

        private sealed class StubResourceService : IWidgetResourceService
        {
            public IDictionary<string, string> Fields;
            public readonly List<string> ImageUrls = new List<string>();
            public Task<IDictionary<string, string>> FetchFieldsAsync(string url, IDictionary<string, string> extract, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken) { return Task.FromResult(Fields); }
            public Task<byte[]> FetchImageAsync(string url, IList<string> allowedDomains, int cacheSeconds, CancellationToken cancellationToken)
            {
                ImageUrls.Add(url);
                return Task.FromResult(new byte[] { 9, 8, 7 });
            }
        }

        private sealed class RecordingShell : IShellService
        {
            public readonly List<string> OpenedUrls = new List<string>();
            public void OpenUrl(string url) { OpenedUrls.Add(url); }
            public void OpenFolder(string path) { }
            public Task<bool> RegisterProtocolAsync(string scheme) { return Task.FromResult(false); }
            public bool TryMoveToRecycle(string path) { return false; }
        }

        private sealed class InlineDispatcher : IUiDispatcher
        {
            public bool IsUiThread { get { return true; } }
            public void Post(Action action) { action(); }
            public void Send(Action action) { action(); }
        }
    }
}
