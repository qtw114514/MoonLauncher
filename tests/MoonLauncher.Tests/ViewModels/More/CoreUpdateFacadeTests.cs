using System;
using System.IO;
using System.Threading.Tasks;
using MoonLauncher.Core.Updates;
using MoonLauncher.Tests.Updates;
using MoonLauncher.ViewModels.Ui.More;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.ViewModels.More
{
    public sealed class CoreUpdateFacadeTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-update-facade-" + Guid.NewGuid().ToString("N"));

        public CoreUpdateFacadeTests()
        {
            Directory.CreateDirectory(_directory);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void EmptySourcesFallBackToDefault(string configured)
        {
            var sources = CoreUpdateFacade.ResolveSources(configured);

            Assert.Single(sources);
            Assert.Equal(CoreUpdateFacade.DefaultSource, sources[0]);
        }

        [Fact]
        public void ConfiguredSourcesSplitAndDeduplicate()
        {
            var sources = CoreUpdateFacade.ResolveSources(" https://a.example/feed.json ;https://b.example/feed.json\nhttps://a.example/feed.json");

            Assert.Equal(2, sources.Count);
            Assert.Equal("https://a.example/feed.json", sources[0]);
            Assert.Equal("https://b.example/feed.json", sources[1]);
        }

        [Fact]
        public async Task CheckUsesDefaultSourceWhenSettingEmpty()
        {
            var http = new UpdateHttp();
            http.Texts[CoreUpdateFacade.DefaultSource] = UpdateTestData.Envelope(UpdateTestData.Feed("9.9.9"));
            CoreUpdateFacade facade = CreateFacade(http, new CoreSettings(SettingsPath()));

            UpdateCheckResult result = await facade.CheckForUpdateAsync();

            Assert.True(result.HasUpdate);
            Assert.Equal("9.9.9", result.Artifact.Version);
            Assert.Contains(CoreUpdateFacade.DefaultSource, http.Requests);
        }

        [Fact]
        public async Task CheckUsesConfiguredSourceWhenSet()
        {
            const string custom = "https://custom.example/feed.json";
            var settings = new CoreSettings(SettingsPath());
            settings.Set("updates.sources", custom);
            var http = new UpdateHttp();
            http.Texts[custom] = UpdateTestData.Envelope(UpdateTestData.Feed("9.9.9"));
            CoreUpdateFacade facade = CreateFacade(http, settings);

            UpdateCheckResult result = await facade.CheckForUpdateAsync();

            Assert.True(result.HasUpdate);
            Assert.Contains(custom, http.Requests);
            Assert.DoesNotContain(CoreUpdateFacade.DefaultSource, http.Requests);
        }

        private CoreUpdateFacade CreateFacade(UpdateHttp http, CoreSettings settings)
        {
            // 文件钥匙与内置钥匙合并；测试信封由测试钥匙签名
            new TrustedKeyStore(CoreUpdateFacade.TrustedKeysFile(_directory))
                .Trust(UpdateTestData.PublicKey, UpdateTestData.Fingerprint);
            return new CoreUpdateFacade(
                http,
                settings,
                _directory,
                "0.1.0",
                new UpdateIdentity("windows", "x64", "wpf"),
                null);
        }

        private string SettingsPath()
        {
            return Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json");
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
