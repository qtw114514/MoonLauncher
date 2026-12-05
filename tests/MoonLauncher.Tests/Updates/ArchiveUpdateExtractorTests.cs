using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using MoonLauncher.Core.Platform;
using MoonLauncher.Core.Updates;
using Xunit;

namespace MoonLauncher.Tests.Updates
{
    public sealed class ArchiveUpdateExtractorTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "ml-extract-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void ExtractsTarGzCreatedWithDotRootPrefix()
        {
            if (PlatformInfo.IsWindows) return;
            Directory.CreateDirectory(_directory);
            string source = Path.Combine(_directory, "src");
            string nested = Path.Combine(source, "sub");
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(source, "MoonLauncher.Avalonia"), "binary");
            File.WriteAllText(Path.Combine(nested, "data.txt"), "payload");
            string archive = Path.Combine(_directory, "release.tar.gz");

            var start = new ProcessStartInfo
            {
                FileName = "tar",
                UseShellExecute = false,
            };
            start.ArgumentList.Add("-czf");
            start.ArgumentList.Add(archive);
            start.ArgumentList.Add("-C");
            start.ArgumentList.Add(source);
            start.ArgumentList.Add(".");
            using (Process process = Process.Start(start))
            {
                process.WaitForExit();
                Assert.Equal(0, process.ExitCode);
            }

            string destination = Path.Combine(_directory, "out");
            ArchiveExtractionResult result = new ArchiveUpdateExtractor().Extract(archive, destination, "tar.gz");

            Assert.Equal(2, result.FileCount);
            Assert.Equal("binary", File.ReadAllText(Path.Combine(destination, "MoonLauncher.Avalonia")));
            Assert.Equal("payload", File.ReadAllText(Path.Combine(destination, "sub", "data.txt")));
        }

        [Fact]
        public void ExtractsZipWithLeadingDotSlashAndRejectsTraversal()
        {
            Directory.CreateDirectory(_directory);
            string validZip = Path.Combine(_directory, "valid.zip");
            using (var archive = ZipFile.Open(validZip, ZipArchiveMode.Create))
            {
                archive.CreateEntry("./");
                ZipArchiveEntry file = archive.CreateEntry("./app/MoonLauncher.exe");
                using (var writer = new StreamWriter(file.Open(), new UTF8Encoding(false)))
                {
                    writer.Write("ok");
                }
            }

            string destination = Path.Combine(_directory, "out-zip");
            ArchiveExtractionResult result = new ArchiveUpdateExtractor().Extract(validZip, destination, "zip");
            Assert.Equal(1, result.FileCount);
            Assert.Equal("ok", File.ReadAllText(Path.Combine(destination, "app", "MoonLauncher.exe")));

            string evilZip = Path.Combine(_directory, "evil.zip");
            using (var archive = ZipFile.Open(evilZip, ZipArchiveMode.Create))
            {
                ZipArchiveEntry file = archive.CreateEntry("./../escape.txt");
                using (var writer = new StreamWriter(file.Open(), new UTF8Encoding(false)))
                {
                    writer.Write("bad");
                }
            }

            Assert.Throws<InvalidDataException>(() => new ArchiveUpdateExtractor().Extract(evilZip, Path.Combine(_directory, "out-evil"), "zip"));
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }
    }
}
