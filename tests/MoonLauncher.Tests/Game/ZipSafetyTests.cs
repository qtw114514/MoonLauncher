using System;
using System.IO;
using System.IO.Compression;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class ZipSafetyTests
    {
        [Fact]
        public void ValidateArchiveEnforcesEntryCountSingleSizeAndTotalBytes()
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    WriteTextEntry(zip, "a.txt");
                    WriteTextEntry(zip, "b.txt");
                    WriteTextEntry(zip, "c.txt");
                }

                using (var readStream = new MemoryStream(stream.ToArray()))
                using (var archive = new ZipArchive(readStream, ZipArchiveMode.Read))
                {
                    Assert.Throws<InvalidDataException>(() => ZipSafety.ValidateArchive(archive, 2, 100, 1000, 200));
                    Assert.Throws<InvalidDataException>(() => ZipSafety.ValidateArchive(archive, 10, 1, 1000, 200));
                    Assert.Throws<InvalidDataException>(() => ZipSafety.ValidateArchive(archive, 10, 100, 2, 200));
                    ZipSafety.ValidateArchive(archive, 10, 100, 1000, 200);
                }
            }
        }

        private static void WriteTextEntry(ZipArchive zip, string name)
        {
            using (var writer = new StreamWriter(zip.CreateEntry(name).Open()))
            {
                writer.Write("12345");
            }
        }

        [Fact]
        public void CopyEntryBoundedStopsActualExpansionBeyondDeclaredAndTotalLimits()
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    ZipArchiveEntry entry = zip.CreateEntry("expand.bin", CompressionLevel.Optimal);
                    using (var output = entry.Open())
                    {
                        byte[] chunk = new byte[4096];
                        for (int i = 0; i < 256; i++)
                        {
                            output.Write(chunk, 0, chunk.Length);
                        }
                    }
                }

                using (var readStream = new MemoryStream(stream.ToArray()))
                using (var archive = new ZipArchive(readStream, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry entry = archive.Entries[0];
                    using (var sink = new MemoryStream())
                    {
                        Assert.Throws<InvalidDataException>(() => ZipSafety.CopyEntryBounded(entry, sink, 1024, 0, 10 * 1024));
                    }

                    using (var sink = new MemoryStream())
                    {
                        Assert.Throws<InvalidDataException>(() => ZipSafety.CopyEntryBounded(entry, sink, 2 * 1024 * 1024, 900 * 1024, 1024 * 1024));
                    }
                }
            }
        }
    }
}
