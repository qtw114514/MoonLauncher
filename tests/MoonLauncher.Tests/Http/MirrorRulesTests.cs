using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;
using SettingsStore = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.Http
{
    [CollectionDefinition("MirrorHealth", DisableParallelization = true)]
    public sealed class MirrorHealthCollection
    {
    }

    [Collection("MirrorHealth")]
    public class MirrorRulesTests : IDisposable
    {
        private const string PistonMetaUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        private const string PistonMetaMirror = "https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json";

        private readonly string _dir;
        private readonly SettingsStore _settings;

        public MirrorRulesTests()
        {
            MirrorRules.ResetFailureCounts();
            _dir = Path.Combine(Path.GetTempPath(), "ml-mirror-rules-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        }

        public void Dispose()
        {
            MirrorRules.ResetFailureCounts();
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void PistonMetaExpandsToBmclapiWithSamePath()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Equal(PistonMetaMirror, candidates[0]);
            Assert.Equal(PistonMetaUrl, candidates[candidates.Count - 1]);
        }

        [Fact]
        public void LibrariesExpandToBmclapiMaven()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(
                "https://libraries.minecraft.net/com/google/guava/guava/21.0/guava-21.0.jar");

            Assert.Equal("https://bmclapi2.bangbang93.com/maven/com/google/guava/guava/21.0/guava-21.0.jar", candidates[0]);
        }

        [Fact]
        public void QuiltMavenReleasePathMapsWithoutRepositoryPrefix()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(
                "https://maven.quiltmc.org/repository/release/org/quiltmc/quilt-loader/0.26.0/quilt-loader-0.26.0.jar");

            Assert.Equal(2, candidates.Count);
            Assert.Equal("https://bmclapi2.bangbang93.com/maven/org/quiltmc/quilt-loader/0.26.0/quilt-loader-0.26.0.jar", candidates[0]);
        }

        [Fact]
        public void ResourcesExpandToBmclapiAssets()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(
                "https://resources.download.minecraft.net/ab/abcdef0123456789");

            Assert.Equal("https://bmclapi2.bangbang93.com/assets/ab/abcdef0123456789", candidates[0]);
        }

        [Fact]
        public void FileCdnsExpandToMcimSamePath()
        {
            // MCIM 文件镜像与 API 同域（mod.mcimirror.top），同路径映射
            IList<string> modrinth = new MirrorRules(_settings).Expand(
                "https://cdn.modrinth.com/data/AbCdEf/versions/1.0/mod-1.0.jar");
            Assert.Equal("https://mod.mcimirror.top/data/AbCdEf/versions/1.0/mod-1.0.jar", modrinth[0]);
            Assert.Equal("https://cdn.modrinth.com/data/AbCdEf/versions/1.0/mod-1.0.jar", modrinth[modrinth.Count - 1]);

            IList<string> forgeCdn = new MirrorRules(_settings).Expand(
                "https://edge.forgecdn.net/files/9314/815/pack.zip");
            Assert.Equal("https://mod.mcimirror.top/files/9314/815/pack.zip", forgeCdn[0]);
            Assert.Equal("https://edge.forgecdn.net/files/9314/815/pack.zip", forgeCdn[forgeCdn.Count - 1]);
        }

        [Fact]
        public void MediafilezHasNoMirror()
        {
            // mediafilez.forgecdn.net 没有对应镜像，映射过去会 404
            IList<string> candidates = new MirrorRules(_settings).Expand(
                "https://mediafilez.forgecdn.net/files/9314/815/pack.zip");

            Assert.Single(candidates);
            Assert.Equal("https://mediafilez.forgecdn.net/files/9314/815/pack.zip", candidates[0]);
        }

        [Fact]
        public void UnmatchedUrlReturnsOnlyOriginal()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand("https://example.com/files/mod.jar");

            Assert.Single(candidates);
            Assert.Equal("https://example.com/files/mod.jar", candidates[0]);
        }

        [Fact]
        public void DuplicateCandidatesAreRemoved()
        {
            SetCustomRules(new[] { new[] { "https://piston-meta.mojang.com/", "https://bmclapi2.bangbang93.com/", "mine" } });

            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Equal(2, candidates.Count);
            Assert.Equal(PistonMetaMirror, candidates[0]);
            Assert.Equal(PistonMetaUrl, candidates[1]);
        }

        [Fact]
        public void MirrorFirstPutsMirrorBeforeOfficial()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl, MirrorRules.ModeMirrorFirst);

            Assert.Equal(PistonMetaMirror, candidates[0]);
            Assert.Equal(PistonMetaUrl, candidates[1]);
        }

        [Fact]
        public void OfficialFirstPutsOfficialBeforeMirror()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl, MirrorRules.ModeOfficialFirst);

            Assert.Equal(PistonMetaUrl, candidates[0]);
            Assert.Equal(PistonMetaMirror, candidates[1]);
        }

        [Fact]
        public void OfficialOnlyReturnsOnlyOfficial()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl, MirrorRules.ModeOfficialOnly);

            Assert.Single(candidates);
            Assert.Equal(PistonMetaUrl, candidates[0]);
        }

        [Fact]
        public void DisabledBmclapiSwitchRemovesBmclapiCandidates()
        {
            _settings.Set("mirrors.bmclapi", false);

            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Single(candidates);
            Assert.Equal(PistonMetaUrl, candidates[0]);
        }

        [Fact]
        public void OfficialOnlyDropsPreExpandedMirrorCandidate()
        {
            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaMirror, MirrorRules.ModeOfficialOnly);

            Assert.Empty(candidates);
        }

        [Fact]
        public void DisabledBmclapiSwitchDropsPreExpandedMirrorCandidate()
        {
            _settings.Set("mirrors.bmclapi", false);

            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaMirror);

            Assert.Empty(candidates);
        }

        [Fact]
        public void FailingHostIsDemotedToEnd()
        {
            for (int i = 0; i < 3; i++)
            {
                MirrorRules.ReportFailure(PistonMetaMirror);
            }

            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Equal(PistonMetaUrl, candidates[0]);
            Assert.Equal(PistonMetaMirror, candidates[1]);
        }

        [Fact]
        public void SuccessRestoresOriginalOrder()
        {
            for (int i = 0; i < 3; i++)
            {
                MirrorRules.ReportFailure(PistonMetaMirror);
            }

            MirrorRules.ReportSuccess(PistonMetaMirror);
            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Equal(PistonMetaMirror, candidates[0]);
        }

        [Fact]
        public void SuccessDecaysFailureCountInsteadOfClearing()
        {
            MirrorRules.ReportFailure(PistonMetaMirror);
            MirrorRules.ReportFailure(PistonMetaMirror);
            MirrorRules.ReportSuccess(PistonMetaMirror);
            MirrorRules.ReportFailure(PistonMetaMirror);

            Assert.Equal(PistonMetaMirror, new MirrorRules(_settings).Expand(PistonMetaUrl)[0]);

            MirrorRules.ReportFailure(PistonMetaMirror);

            Assert.Equal(PistonMetaUrl, new MirrorRules(_settings).Expand(PistonMetaUrl)[0]);
        }

        [Fact]
        public void DemotedHostRecoversAfterCooldown()
        {
            DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Func<DateTime> originalNow = MirrorRules.UtcNowProvider;
            TimeSpan originalCooldown = MirrorRules.FailureCooldown;
            try
            {
                MirrorRules.UtcNowProvider = () => now;
                MirrorRules.FailureCooldown = TimeSpan.FromSeconds(60);
                for (int i = 0; i < 3; i++)
                {
                    MirrorRules.ReportFailure(PistonMetaMirror);
                }

                IList<string> demoted = new MirrorRules(_settings).Expand(PistonMetaUrl);
                Assert.Equal(PistonMetaUrl, demoted[0]);

                now = now.AddSeconds(61);
                IList<string> recovered = new MirrorRules(_settings).Expand(PistonMetaUrl);
                Assert.Equal(PistonMetaMirror, recovered[0]);
            }
            finally
            {
                MirrorRules.UtcNowProvider = originalNow;
                MirrorRules.FailureCooldown = originalCooldown;
            }
        }

        [Fact]
        public void CustomRuleRunsBeforeBuiltin()
        {
            SetCustomRules(new[] { new[] { "https://piston-meta.mojang.com/", "https://my-mirror.example.com/", "mine" } });

            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Equal(3, candidates.Count);
            Assert.Equal("https://my-mirror.example.com/mc/game/version_manifest_v2.json", candidates[0]);
            Assert.Equal(PistonMetaMirror, candidates[1]);
            Assert.Equal(PistonMetaUrl, candidates[2]);
        }

        [Fact]
        public void DisabledNameRemovesCustomRule()
        {
            SetCustomRules(new[] { new[] { "https://piston-meta.mojang.com/", "https://my-mirror.example.com/", "mine" } });
            var disabled = JNode.CreateArray();
            disabled.Add(JNode.CreateString("mine"));
            _settings.SetNode(MirrorRules.DisabledNamesKey, disabled);

            IList<string> candidates = new MirrorRules(_settings).Expand(PistonMetaUrl);

            Assert.Equal(2, candidates.Count);
            Assert.Equal(PistonMetaMirror, candidates[0]);
        }

        [Fact]
        public void CreateExpanderBindsSourceMode()
        {
            Func<string, IList<string>> expander = new MirrorRules(_settings).CreateExpander(MirrorRules.ModeOfficialOnly);

            IList<string> candidates = expander(PistonMetaUrl);

            Assert.Single(candidates);
        }

        private void SetCustomRules(string[][] rules)
        {
            var array = JNode.CreateArray();
            foreach (string[] rule in rules)
            {
                JNode entry = JNode.CreateObject();
                entry["prefix"] = JNode.CreateString(rule[0]);
                entry["replacement"] = JNode.CreateString(rule[1]);
                entry["name"] = JNode.CreateString(rule[2]);
                array.Add(entry);
            }

            _settings.SetNode(MirrorRules.CustomRulesKey, array);
        }
    }
}
