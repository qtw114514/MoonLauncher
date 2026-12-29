using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Plugins.L0;
using MoonLauncher.ViewModels.Ui.Plugins;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class RootDeclarativeTemplatesTests : IDisposable
    {
        private const string NewsFixture = @"{
  ""schema"": 1,
  ""id"": ""minecraft-news"",
  ""version"": ""0.1.0"",
  ""minHostVersion"": ""0.2.0"",
  ""kind"": ""l0"",
  ""name"": ""@meta.name"",
  ""author"": ""MoonLauncher Official"",
  ""description"": ""@meta.description"",
  ""hosts"": [
    ""launchercontent.mojang.com"",
    ""www.minecraft.net""
  ],
  ""primitives"": [
    {
      ""type"": ""locale"",
      ""culture"": ""zh-CN"",
      ""entries"": {
        ""meta.name"": ""Minecraft 新闻"",
        ""meta.description"": ""获取最新的 Minecraft 新闻"",
        ""widget.loading"": ""正在获取最新资讯…"",
        ""widget.readMore"": ""查看详情"",
        ""widget.badge"": ""资讯""
      }
    },
    {
      ""type"": ""locale"",
      ""culture"": ""en-US"",
      ""entries"": {
        ""meta.name"": ""Minecraft News"",
        ""meta.description"": ""Fetch the latest Minecraft news"",
        ""widget.loading"": ""Loading latest news..."",
        ""widget.readMore"": ""Read more"",
        ""widget.badge"": ""News""
      }
    },
    {
      ""type"": ""widget"",
      ""id"": ""latest-news"",
      ""title"": ""@meta.name"",
      ""description"": ""@meta.description"",
      ""icon"": ""news"",
      ""slot"": ""home.right"",
      ""cacheSeconds"": 1800,
      ""slots"": {
        ""title"": { ""type"": ""text"", ""default"": ""@widget.loading"" },
        ""summary"": { ""type"": ""text"", ""default"": """" },
        ""cover"": { ""type"": ""image"" },
        ""link"": { ""type"": ""url"" }
      },
      ""actions"": {
        ""startup"": [
          {
            ""type"": ""fetchJson"",
            ""url"": ""https://launchercontent.mojang.com/news.json"",
            ""extract"": {
              ""title"": ""entries[0].title"",
              ""summary"": ""entries[0].text"",
              ""cover"": ""entries[0].playPageImage.url"",
              ""link"": ""entries[0].readMoreLink""
            }
          }
        ]
      },
      ""layout"": {
        ""type"": ""box"",
        ""backgroundImage"": ""%cover"",
        ""overlay"": ""scrim"",
        ""padding"": ""md"",
        ""child"": {
          ""type"": ""stack"",
          ""direction"": ""vertical"",
          ""spacing"": ""sm"",
          ""children"": [
            { ""type"": ""badge"", ""content"": ""@widget.badge"", ""tone"": ""accent"" },
            { ""type"": ""text"", ""content"": ""%title"", ""role"": ""title"", ""maxLines"": 2 },
            { ""type"": ""text"", ""content"": ""%summary"", ""role"": ""body"", ""maxLines"": 3, ""visibleWhen"": ""%summary"" },
            { ""type"": ""button"", ""label"": ""@widget.readMore"", ""style"": ""ghost"", ""visibleWhen"": ""%link"",
              ""action"": { ""type"": ""openUrl"", ""url"": ""%link"" } }
          ]
        }
      }
    }
  ]
}";

        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-root-mlp-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task OfficialL0TemplateInstallsAndBuildsCard()
        {
            string repoRoot = FindRoot();
            string manifestPath = Path.Combine(repoRoot, "plugins", "l0-widget-template", "package", "manifest.json");
            using (var manager = CreateManager())
            {
                WidgetInstallResult result = await manager.InstallAsync(manifestPath, CancellationToken.None);
                Assert.False(Assert.Single(result.Widgets).IsEnabled);
                await manager.SetEnabledAsync("sample-l0-card", "welcome-card", true, CancellationToken.None);

                var host = new WidgetUiHostViewModel(manager, null, null, new InlineDispatcher());
                await host.ReloadAsync();
                WidgetCardViewModel card = Assert.Single(host.HomeCards);
                var box = Assert.IsType<WidgetBoxNodeViewModel>(card.Root);
                var stack = Assert.IsType<WidgetStackNodeViewModel>(box.Child);
                Assert.IsType<WidgetBadgeNodeViewModel>(stack.Children[0]);
                Assert.IsType<WidgetTextNodeViewModel>(stack.Children[1]);
                Assert.IsType<WidgetTextNodeViewModel>(stack.Children[2]);
            }
        }

        [Fact]
        public async Task NewsManifestInstallsEnablesAndRendersFetchedFieldsCoverAndLink()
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
                    await manager.SetEnabledAsync("minecraft-news", "latest-news", true, CancellationToken.None);
                    InstalledWidget news = Assert.Single(await manager.GetWidgetsAsync(CancellationToken.None));
                    Assert.True(news.IsEnabled);
                    Assert.Equal("Minecraft News", news.Title);
                    Assert.Equal("MoonLauncher Official", news.Author);
                    Assert.Equal("Loading latest news...", news.Contribution.Slots["title"].DefaultValue);

                    var widgetManager = new SingleWidgetManager(new[] { news });
                    var resources = new StubResourceService
                    {
                        Result = new WidgetFetchResult(new Dictionary<string, string>
                        {
                            ["title"] = "Fetched headline",
                            ["summary"] = "Fetched body",
                            ["cover"] = "/images/cover.jpeg",
                            ["link"] = "https://www.minecraft.net/article/fetched",
                        })
                    };
                    var shell = new RecordingShell();
                    var decoder = new RecordingImageDecoder();
                    var host = new WidgetUiHostViewModel(widgetManager, resources, shell, new InlineDispatcher(), decoder);
                    await host.ReloadAsync();

                    WidgetCardViewModel card = Assert.Single(host.HomeCards);
                    var box = Assert.IsType<WidgetBoxNodeViewModel>(card.Root);
                    Assert.True(box.HasBackgroundImage);
                    Assert.True(box.ShowOverlay);
                    Assert.Equal(512, decoder.LastMaxWidth);
                    Assert.Equal("https://launchercontent.mojang.com/images/cover.jpeg", Assert.Single(resources.ImageUrls));
                    var stack = Assert.IsType<WidgetStackNodeViewModel>(box.Child);
                    Assert.Equal("News", ((WidgetBadgeNodeViewModel)stack.Children[0]).Content);
                    Assert.Equal("Fetched headline", ((WidgetTextNodeViewModel)stack.Children[1]).Text);
                    Assert.Equal("Fetched body", ((WidgetTextNodeViewModel)stack.Children[2]).Text);
                    var button = Assert.IsType<WidgetButtonNodeViewModel>(stack.Children[3]);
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

        private static string FindRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "MoonLauncher.sln")))
            {
                directory = directory.Parent;
            }

            return directory.FullName;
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
            public WidgetFetchResult Result = new WidgetFetchResult();
            public readonly List<string> ImageUrls = new List<string>();
            public Task<WidgetFetchResult> FetchJsonAsync(string url, IDictionary<string, string> scalarExtract, IDictionary<string, WidgetListExtractDefinition> listExtract, IList<string> allowedHosts, int cacheSeconds, bool bypassCache, CancellationToken cancellationToken) { return Task.FromResult(Result); }
            public Task<WidgetFetchResult> FetchTextAsync(string url, IDictionary<string, WidgetRegexExtractDefinition> regexExtract, IList<string> allowedHosts, int cacheSeconds, bool bypassCache, CancellationToken cancellationToken) { return Task.FromResult(Result); }
            public Task<byte[]> FetchImageAsync(string url, IList<string> allowedHosts, int cacheSeconds, bool bypassCache, CancellationToken cancellationToken)
            {
                ImageUrls.Add(url);
                return Task.FromResult(new byte[] { 9, 8, 7 });
            }
        }

        private sealed class RecordingImageDecoder : IImageDecoder
        {
            public int LastMaxWidth;
            public Task<byte[]> DecodeAsync(byte[] source, int maxWidth) { LastMaxWidth = maxWidth; return Task.FromResult(source); }
            public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex) { return Task.FromResult(source); }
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
