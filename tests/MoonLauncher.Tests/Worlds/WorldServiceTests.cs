using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Nbt;
using MoonLauncher.Core.Worlds;
using Xunit;

namespace MoonLauncher.Tests.Worlds
{
    public sealed class WorldServiceTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-worlds-" + Guid.NewGuid().ToString("N"));
        private readonly string _saves;
        private readonly string _versionDir;
        private readonly WorldService _service = new WorldService();

        public WorldServiceTests()
        {
            _saves = Path.Combine(_dir, "saves");
            _versionDir = Path.Combine(_dir, "versions", "1.20.1");
            Directory.CreateDirectory(_saves);
            Directory.CreateDirectory(_versionDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void ScanReadsLevelDatFallsBackAndIgnoresSymlinks()
        {
            string alpha = Path.Combine(_saves, "alpha");
            Directory.CreateDirectory(alpha);
            var root = NbtValue.CreateCompound();
            var data = NbtValue.CreateCompound();
            data["LevelName"] = NbtValue.CreateString("主世界");
            var version = NbtValue.CreateCompound();
            version["Name"] = NbtValue.CreateString("1.20.1");
            data["Version"] = version;
            root["Data"] = data;
            File.WriteAllBytes(Path.Combine(alpha, "level.dat"), NbtCodec.WriteGzip(root));

            Directory.CreateDirectory(Path.Combine(_saves, "broken"));
            File.WriteAllBytes(Path.Combine(_saves, "broken", "level.dat"), new byte[] { 1, 2, 3 });
            Directory.CreateDirectory(Path.Combine(_saves, "empty"));

            string external = Path.Combine(_dir, "external");
            Directory.CreateDirectory(external);
            if (TryLink(Path.Combine(_saves, "linked"), external))
            {
                var worlds = _service.Scan(_saves);
                Assert.DoesNotContain(worlds, w => w.DirectoryName == "linked");
            }

            var list = _service.Scan(_saves);
            Assert.Collection(list,
                w => Assert.Equal("alpha", w.DirectoryName),
                w => Assert.Equal("broken", w.DirectoryName),
                w => Assert.Equal("empty", w.DirectoryName));
            WorldEntry alphaEntry = list.Single(w => w.DirectoryName == "alpha");
            Assert.Equal("主世界", alphaEntry.LevelName);
            Assert.Equal("1.20.1", alphaEntry.VersionName);
            Assert.False(alphaEntry.HasError);

            WorldEntry broken = list.Single(w => w.DirectoryName == "broken");
            Assert.Equal("broken", broken.LevelName);
            Assert.Null(broken.VersionName);
            Assert.True(broken.HasError);

            WorldEntry empty = list.Single(w => w.DirectoryName == "empty");
            Assert.Equal("empty", empty.LevelName);
            Assert.False(empty.HasError);

            Assert.Empty(_service.Scan(Path.Combine(_dir, "nonexistent")));
        }

        [Fact]
        public void BackupCreatesUniqueZipInVersionBackupsAndSkipsSymlinks()
        {
            string world = Path.Combine(_saves, "MyWorld");
            Directory.CreateDirectory(Path.Combine(world, "region"));
            File.WriteAllText(Path.Combine(world, "level.dat"), "dat");
            File.WriteAllText(Path.Combine(world, "region", "r.0.0.mca"), "region-data");

            string external = Path.Combine(_dir, "secret");
            Directory.CreateDirectory(external);
            string secretFile = Path.Combine(external, "secret.txt");
            File.WriteAllText(secretFile, "do-not-backup");
            bool linked = TryLink(Path.Combine(world, "region", "linked"), external);

            string first = _service.Backup(_saves, _versionDir, "MyWorld");
            string second = _service.Backup(_saves, _versionDir, "MyWorld");

            Assert.NotEqual(first, second);
            Assert.StartsWith(Path.Combine(_versionDir, "backups"), first);
            using (ZipArchive zip = ZipFile.OpenRead(first))
            {
                Assert.Contains(zip.Entries, e => e.FullName == "MyWorld/level.dat");
                Assert.Contains(zip.Entries, e => e.FullName == "MyWorld/region/r.0.0.mca");
                Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("linked") || e.FullName.Contains("secret"));
            }

            Assert.True(File.Exists(secretFile));
        }

        [Fact]
        public void DeleteUsesRecycleWhenAvailableAndSafeRecursiveFallback()
        {
            string world = Path.Combine(_saves, "ToDelete");
            Directory.CreateDirectory(world);
            File.WriteAllText(Path.Combine(world, "a.txt"), "a");

            bool recycled = false;
            _service.Delete(_saves, "ToDelete", path =>
            {
                recycled = true;
                Assert.Equal(world, path);
                return true;
            });
            Assert.True(recycled);
            Assert.True(Directory.Exists(world));

            // 回收站失败时走安全递归删除，内部链接不进入外部目录
            string external = Path.Combine(_dir, "external-keep");
            Directory.CreateDirectory(external);
            string externalFile = Path.Combine(external, "keep.txt");
            File.WriteAllText(externalFile, "keep");
            if (TryLink(Path.Combine(world, "inner-link"), external))
            {
                _service.Delete(_saves, "ToDelete", _ => false);
                Assert.False(Directory.Exists(world));
                Assert.Equal("keep", File.ReadAllText(externalFile));
            }
        }

        [Fact]
        public void RejectsTraversalAndSymlinkWorlds()
        {
            Assert.Throws<IOException>(() => WorldService.EnsureWorldPath(_saves, ".."));
            Assert.Throws<IOException>(() => WorldService.EnsureWorldPath(_saves, "a/b"));
            Assert.Throws<DirectoryNotFoundException>(() => WorldService.EnsureWorldPath(_saves, "missing"));
            Assert.ThrowsAny<IOException>(() => _service.Delete(_saves, "missing", null));
            Assert.True(Directory.Exists(_saves));
        }

        private static bool TryLink(string link, string target)
        {
            try
            {
                Directory.CreateSymbolicLink(link, target);
                return true;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is PlatformNotSupportedException)
            {
                return false;
            }
        }
    }
}
