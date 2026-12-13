using System;
using System.Collections.Generic;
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
            // files.mcimirror.top 已无 DNS 记录，不在内置表里
            Assert.DoesNotContain("https://files.mcimirror.top", assets);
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
        public void OfficialFirstPutsOfficialSourcesAhead()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("download.gameSource", "officialFirst");
            CustomMirrorStore.Save(settings, new List<CustomMirror>
            {
                new CustomMirror { Name = "M", Url = "https://mirror.example.com", Enabled = true },
            });

            var manifests = MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings);
            var assets = MirrorSet.Sources(MirrorSet.GroupAssets, settings);

            Assert.Equal("https://piston-meta.mojang.com", manifests[0]);
            Assert.Equal("https://resources.download.minecraft.net", assets[0]);
            Assert.Contains("https://mirror.example.com", manifests);
        }

        [Fact]
        public void OfficialOnlyDropsMirrorsAndCustomSources()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("download.gameSource", "officialOnly");
            CustomMirrorStore.Save(settings, new List<CustomMirror>
            {
                new CustomMirror { Name = "M", Url = "https://mirror.example.com", Enabled = true },
            });

            var manifests = MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings);
            var assets = MirrorSet.Sources(MirrorSet.GroupAssets, settings);

            Assert.Equal("https://piston-meta.mojang.com", Assert.Single(manifests));
            Assert.Equal("https://resources.download.minecraft.net", Assert.Single(assets));
        }

        [Fact]
        public void OfficialOnlyIgnoresCustomSourceOverride()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("download.gameSource", "officialOnly");
            var custom = JNode.CreateArray();
            custom.Add(JNode.CreateString("https://mirror.example.com"));
            settings.SetNode("mirrors.version-manifest", custom);

            IList<string> sources = MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings);

            Assert.Equal("https://piston-meta.mojang.com", Assert.Single(sources));
        }

        [Fact]
        public void DisabledCustomMirrorIsNotUsed()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            CustomMirrorStore.Save(settings, new List<CustomMirror>
            {
                new CustomMirror { Name = "Off", Url = "https://off.example.com", Enabled = false },
                new CustomMirror { Name = "On", Url = "https://on.example.com", Enabled = true },
            });

            var manifests = MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings);

            Assert.DoesNotContain("https://off.example.com", manifests);
            Assert.Contains("https://on.example.com", manifests);
            Assert.False(CustomMirrorStore.Read(settings)[0].Enabled);
        }

        [Fact]
        public void DisabledBuiltinMirrorsAreFiltered()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            settings.Set("mirrors.bmclapi", false);
            settings.Set("mirrors.mcim", false);

            var manifests = MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings);
            var assets = MirrorSet.Sources(MirrorSet.GroupAssets, settings);

            Assert.DoesNotContain(manifests, url => url.IndexOf("bmclapi", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.Contains("https://piston-meta.mojang.com", manifests);
            Assert.DoesNotContain(assets, url => url.IndexOf("bmclapi", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.DoesNotContain(assets, url => url.IndexOf("mcimirror", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.Contains("https://resources.download.minecraft.net", assets);
        }

        [Fact]
        public void UnknownGroupHasNoSources()
        {
            Assert.Empty(MirrorSet.Sources("no-such-group"));
        }

        [Fact]
        public void JavaObjectUrlsUsePistonDataForOfficialHost()
        {
            List<string> urls = MoonLauncher.Core.Game.MirrorUrls.SamePathOnManifestMirrors(
                "https://piston-data.mojang.com/v1/objects/abcd/ADDITIONAL_LICENSE_INFO",
                null);

            Assert.Contains("https://bmclapi2.bangbang93.com/v1/objects/abcd/ADDITIONAL_LICENSE_INFO", urls);
            Assert.Contains("https://piston-data.mojang.com/v1/objects/abcd/ADDITIONAL_LICENSE_INFO", urls);
            Assert.DoesNotContain("https://piston-meta.mojang.com/v1/objects/abcd/ADDITIONAL_LICENSE_INFO", urls);
        }

        [Fact]
        public void CustomMirrorsAreStoredAndInsertedAfterFirstBuiltin()
        {
            string path = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(path);
            CustomMirrorStore.Save(settings, new List<CustomMirror>
            {
                new CustomMirror { Name = "Mine", Url = "https://mirror.example.com/" },
            });

            IList<CustomMirror> stored = CustomMirrorStore.Read(settings);
            IList<string> manifests = MirrorSet.Sources(MirrorSet.GroupVersionManifest, settings);

            Assert.Single(stored);
            Assert.Equal("Mine", stored[0].Name);
            Assert.Equal("https://mirror.example.com/", stored[0].Url);
            Assert.Equal("https://bmclapi2.bangbang93.com", manifests[0]);
            Assert.Equal("https://mirror.example.com", manifests[1]);
            Assert.Contains("https://piston-meta.mojang.com", manifests);
            Assert.True(stored[0].Enabled);
        }


    }
}
