using System;
using System.IO;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class InstanceIconStoreTests : IDisposable
    {
        private readonly string _dir;
        private readonly GameRepo _repo;
        private readonly InstanceIconStore _store;

        public InstanceIconStoreTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-icon-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _repo = new GameRepo(Path.Combine(_dir, "game"));
            _store = new InstanceIconStore(_repo);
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

        private string WritePng(string name)
        {
            // PNG 文件头 + 任意内容；解码由 UI 转换器负责，这里只验存储
            string path = Path.Combine(_dir, name);
            File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 });
            return path;
        }

        [Fact]
        public void SetGetResetRoundTrip()
        {
            string source = WritePng("icon.png");
            Directory.CreateDirectory(_repo.VersionDir("1.20.1"));

            Assert.Null(_store.GetIconPath("1.20.1"));
            _store.SetIcon("1.20.1", source);

            string stored = _store.GetIconPath("1.20.1");
            Assert.Equal(Path.Combine(_repo.VersionDir("1.20.1"), "icon.png"), stored);
            Assert.Equal(File.ReadAllBytes(source), _store.ReadIcon("1.20.1"));

            _store.ResetIcon("1.20.1");
            Assert.Null(_store.GetIconPath("1.20.1"));
            Assert.Null(_store.ReadIcon("1.20.1"));
        }

        [Fact]
        public void SetIconBytesCreatesDirectoryAndStoresPng()
        {
            byte[] png = { 0x89, 0x50, 0x4E, 0x47, 7, 8 };

            _store.SetIcon("decoded-instance", png);

            Assert.Equal(png, _store.ReadIcon("decoded-instance"));
        }

        [Fact]
        public void SetIconBytesRejectsNonPng()
        {
            byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0 };

            Assert.Throws<InvalidDataException>(() => _store.SetIcon("decoded-instance", jpeg));
            Assert.Null(_store.GetIconPath("decoded-instance"));
        }

        [Fact]
        public void SetCreatesMissingInstanceDirectory()
        {
            string source = WritePng("icon.png");

            _store.SetIcon("new-instance", source);

            Assert.True(Directory.Exists(_repo.VersionDir("new-instance")));
            Assert.NotNull(_store.GetIconPath("new-instance"));
        }

        [Fact]
        public void JpegIsAcceptedWithPngFileName()
        {
            string source = Path.Combine(_dir, "photo.jpg");
            File.WriteAllBytes(source, new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 9, 9 });

            _store.SetIcon("1.20.1", source);

            Assert.EndsWith("icon.png", _store.GetIconPath("1.20.1"));
        }

        [Fact]
        public void RejectsNonImageContent()
        {
            string source = Path.Combine(_dir, "fake.png");
            File.WriteAllText(source, "not an image at all");

            Assert.Throws<InvalidDataException>(() => _store.SetIcon("1.20.1", source));
            Assert.Null(_store.GetIconPath("1.20.1"));
        }

        [Fact]
        public void RejectsUnknownExtension()
        {
            string source = Path.Combine(_dir, "icon.webp");
            File.WriteAllBytes(source, new byte[] { 0x89, 0x50, 0x4E, 0x47 });

            Assert.Throws<InvalidDataException>(() => _store.SetIcon("1.20.1", source));
        }

        [Fact]
        public void RejectsPathTraversalVersionId()
        {
            string source = WritePng("icon.png");

            Assert.Throws<ArgumentException>(() => _store.SetIcon("../escape", source));
        }
    }
}
