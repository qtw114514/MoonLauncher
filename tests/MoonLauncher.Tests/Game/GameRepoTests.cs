using System;
using System.IO;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class GameRepoTests : IDisposable
    {
        private readonly string _gameDir;

        public GameRepoTests()
        {
            _gameDir = Path.Combine(Path.GetTempPath(), "ml-repo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_gameDir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_gameDir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void EmptyDirectoryYieldsEmptyList()
        {
            var repo = new GameRepo(_gameDir);

            Assert.Empty(repo.ListInstalled());
        }

        [Fact]
        public void CompleteVanillaVersionIsDetected()
        {
            WriteVersion("1.20.1", "{\"id\":\"1.20.1\",\"type\":\"release\"}", withJar: true);

            var repo = new GameRepo(_gameDir);
            var list = repo.ListInstalled();

            Assert.Single(list);
            Assert.Equal("1.20.1", list[0].Id);
            Assert.Equal("release", list[0].Type);
            Assert.Equal(VersionLoader.Vanilla, list[0].Loader);
            Assert.True(list[0].IsComplete);
            Assert.True(File.Exists(list[0].VersionJsonPath));
            Assert.True(repo.IsInstalled("1.20.1"));
        }

        [Fact]
        public void InternalDependencyStaysInstalledButIsHiddenUntilCleared()
        {
            WriteVersion("1.20.1", "{\"id\":\"1.20.1\",\"type\":\"release\"}", withJar: true);
            var repo = new GameRepo(_gameDir);

            repo.SetInternalDependency("1.20.1", true);

            Assert.Empty(repo.ListInstalled());
            Assert.True(repo.IsInstalled("1.20.1"));

            repo.SetInternalDependency("1.20.1", false);
            Assert.Single(repo.ListInstalled());
        }

        [Fact]
        public void LoaderIsInferredThroughInheritsChain()
        {
            WriteVersion("1.20.1", "{\"id\":\"1.20.1\",\"type\":\"release\"}", withJar: true);
            WriteVersion(
                "1.20.1-fabric",
                "{\"id\":\"1.20.1-fabric\",\"inheritsFrom\":\"1.20.1\","
                + "\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]}",
                withJar: false);

            var list = new GameRepo(_gameDir).ListInstalled();

            Assert.Equal(2, list.Count);
            var fabric = list.Find(v => v.Id == "1.20.1-fabric");
            Assert.NotNull(fabric);
            Assert.Equal(VersionLoader.Fabric, fabric.Loader);
            Assert.True(fabric.IsComplete);
        }

        [Fact]
        public void McVersionResolvesToBaseOfInheritsChain()
        {
            WriteVersion("1.20.1", "{\"id\":\"1.20.1\",\"type\":\"release\"}", withJar: true);
            WriteVersion(
                "1.20.1-fabric",
                "{\"id\":\"1.20.1-fabric\",\"inheritsFrom\":\"1.20.1\","
                + "\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]}",
                withJar: false);

            var list = new GameRepo(_gameDir).ListInstalled();

            Assert.Equal("1.20.1", list.Find(v => v.Id == "1.20.1-fabric").McVersion);
            Assert.Equal("1.20.1", list.Find(v => v.Id == "1.20.1").McVersion);
        }

        [Fact]
        public void ExplicitMinecraftVersionTakesPriorityOverInheritance()
        {
            WriteVersion(
                "custom",
                "{\"id\":\"custom\",\"moonlauncher:mcVersion\":\"1.20.1\",\"inheritsFrom\":\"unrelated\"}",
                withJar: true);

            var installed = Assert.Single(new GameRepo(_gameDir).ListInstalled());

            Assert.Equal("1.20.1", installed.McVersion);
        }

        [Fact]
        public void ForgeAndNeoForgeLoadersAreDetected()
        {
            WriteVersion(
                "1.20.1-forge",
                "{\"id\":\"1.20.1-forge\",\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.0.0\"}]}",
                withJar: true);
            WriteVersion(
                "1.21.1-neoforge",
                "{\"id\":\"1.21.1-neoforge\",\"libraries\":[{\"name\":\"net.neoforged:neoforge:21.1.0\"}]}",
                withJar: true);

            var list = new GameRepo(_gameDir).ListInstalled();

            Assert.Equal(VersionLoader.Forge, list.Find(v => v.Id == "1.20.1-forge").Loader);
            Assert.Equal(VersionLoader.NeoForge, list.Find(v => v.Id == "1.21.1-neoforge").Loader);
        }

        [Fact]
        public void DirectoriesWithoutJsonAreSkipped()
        {
            Directory.CreateDirectory(Path.Combine(_gameDir, "versions", "leftover"));

            Assert.Empty(new GameRepo(_gameDir).ListInstalled());
        }

        [Fact]
        public void BrokenJsonDoesNotBreakWholeList()
        {
            WriteVersion("good", "{\"id\":\"good\"}", withJar: true);
            WriteVersion("bad", "not json at all", withJar: true);

            var list = new GameRepo(_gameDir).ListInstalled();

            Assert.Single(list);
            Assert.Equal("good", list[0].Id);
        }

        [Fact]
        public void BrokenParentLeavesChildListedAsIncomplete()
        {
            WriteVersion("broken-parent", "not json", withJar: false);
            WriteVersion("child", "{\"id\":\"child\",\"inheritsFrom\":\"broken-parent\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:1.0\"}]}", withJar: false);

            var list = new GameRepo(_gameDir).ListInstalled();

            var child = list.Find(v => v.Id == "child");
            Assert.NotNull(child);
            Assert.False(child.IsComplete);
        }

        [Fact]
        public void DetectsLegacyAndModernInstalledOptiFine()
        {
            var repo = new GameRepo(_gameDir);
            WriteVersion("1.8.9", "{\"id\":\"1.8.9\"}", withJar: false);
            WriteVersion("1.8.9-forge", "{\"id\":\"1.8.9-forge\",\"inheritsFrom\":\"1.8.9\"}", withJar: false);
            WriteVersion("1.8.9-forge-optifine", "{\"id\":\"1.8.9-forge-optifine\",\"inheritsFrom\":\"1.8.9-forge\",\"libraries\":[{\"name\":\"optifine:OptiFine:1.8.9_HD_U_H5\"}]}", withJar: false);
            WriteVersion("1.20.1", "{\"id\":\"1.20.1\"}", withJar: false);
            WriteVersion("1.21.1", "{\"id\":\"1.21.1\"}", withJar: false);

            string modsDir = Path.Combine(_gameDir, "mods");
            Directory.CreateDirectory(modsDir);
            File.WriteAllText(Path.Combine(modsDir, "OptiFine_1.20.1_HD_U_I6.jar"), "jar");

            string version;
            Assert.True(repo.TryGetInstalledOptiFine("1.8.9-forge-optifine", "1.8.9", out version));
            Assert.Equal("HD_U_H5", version);
            Assert.True(repo.TryGetInstalledOptiFine("1.20.1", "1.20.1", out version));
            Assert.Equal("HD_U_I6", version);
            Assert.False(repo.TryGetInstalledOptiFine("1.21.1", "1.21.1", out version));
        }

        private void WriteVersion(string id, string json, bool withJar)
        {
            string dir = Path.Combine(_gameDir, "versions", id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, id + ".json"), json);
            if (withJar)
            {
                File.WriteAllText(Path.Combine(dir, id + ".jar"), "jar");
            }
        }
    }
}
