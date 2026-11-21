using System;
using System.IO;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ContentDirsTests : IDisposable
    {
        private readonly string _gameDir = ContentTestFiles.TempDir();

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
        public void NoneIsolationUsesSharedModsDir()
        {
            var repo = new GameRepo(_gameDir);

            Assert.Equal(
                Path.Combine(_gameDir, "mods"),
                ContentDirs.GetModsDir(repo, "1.20.1", VersionLoader.Fabric, "none"));
        }

        [Fact]
        public void ModdedIsolationSeparatesOnlyModdedVersions()
        {
            var repo = new GameRepo(_gameDir);

            Assert.Equal(
                Path.Combine(_gameDir, "versions", "1.20.1-fabric", "mods"),
                ContentDirs.GetModsDir(repo, "1.20.1-fabric", VersionLoader.Fabric, "modded"));
            Assert.Equal(
                Path.Combine(_gameDir, "mods"),
                ContentDirs.GetModsDir(repo, "1.20.1", VersionLoader.Vanilla, "modded"));
        }

        [Fact]
        public void AllIsolationSeparatesEveryVersion()
        {
            var repo = new GameRepo(_gameDir);

            Assert.Equal(
                Path.Combine(_gameDir, "versions", "1.20.1", "mods"),
                ContentDirs.GetModsDir(repo, "1.20.1", VersionLoader.Vanilla, "all"));
        }

        [Fact]
        public void UnknownIsolationFallsBackToSharedDir()
        {
            var repo = new GameRepo(_gameDir);

            Assert.Equal(
                Path.Combine(_gameDir, "mods"),
                ContentDirs.GetModsDir(repo, "1.20.1", VersionLoader.Fabric, string.Empty));
        }
    }
}
