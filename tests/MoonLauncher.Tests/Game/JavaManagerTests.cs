using System;
using System.Collections.Generic;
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
    [Collection("MirrorHealth")]
    public class JavaManagerTests : IDisposable
    {
        private readonly string _dir;
        private readonly string _javaRoot;

        public JavaManagerTests()
        {
            MirrorRules.ResetFailureCounts();
            _dir = Path.Combine(Path.GetTempPath(), "ml-javamgr-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _javaRoot = Path.Combine(_dir, "java");
            JavaManager.PathVariableOverride = () => string.Empty;
            JavaInstallLocator.HomeDirectoriesOverride = () => new string[0];
        }

        public void Dispose()
        {
            MirrorRules.ResetFailureCounts();
            JavaManager.PathVariableOverride = null;
            JavaManager.InstallProbeOverride = null;
            JavaInstallLocator.HomeDirectoriesOverride = null;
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
        public async Task VersionForcedPathTakesPriorityOverGlobalSetting()
        {
            string globalExe = Path.Combine(_dir, "global-java", "javaw.exe");
            string versionExe = Path.Combine(_dir, "version-java", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(globalExe));
            Directory.CreateDirectory(Path.GetDirectoryName(versionExe));
            File.WriteAllText(globalExe, "global");
            File.WriteAllText(versionExe, "version");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-priority.json"));
            settings.Set("launch.javaPath", globalExe);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.3"),
            };
            var info = VersionInfo.FromJson("1.20.4", JNode.Parse("{\"id\":\"1.20.4\",\"javaVersion\":{\"majorVersion\":21}}"));

            string resolved = await manager.ResolveAsync(info, null, CancellationToken.None, forcedJavaPath: versionExe);

            Assert.Equal(versionExe, resolved);
        }

        [Fact]
        public async Task VersionForcedPathKeepsFileAndVersionValidation()
        {
            string globalExe = Path.Combine(_dir, "global-valid", "javaw.exe");
            string versionExe = Path.Combine(_dir, "version-old", "javaw.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(globalExe));
            Directory.CreateDirectory(Path.GetDirectoryName(versionExe));
            File.WriteAllText(globalExe, "global");
            File.WriteAllText(versionExe, "version");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-validate.json"));
            settings.Set("launch.javaPath", globalExe);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("1.8.0_392"),
            };
            var info = VersionInfo.FromJson("1.20.4", JNode.Parse("{\"id\":\"1.20.4\",\"javaVersion\":{\"majorVersion\":17}}"));

            InvalidOperationException missing = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None, forcedJavaPath: versionExe + ".missing"));
            Assert.Equal(string.Format(L.Game.JavaPathInvalid, versionExe + ".missing"), missing.Message);

            InvalidOperationException incompatible = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None, forcedJavaPath: versionExe));
            Assert.Equal(string.Format(L.Game.JavaVersionIncompatible, "1.8.0_392", 17), incompatible.Message);
        }

        [Fact]
        public async Task AlreadyDownloadedRuntimeIsReused()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] binary = Encoding.UTF8.GetBytes("exe");
            CreateCachedRuntime("java-runtime-gamma", relative, binary, null, null);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(Path.Combine(_javaRoot, "java-runtime-gamma", "bin", exeName), exe);
            Assert.Empty(http.RequestedUrls);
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
        public async Task FallsBackToWellKnownInstallWhenPathMisses()
        {
            string home = Path.Combine(_dir, "installed-jdk");
            Directory.CreateDirectory(Path.Combine(home, "bin"));
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            File.WriteAllText(Path.Combine(home, "bin", consoleExe), "exe");
            string windowedExe = PlatformInfo.IsWindows ? "javaw.exe" : null;
            if (windowedExe != null)
            {
                File.WriteAllText(Path.Combine(home, "bin", windowedExe), "exe");
            }

            JavaInstallLocator.HomeDirectoriesOverride = () => new[] { home };
            JavaManager.PathVariableOverride = () => Path.Combine(_dir, "empty-path");
            try
            {
                var http = new FakeHttpClient();
                var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, null)
                {
                    ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
                };

                string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

                string expected = windowedExe != null ? Path.Combine(home, "bin", windowedExe) : Path.Combine(home, "bin", consoleExe);
                Assert.Equal(expected, exe);
            }
            finally
            {
                JavaInstallLocator.HomeDirectoriesOverride = null;
                JavaManager.PathVariableOverride = null;
            }
        }

        [Fact]
        public async Task IncompatibleWellKnownInstallIsSkipped()
        {
            string home = Path.Combine(_dir, "installed-old-jdk");
            Directory.CreateDirectory(Path.Combine(home, "bin"));
            File.WriteAllText(Path.Combine(home, "bin", PlatformInfo.IsWindows ? "java.exe" : "java"), "exe");

            JavaInstallLocator.HomeDirectoriesOverride = () => new[] { home };
            try
            {
                var http = new FakeHttpClient();
                var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, null)
                {
                    ProbeVersionOverride = _ => Task.FromResult("1.8.0_392"),
                };

                var error = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None));

                Assert.Equal(L.Game.JavaNotFound, error.Message);
            }
            finally
            {
                JavaInstallLocator.HomeDirectoriesOverride = null;
            }
        }

        [Fact]
        public async Task ScanJavaIncludesSystemInstallFromWellKnownHome()
        {
            string home = Path.Combine(_dir, "scanned-jdk");
            Directory.CreateDirectory(Path.Combine(home, "bin"));
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            File.WriteAllText(Path.Combine(home, "bin", consoleExe), "exe");
            string expected = Path.Combine(home, "bin", consoleExe);
            if (PlatformInfo.IsWindows)
            {
                string windowed = Path.Combine(home, "bin", "javaw.exe");
                File.WriteAllText(windowed, "exe");
                expected = windowed;
            }

            JavaInstallLocator.HomeDirectoriesOverride = () => new[] { home };
            try
            {
                var http = new FakeHttpClient();
                var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, null)
                {
                    ProbeVersionOverride = _ => Task.FromResult("17.0.8"),
                };
                var facade = new JavaSettingsFacade(_javaRoot, manager);

                IList<JavaRuntimeOption> options = await facade.ScanJavaAsync();

                Assert.Contains(options, o => o.Name == "Java 17" && o.Path == expected);
            }
            finally
            {
                JavaInstallLocator.HomeDirectoriesOverride = null;
            }
        }

        [Fact]
        public async Task ResolveInstallDirectoryFindsExecutableWithFallbackName()
        {
            string home = Path.Combine(_dir, "picked-jdk");
            Directory.CreateDirectory(Path.Combine(home, "bin"));
            string consoleExe = PlatformInfo.IsWindows ? "java.exe" : "java";
            File.WriteAllText(Path.Combine(home, "bin", consoleExe), "not a real exe");
            string expected = Path.Combine(home, "bin", consoleExe);
            if (PlatformInfo.IsWindows)
            {
                string windowed = Path.Combine(home, "bin", "javaw.exe");
                File.WriteAllText(windowed, "not a real exe");
                expected = windowed;
            }

            JavaManager.InstallProbeOverride = _ => Task.FromResult("21.0.1");
            JavaRuntimeOption option = await JavaManager.ResolveInstallDirectoryAsync(home);

            Assert.NotNull(option);
            Assert.Equal(expected, option.Path);
            Assert.Equal("Java 21", option.Name);
        }

        [Fact]
        public async Task ResolveInstallDirectoryReturnsNullForPlainDirectory()
        {
            string plain = Path.Combine(_dir, "not-a-jdk");
            Directory.CreateDirectory(plain);

            Assert.Null(await JavaManager.ResolveInstallDirectoryAsync(plain));
            Assert.Null(await JavaManager.ResolveInstallDirectoryAsync(null));
        }

        [Fact]
        public async Task ResolveInstallDirectoryReturnsNullWhenProbeFails()
        {
            string home = Path.Combine(_dir, "broken-jdk");
            WriteFakeJava(home, 21);
            JavaManager.InstallProbeOverride = _ => Task.FromResult<string>(null);

            Assert.Null(await JavaManager.ResolveInstallDirectoryAsync(home));
        }

        [Fact]
        public async Task MaliciousComponentCannotEscapeJavaRoot()
        {
            string victim = Path.Combine(_dir, "victim");
            Directory.CreateDirectory(victim);
            string sentinel = Path.Combine(victim, "keep.txt");
            File.WriteAllText(sentinel, "keep");
            var info = VersionInfo.FromJson("evil", JNode.Parse(
                "{\"id\":\"evil\",\"javaVersion\":{\"component\":\"../victim\",\"majorVersion\":21}}"));
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None));

            Assert.True(File.Exists(sentinel));
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task LocalExactMajorPreferredOverNewerWithoutDownload()
        {
            string jdk8 = Path.Combine(_dir, "jdk8");
            string jdk21 = Path.Combine(_dir, "jdk21");
            string exe8 = WriteFakeJava(jdk8, 8);
            string exe21 = WriteFakeJava(jdk21, 21);
            JavaInstallLocator.HomeDirectoriesOverride = () => new[] { jdk8, jdk21 };
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, null)
            {
                ProbeVersionOverride = exe => Task.FromResult(exe.StartsWith(jdk8, StringComparison.Ordinal) ? "1.8.0_402" : "21.0.1"),
            };
            var modern = VersionInfo.FromJson("1.20.5", JNode.Parse("{\"id\":\"1.20.5\",\"javaVersion\":{\"majorVersion\":21}}"));
            var legacy = VersionInfo.FromJson("1.12.2", JNode.Parse("{\"id\":\"1.12.2\",\"javaVersion\":{\"majorVersion\":8}}"));

            Assert.Equal(PreferWindowed(jdk21), await manager.ResolveAsync(modern, null, CancellationToken.None));
            Assert.Equal(PreferWindowed(jdk8), await manager.ResolveAsync(legacy, null, CancellationToken.None));
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task LegacyVersionRejectsForcedJavaNewerThan8()
        {
            string forced = WriteFakeJava(Path.Combine(_dir, "forced21"), 21);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-cap.json"));
            settings.Set("launch.javaPath", forced);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };
            var info = VersionInfo.FromJson("1.12.2", JNode.Parse(
                "{\"id\":\"1.12.2\",\"mainClass\":\"net.minecraft.launchwrapper.Launch\",\"javaVersion\":{\"majorVersion\":8}}"));

            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None));

            Assert.Equal(string.Format(L.Game.JavaVersionTooNew, "21.0.1", 8), ex.Message);
        }

        [Fact]
        public async Task LegacyVersionDoesNotFallBackToLocalJava21()
        {
            string jdk21 = Path.Combine(_dir, "only21");
            WriteFakeJava(jdk21, 21);
            JavaManager.PathVariableOverride = () => Path.Combine(jdk21, "bin");
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };
            var info = VersionInfo.FromJson("1.12.2", JNode.Parse("{\"id\":\"1.12.2\",\"javaVersion\":{\"majorVersion\":8}}"));

            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => manager.ResolveAsync(info, null, CancellationToken.None));

            Assert.Equal(L.Game.JavaNotFound, ex.Message);
        }

        [Fact]
        public async Task ScanJavaIncludesPathEntries()
        {
            string jdk17 = Path.Combine(_dir, "path-jdk17");
            string exe17 = WriteFakeJava(jdk17, 17);
            JavaManager.PathVariableOverride = () => Path.Combine(jdk17, "bin");
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot, null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("17.0.8"),
            };
            var facade = new JavaSettingsFacade(_javaRoot, manager);

            IList<JavaRuntimeOption> options = await facade.ScanJavaAsync();

            Assert.Contains(options, o => o.Name == "Java 17" && o.Path == PreferWindowed(jdk17));
        }

        private static string WriteFakeJava(string home, int major)
        {
            string bin = Path.Combine(home, "bin");
            Directory.CreateDirectory(bin);
            File.WriteAllText(Path.Combine(bin, PlatformInfo.IsWindows ? "java.exe" : "java"), major.ToString());
            if (PlatformInfo.IsWindows)
            {
                File.WriteAllText(Path.Combine(bin, "javaw.exe"), major.ToString());
            }

            return PreferWindowed(home);
        }

        private static string PreferWindowed(string home)
        {
            return Path.Combine(home, "bin", PlatformInfo.IsWindows ? "javaw.exe" : "java");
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
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] binary = Encoding.UTF8.GetBytes("exe");
            CreateCachedRuntime("java-runtime-delta", relative, binary, null, null);
            string executable = Path.Combine(_javaRoot, "java-runtime-delta", "bin", exeName);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-download.json"));
            settings.Set("launch.javaPath", Path.Combine(_dir, "old-java"));
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };
            var facade = new JavaSettingsFacade(_javaRoot, manager);

            JavaRuntimeOption downloaded = await facade.DownloadJavaAsync("mojang", 21);

            Assert.Equal(executable, downloaded.Path);
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task ResolveDownloadsZuluFirstAndFallsBackToMojangWhenZuluUnavailable()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "zulu21/bin/" + exeName;
            byte[] zipBytes = MoonLauncher.Tests.Game.TestZip.Build(relative);
            string sha256;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                sha256 = BitConverter.ToString(sha.ComputeHash(zipBytes)).Replace("-", string.Empty).ToLowerInvariant();
            }

            var http = new FakeHttpClient();
            http.Texts[ZuluJavaDownloader.BuildListUrl(21)] = "[{\"package_uuid\":\"uuid-1\"}]";
            http.Texts[ZuluJavaDownloader.ApiBase + "uuid-1/"] =
                "{\"download_url\":\"https://cdn.azul.com/zulu.zip\",\"sha256_hash\":\"" + sha256 + "\",\"size\":" + zipBytes.Length + "}";
            http.Blobs["https://cdn.azul.com/zulu.zip"] = zipBytes;
            string zuluRoot = Path.Combine(_dir, "zulu-first");
            var zuluManager = new JavaManager(http, new Downloader(http, null), zuluRoot, null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.7"),
            };

            string zuluPath = await zuluManager.ResolveAsync(InfoWithComponent("java-runtime-delta"), null, CancellationToken.None);

            Assert.Equal(Path.Combine(zuluRoot, "zulu-21", "zulu21", "bin", exeName), zuluPath);
            Assert.Equal(relative, File.ReadAllText(zuluPath));

            var fallbackHttp = new FakeHttpClient();
            fallbackHttp.Texts[ZuluJavaDownloader.BuildListUrl(21)] = "[]";
            byte[] mojangBinary = Encoding.UTF8.GetBytes("mojang-java");
            ConfigureRuntimeHttp(fallbackHttp, "java-runtime-delta", "bin/" + exeName, mojangBinary, null, null);
            string mojangRoot = Path.Combine(_dir, "mojang-fallback");
            var fallbackManager = new JavaManager(fallbackHttp, new Downloader(fallbackHttp, null), mojangRoot, null, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.7"),
            };

            string mojangPath = await fallbackManager.ResolveAsync(InfoWithComponent("java-runtime-delta"), null, CancellationToken.None);

            Assert.Equal(Path.Combine(mojangRoot, "java-runtime-delta", "bin", exeName), mojangPath);
            Assert.Equal(mojangBinary, File.ReadAllBytes(mojangPath));
        }

        [Fact]
        public async Task DownloadedRuntimePersistsManifestAndMissingManifestTriggersRedownload()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] binary = Encoding.UTF8.GetBytes("java");
            var http = new FakeHttpClient();
            ConfigureRuntimeHttp(http, "java-runtime-gamma", relative, binary, null, null);
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };
            string manifestPath = Path.Combine(_javaRoot, "java-runtime-gamma", ".moonlauncher-manifest.json");

            await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);
            Assert.True(File.Exists(manifestPath));
            File.Delete(manifestPath);
            await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.True(File.Exists(manifestPath));
            Assert.Equal(2, CountRequests(http, "/objects/java"));
        }

        [Fact]
        public async Task LegacyRuntimeWithoutManifestIsDownloadedOnceAndMigrated()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] oldBinary = Encoding.UTF8.GetBytes("old");
            byte[] newBinary = Encoding.UTF8.GetBytes("new");
            CreateCachedRuntime("java-runtime-gamma", relative, oldBinary, null, null);
            string manifestPath = Path.Combine(_javaRoot, "java-runtime-gamma", ".moonlauncher-manifest.json");
            File.Delete(manifestPath);
            var http = new FakeHttpClient();
            ConfigureRuntimeHttp(http, "java-runtime-gamma", relative, newBinary, null, null);
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(newBinary, File.ReadAllBytes(exe));
            Assert.True(File.Exists(manifestPath));
            Assert.Equal(1, CountRequests(http, "/objects/java"));
        }

        [Fact]
        public async Task CachedRuntimeWithFailedVersionProbeIsDownloadedAgain()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] oldBinary = Encoding.UTF8.GetBytes("old");
            byte[] newBinary = Encoding.UTF8.GetBytes("new");
            CreateCachedRuntime("java-runtime-gamma", relative, oldBinary, null, null);
            var http = new FakeHttpClient();
            ConfigureRuntimeHttp(http, "java-runtime-gamma", relative, newBinary, null, null);
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot)
            {
                ProbeVersionOverride = _ => Task.FromResult<string>(null),
            };

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(newBinary, File.ReadAllBytes(exe));
            Assert.Equal(1, CountRequests(http, "/objects/java"));
        }

        [Fact]
        public async Task ExplicitJavaDownloadRepairsSameLengthHashMismatch()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] binary = Encoding.UTF8.GetBytes("java");
            byte[] expectedData = Encoding.UTF8.GetBytes("good");
            byte[] corruptData = Encoding.UTF8.GetBytes("evil");
            CreateCachedRuntime("java-runtime-delta", relative, binary, corruptData, expectedData);
            var http = new FakeHttpClient();
            ConfigureRuntimeHttp(http, "java-runtime-delta", relative, binary, expectedData, null);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings-deep.json"));
            var manager = new JavaManager(http, new Downloader(http, settings), _javaRoot, settings, null)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };
            var facade = new JavaSettingsFacade(_javaRoot, manager);

            JavaRuntimeOption downloaded = await facade.DownloadJavaAsync("mojang", 21);

            Assert.Equal(expectedData, File.ReadAllBytes(Path.Combine(_javaRoot, "java-runtime-delta", "runtime.dat")));
            Assert.Equal(1, CountRequests(http, "/objects/data"));
        }

        [Fact]
        public async Task NormalResolveReusesSameLengthHashMismatchDataFile()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] binary = Encoding.UTF8.GetBytes("java");
            byte[] expectedData = Encoding.UTF8.GetBytes("good");
            byte[] corruptData = Encoding.UTF8.GetBytes("evil");
            CreateCachedRuntime("java-runtime-gamma", relative, binary, corruptData, expectedData);
            var http = new FakeHttpClient();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot)
            {
                ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
            };

            string exe = await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), null, CancellationToken.None);

            Assert.Equal(corruptData, File.ReadAllBytes(Path.Combine(_javaRoot, "java-runtime-gamma", "runtime.dat")));
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task JavaDownloadReportsOfflineWaitAndRecoveryStages()
        {
            string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
            string relative = "bin/" + exeName;
            byte[] binary = Encoding.UTF8.GetBytes("java");
            var fake = new FakeHttpClient();
            ConfigureRuntimeHttp(fake, "java-runtime-gamma", relative, binary, null, null);
            var http = new OfflineOnceHttpClient(fake);
            var stages = new StageProgress();
            var manager = new JavaManager(http, new Downloader(http, null), _javaRoot);
            var previousProbe = NetWatch.ProbeWithSettingsAsync;
            NetWatch.ProbeWithSettingsAsync = (url, settings, ct) =>
            {
                http.RestoreOnline();
                return Task.FromResult(true);
            };
            try
            {
                await manager.ResolveAsync(InfoWithComponent("java-runtime-gamma"), stages, CancellationToken.None);
            }
            finally
            {
                NetWatch.ProbeWithSettingsAsync = previousProbe;
            }

            Assert.Contains(L.Game.StageWaitingNetwork, stages.Values);
            Assert.Equal(L.Game.JavaStageDownload, stages.Values[stages.Values.Count - 1]);
        }

        private void CreateCachedRuntime(
            string component,
            string executableRelative,
            byte[] executableContent,
            byte[] dataContent,
            byte[] manifestDataContent)
        {
            string home = Path.Combine(_javaRoot, component);
            WriteRuntimeFile(home, executableRelative, executableContent);
            if (dataContent != null)
            {
                WriteRuntimeFile(home, "runtime.dat", dataContent);
            }

            string manifest = RuntimeManifest(executableRelative, executableContent, dataContent == null ? null : "runtime.dat", manifestDataContent ?? dataContent);
            File.WriteAllText(Path.Combine(home, ".moonlauncher-manifest.json"), manifest);
            File.WriteAllText(Path.Combine(home, ".moonlauncher-complete"), "ok");
        }

        private static void ConfigureRuntimeHttp(
            FakeHttpClient http,
            string component,
            string executableRelative,
            byte[] executableContent,
            byte[] dataContent,
            string dataRelative)
        {
            const string manifestUrl = "https://piston-meta.mojang.com/v1/packages/rt/manifest.json";
            string runtimeJson = "{\"" + JavaRuntime.PlatformKey() + "\":{\"" + component + "\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;
            http.Texts["https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;
            string manifest = RuntimeManifest(executableRelative, executableContent, dataRelative ?? (dataContent == null ? null : "runtime.dat"), dataContent);
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/rt/manifest.json"] = manifest;
            http.Texts[manifestUrl] = manifest;
            http.Blobs["https://piston-data.mojang.com/v1/objects/java"] = executableContent;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java"] = executableContent;
            if (dataContent != null)
            {
                http.Blobs["https://piston-data.mojang.com/v1/objects/data"] = dataContent;
                http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/data"] = dataContent;
            }
        }

        private static string RuntimeManifest(string executableRelative, byte[] executableContent, string dataRelative, byte[] dataContent)
        {
            string files = FileManifestEntry(executableRelative, executableContent, "java");
            if (dataContent != null)
            {
                files += "," + FileManifestEntry(dataRelative, dataContent, "data");
            }

            return "{\"files\":{" + files + "}}";
        }

        private static string FileManifestEntry(string relative, byte[] content, string objectName)
        {
            string url = "https://piston-data.mojang.com/v1/objects/" + objectName;
            return "\"" + relative + "\":{\"type\":\"file\",\"executable\":true,\"downloads\":{\"raw\":{\"url\":\"" + url + "\",\"sha1\":\"" + FileHash.Sha1Hex(content) + "\",\"size\":" + content.Length + "}}}";
        }

        private static void WriteRuntimeFile(string home, string relative, byte[] content)
        {
            string path = Path.Combine(home, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, content);
        }

        private static int CountRequests(FakeHttpClient http, string suffix)
        {
            int count = 0;
            foreach (string url in http.RequestedUrls)
            {
                if (url.EndsWith(suffix, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        private sealed class StageProgress : IProgress<string>
        {
            public readonly System.Collections.Generic.List<string> Values = new System.Collections.Generic.List<string>();

            public void Report(string value)
            {
                Values.Add(value);
            }
        }

        private sealed class OfflineOnceHttpClient : IHttpClient
        {
            private readonly FakeHttpClient _inner;
            private volatile bool _offline = true;

            public OfflineOnceHttpClient(FakeHttpClient inner)
            {
                _inner = inner;
            }

            public void RestoreOnline()
            {
                _offline = false;
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                return _offline
                    ? Task.FromException<RangeStreamResult>(new TimeoutException("offline"))
                    : _inner.OpenRangeStreamAsync(url, from, to, cancellationToken);
            }

            public Task<JNode> GetJsonAsync(string url) { return _inner.GetJsonAsync(url); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { return _inner.GetJsonAsync(url, cancellationToken); }
            public Task<JNode> GetJsonAsync(string url, System.Collections.Generic.Dictionary<string, string> headers) { return _inner.GetJsonAsync(url, headers); }
            public Task<JNode> GetJsonAsync(string url, System.Collections.Generic.Dictionary<string, string> headers, CancellationToken cancellationToken) { return _inner.GetJsonAsync(url, headers, cancellationToken); }
            public Task<string> GetStringAsync(string url) { return _inner.GetStringAsync(url); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { return _inner.GetStringAsync(url, cancellationToken); }
            public Task<byte[]> GetBytesAsync(string url) { return _inner.GetBytesAsync(url); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { return _inner.GetBytesAsync(url, cancellationToken); }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                return _offline
                    ? Task.FromException(new TimeoutException("offline"))
                    : _inner.DownloadFileAsync(url, path, progress, cancellationToken);
            }

            public Task<JNode> PostJsonAsync(string url, JNode body, System.Collections.Generic.Dictionary<string, string> headers) { return _inner.PostJsonAsync(url, body, headers); }
            public Task<JNode> PostJsonAsync(string url, JNode body, System.Collections.Generic.Dictionary<string, string> headers, CancellationToken cancellationToken) { return _inner.PostJsonAsync(url, body, headers, cancellationToken); }
            public Task<JNode> PostFormAsync(string url, System.Collections.Generic.Dictionary<string, string> form, System.Collections.Generic.Dictionary<string, string> headers) { return _inner.PostFormAsync(url, form, headers); }
            public Task<JNode> PostFormAsync(string url, System.Collections.Generic.Dictionary<string, string> form, System.Collections.Generic.Dictionary<string, string> headers, CancellationToken cancellationToken) { return _inner.PostFormAsync(url, form, headers, cancellationToken); }
        }

        private static VersionInfo InfoWithComponent(string component)
        {
            return VersionInfo.FromJson("1.20.1", JNode.Parse(
                "{\"id\":\"1.20.1\",\"javaVersion\":{\"component\":\"" + component + "\",\"majorVersion\":21}}"));
        }
    }
}
