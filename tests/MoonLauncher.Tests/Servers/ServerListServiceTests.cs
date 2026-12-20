using System;
using System.IO;
using System.Linq;
using MoonLauncher.Core.Nbt;
using MoonLauncher.Core.Servers;
using Xunit;

namespace MoonLauncher.Tests.Servers
{
    public sealed class ServerListServiceTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-servers-" + Guid.NewGuid().ToString("N"));
        private readonly string _path;
        private readonly ServerListService _service = new ServerListService();

        public ServerListServiceTests()
        {
            _dir = Path.GetFullPath(_dir);
            Directory.CreateDirectory(_dir);
            _path = Path.Combine(_dir, "servers.dat");
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void LoadEditMoveSavePreservesUnknownRootAndServerFields()
        {
            var root = NbtValue.CreateCompound();
            root["DataVersion"] = NbtValue.CreateInt(3465);
            root["customRoot"] = NbtValue.CreateString("keep-me");
            var servers = NbtValue.CreateList(NbtTagType.Compound);

            var a = NbtValue.CreateCompound();
            a["name"] = NbtValue.CreateString("Alpha");
            a["ip"] = NbtValue.CreateString("alpha.example.com:25565");
            a["icon"] = NbtValue.CreateString("iVBORw0KGgo=");
            a["acceptTextures"] = NbtValue.CreateByte(1);
            a["moddedField"] = NbtValue.CreateLong(123456L);
            servers.Add(a);

            var b = NbtValue.CreateCompound();
            b["name"] = NbtValue.CreateString("Beta");
            b["ip"] = NbtValue.CreateString("beta.example.com");
            b["futureTag"] = NbtValue.CreateIntArray(new[] { 1, 2, 3 });
            servers.Add(b);
            root["servers"] = servers;
            File.WriteAllBytes(_path, NbtCodec.Write(root));

            ServerListDocument doc = _service.Load(_path);
            Assert.Equal(2, doc.Servers.Count);
            Assert.Equal(3465, doc.Root["DataVersion"].IntValue);

            doc.Servers[1].Name = "Beta Renamed";
            doc.Servers[1].Address = "beta.example.com:19132";
            Assert.True(doc.Move(1, -1));
            doc.Add(ServerEntry.Create("Gamma", "127.0.0.1:65535"));
            _service.Save(_path, doc);

            Assert.Empty(Directory.GetFiles(_dir, "servers.dat.tmp-*"));
            byte[] raw = File.ReadAllBytes(_path);
            Assert.Equal(10, raw[0]); // 未压缩 NBT

            ServerListDocument reloaded = _service.Load(_path);
            Assert.Equal(3465, reloaded.Root["DataVersion"].IntValue);
            Assert.Equal("keep-me", reloaded.Root["customRoot"].StringValue);
            Assert.Equal(new[] { "Beta Renamed", "Alpha", "Gamma" }, reloaded.Servers.Select(s => s.Name).ToArray());
            Assert.Equal("beta.example.com:19132", reloaded.Servers[0].Address);
            Assert.Equal(1, reloaded.Servers[1].Tag["acceptTextures"].ByteValue);
            Assert.Equal(123456L, reloaded.Servers[1].Tag["moddedField"].LongValue);
            Assert.Equal(3, reloaded.Servers[0].Tag["futureTag"].IntArrayValue.Length);
        }

        [Fact]
        public void ValidationBlocksEmptyNameEmptyAddressAndBadPorts()
        {
            ServerListDocument doc = ServerListDocument.CreateEmpty();
            Assert.True(doc.TryValidate(out _));

            doc.Add(ServerEntry.Create("   ", "example.com"));
            Assert.False(doc.TryValidate(out string error));
            Assert.Contains("1", error);

            doc.Servers[0].Name = "Valid";
            doc.Servers[0].Address = "  ";
            Assert.False(doc.TryValidate(out _));

            foreach (string bad in new[] { "host:0", "host:65536", "host:-1", "host:abc", "host:", ":25565", "host name:80", "http://example.com", "[::1]:70000" })
            {
                doc.Servers[0].Address = bad;
                Assert.False(doc.TryValidate(out _), bad);
                Assert.Throws<InvalidDataException>(() => _service.Save(_path, doc));
            }

            foreach (string good in new[] { "localhost", "mc.example.com:1", "192.168.1.10:65535", "::1", "[::1]", "[2001:db8::1]:25565" })
            {
                doc.Servers[0].Address = good;
                Assert.True(doc.TryValidate(out _), good);
            }
        }

        [Fact]
        public void CorruptedFileThrowsAndDoesNotOverwriteOriginal()
        {
            byte[] corrupt = { 10, 0, 0, 9, 0, 7, (byte)'s', (byte)'e', (byte)'r', (byte)'v', (byte)'e', (byte)'r', (byte)'s', 99, 0, 0, 0, 0 };
            File.WriteAllBytes(_path, corrupt);

            Assert.Throws<InvalidDataException>(() => _service.Load(_path));
            Assert.Equal(corrupt, File.ReadAllBytes(_path));
        }

        [Fact]
        public void SaveFailurePropagatesAndPreservesOriginalFile()
        {
            var doc = ServerListDocument.CreateEmpty();
            doc.Add(ServerEntry.Create("Alpha", "alpha.example.com"));
            _service.Save(_path, doc);
            byte[] original = File.ReadAllBytes(_path);

            var updated = ServerListDocument.CreateEmpty();
            updated.Add(ServerEntry.Create("Beta", "beta.example.com"));

            // 独占锁让替换与备份均失败，模拟保存故障窗口
            using (var locked = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Exception error = Assert.ThrowsAny<Exception>(() => _service.Save(_path, updated));
                Assert.True(error is IOException || error is UnauthorizedAccessException, error.GetType().ToString());
            }

            Assert.Equal(original, File.ReadAllBytes(_path));
            Assert.Empty(Directory.GetFiles(_dir, "servers.dat.tmp-*"));
        }
    }
}
