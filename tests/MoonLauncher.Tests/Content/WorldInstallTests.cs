using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Nbt;
using MoonLauncher.Core.Worlds;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class WorldInstallTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();
        private readonly GameRepo _repo;
        private readonly string _saves;

        public WorldInstallTests()
        {
            _repo = new GameRepo(Path.Combine(_dir, "game"));
            _saves = ContentDirResolver.GetSavesDir(_repo, null, "1.20.1");
            Directory.CreateDirectory(_saves);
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
        public async Task InstallsSinglePrefixWorldAndReadsLevelName()
        {
            byte[] levelDat = LevelDatBytes("酷地图");
            byte[] bytes = WorldZip(
                new Tuple<string, byte[]>("CoolMap/level.dat", levelDat),
                new Tuple<string, byte[]>("CoolMap/region/r.0.0.mca", new byte[] { 1, 2, 3 }));
            string installed = await InstallAsync(bytes, "cool-map.zip");

            string expected = Path.Combine(_saves, "CoolMap");
            Assert.Equal(expected, installed);
            Assert.True(File.Exists(Path.Combine(installed, "level.dat")));
            WorldEntry entry = Assert.Single(new WorldService().Scan(_saves));
            Assert.True(entry.HasLevelDat);
            Assert.Equal("酷地图", entry.LevelName);
            Assert.True(File.Exists(Path.Combine(installed, "region", "r.0.0.mca")));
        }

        [Fact]
        public async Task InstallsNestedPrefixWorldUsingInnermostDirectoryName()
        {
            byte[] levelDat = LevelDatBytes("Deep World");
            byte[] bytes = WorldZip(
                new Tuple<string, byte[]>("outer/inner/DeepWorld/level.dat", levelDat));
            string installed = await InstallAsync(bytes, "deep.zip");

            string expected = Path.Combine(_saves, "DeepWorld");
            Assert.Equal(expected, installed);
            WorldEntry entry = Assert.Single(new WorldService().Scan(_saves));
            Assert.True(entry.HasLevelDat);
            Assert.Equal("Deep World", entry.LevelName);
        }

        [Fact]
        public async Task ConflictRenamesToSuffixAndKeepsExistingWorldUntouched()
        {
            byte[] existingLevelDat = LevelDatBytes("旧存档");
            string existing = Path.Combine(_saves, "CoolMap");
            Directory.CreateDirectory(existing);
            File.WriteAllBytes(Path.Combine(existing, "level.dat"), existingLevelDat);
            File.WriteAllText(Path.Combine(existing, "marker.txt"), "original");

            byte[] bytes = WorldZip(
                new Tuple<string, byte[]>("CoolMap/level.dat", LevelDatBytes("新存档")));
            string installed = await InstallAsync(bytes, "cool-map.zip");

            string expected = Path.Combine(_saves, "CoolMap-1");
            Assert.Equal(expected, installed);
            Assert.Equal("original", File.ReadAllText(Path.Combine(existing, "marker.txt")));
            var worlds = new WorldService().Scan(_saves);
            Assert.Equal(2, worlds.Count);
            Assert.Equal("旧存档", worlds.Single(w => w.DirectoryName == "CoolMap").LevelName);
            Assert.Equal("新存档", worlds.Single(w => w.DirectoryName == "CoolMap-1").LevelName);
        }

        [Fact]
        public async Task ArchiveWithoutLevelDatFailsAndLeavesNoResidue()
        {
            byte[] bytes = WorldZip(
                new Tuple<string, byte[]>("__MACOSX/._level.dat", new byte[] { 1 }),
                new Tuple<string, byte[]>("readme.txt", new byte[] { 2 }));
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/world.zip"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                Entry("world.zip", bytes, ContentTestFiles.Sha1Hex(bytes)),
                ContentProjectType.World,
                "1.20.1",
                VersionLoader.Vanilla,
                null,
                null,
                CancellationToken.None));

            Assert.Equal(L.Content.World.InvalidArchive, ex.Message);
            Assert.Empty(Directory.GetDirectories(_saves));
            Assert.Empty(Directory.GetDirectories(_repo.GameDir, ".ml-world-*"));
        }

        private async Task<string> InstallAsync(byte[] zipBytes, string fileName)
        {
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/" + fileName] = zipBytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);
            return await service.InstallAsync(
                Entry(fileName, zipBytes, ContentTestFiles.Sha1Hex(zipBytes)),
                ContentProjectType.World,
                "1.20.1",
                VersionLoader.Vanilla,
                null,
                null,
                CancellationToken.None);
        }

        private static ProjectFileEntry Entry(string fileName, byte[] bytes, string sha1)
        {
            return new ProjectFileEntry
            {
                FileName = fileName,
                Url = "https://cdn.test/" + fileName,
                Size = bytes.Length,
                Sha1 = sha1,
            };
        }

        private static byte[] WorldZip(params Tuple<string, byte[]>[] entries)
        {
            string path = Path.Combine(Path.GetTempPath(), "ml-worldzip-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                var pairs = new System.Collections.Generic.KeyValuePair<string, byte[]>[entries.Length];
                for (int i = 0; i < entries.Length; i++)
                {
                    pairs[i] = new System.Collections.Generic.KeyValuePair<string, byte[]>(entries[i].Item1, entries[i].Item2);
                }

                ContentTestFiles.WriteZipBytes(path, pairs);
                return File.ReadAllBytes(path);
            }
            finally
            {
                try
                {
                    File.Delete(path);
                }
                catch
                {
                }
            }
        }

        private static byte[] LevelDatBytes(string levelName)
        {
            var root = NbtValue.CreateCompound();
            var data = NbtValue.CreateCompound();
            data["LevelName"] = NbtValue.CreateString(levelName);
            root["Data"] = data;
            return NbtCodec.WriteGzip(root);
        }
    }
}
