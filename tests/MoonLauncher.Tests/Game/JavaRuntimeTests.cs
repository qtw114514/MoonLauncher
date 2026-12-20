using System;
using System.IO;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class JavaRuntimeTests : IDisposable
    {
        private readonly string _dir;

        public JavaRuntimeTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-javaruntime-" + Guid.NewGuid().ToString("N"));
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

        [Theory]
        [InlineData("1.8.0_402", 8)]
        [InlineData("8u51", 8)]
        [InlineData("17.0.8", 17)]
        [InlineData("21.0.1", 21)]
        [InlineData("21-ea", 21)]
        [InlineData("garbage", 0)]
        public void ParseMajorHandlesCommonVersionShapes(string version, int expected)
        {
            Assert.Equal(expected, JavaRuntime.ParseMajor(version));
        }

        [Fact]
        public void ExtractZipFindsExecutableOneLevelDeep()
        {
            string target = Path.Combine(_dir, "runtime");
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            string windowedExe = PlatformInfo.IsWindows ? "javaw.exe" : null;
            var entries = new System.Collections.Generic.List<string> { "jdk-21/bin/" + consoleExe, "jdk-21/release" };
            if (windowedExe != null)
            {
                entries.Add("jdk-21/bin/" + windowedExe);
            }

            byte[] zip = TestZip.Build(entries.ToArray());

            string exe = JavaRuntime.ExtractZip(zip, target);

            string expected = Path.Combine(
                target,
                "jdk-21",
                "bin",
                windowedExe ?? consoleExe);
            Assert.Equal(expected, exe);
            Assert.True(File.Exists(expected));
        }

        [Fact]
        public void ExtractZipFindsExecutableAtArchiveRoot()
        {
            string target = Path.Combine(_dir, "flat");
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            byte[] zip = TestZip.Build("bin/" + consoleExe);

            string exe = JavaRuntime.ExtractZip(zip, target);

            Assert.Equal(Path.Combine(target, "bin", consoleExe), exe);
        }

        [Fact]
        public void ExtractZipSkipsEntriesEscapingTarget()
        {
            string outsideFile = Path.Combine(_dir, "evil.txt");
            string target = Path.Combine(_dir, "safe");
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            byte[] zip = TestZip.Build("bin/" + consoleExe, "../evil.txt");

            JavaRuntime.ExtractZip(zip, target);

            Assert.False(File.Exists(outsideFile));
        }

        [Fact]
        public void FindExecutableScansSingleSubdirectory()
        {
            string home = Path.Combine(_dir, "home");
            string bin = Path.Combine(home, "zulu17", "bin");
            Directory.CreateDirectory(bin);
            string exeName = PlatformInfo.IsWindows ? "java.exe" : "java";
            File.WriteAllText(Path.Combine(bin, exeName), "exe");

            Assert.Equal(Path.Combine(bin, exeName), JavaRuntime.FindExecutable(home));
            Assert.Null(JavaRuntime.FindExecutable(Path.Combine(_dir, "missing")));
        }

        [Fact]
        public void ExtractZipRejectsCompressionRatioBomb()
        {
            using (var stream = new System.IO.MemoryStream())
            {
                using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    var entry = zip.CreateEntry("jdk/bin/java.exe", System.IO.Compression.CompressionLevel.Optimal);
                    using (var output = entry.Open())
                    {
                        var zeros = new byte[65536];
                        for (int i = 0; i < 64; i++)
                        {
                            output.Write(zeros, 0, zeros.Length);
                        }
                    }
                }

                string target = Path.Combine(_dir, "bomb-runtime");
                Assert.Throws<System.IO.InvalidDataException>(() => JavaRuntime.ExtractZip(stream.ToArray(), target));
                Assert.False(File.Exists(Path.Combine(target, "jdk", "bin", "java.exe")));
            }
        }
    }
}
