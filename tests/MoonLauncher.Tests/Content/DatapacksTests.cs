using System;
using System.Collections.Generic;
using System.IO;
using MoonLauncher.Core.Content;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class DatapacksTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();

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
        public void ValidPackHasPackMcmetaAtZipRoot()
        {
            string good = Path.Combine(_dir, "good.zip");
            ContentTestFiles.WriteZip(good, new KeyValuePair<string, string>("pack.mcmeta", "{}"));
            Assert.True(Datapacks.IsValidPack(good));

            string nested = Path.Combine(_dir, "nested.zip");
            ContentTestFiles.WriteZip(nested, new KeyValuePair<string, string>("data/x/pack.mcmeta", "{}"));
            Assert.False(Datapacks.IsValidPack(nested));

            Assert.False(Datapacks.IsValidPack(Path.Combine(_dir, "missing.zip")));
        }

        [Fact]
        public void InstallCopiesIntoWorldDatapacksDir()
        {
            string pack = Path.Combine(_dir, "pack.zip");
            ContentTestFiles.WriteZip(pack, new KeyValuePair<string, string>("pack.mcmeta", "{}"));
            string world = Path.Combine(_dir, "game", "saves", "world1");
            Directory.CreateDirectory(world);

            string installed = Datapacks.Install(pack, world);

            Assert.Equal(Path.Combine(world, "datapacks", "pack.zip"), installed);
            Assert.True(File.Exists(installed));
        }

        [Fact]
        public void InstallRejectsInvalidPack()
        {
            string notPack = Path.Combine(_dir, "notpack.zip");
            File.WriteAllText(notPack, "plain text");

            var ex = Assert.Throws<InvalidOperationException>(() => Datapacks.Install(notPack, Path.Combine(_dir, "w")));
            Assert.Contains("pack.mcmeta", ex.Message);
        }

        [Fact]
        public void WorldsAreListedByDirectoryName()
        {
            string saves = Path.Combine(_dir, "game", "saves");
            Directory.CreateDirectory(Path.Combine(saves, "alpha"));
            Directory.CreateDirectory(Path.Combine(saves, "beta"));

            var worlds = Datapacks.ListWorlds(Path.Combine(_dir, "game"));

            Assert.Equal(new[] { "alpha", "beta" }, worlds);
        }

        [Fact]
        public void InstalledPacksAreListed()
        {
            string world = Path.Combine(_dir, "game", "saves", "w");
            string packsDir = Path.Combine(world, "datapacks");
            Directory.CreateDirectory(packsDir);
            File.WriteAllText(Path.Combine(packsDir, "b.zip"), string.Empty);
            File.WriteAllText(Path.Combine(packsDir, "a.zip"), string.Empty);
            File.WriteAllText(Path.Combine(packsDir, "note.txt"), string.Empty);

            var packs = Datapacks.ListInstalled(world);

            Assert.Equal(new[] { "a.zip", "b.zip" }, packs);
        }
    }
}
