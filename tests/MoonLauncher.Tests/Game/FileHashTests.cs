using System;
using System.IO;
using System.Text;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class FileHashTests : IDisposable
    {
        private readonly string _dir;

        public FileHashTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-hash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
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
        public void KnownSha1Vector()
        {
            Assert.Equal(
                "a9993e364706816aba3e25717850c26c9cd0d89d",
                FileHash.Sha1Hex(Encoding.UTF8.GetBytes("abc")));
        }

        [Fact]
        public void FileHashMatchesContent()
        {
            string path = Path.Combine(_dir, "a.bin");
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes("abc"));

            Assert.Equal(FileHash.Sha1Hex(Encoding.UTF8.GetBytes("abc")), FileHash.Sha1File(path));
        }

        [Fact]
        public void MatchesChecksSizeAndHash()
        {
            string path = Path.Combine(_dir, "b.bin");
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes("hello"));
            string sha1 = FileHash.Sha1Hex(Encoding.UTF8.GetBytes("hello"));

            Assert.True(FileHash.Matches(path, sha1, 5));
            Assert.False(FileHash.Matches(path, sha1, 6));
            Assert.False(FileHash.Matches(path, "0000000000000000000000000000000000000000", 5));
            Assert.False(FileHash.Matches(Path.Combine(_dir, "missing"), sha1, 5));
        }

        [Fact]
        public void MatchesWithNullSha1FallsBackToSize()
        {
            string path = Path.Combine(_dir, "c.bin");
            File.WriteAllBytes(path, new byte[3]);

            Assert.True(FileHash.Matches(path, null, 3));
            Assert.False(FileHash.Matches(path, null, 4));
        }
    }
}
