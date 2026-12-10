using System;
using System.IO;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Http
{
    public sealed class DownloadItemTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-download-item-" + Guid.NewGuid().ToString("N"));
        private readonly string _file;

        public DownloadItemTests()
        {
            Directory.CreateDirectory(_directory);
            _file = Path.Combine(_directory, "empty.bin");
            File.WriteAllBytes(_file, new byte[0]);
        }

        [Fact]
        public void UnknownSizeDoesNotAcceptEmptyFile()
        {
            var item = new DownloadItem { LocalPath = _file, Size = -1 };

            Assert.False(item.IsValid(true));
            Assert.False(item.IsValid(false));
        }

        [Fact]
        public void ExplicitZeroSizeAcceptsEmptyFile()
        {
            var item = new DownloadItem { LocalPath = _file, Size = 0 };

            Assert.True(item.IsValid(true));
            Assert.True(item.IsValid(false));
        }

        [Fact]
        public void QuickValidationCanSkipHashForExistingContent()
        {
            byte[] expected = { 1, 2, 3, 4 };
            File.WriteAllBytes(_file, new byte[] { 4, 3, 2, 1 });
            var item = new DownloadItem
            {
                LocalPath = _file,
                Size = expected.Length,
                Sha1 = MoonLauncher.Core.Game.FileHash.Sha1Hex(expected),
            };

            Assert.True(item.IsValid(true, false));
            Assert.False(item.IsValid(true, true));
            Assert.False(item.IsValid(true));
            Assert.False(item.IsValid(false, false));
        }

        [Fact]
        public void QuickValidationWithoutHashVerificationRejectsEmptyFile()
        {
            var item = new DownloadItem
            {
                LocalPath = _file,
                Size = -1,
                Sha1 = MoonLauncher.Core.Game.FileHash.Sha1Hex(new byte[] { 1 }),
            };

            Assert.False(item.IsValid(true, false));
        }

        public void Dispose()
        {
            Directory.Delete(_directory, true);
        }
    }
}
