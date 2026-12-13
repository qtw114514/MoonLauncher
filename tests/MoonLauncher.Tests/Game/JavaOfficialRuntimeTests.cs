using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    [Collection("MirrorHealth")]
    public class JavaOfficialRuntimeTests : IDisposable
    {
        private readonly string _dir;

        public JavaOfficialRuntimeTests()
        {
            MirrorRules.ResetFailureCounts();
            _dir = Path.Combine(Path.GetTempPath(), "ml-java-official-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            MirrorRules.ResetFailureCounts();
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public async Task DownloadsRawFilesVerifiesThemAndWritesCompletionMarker()
        {
            string exeName = MoonLauncher.Core.Platform.PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "runtime/bin/" + exeName;
            byte[] content = Encoding.UTF8.GetBytes("java-binary");
            string manifestUrl = "https://piston-meta.mojang.com/v1/packages/rt/manifest.json";
            string rawUrl = "https://piston-data.mojang.com/v1/objects/java";
            string platform = JavaRuntime.PlatformKey();
            var http = new FakeHttpClient();
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] =
                "{\"" + platform + "\":{\"java-runtime-gamma\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}}";
            http.Texts[manifestUrl] = "{\"files\":{\"" + relative + "\":{\"type\":\"file\",\"executable\":true,\"downloads\":{\"raw\":{\"url\":\"" + rawUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(content) + "\",\"size\":" + content.Length + "}}},\"runtime/bin/java-link\":{\"type\":\"link\",\"target\":\"" + exeName + "\"}}}";
            http.Blobs[rawUrl] = content;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java"] = content;

            var manager = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, () => Task.FromResult<string>(null));
            string exe = await manager.ResolveAsync(Version(21), null, CancellationToken.None);

            Assert.Equal(Path.Combine(_dir, "java", "java-runtime-gamma", relative.Replace('/', Path.DirectorySeparatorChar)), exe);
            Assert.Equal(content, File.ReadAllBytes(exe));
            Assert.Equal(content, File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(exe), "java-link")));
            Assert.True(File.Exists(Path.Combine(_dir, "java", "java-runtime-gamma", ".moonlauncher-complete")));
            Assert.Contains(http.RequestedUrls, url => url.EndsWith("/v1/objects/java", StringComparison.Ordinal));
        }

        [Fact]
        public async Task ConcurrentResolutionInstallsTheSameComponentOnlyOnce()
        {
            string exeName = MoonLauncher.Core.Platform.PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "runtime/bin/" + exeName;
            byte[] content = Encoding.UTF8.GetBytes("java-binary");
            string manifestUrl = "https://piston-meta.mojang.com/v1/packages/rt/manifest.json";
            string rawUrl = "https://piston-data.mojang.com/v1/objects/java";
            var http = new FakeHttpClient { OpenRangeDelayMilliseconds = 1000 };
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] =
                "{\"" + JavaRuntime.PlatformKey() + "\":{\"java-runtime-gamma\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}}";
            http.Texts[manifestUrl] = "{\"files\":{\"" + relative + "\":{\"type\":\"file\",\"executable\":true,\"downloads\":{\"raw\":{\"url\":\"" + rawUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(content) + "\",\"size\":" + content.Length + "}}}}}";
            http.Blobs[rawUrl] = content;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java"] = content;
            var manager = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, () => Task.FromResult<string>(null))
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };

            Task<string> first = manager.ResolveAsync(Version(21), null, CancellationToken.None);
            for (int i = 0; i < 200 && http.MaxActiveRanges == 0; i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(1, http.MaxActiveRanges);
            Task<string> second = manager.ResolveAsync(Version(21), null, CancellationToken.None);
            string[] paths = await Task.WhenAll(first, second);

            Assert.Equal(paths[0], paths[1]);
            int downloads = 0;
            for (int i = 0; i < http.RequestedUrls.Count; i++)
            {
                if (http.RequestedUrls[i].EndsWith("/v1/objects/java", StringComparison.Ordinal))
                {
                    downloads++;
                }
            }

            Assert.Equal(1, downloads);
        }

        [Fact]
        public async Task IncompleteRuntimeIsNotReused()
        {
            string home = Path.Combine(_dir, "java", "java-runtime-gamma");
            string bin = Path.Combine(home, "bin");
            Directory.CreateDirectory(bin);
            File.WriteAllText(Path.Combine(bin, MoonLauncher.Core.Platform.PlatformInfo.IsWindows ? "javaw.exe" : "java"), "bad");
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, () => Task.FromResult<string>(null));

            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.ResolveAsync(Version(21), null, CancellationToken.None));
        }

        [Fact]
        public void FindExecutableRecursesThroughMacBundle()
        {
            string bin = Path.Combine(_dir, "jdk", "Contents", "Home", "bin");
            Directory.CreateDirectory(bin);
            string exe = Path.Combine(bin, MoonLauncher.Core.Platform.PlatformInfo.IsWindows ? "javaw.exe" : "java");
            File.WriteAllText(exe, "java");

            Assert.Equal(exe, JavaRuntime.FindExecutable(Path.Combine(_dir, "jdk")));
        }

        [Theory]
        [InlineData("1.8.0_402", 8, true)]
        [InlineData("17.0.8", 21, false)]
        [InlineData("21.0.1", 21, true)]
        [InlineData("garbage", 21, false)]
        public void PathProbeRequiresRequestedMajor(string version, int required, bool expected)
        {
            Assert.Equal(expected, JavaManager.IsCompatibleVersion(version, required));
        }

        [Fact]
        public async Task ManifestCannotEscapeRuntimeDirectory()
        {
            string manifestUrl = "https://piston-meta.mojang.com/v1/packages/unsafe/manifest.json";
            string rawUrl = "https://piston-data.mojang.com/v1/objects/unsafe";
            byte[] content = Encoding.UTF8.GetBytes("unsafe");
            var http = new FakeHttpClient();
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] =
                "{\"" + JavaRuntime.PlatformKey() + "\":{\"java-runtime-gamma\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/unsafe/manifest.json"] =
                "{\"files\":{\"../outside.txt\":{\"type\":\"file\",\"downloads\":{\"raw\":{\"url\":\"" + rawUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(content) + "\",\"size\":" + content.Length + "}}}}}";
            var manager = new JavaManager(http, new Downloader(http, null), Path.Combine(_dir, "java"), null, () => Task.FromResult<string>(null));

            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.ResolveAsync(Version(21), null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(_dir, "java", "outside.txt")));
        }

        private static VersionInfo Version(int major)
        {
            return VersionInfo.FromJson("test", MoonLauncher.Core.Json.JNode.Parse(
                "{\"javaVersion\":{\"component\":\"java-runtime-gamma\",\"majorVersion\":" + major + "}}"));
        }
    }
}
