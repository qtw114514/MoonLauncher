using System;
using System.IO;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class CustomServerStoreTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-customservers-" + Guid.NewGuid().ToString("N"));
        private readonly string _path;

        public CustomServerStoreTests()
        {
            _dir = Path.GetFullPath(_dir);
            Directory.CreateDirectory(_dir);
            _path = Path.Combine(_dir, "network-servers.json");
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void AddSplitsAddressAndPersists()
        {
            var store = new CustomServerStore(_path);
            NetworkServerSeed seed = store.Add("My Server", "mc.example.com:25599");

            Assert.Equal("My Server", seed.Name);
            Assert.Equal("mc.example.com", seed.Host);
            Assert.Equal(25599, seed.Port);
            Assert.Equal(NetworkServerSource.Custom, seed.Source);
            Assert.False(seed.VerifiedOnlineMode.HasValue);

            var reloaded = new CustomServerStore(_path);
            Assert.Single(reloaded.Load());
            Assert.Equal("mc.example.com", reloaded.Load()[0].Host);
        }

        [Fact]
        public void AddDefaultsNameToHost()
        {
            var store = new CustomServerStore(_path);
            NetworkServerSeed seed = store.Add("  ", "mc.example.com");
            Assert.Equal("mc.example.com", seed.Name);
            Assert.Equal(25565, seed.Port);
        }

        [Fact]
        public void AddRejectsDuplicatesAndInvalidAddresses()
        {
            var store = new CustomServerStore(_path);
            store.Add("A", "mc.example.com");
            Assert.Throws<InvalidOperationException>(() => store.Add("B", "MC.EXAMPLE.COM"));
            Assert.Throws<InvalidDataException>(() => store.Add("C", "not a host"));
            Assert.Throws<ArgumentNullException>(() => store.Add("D", "  "));
        }

        [Fact]
        public void RemoveDeletesPersistedEntry()
        {
            var store = new CustomServerStore(_path);
            store.Add("A", "a.example.com");
            store.Add("B", "b.example.com");
            Assert.True(store.Remove("a.example.com", 25565));
            Assert.False(store.Remove("a.example.com", 25565));
            Assert.Single(new CustomServerStore(_path).Load());
        }

        [Fact]
        public void MissingFileLoadsEmpty()
        {
            var store = new CustomServerStore(_path);
            Assert.Empty(store.Load());
        }

        [Fact]
        public void CorruptFileResetsToEmpty()
        {
            File.WriteAllText(_path, "{ not json");
            var store = new CustomServerStore(_path);
            Assert.Empty(store.Load());
        }

        [Fact]
        public void SaveFailurePropagatesAndKeepsLastValidFile()
        {
            var store = new CustomServerStore(_path);
            store.Add("A", "a.example.com");
            string original = File.ReadAllText(_path);

            // 独占锁让替换与备份均失败，模拟保存故障窗口
            using (var locked = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Exception error = Assert.ThrowsAny<Exception>(() => store.Add("B", "b.example.com"));
                Assert.True(error is IOException || error is UnauthorizedAccessException, error.GetType().ToString());
            }

            Assert.Equal(original, File.ReadAllText(_path));
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        }
    }
}
