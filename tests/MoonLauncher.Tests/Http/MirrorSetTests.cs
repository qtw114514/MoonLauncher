using System;
using System.IO;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public class MirrorSetTests : IDisposable
    {
        private readonly string _dir;

        public MirrorSetTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-mirrors-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void BuiltinGroupsProvideDefaultSources()
        {
            var manifests = MirrorSet.Sources(MirrorSet.GroupVersionManifest);
            var assets = MirrorSet.Sources(MirrorSet.GroupAssets);

            Assert.Equal("https://bmclapi2.bangbang93.com", manifests[0]);
            Assert.Contains("https://resources.download.minecraft.net", assets);
            Assert.Contains("https://files.mcimirror.top", assets);
        }

        [Fact]
        public void SettingsOverrideReplacesBuiltinSources()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            var custom = JNode.CreateArray();
            custom.Add(JNode.CreateString("https://mirror.example.com"));
            settings.SetNode("mirrors.assets", custom);

            var sources = MirrorSet.Sources(MirrorSet.GroupAssets, settings);

            Assert.Single(sources);
            Assert.Equal("https://mirror.example.com", sources[0]);
        }

        [Fact]
        public void EmptyOverrideFallsBackToBuiltin()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.SetNode("mirrors.assets", JNode.CreateArray());

            var sources = MirrorSet.Sources(MirrorSet.GroupAssets, settings);

            Assert.NotEmpty(sources);
            Assert.Equal("https://bmclapi2.bangbang93.com", sources[0]);
        }

        [Fact]
        public void UnknownGroupHasNoSources()
        {
            Assert.Empty(MirrorSet.Sources("no-such-group"));
        }
    }
}
