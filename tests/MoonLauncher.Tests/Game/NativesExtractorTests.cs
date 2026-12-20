using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class NativesExtractorTests : IDisposable
    {
        private readonly string _dir;
        private readonly GameRepo _repo;

        public NativesExtractorTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-natives-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _repo = new GameRepo(_dir);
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
        public void NestedNativesDirectoryFollowsModernJvmArgument()
        {
            string osToken = PlatformInfo.IsWindows ? "windows" : PlatformInfo.IsMac ? "macos" : "linux";
            string classifier = "natives-" + osToken + (PlatformInfo.Arch == "arm64" ? "-arm64" : string.Empty);
            string relativePath = "org/lwjgl/lwjgl/3.4.3/lwjgl-3.4.3-" + classifier + ".jar";
            string jarPath = Path.Combine(_repo.LibrariesDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(jarPath));
            File.WriteAllBytes(jarPath, BuildNativeJar("liblwjgl" + NativeExtension()));

            string json = "{\"id\":\"26.3\",\"arguments\":{\"jvm\":[\"-Djava.library.path=${natives_directory}/java\"]},"
                + "\"libraries\":[{\"name\":\"org.lwjgl:lwjgl:3.4.3:" + classifier + "\","
                + "\"downloads\":{\"artifact\":{\"path\":\"" + relativePath + "\",\"url\":\"\",\"sha1\":\"\",\"size\":1}}}]}";
            string versionDir = Path.Combine(_repo.VersionsDir, "26.3");
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, "26.3.json"), json, Encoding.UTF8);

            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, "26.3");
            NativesExtractor.EnsureCurrentPlatform(_repo, info, true);

            string expected = Path.Combine(_repo.NativesDir("26.3"), "java", "liblwjgl" + NativeExtension());
            Assert.True(File.Exists(expected), expected);
            Assert.True(File.Exists(Path.Combine(_repo.NativesDir("26.3"), ".moonlauncher-natives")));
        }

        [Fact]
        public void LegacyNativesStayAtNativesRoot()
        {
            string osToken = PlatformInfo.IsWindows ? "windows" : PlatformInfo.IsMac ? "macos" : "linux";
            string classifier = "natives-" + osToken + (PlatformInfo.Arch == "arm64" ? "-arm64" : string.Empty);
            string relativePath = "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-" + classifier + ".jar";
            string jarPath = Path.Combine(_repo.LibrariesDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(jarPath));
            File.WriteAllBytes(jarPath, BuildNativeJar("legacy" + NativeExtension()));

            string json = "{\"id\":\"1.20.1\",\"minecraftArguments\":\"--username ${auth_player_name}\","
                + "\"libraries\":[{\"name\":\"org.lwjgl:lwjgl:3.3.1:" + classifier + "\","
                + "\"downloads\":{\"artifact\":{\"path\":\"" + relativePath + "\",\"url\":\"\",\"sha1\":\"\",\"size\":1}}}]}";
            string versionDir = Path.Combine(_repo.VersionsDir, "1.20.1");
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, "1.20.1.json"), json, Encoding.UTF8);

            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, "1.20.1");
            NativesExtractor.EnsureCurrentPlatform(_repo, info, true);

            Assert.True(File.Exists(Path.Combine(_repo.NativesDir("1.20.1"), "legacy" + NativeExtension())));
        }

        [Fact]
        public void CorruptNativeJarFailsWithoutWritingMarker()
        {
            string osToken = PlatformInfo.IsWindows ? "windows" : PlatformInfo.IsMac ? "macos" : "linux";
            string classifier = "natives-" + osToken + (PlatformInfo.Arch == "arm64" ? "-arm64" : string.Empty);
            string relativePath = "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-" + classifier + ".jar";
            string jarPath = Path.Combine(_repo.LibrariesDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(jarPath));
            File.WriteAllBytes(jarPath, Encoding.UTF8.GetBytes("not a zip"));

            string json = "{\"id\":\"1.20.1\",\"minecraftArguments\":\"--username ${auth_player_name}\","
                + "\"libraries\":[{\"name\":\"org.lwjgl:lwjgl:3.3.1:" + classifier + "\","
                + "\"downloads\":{\"artifact\":{\"path\":\"" + relativePath + "\",\"url\":\"\",\"sha1\":\"\",\"size\":1}}}]}";
            string versionDir = Path.Combine(_repo.VersionsDir, "1.20.1");
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, "1.20.1.json"), json, Encoding.UTF8);

            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, "1.20.1");
            string marker = Path.Combine(_repo.NativesDir("1.20.1"), ".moonlauncher-natives");

            Assert.Throws<IOException>(() => NativesExtractor.EnsureCurrentPlatform(_repo, info, true));
            Assert.False(File.Exists(marker));

            // 修好 jar 后重试成功，标记才落盘
            File.WriteAllBytes(jarPath, BuildNativeJar("legacy" + NativeExtension()));
            NativesExtractor.EnsureCurrentPlatform(_repo, info, true);
            Assert.True(File.Exists(marker));
        }

        [Fact]
        public void CompressionBombNativeJarFailsWithoutWritingMarkerOrNative()
        {
            string osToken = PlatformInfo.IsWindows ? "windows" : PlatformInfo.IsMac ? "macos" : "linux";
            string classifier = "natives-" + osToken + (PlatformInfo.Arch == "arm64" ? "-arm64" : string.Empty);
            string relativePath = "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-" + classifier + ".jar";
            string jarPath = Path.Combine(_repo.LibrariesDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(jarPath));

            string nativeName = "bomb" + NativeExtension();
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    ZipArchiveEntry entry = zip.CreateEntry(nativeName, CompressionLevel.Optimal);
                    using (var output = entry.Open())
                    {
                        var zeros = new byte[65536];
                        for (int i = 0; i < 128; i++)
                        {
                            output.Write(zeros, 0, zeros.Length);
                        }
                    }
                }

                File.WriteAllBytes(jarPath, stream.ToArray());
            }

            string json = "{\"id\":\"1.20.1\",\"minecraftArguments\":\"--username ${auth_player_name}\","
                + "\"libraries\":[{\"name\":\"org.lwjgl:lwjgl:3.3.1:" + classifier + "\","
                + "\"downloads\":{\"artifact\":{\"path\":\"" + relativePath + "\",\"url\":\"\",\"sha1\":\"\",\"size\":1}}}]}";
            string versionDir = Path.Combine(_repo.VersionsDir, "1.20.1");
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, "1.20.1.json"), json, Encoding.UTF8);

            VersionInfo info = VersionInfo.Load(_repo.VersionsDir, "1.20.1");
            string marker = Path.Combine(_repo.NativesDir("1.20.1"), ".moonlauncher-natives");

            Assert.Throws<IOException>(() => NativesExtractor.EnsureCurrentPlatform(_repo, info, true));
            Assert.False(File.Exists(marker));
            Assert.False(File.Exists(Path.Combine(_repo.NativesDir("1.20.1"), nativeName)));
        }

        private static string NativeExtension()
        {
            return PlatformInfo.IsMac ? ".dylib" : PlatformInfo.IsWindows ? ".dll" : ".so";
        }

        private static byte[] BuildNativeJar(string entryName)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    ZipArchiveEntry entry = zip.CreateEntry(entryName);
                    using (var writer = new StreamWriter(entry.Open(), Encoding.UTF8))
                    {
                        writer.Write(entryName);
                    }
                }

                return stream.ToArray();
            }
        }
    }
}
