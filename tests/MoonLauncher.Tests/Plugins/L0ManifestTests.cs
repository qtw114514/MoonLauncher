using System;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Core.Settings;
using MoonLauncher.Plugins.L0;
using MoonLauncher.Plugins.Manifests;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class L0ManifestTests : IDisposable
    {
        private const string ValidManifest = "{\"schema\":1,\"id\":\"sample\",\"version\":\"1.2.3\",\"kind\":\"l0\",\"primitives\":[" +
            "{\"type\":\"command\",\"id\":\"open.news\",\"title\":\"News\",\"action\":\"navigation.open\"}," +
            "{\"type\":\"setting\",\"key\":\"news.enabled\",\"title\":\"News enabled\",\"valueType\":\"boolean\",\"default\":true}," +
            "{\"type\":\"mirror\",\"id\":\"assets\",\"sourcePrefix\":\"https://resources.download.minecraft.net/\",\"targetPrefix\":\"https://files.mcimirror.top/\"}," +
            "{\"type\":\"locale\",\"culture\":\"zh-CN\",\"entries\":{\"sample.hello\":\"你好\"}}]}";

        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-l0-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public async Task ParsesAndRunsAllPrimitivesWithNamespacedSettings()
        {
            L0PluginManifest manifest = L0ManifestParser.Parse(ValidManifest);
            Assert.Equal(4, manifest.Primitives.Count);
            bool invoked = false;
            var dispatcher = new L0CommandDispatcher();
            dispatcher.Register("navigation.open", () => { invoked = true; return Task.CompletedTask; });
            var plugins = new L0PluginSet(dispatcher);
            string path = Path.Combine(_directory, "plugin.json");
            Directory.CreateDirectory(_directory);
            File.WriteAllText(path, ValidManifest);
            plugins.LoadFile(path);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_directory, "settings.json"));

            plugins.ApplySettingDefaults("sample", settings);
            await plugins.InvokeCommandAsync("sample", "open.news");
            Uri mirrored = plugins.ApplyMirror("sample", new Uri("https://resources.download.minecraft.net/ab/cd/file"));
            string translated;
            bool found = plugins.TryTranslate("sample", "en-US", "sample.hello", out translated);

            Assert.True(settings.GetBool("plugins.sample.settings.news.enabled", false));
            Assert.True(invoked);
            Assert.Equal("https://files.mcimirror.top/ab/cd/file", mirrored.AbsoluteUri);
            Assert.True(found);
            Assert.Equal("你好", translated);
        }

        [Fact]
        public async Task CommandsCannotInvokeUnregisteredCode()
        {
            var plugins = new L0PluginSet(new L0CommandDispatcher());
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, "plugin.json");
            File.WriteAllText(path, ValidManifest);
            plugins.LoadFile(path);

            await Assert.ThrowsAsync<InvalidOperationException>(() => plugins.InvokeCommandAsync("sample", "open.news"));
        }

        [Fact]
        public void ParsesWidgetPrimitivesWithOptionalFields()
        {
            L0PluginManifest manifest = L0ManifestParser.Parse(
                "{\"schema\":1,\"id\":\"sample-widgets\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[" +
                "{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"description\":\"Latest news\",\"icon\":\"news\"}," +
                "{\"type\":\"widget\",\"id\":\"mods\",\"title\":\"Mods\"}]}");

            Assert.Equal(2, manifest.Primitives.Count);
            var news = Assert.IsType<L0WidgetPrimitive>(manifest.Primitives[0]);
            Assert.Equal("news", news.Id);
            Assert.Equal("News", news.Title);
            Assert.Equal("Latest news", news.Description);
            Assert.Equal("news", news.Icon);
            var mods = Assert.IsType<L0WidgetPrimitive>(manifest.Primitives[1]);
            Assert.Equal(string.Empty, mods.Description);
            Assert.Equal(string.Empty, mods.Icon);
        }

        [Theory]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[],\"script\":\"process.start\"}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"id\":\"other\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"process\",\"id\":\"x\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"setting\",\"key\":\"x\",\"title\":\"X\",\"valueType\":\"integer\",\"default\":1.5}]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"mirror\",\"id\":\"x\",\"sourcePrefix\":\"file:///tmp/\",\"targetPrefix\":\"https://example.com/\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\",\"title\":\"News\",\"data\":{}}]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"News\",\"title\":\"News\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\",\"title\":\"A\"},{\"type\":\"widget\",\"id\":\"news\",\"title\":\"B\"}]}")]
        [InlineData("{\"schema\":1,\"id\":\"sample\",\"version\":\"1.0.0\",\"kind\":\"l0\",\"primitives\":[{\"type\":\"widget\",\"id\":\"news\"}]}")]
        public void RejectsUnknownDuplicateExecutableAndMistypedData(string json)
        {
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(json));
        }

        [Fact]
        public void RejectsExcessivelyDeepManifestJson()
        {
            string deep = new string('[', 80) + new string(']', 80);
            Assert.Throws<PluginManifestException>(() => L0ManifestParser.Parse(deep));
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
    }
}
