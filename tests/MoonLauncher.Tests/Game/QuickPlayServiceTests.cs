using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Settings;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class QuickPlayServiceTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-quickplay-" + Guid.NewGuid().ToString("N"));
        private readonly GameRepo _repo;

        public QuickPlayServiceTests()
        {
            _repo = new GameRepo(Path.Combine(_dir, "game"));
            Directory.CreateDirectory(_repo.GameDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Theory]
        [InlineData("1.20", "release", false)]
        [InlineData("1.20.1", "release", true)]
        [InlineData("1.21", "release", true)]
        [InlineData("1.21.4", "release", true)]
        [InlineData("23w14a", "snapshot", false)]
        [InlineData("1.20.1", "snapshot", false)]
        [InlineData("1.21.1-pre1", "release", false)]
        [InlineData("1.20.2-rc1", "release", false)]
        [InlineData("1.19.4", "release", false)]
        public void VersionGateRequiresFormalReleaseAtLeast1201(string id, string type, bool expected)
        {
            var info = VersionInfo.FromJson(id, JNode.Parse("{\"id\":\"" + id + "\",\"type\":\"" + type + "\"}"));
            Assert.Equal(expected, QuickPlayService.IsSupportedRelease(info));
        }

        [Fact]
        public void ModdedChainUsesBaseVanillaVersionAndCustomIdFallback()
        {
            var chain = VersionInfo.FromJson("Fabric-1.20.1", JNode.Parse(
                "{\"id\":\"Fabric-1.20.1\",\"type\":\"release\",\"inheritsFrom\":\"1.20.1\"}"));
            Assert.True(QuickPlayService.IsSupportedRelease(chain));

            var custom = VersionInfo.FromJson("1.20.4-OptiFine", JNode.Parse(
                "{\"id\":\"1.20.4-OptiFine\",\"type\":\"release\"}"));
            Assert.True(QuickPlayService.IsSupportedRelease(custom));
        }

        [Fact]
        public void ResolveArgumentsValidatesWorldExistenceAndServerAddress()
        {
            var info = VersionInfo.FromJson("1.20.1", JNode.Parse("{\"id\":\"1.20.1\",\"type\":\"release\"}"));
            var instance = new InstanceSettings { QuickPlayMode = QuickPlayService.ModeSingleplayer, QuickPlayTarget = "Survival" };
            Assert.Empty(QuickPlayService.ResolveArguments(_repo, null, "1.20.1", info, instance));

            Directory.CreateDirectory(Path.Combine(_repo.GameDir, "saves", "Survival"));
            Assert.Equal(new[] { "--quickPlaySingleplayer", "Survival" },
                QuickPlayService.ResolveArguments(_repo, null, "1.20.1", info, instance));

            instance.QuickPlayTarget = "../outside";
            Assert.Empty(QuickPlayService.ResolveArguments(_repo, null, "1.20.1", info, instance));

            instance.QuickPlayMode = QuickPlayService.ModeMultiplayer;
            instance.QuickPlayTarget = "mc.example.com:25565";
            Assert.Equal(new[] { "--quickPlayMultiplayer", "mc.example.com:25565" },
                QuickPlayService.ResolveArguments(_repo, null, "1.20.1", info, instance));

            instance.QuickPlayTarget = "bad host:99999";
            Assert.Empty(QuickPlayService.ResolveArguments(_repo, null, "1.20.1", info, instance));
        }

        [Fact]
        public void LaunchServiceAppendsQuickPlayAsIndependentGameArguments()
        {
            var info = VersionInfo.FromJson("1.20.1", JNode.Parse(
                "{\"id\":\"1.20.1\",\"type\":\"release\",\"mainClass\":\"net.minecraft.client.main.Main\"," +
                "\"arguments\":{\"jvm\":[\"-cp\",\"${classpath}\"],\"game\":[\"--username\",\"${auth_player_name}\"]},\"libraries\":[]}"));
            var session = new FakeSession();
            var launcher = new LaunchService(_repo.GameDir);

            var args = launcher.BuildArguments(info, session, new LaunchOptions
            {
                QuickPlayMode = QuickPlayService.ModeSingleplayer,
                QuickPlayTarget = "My World",
                WindowTitle = "Title",
            });
            int idx = args.IndexOf("--quickPlaySingleplayer");
            Assert.True(idx >= 0);
            Assert.Equal("My World", args[idx + 1]);
            Assert.True(idx < args.IndexOf("--title"));

            ProcessStartInfo startInfo = launcher.BuildStartInfo(info, session, "java", new LaunchOptions
            {
                QuickPlayMode = QuickPlayService.ModeMultiplayer,
                QuickPlayTarget = "mc.example.com:25565",
            });
            string script = launcher.BuildScriptText(startInfo, false);
            Assert.Contains("'--quickPlayMultiplayer' 'mc.example.com:25565'", script);

            // 低版本即使传了 QuickPlay 选项也不会追加
            var oldInfo = VersionInfo.FromJson("1.20", JNode.Parse(
                "{\"id\":\"1.20\",\"type\":\"release\",\"mainClass\":\"Main\",\"arguments\":{\"game\":[]},\"libraries\":[]}"));
            Assert.DoesNotContain("--quickPlayMultiplayer", launcher.BuildArguments(oldInfo, session, new LaunchOptions
            {
                QuickPlayMode = QuickPlayService.ModeMultiplayer,
                QuickPlayTarget = "mc.example.com:25565",
            }));
        }

        private sealed class FakeSession : IGameSession
        {
            public string PlayerName { get { return "Steve"; } }
            public string Uuid { get { return "00000000-0000-0000-0000-000000000000"; } }
            public string AccessToken { get { return "token"; } }
            public string UserType { get { return "msa"; } }
            public string Xuid { get { return null; } }
        }
    }
}
