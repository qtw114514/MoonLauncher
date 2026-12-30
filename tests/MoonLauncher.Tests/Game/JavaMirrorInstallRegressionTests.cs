using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Platform;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class JavaMirrorInstallRegressionTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-d-regression-" + Guid.NewGuid().ToString("N"));
        private readonly string _gameDir;

        public JavaMirrorInstallRegressionTests()
        {
            _gameDir = Path.Combine(_dir, "game");
            Directory.CreateDirectory(_gameDir);
        }

        [Fact]
        public async Task DownloadMojangJavaDoesNotSubstituteLocalJava()
        {
            string javaRoot = Path.Combine(_dir, "java");
            string localHome = Path.Combine(_dir, "local-jdk");
            string bin = Path.Combine(localHome, "bin");
            Directory.CreateDirectory(bin);
            string localExe = Path.Combine(bin, PlatformInfo.IsWindows ? "java.exe" : "java");
            File.WriteAllText(localExe, "local");
            JavaInstallLocator.HomeDirectoriesOverride = () => new[] { localHome };
            JavaManager.PathVariableOverride = () => bin;
            try
            {
                var http = new FakeHttpClient();
                byte[] binary = Encoding.UTF8.GetBytes("mojang-java");
                string exeName = PlatformInfo.IsWindows ? "javaw.exe" : "java";
                ConfigureMojangRuntime(http, "java-runtime-delta", "bin/" + exeName, binary);
                var manager = new JavaManager(http, new Downloader(http, null), javaRoot, null, null)
                {
                    ProbeVersionOverride = _ => Task.FromResult("21.0.1"),
                };
                var facade = new JavaSettingsFacade(javaRoot, manager);

                JavaRuntimeOption option = await facade.DownloadJavaAsync("mojang", 21);

                string expected = Path.Combine(javaRoot, "java-runtime-delta", "bin", exeName);
                Assert.Equal("Mojang Java 21", option.Name);
                Assert.Equal(expected, option.Path);
                Assert.NotEqual(localExe, option.Path);
            }
            finally
            {
                JavaManager.PathVariableOverride = null;
                JavaInstallLocator.HomeDirectoriesOverride = null;
            }
        }

        [Fact]
        public void LibraryArtifactUrlsRespectExplicitSourceMode()
        {
            const string official = "https://libraries.minecraft.net/com/example/a/1.0/a-1.0.jar";
            const string path = "com/example/a/1.0/a-1.0.jar";
            const string bmclapi = "https://bmclapi2.bangbang93.com/maven/" + path;

            List<string> officialFirst = MirrorUrls.LibraryArtifactUrls(official, path, MirrorRules.ModeOfficialFirst);
            Assert.Equal(official, officialFirst[0]);
            Assert.Contains(bmclapi, officialFirst);

            List<string> mirrorFirst = MirrorUrls.LibraryArtifactUrls(official, path, MirrorRules.ModeMirrorFirst);
            Assert.Equal(bmclapi, mirrorFirst[0]);

            List<string> officialOnly = MirrorUrls.LibraryArtifactUrls(official, path, MirrorRules.ModeOfficialOnly);
            Assert.Equal(new[] { official }, officialOnly);

            Assert.Empty(MirrorUrls.LibraryArtifactUrls("", path, MirrorRules.ModeMirrorFirst));
            Assert.Empty(MirrorUrls.LibraryArtifactUrls("   ", path));
        }

        [Fact]
        public void LibraryArtifactDefaultOrderExpandsOfficialFirstWhenConfigured()
        {
            const string official = "https://libraries.minecraft.net/com/example/a/1.0/a-1.0.jar";
            const string path = "com/example/a/1.0/a-1.0.jar";
            List<string> raw = MirrorUrls.LibraryArtifactUrls(official, path);

            var officialSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "official.json"));
            officialSettings.Set("download.gameSource", MirrorRules.ModeOfficialFirst);
            var officialExpander = GameDownloadOptions.Create(officialSettings).CandidateExpander;
            MirrorRules.ResetFailureCounts();
            string officialFirstCandidate = FirstExpanded(raw, officialExpander);
            Assert.Equal(official, officialFirstCandidate);

            var mirrorSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "mirror.json"));
            mirrorSettings.Set("download.gameSource", MirrorRules.ModeMirrorFirst);
            var mirrorExpander = GameDownloadOptions.Create(mirrorSettings).CandidateExpander;
            MirrorRules.ResetFailureCounts();
            string mirrorFirstCandidate = FirstExpanded(raw, mirrorExpander);
            Assert.StartsWith("https://bmclapi2.bangbang93.com/maven/", mirrorFirstCandidate);
        }

        [Fact]
        public async Task RepairDoesNotTurnEmptyLibraryUrlIntoBmclapiDownload()
        {
            const string id = "forge-generated-test";
            string versionDir = Path.Combine(_gameDir, "versions", id);
            Directory.CreateDirectory(versionDir);
            string json = "{\"id\":\"" + id + "\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":["
                + "{\"name\":\"net.minecraftforge:generated:1.0\",\"downloads\":{\"artifact\":{\"url\":\"\",\"path\":\"net/minecraftforge/generated/1.0/generated-1.0.jar\"}}}"
                + "]}";
            File.WriteAllText(Path.Combine(versionDir, id + ".json"), json);
            string localArtifact = Path.Combine(_gameDir, "libraries", "net", "minecraftforge", "generated", "1.0", "generated-1.0.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(localArtifact));
            File.WriteAllText(localArtifact, "processor-output");

            var http = new FakeHttpClient();
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "repair-settings.json"));
            var racing = new RacingDownloader((url, ct) => Task.FromException<Stream>(new System.Net.Http.HttpRequestException()));
            var service = new InstallService(http, racing, new Downloader(http, settings), _gameDir, settings, null);

            await service.RepairVersionAsync(id, null, CancellationToken.None);

            Assert.Equal("processor-output", File.ReadAllText(localArtifact));
            Assert.Empty(http.RequestedUrls);
        }

        [Fact]
        public async Task DeleteVersionReturnsBeforeSlowRecycleFinishesAndRemovesDirectory()
        {
            const string id = "big-instance";
            string versionDir = Path.Combine(_gameDir, "versions", id);
            string nested = Path.Combine(versionDir, "saves", "world", "region");
            Directory.CreateDirectory(nested);
            for (int i = 0; i < 50; i++)
            {
                File.WriteAllText(Path.Combine(nested, i + ".mca"), new string('x', 1024));
            }

            var recycleEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var release = new ManualResetEventSlim(false))
            {
                var idleHttp = new FakeHttpClient();
                var racing = new RacingDownloader((url, ct) => Task.FromException<Stream>(new System.Net.Http.HttpRequestException()));
                var service = new InstallService(idleHttp, racing, new Downloader(idleHttp, null), _gameDir, null, dir =>
                {
                    recycleEntered.TrySetResult(true);
                    release.Wait(TimeSpan.FromSeconds(10));
                    return false;
                });

                Task delete = service.DeleteVersionAsync(id);
                Task finishedSignal = await Task.WhenAny(recycleEntered.Task, Task.Delay(5000));
                Assert.Same(recycleEntered.Task, finishedSignal);
                Assert.False(delete.IsCompleted);
                release.Set();
                await delete;
            }

            Assert.False(Directory.Exists(versionDir));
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

        private static string FirstExpanded(List<string> raw, Func<string, IList<string>> expander)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string url in raw)
            {
                foreach (string candidate in expander(url))
                {
                    if (seen.Add(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private static void ConfigureMojangRuntime(FakeHttpClient http, string component, string executableRelative, byte[] binary)
        {
            const string manifestUrl = "https://piston-meta.mojang.com/v1/packages/rt/manifest.json";
            string runtimeJson = "{\"" + JavaRuntime.PlatformKey() + "\":{\"" + component + "\":[{\"version\":{\"name\":\"21.0.1\"},\"manifest\":{\"url\":\"" + manifestUrl + "\"}}]}}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;
            http.Texts["https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json"] = runtimeJson;
            string manifest = "{\"files\":{\"" + executableRelative + "\":{\"type\":\"file\",\"executable\":true,\"downloads\":{\"raw\":{\"url\":\"https://piston-data.mojang.com/v1/objects/java\",\"sha1\":\"" + FileHash.Sha1Hex(binary) + "\",\"size\":" + binary.Length + "}}}}}";
            http.Texts["https://bmclapi2.bangbang93.com/v1/packages/rt/manifest.json"] = manifest;
            http.Texts[manifestUrl] = manifest;
            http.Blobs["https://piston-data.mojang.com/v1/objects/java"] = binary;
            http.Blobs["https://bmclapi2.bangbang93.com/v1/objects/java"] = binary;
        }
    }
}
