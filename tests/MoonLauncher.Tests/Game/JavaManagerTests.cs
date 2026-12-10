using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Localization;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public class JavaManagerTests : IDisposable
    {
        private readonly string _dir;
        private readonly string _javaRoot;

        public JavaManagerTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-javamgr-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _javaRoot = Path.Combine(_dir, "java");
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
        public async Task ExplicitSettingWinsWhenFileExistsAndVersionCompatible()
        {
            string forced = Path.Combine(_dir, "forced", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(forced));
            File.WriteAllText(forced, "exe");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            settings.Set("launch.javaPath", forced);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.3"),
            };

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(forced, exe);
        }

        [Fact]
        public async Task ExplicitSettingRejectsIncompatibleMajorVersion()
        {
            string forced = Path.Combine(_dir, "forced-old", "java");
            Directory.CreateDirectory(Path.GetDirectoryName(forced));
            File.WriteAllText(forced, "exe");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-old.json"));
            settings.Set("launch.javaPath", forced);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("1.8.0_392"),
            };

            var info = VersionInfo.FromJson("1.20.4", JNode.Parse("{\"id\":\"1.20.4\",\"javaVersion\":{\"majorVersion\":17}}"));
            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None));

            Assert.Equal(string.Format(L.Game.JavaVersionIncompatible, "1.8.0_392", 17), ex.Message);
        }

        [Fact]
        public async Task ExplicitSettingRejectsNonExecutablePath()
        {
            string forced = Path.Combine(_dir, "forced-bad", "not-java.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(forced));
            File.WriteAllText(forced, "not an executable");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-bad.json"));
            settings.Set("launch.javaPath", forced);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult<string>(null),
            };

            var info = VersionInfo.FromJson("1.20.4", JNode.Parse("{\"id\":\"1.20.4\",\"javaVersion\":{\"majorVersion\":17}}"));
            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None));

            Assert.Equal(string.Format(L.Game.JavaPathInvalid, forced), ex.Message);
        }

        [Fact]
        public async Task AlreadyDownloadedRuntimeIsReused()
        {
            string home = Path.Combine(_javaRoot, "java-runtime-gamma");
            string bin = Path.Combine(home, "bin");
            Directory.CreateDirectory(bin);
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            File.WriteAllText(Path.Combine(bin, exeName), "exe");
            File.WriteAllText(Path.Combine(home, ".moonlauncher-complete"), "ok");
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot);

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(Path.Combine(bin, exeName), exe);
        }

        [Fact]
        public async Task DownloadsAndExtractsRuntimeFromIndex()
        {
            var http = new FakeHttpClient();
            string platformKey = JavaRuntime.PlatformKey();
            string manifestUrl = "https://piston-meta.mojang.com/v1/packages/rt/manifest.json";
            string runtimeJson = "{"
                + "\"" + platformKey + "\":{\"java-runtime-gamma\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}"
                + "}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;
            http.Texts["https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;

            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            string rawUrl = "https://piston-data.mojang.com/v1/objects/java";
            byte[] binary = Encoding.UTF8.GetBytes("java");
            string relative = "jdk/bin/" + consoleExe;
            string files = "{\"files\":{\"" + relative + "\":{\"type\":\"file\",\"downloads\":{\"raw\":{\"url\":\"" + rawUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(binary) + "\",\"size\":" + binary.Length + "}}}}}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/rt/manifest.json"] = files;
            http.Texts[manifestUrl] = files;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java"] = binary;
            http.Blobs[rawUrl] = binary;

            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot);
            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(Path.Combine(_javaRoot, "java-runtime-gamma", "jdk", "bin", consoleExe), exe);
        }

        [Fact]
        public async Task MajorVersionMapsToComponentWhenJsonOmitsIt()
        {
            var http = new FakeHttpClient();
            string platformKey = JavaRuntime.PlatformKey();
            string manifestUrl = "https://piston-meta.mojang.com/v1/packages/legacy/manifest.json";
            string runtimeJson = "{"
                + "\"" + platformKey + "\":{\"jre-legacy\":[{\"version\":{\"name\":\"1.8.0_202\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}"
                + "}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;

            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            string rawUrl = "https://piston-data.mojang.com/v1/objects/java8";
            byte[] binary = Encoding.UTF8.GetBytes("java8");
            string relative = "jre8/bin/" + consoleExe;
            string files = "{\"files\":{\"" + relative + "\":{\"type\":\"file\",\"downloads\":{\"raw\":{\"url\":\"" + rawUrl + "\",\"sha1\":\"" + FileHash.Sha1Hex(binary) + "\",\"size\":" + binary.Length + "}}}}}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/legacy/manifest.json"] = files;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java8"] = binary;

            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot);
            var info = VersionInfo.FromJson("1.12.2", JNode.Parse(
                "{\"id\":\"1.12.2\",\"javaVersion\":{\"majorVersion\":8}}"));
            string exe = await manager.ResolveAsync(info, null, CancellationToken.None);

            Assert.Equal(Path.Combine(_javaRoot, "jre-legacy", "jre8", "bin", consoleExe), exe);
        }

        [Fact]
        public async Task FallsBackToSystemProbeWhenDownloadFails()
        {
            var http = new FakeHttpClient();
            string systemJava = Path.Combine(_dir, "system-java");
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, () => Task.FromResult(systemJava));

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(systemJava, exe);
        }

        [Fact]
        public async Task ThrowsLocalizedErrorWhenNothingWorks()
        {
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, () => Task.FromResult<string>(null));

            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None));

            Assert.Equal(L.Game.JavaNotFound, error.Message);
        }

        [Fact]
        public async Task NewerForcedJavaSatisfiesMinimumMajor()
        {
            string forced = Path.Combine(_dir, "forced-new", "java");
            Directory.CreateDirectory(Path.GetDirectoryName(forced));
            File.WriteAllText(forced, "exe");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-new.json"));
            settings.Set("launch.javaPath", forced);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.3"),
            };
            var info = VersionInfo.FromJson("1.20.1", JNode.Parse("{\"id\":\"1.20.1\",\"javaVersion\":{\"majorVersion\":17}}"));

            string resolved = await manager.ResolveAsync(info, null, CancellationToken.None);

            Assert.Equal(forced, resolved);
        }

        [Fact]
        public async Task JavaSettingsDownloadIgnoresForcedPath()
        {
            string runtimeDir = Path.Combine(_javaRoot, "java-runtime-delta");
            string bin = Path.Combine(runtimeDir, "bin");
            Directory.CreateDirectory(bin);
            string executable = Path.Combine(bin, PlatformInfo.IsWindows ? "javaw.exe" : "java");
            File.WriteAllText(executable, "exe");
            File.WriteAllText(Path.Combine(runtimeDir, ".moonlauncher-complete"), "ok");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-download.json"));
            settings.Set("launch.javaPath", Path.Combine(_dir, "old-java"));
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null);
            var facade = new JavaSettingsFacade(_javaRoot, manager);

            JavaRuntimeOption downloaded = await facade.DownloadJavaAsync();

            Assert.Equal(executable, downloaded.Path);
        }

        private static VersionInfo InfoWithComponent(string component)
        {
            return VersionInfo.FromJson("1.20.1", JNode.Parse(
                "{\"id\":\"1.20.1\",\"javaVersion\":{\"component\":\"" + component + "\",\"majorVersion\":21}}"));
        }
    }
}
