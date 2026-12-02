using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Game.Loaders;
using Xunit;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.Game.Loaders
{
    public class MavenRepoCandidatesTests
    {
        [Fact]
        public void DefaultOrderIsBmclapiThenOfficial()
        {
            IList<string> roots = MavenRepoCandidates.Roots(null, "https://maven.neoforged.net/releases/");

            Assert.Equal(
                new[] { "https://bmclapi2.bangbang93.com/maven/", "https://maven.neoforged.net/releases/" },
                roots);
        }

        [Fact]
        public void PrivateMirrorsComeFirstInDeclaredOrder()
        {
            var settings = new SettingsStore(Path.Combine(Path.GetTempPath(), "ml-maven-" + Guid.NewGuid().ToString("N") + ".json"));
            settings.Set(MavenRepoCandidates.MavenMirrorKey, " https://a.example.com/maven/ ;https://b.example.com/maven");

            IList<string> roots = MavenRepoCandidates.Roots(settings, "https://official.example.com");

            Assert.Equal(
                new[]
                {
                    "https://a.example.com/maven/",
                    "https://b.example.com/maven/",
                    "https://bmclapi2.bangbang93.com/maven/",
                    "https://official.example.com/",
                },
                roots);
        }

        [Fact]
        public void BmclapiToggleDropsBmclapiCandidate()
        {
            var settings = new SettingsStore(Path.Combine(Path.GetTempPath(), "ml-maven-" + Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("mirrors.bmclapi", false);

            IList<string> roots = MavenRepoCandidates.Roots(settings, "https://official.example.com/");

            Assert.Equal(new[] { "https://official.example.com/" }, roots);
        }

        [Fact]
        public void OfficialOnlyDropsEveryMirrorRoot()
        {
            var settings = new SettingsStore(Path.Combine(Path.GetTempPath(), "ml-maven-" + Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("download.gameSource", "officialOnly");
            settings.Set(MavenRepoCandidates.MavenMirrorKey, "https://private.example.com/maven");

            IList<string> roots = MavenRepoCandidates.Roots(
                settings,
                "https://maven.neoforged.net/releases/",
                new[] { "https://mirrors.lzu.edu.cn/bmclapi/" });

            Assert.Equal(new[] { "https://maven.neoforged.net/releases/" }, roots);
        }

        [Fact]
        public void OfficialFirstPutsOfficialRootBeforeMirrors()
        {
            var settings = new SettingsStore(Path.Combine(Path.GetTempPath(), "ml-maven-" + Guid.NewGuid().ToString("N") + ".json"));
            settings.Set("download.gameSource", "officialFirst");
            settings.Set(MavenRepoCandidates.MavenMirrorKey, "https://private.example.com/maven");

            IList<string> roots = MavenRepoCandidates.Roots(settings, "https://official.example.com");

            Assert.Equal("https://official.example.com/", roots[0]);
            Assert.Equal("https://private.example.com/maven/", roots[1]);
        }

        [Fact]
        public void UrlsAppendRelativePathToEveryRoot()
        {
            List<string> urls = MavenRepoCandidates.Urls(null, "https://official.example.com", "net/x/maven-metadata.xml");

            Assert.Equal(
                new[]
                {
                    "https://bmclapi2.bangbang93.com/maven/net/x/maven-metadata.xml",
                    "https://official.example.com/net/x/maven-metadata.xml",
                },
                urls);
        }

        [Fact]
        public void ExtraRootsSitBetweenBmclapiAndOfficial()
        {
            IList<string> roots = MavenRepoCandidates.Roots(
                null,
                "https://maven.neoforged.net/releases/",
                new[] { "https://mirrors.lzu.edu.cn/bmclapi/", "https://mirrors.qlu.edu.cn/bmclapi" });

            Assert.Equal(
                new[]
                {
                    "https://bmclapi2.bangbang93.com/maven/",
                    "https://mirrors.lzu.edu.cn/bmclapi/",
                    "https://mirrors.qlu.edu.cn/bmclapi/",
                    "https://maven.neoforged.net/releases/",
                },
                roots);
        }
    }

    public sealed class LoaderMetadataCacheTests : IDisposable
    {
        private readonly string _dir;

        public LoaderMetadataCacheTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-meta-cache-" + Guid.NewGuid().ToString("N"));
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
        public void FreshWithinTtlAndStaleOnlyAfterExpiry()
        {
            var cache = new LoaderMetadataCache(_dir);
            cache.Write("https://x.example.com/maven-metadata.xml", "content");

            Assert.Equal("content", cache.ReadFresh("https://x.example.com/maven-metadata.xml"));

            string file = Assert.Single(Directory.GetFiles(Path.Combine(_dir, "cache", "loader-meta")));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow - LoaderMetadataCache.Ttl - TimeSpan.FromMinutes(1));

            Assert.Null(cache.ReadFresh("https://x.example.com/maven-metadata.xml"));
            Assert.Equal("content", cache.ReadStale("https://x.example.com/maven-metadata.xml"));
        }

        [Fact]
        public void MissingEntryReturnsNull()
        {
            var cache = new LoaderMetadataCache(_dir);

            Assert.Null(cache.ReadFresh("https://x.example.com/none.xml"));
            Assert.Null(cache.ReadStale("https://x.example.com/none.xml"));
        }
    }
}
