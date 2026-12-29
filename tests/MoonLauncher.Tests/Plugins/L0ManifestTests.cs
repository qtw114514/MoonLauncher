using System;
using System.Threading.Tasks;
using MoonLauncher.Abstractions.Plugins;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L0ManifestTests
    {
        private const string FullNewsManifest = @"{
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

        [Fact]
        public void ParsesFullSchema1ManifestWithAllMetadataAndNewsLayout()
        {
            L0PluginManifest manifest = L0ManifestParser.Parse(FullNewsManifest);

            Assert.Equal(1, manifest.Schema);
            Assert.Equal("minecraft-news", manifest.Id);
            Assert.Equal("0.1.0", manifest.Version);
            Assert.Equal("0.2.0", manifest.MinHostVersion);
            Assert.Equal("MoonLauncher Official", manifest.Author);
            Assert.Equal(new[] { "launchercontent.mojang.com", "www.minecraft.net" }, manifest.Hosts);
            Assert.Equal(3, manifest.Primitives.Count);

            var widget = Assert.IsType<L0WidgetPrimitive>(manifest.Primitives[2]);
            Assert.Equal("home.right", widget.Contribution.Slot);
            Assert.Equal("md", widget.Contribution.Size);
            Assert.Equal(new[] { "md" }, widget.Contribution.SupportedSizes);
            Assert.Equal(1800, widget.Contribution.CacheSeconds);
            Assert.Equal(4, widget.Contribution.Slots.Count);
            Assert.Single(widget.Contribution.StartupActions);
            Assert.Equal("fetchJson", widget.Contribution.StartupActions[0].Type);
            Assert.Equal("box", widget.Contribution.Layout.Type);
        }

        [Fact]
        public void ParsesFetchTextImageListAndRunCommand()
        {
            string json = @"{
  ""schema"": 1,
  ""id"": ""all-nodes"",
  ""version"": ""1.0.0"",
  ""kind"": ""l0"",
  ""hosts"": [""example.com""],
  ""primitives"": [{
    ""type"": ""widget"",
    ""id"": ""card"",
    ""title"": ""All"",
    ""slot"": ""home.right"",
    ""slots"": {
      ""headline"": { ""type"": ""text"", ""default"": ""Loading"" },
      ""pic"": { ""type"": ""image"" },
      ""items"": { ""type"": ""list"", ""maxItems"": 5 }
    },
    ""actions"": {
      ""startup"": [
        {
          ""type"": ""fetchText"",
          ""url"": ""https://example.com/news"",
          ""extract"": {
            ""headline"": { ""regex"": ""<h1>([^<]+)</h1>"", ""group"": 1 }
          }
        },
        {
          ""type"": ""fetchJson"",
          ""url"": ""https://example.com/list.json"",
          ""extract"": {
            ""items"": { ""path"": ""entries"", ""maxItems"": 3, ""fields"": { ""title"": ""title"" } }
          }
        }
      ]
    },
    ""layout"": {
      ""type"": ""stack"",
      ""children"": [
        { ""type"": ""image"", ""source"": ""%pic"", ""height"": ""sm"", ""alt"": ""Preview"" },
        { ""type"": ""list"", ""source"": ""%items"", ""maxItems"": 3,
          ""itemTemplate"": { ""type"": ""text"", ""content"": ""%item.title"", ""visibleWhen"": ""%item.title"" } },
        { ""type"": ""button"", ""label"": ""Open"", ""style"": ""primary"",
          ""action"": { ""type"": ""runCommand"", ""id"": ""navigation.home"" } }
      ]
    }
  }]
}";

            L0PluginManifest manifest = L0ManifestParser.Parse(json);
            var widget = Assert.IsType<L0WidgetPrimitive>(manifest.Primitives[0]);
            Assert.Equal("fetchText", widget.Contribution.StartupActions[0].Type);
            Assert.Equal(1, widget.Contribution.StartupActions[0].RegexExtract["headline"].Group);
            Assert.Equal(3, widget.Contribution.StartupActions[1].ListExtract["items"].MaxItems);
            Assert.Equal("runCommand", widget.Contribution.Layout.Children[2].Action.Type);
        }

        [Fact]
        public void ParsesDeclaredSupportedSizesAndDefaultsSizeToFirstSupported()
        {
            string withExplicitSize = "{\"schema\":1,\"id\":\"multi-size\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"size\":\"lg\",\"sizes\":[\"sm\",\"md\",\"lg\"]}]}";
            L0PluginManifest m1 = L0ManifestParser.Parse(withExplicitSize);
            var w1 = Assert.IsType<L0WidgetPrimitive>(m1.Primitives[0]);
            Assert.Equal("lg", w1.Contribution.Size);
            Assert.Equal(new[] { "sm", "md", "lg" }, w1.Contribution.SupportedSizes);

            string withoutExplicitSize = "{\"schema\":1,\"id\":\"multi-size-default\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"sizes\":[\"sm\",\"lg\"]}]}";
            L0PluginManifest m2 = L0ManifestParser.Parse(withoutExplicitSize);
            var w2 = Assert.IsType<L0WidgetPrimitive>(m2.Primitives[0]);
            Assert.Equal("sm", w2.Contribution.Size);
            Assert.Equal(new[] { "sm", "lg" }, w2.Contribution.SupportedSizes);
        }

        [Fact]
        public async Task CommandDispatcherOnlyInvokesRegisteredActions()
        {
            var dispatcher = new L0CommandDispatcher();
            bool invoked = false;
            dispatcher.Register("navigation.open", () => { invoked = true; return Task.CompletedTask; });

            await dispatcher.DispatchAsync("navigation.open");
            Assert.True(invoked);
            await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync("navigation.missing"));
        }

        [Theory]
        [InlineData("{\"schema\":2,\"id\":\"bad-schema\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-kind\",\"version\":\"1.0.0\",\"kind\":\"l1\",\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"dup\",\"id\":\"other\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"scripted\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[],\"script\":\"process.start\"}")]
        [InlineData("{\"schema\":1,\"id\":\"deps\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"dependencies\":{},\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"old-perm\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"permissions\":[{\"type\":\"network\",\"domain\":\"example.com\"}],\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"old-cmd\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"command\",\"id\":\"a\",\"title\":\"A\",\"action\":\"b\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"old-set\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"setting\",\"key\":\"a\",\"title\":\"A\",\"valueType\":\"boolean\",\"default\":true}]}")]
        [InlineData("{\"schema\":1,\"id\":\"old-mir\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"mirror\",\"id\":\"a\",\"sourcePrefix\":\"https://a.com/\",\"targetPrefix\":\"https://b.com/\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-host-wild\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"*.example.com\"],\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-host-port\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"example.com:8443\"],\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-host-ip\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"127.0.0.1\"],\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"global-slot\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"nav.items\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-size\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"size\":\"xl\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-size-px\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"size\":\"300px\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"empty-sizes\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"sizes\":[]}]}")]
        [InlineData("{\"schema\":1,\"id\":\"dup-sizes\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"sizes\":[\"sm\",\"sm\"]}]}")]
        [InlineData("{\"schema\":1,\"id\":\"size-not-in-sizes\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"size\":\"lg\",\"sizes\":[\"sm\",\"md\"]}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-sizes-item\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"sizes\":[\"sm\",\"xl\"]}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-cache\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"cacheSeconds\":10}]}")]
        [InlineData("{\"schema\":1,\"id\":\"http-fetch\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"example.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"t\":{\"type\":\"text\"}},\"actions\":{\"startup\":[{\"type\":\"fetchJson\",\"url\":\"http://example.com/a\",\"extract\":{\"t\":\"t\"}}]}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"unlisted-host\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"a.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"t\":{\"type\":\"text\"}},\"actions\":{\"startup\":[{\"type\":\"fetchJson\",\"url\":\"https://b.com/a\",\"extract\":{\"t\":\"t\"}}]}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-action\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"actions\":{\"startup\":[{\"type\":\"if\",\"url\":\"https://a.com/a\",\"extract\":{\"t\":\"t\"}}]}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"nested-list\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"a\":{\"type\":\"list\"},\"b\":{\"type\":\"list\"}},\"layout\":{\"type\":\"list\",\"source\":\"%a\",\"itemTemplate\":{\"type\":\"list\",\"source\":\"%b\",\"itemTemplate\":{\"type\":\"text\",\"content\":\"x\"}}}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-px\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"layout\":{\"type\":\"box\",\"padding\":\"12px\",\"child\":{\"type\":\"text\",\"content\":\"x\"}}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-spacing\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"layout\":{\"type\":\"stack\",\"spacing\":\"12\",\"children\":[{\"type\":\"text\",\"content\":\"x\"}]}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-overlay\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"layout\":{\"type\":\"box\",\"overlay\":\"true\",\"child\":{\"type\":\"text\",\"content\":\"x\"}}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-visible\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"t\":{\"type\":\"text\"}},\"layout\":{\"type\":\"text\",\"content\":\"x\",\"visibleWhen\":\"%t == 'a'\"}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"bad-group\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"example.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"t\":{\"type\":\"text\"}},\"actions\":{\"startup\":[{\"type\":\"fetchText\",\"url\":\"https://example.com/a\",\"extract\":{\"t\":{\"regex\":\"abc\",\"group\":2}}}]}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"http-button\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"layout\":{\"type\":\"button\",\"label\":\"Go\",\"action\":{\"type\":\"openUrl\",\"url\":\"http://example.com\"}}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"dup-widget\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"A\",\"slot\":\"home.right\"},{\"type\":\"widget\",\"id\":\"w\",\"title\":\"B\",\"slot\":\"home.right\"}]}")]
        public void RejectsLegacyScriptedOutOfRangeAndInvalidManifests(string json)
        {
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(json));
        }

        [Fact]
        public void RejectsExcessiveLayoutDepthAndNodeCount()
        {
            string depth7 = "{\"type\":\"text\",\"content\":\"leaf\"}";
            for (int i = 0; i < 6; i++)
            {
                depth7 = "{\"type\":\"box\",\"child\":" + depth7 + "}";
            }

            string tooDeep = "{\"schema\":1,\"id\":\"too-deep\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"layout\":" + depth7 + "}]}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(tooDeep));

            string[] items = new string[32];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = "{\"type\":\"text\",\"content\":\"x\"}";
            }

            string tooManyNodes = "{\"schema\":1,\"id\":\"too-many\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"layout\":{\"type\":\"stack\",\"children\":[" + string.Join(",", items) + "]}}]}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(tooManyNodes));
        }

        [Fact]
        public void RejectsMoreThanFourStartupActionsAndOversizedRegex()
        {
            string[] actions = new string[5];
            for (int i = 0; i < actions.Length; i++)
            {
                actions[i] = "{\"type\":\"fetchJson\",\"url\":\"https://example.com/" + i + "\",\"extract\":{\"t\":\"t\"}}";
            }

            string tooManyActions = "{\"schema\":1,\"id\":\"many-actions\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"example.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"t\":{\"type\":\"text\"}},\"actions\":{\"startup\":[" + string.Join(",", actions) + "]}}]}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(tooManyActions));

            string longRegex = new string('a', 513);
            string badRegex = "{\"schema\":1,\"id\":\"long-regex\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"hosts\":[\"example.com\"],\"primitives\":[{\"type\":\"widget\",\"id\":\"w\",\"title\":\"W\",\"slot\":\"home.right\",\"slots\":{\"t\":{\"type\":\"text\"}},\"actions\":{\"startup\":[{\"type\":\"fetchText\",\"url\":\"https://example.com/a\",\"extract\":{\"t\":{\"regex\":\"" + longRegex + "\"}}}]}}]}";
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(badRegex));
        }

        [Fact]
        public void RejectsExcessivelyDeepManifestJson()
        {
            string deep = new string('[', 80) + new string(']', 80);
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(deep));
        }
    }
}
