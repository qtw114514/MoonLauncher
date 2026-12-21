using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Game.Loaders
{
    [Collection("MirrorHealth")]
    public class LoaderInstallerTests : IDisposable
    {
        private const string McVersion = "1.20.1";
        private const string VersionJsonOfficial = "https://piston-meta.mojang.com/v1/packages/aaaa/1.20.1.json";
        private const string ClientOfficial = "https://piston-data.mojang.com/v1/packages/bbbb/client.jar";

        private readonly string _gameDir;
        private readonly FakeHttpClient _http;
        private readonly RacingDownloader _downloader;
        private readonly Downloader _fileDownloader;

        public LoaderInstallerTests()
        {
            MirrorRules.ResetFailureCounts();
            _gameDir = Path.Combine(Path.GetTempPath(), "ml-loader-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_gameDir);
            _http = new FakeHttpClient();

            SeedVanilla();
            _downloader = new RacingDownloader((url, ct) =>
            {
                byte[] blob;
                return _http.Blobs.TryGetValue(url, out blob)
                    ? Task.FromResult<Stream>(new MemoryStream(blob))
                    : Task.FromException<Stream>(new System.Net.Http.HttpRequestException("no fake blob for " + url));
            });
            _fileDownloader = new Downloader(_http, null);
        }

        public void Dispose()
        {
            MirrorRules.ResetFailureCounts();
            try
            {
                Directory.Delete(_gameDir, true);
            }
            catch
            {
            }
        }

        private void SeedVanilla()
        {
            byte[] jarBytes = Encoding.UTF8.GetBytes("vanilla-client-jar");
            string versionJson = "{"
                + "\"id\":\"" + McVersion + "\",\"type\":\"release\","
                + "\"mainClass\":\"net.minecraft.client.main.Main\",\"assets\":\"5\","
                + "\"downloads\":{\"client\":{\"url\":\"" + ClientOfficial + "\",\"sha1\":\"" + FileHash.Sha1Hex(jarBytes) + "\",\"size\":" + jarBytes.Length + "}},"
                + "\"libraries\":[]}";
            string manifest = "{\"versions\":[{\"id\":\"" + McVersion + "\",\"type\":\"release\",\"url\":\"" + VersionJsonOfficial + "\",\"sha1\":\"" + FileHash.Sha1Hex(Encoding.UTF8.GetBytes(versionJson)) + "\"}]}";

            _http.Texts["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = manifest;
            _http.Texts["https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"] = manifest;
            _http.Blobs["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifest);
            _http.Blobs["https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"] = Encoding.UTF8.GetBytes(manifest);
            _http.Texts["https://bmclapi2.bangbang93.com/v1/packages/aaaa/1.20.1.json"] = versionJson;
            _http.Texts[VersionJsonOfficial] = versionJson;
            _http.Blobs["https://bmclapi2.bangbang93.com/v1/packages/bbbb/client.jar"] = jarBytes;
            _http.Blobs[ClientOfficial] = jarBytes;
        }

        [Fact]
        public async Task ForgeFullInstallParsesInstallerJarAndWritesVersionJson()
        {
            string full = "1.20.1-47.2.0";
            string bare = "47.2.0";
            // 上游真实形状：按 MC 版本分键的对象，bmclapi 与 files.minecraftforge.net 一致
            string metadata = "{\"1.20\":[\"1.20-46.0.14\"],\"1.20.1\":[\"1.20.1-47.1.0\",\"" + full + "\"],\"1.21\":[\"1.21-51.0.0\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            _http.Texts["https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            byte[] embeddedJar = Encoding.UTF8.GetBytes("embedded-forge-jar");
            byte[] externalJar = Encoding.UTF8.GetBytes("external-library-jar");
            string embeddedRelPath = "net/minecraftforge/forge/" + full + "/forge-" + full + ".jar";
            string externalRelPath = "net/minecraftforge/fancymods/2.0/fancymods-2.0.jar";
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"json\":\"/version.json\",\"processors\":[]}"
                },
                {
                    "version.json",
                    "{\"id\":\"forge-" + full + "\",\"type\":\"release\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\","
                    + "\"libraries\":["
                    + "{\"name\":\"net.minecraftforge:forge:" + full + "\",\"downloads\":{\"artifact\":{\"path\":\"" + embeddedRelPath + "\",\"url\":\"\",\"sha1\":\"" + FileHash.Sha1Hex(embeddedJar) + "\",\"size\":" + embeddedJar.Length + "}}},"
                    + "{\"name\":\"net.minecraftforge:fancymods:2.0\",\"downloads\":{\"artifact\":{\"path\":\"" + externalRelPath + "\",\"url\":\"https://maven.minecraftforge.net/" + externalRelPath + "\",\"sha1\":\"" + FileHash.Sha1Hex(externalJar) + "\",\"size\":" + externalJar.Length + "}}}"
                    + "],\"arguments\":{\"jvm\":[],\"game\":[]}}"
                },
                { "maven/" + embeddedRelPath, "embedded-forge-jar" },
            });

            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            string sha1 = FileHash.Sha1Hex(installerJar);
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = sha1 + "  forge-" + full + "-installer.jar\n";
            _http.Texts["https://maven.minecraftforge.net/" + installerUrlPath + ".sha1"] = sha1 + "  forge-" + full + "-installer.jar\n";
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;
            _http.Blobs["https://maven.minecraftforge.net/" + installerUrlPath] = installerJar;
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + externalRelPath] = externalJar;
            _http.Blobs["https://maven.minecraftforge.net/" + externalRelPath] = externalJar;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            List<string> versions = await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None);
            Assert.Equal(new List<string> { bare, "47.1.0" }, versions);

            await installer.InstallAsync(VersionLoader.Forge, McVersion, bare, null, CancellationToken.None);

            string newId = McVersion + "-forge-" + bare;
            // 原版缺失时先补原版
            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", McVersion, McVersion + ".json")));
            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", McVersion, McVersion + ".jar")));

            string newJsonPath = Path.Combine(_gameDir, "versions", newId, newId + ".json");
            Assert.True(File.Exists(newJsonPath));
            var newJson = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(newJsonPath));
            Assert.Equal(newId, MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(newJsonPath))["id"].AsString());
            Assert.Equal(McVersion, newJson["inheritsFrom"].AsString());
            Assert.Equal(bare, newJson["moonlauncher:loaderVersion"].AsString());

            // installer jar 内 maven/ 前缀的构件落 libraries；外部构件正常下载
            Assert.Equal("embedded-forge-jar", File.ReadAllText(Path.Combine(_gameDir, "libraries", embeddedRelPath.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Equal("external-library-jar", File.ReadAllText(Path.Combine(_gameDir, "libraries", externalRelPath.Replace('/', Path.DirectorySeparatorChar))));

            // 继承链可解析，加载器被正确识别
            VersionInfo merged = VersionInfo.Load(Path.Combine(_gameDir, "versions"), newId);
            Assert.Equal(2, merged.Chain.Count);
            Assert.Equal("cpw.mods.modlauncher.Launcher", merged.MainClass);
            Assert.Equal(VersionLoader.Forge, DetectLoader(newJsonPath));
        }

        [Fact]
        public async Task ForgeLegacyProfileExtractsUniversalJar()
        {
            string full = "1.12.2-14.23.5.2860";
            string metadata = "{\"1.12.2\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            _http.Texts["https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            string universalEntry = "forge-" + full + "-universal.jar";
            string installPath = "net/minecraftforge/forge/" + full + "/forge-" + full + ".jar";
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"versionInfo\":{\"id\":\"forge\",\"mainClass\":\"net.minecraft.launchwrapper.Launch\","
                    + "\"libraries\":[{\"name\":\"net.minecraftforge:forge:" + full + "\",\"url\":\"https://maven.minecraftforge.net/\"}],"
                    + "\"minecraftArguments\":\"--username ${auth_player_name}\"},"
                    + "\"install\":{\"filePath\":\"" + universalEntry + "\",\"path\":\"" + installPath + "\"}}"
                },
                { universalEntry, "universal-jar-content" },
            });

            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            string sha1 = FileHash.Sha1Hex(installerJar);
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = sha1;
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var vanilla = Path.Combine(_gameDir, "versions", McVersion, McVersion + ".json");
            Assert.False(File.Exists(vanilla));

            // 旧格式 profile 的 inheritsFrom 同样指向原版；先补装原版（1.20.1 的种子已就位）
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            string legacyMc = "1.12.2";
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(legacyMc));
            File.WriteAllText(repo.VersionJsonPath(legacyMc), "{\"id\":\"" + legacyMc + "\",\"mainClass\":\"M\",\"minecraftArguments\":\"--x 1\",\"libraries\":[]}");

            await installer.InstallAsync(VersionLoader.Forge, legacyMc, "14.23.5.2860", null, CancellationToken.None);

            Assert.Equal(
                "universal-jar-content",
                File.ReadAllText(Path.Combine(_gameDir, "libraries", installPath.Replace('/', Path.DirectorySeparatorChar))));

            string newId = legacyMc + "-forge-14.23.5.2860";
            VersionInfo merged = VersionInfo.Load(repo.VersionsDir, newId);
            Assert.Equal("net.minecraft.launchwrapper.Launch", merged.MainClass);
            Assert.Equal(2, merged.Chain.Count);
        }

        [Fact]
        public async Task Forge189MavenCoordinateInstallPathExtractsUniversalJar()
        {
            string legacyMc = "1.8.9";
            string full = "1.8.9-11.15.1.2318-1.8.9";
            string metadata = "{\"" + legacyMc + "\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            string universalEntry = "forge-" + full + "-universal.jar";
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"install\":{\"filePath\":\"" + universalEntry + "\",\"path\":\"net.minecraftforge:forge:" + full + "\"},"
                    + "\"versionInfo\":{\"id\":\"forge-" + full + "\",\"mainClass\":\"net.minecraft.launchwrapper.Launch\","
                    + "\"inheritsFrom\":\"" + legacyMc + "\",\"minecraftArguments\":\"--tweakClass net.minecraftforge.fml.common.launcher.FMLTweaker\","
                    + "\"libraries\":[{\"name\":\"net.minecraftforge:forge:" + full + "\"}]}}"
                },
                { universalEntry, "universal-189-jar" },
            });
            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(legacyMc));
            File.WriteAllText(
                repo.VersionJsonPath(legacyMc),
                "{\"id\":\"" + legacyMc + "\",\"mainClass\":\"net.minecraft.client.main.Main\",\"libraries\":[]}");

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            string id = await installer.InstallAsync(VersionLoader.Forge, legacyMc, "11.15.1.2318-1.8.9", null, CancellationToken.None);

            Assert.Equal(legacyMc + "-forge-11.15.1.2318-1.8.9", id);
            string expected = Path.Combine(_gameDir, "libraries", "net", "minecraftforge", "forge", full, "forge-" + full + ".jar");
            Assert.Equal("universal-189-jar", File.ReadAllText(expected));
            Assert.Equal(VersionLoader.Forge, DetectLoader(repo.VersionJsonPath(id)));
        }

        [Fact]
        public async Task ForgeLegacyProfileRejectsPathTraversalOutsideLibraries()
        {
            string full = "1.7.10-10.13.4.1614-1.7.10";
            string metadata = "{\"1.7.10\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"install\":{\"filePath\":\"forge-universal.jar\",\"path\":\"../../escape.jar\"},"
                    + "\"versionInfo\":{\"id\":\"forge\",\"mainClass\":\"net.minecraft.launchwrapper.Launch\",\"inheritsFrom\":\"1.7.10\",\"libraries\":[]}}"
                },
                { "forge-universal.jar", "evil" },
            });
            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir("1.7.10"));
            File.WriteAllText(repo.VersionJsonPath("1.7.10"), "{\"id\":\"1.7.10\",\"mainClass\":\"net.minecraft.client.main.Main\",\"libraries\":[]}");

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                installer.InstallAsync(VersionLoader.Forge, "1.7.10", null, null, CancellationToken.None));
            Assert.False(File.Exists(Path.Combine(_gameDir, "escape.jar")));
        }

        [Fact]
        public async Task InstallAbortsWhenAllDownloadSourcesUnreachable()
        {
            string full = "1.20.1-47.1.0";
            string metadata = "{\"1.20.1\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<IOException>(
                () => installer.InstallAsync(VersionLoader.Forge, McVersion, "47.1.0", null, CancellationToken.None));
            Assert.Contains(L.Http.AllSourcesFailed, error.Message);
        }

        [Fact]
        public async Task MissingSidecarFallsBackToCrossMirrorConsensus()
        {
            // BMCLAPI 对 net/neoforged/** 不提供 .sha1 副车；两个独立 host 字节一致即接受
            string full = "1.20.1-47.2.0";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"" + full + "\"]}";
            byte[] installerJar = MinimalForgeInstallerJar("cpw.mods.modlauncher.Launcher");
            string rel = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + rel] = installerJar;
            _http.Blobs["https://maven.minecraftforge.net/" + rel] = installerJar;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None);

            string newId = McVersion + "-forge-47.2.0";
            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", newId, newId + ".json")));
        }

        [Fact]
        public async Task ConsensusMismatchAbortsInstall()
        {
            string full = "1.20.1-47.2.0";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"" + full + "\"]}";
            string rel = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + rel] = MinimalForgeInstallerJar("cpw.mods.modlauncher.Launcher");
            _http.Blobs["https://maven.minecraftforge.net/" + rel] = MinimalForgeInstallerJar("tampered.Main");

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<InvalidDataException>(
                () => installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None));
            Assert.Contains(L.Loaders.InstallerChecksumMismatch, error.Message);
            Assert.False(Directory.Exists(Path.Combine(_gameDir, "versions", McVersion + "-forge-47.2.0")));
        }

        [Fact]
        public async Task ConsensusRollsPastFailedHostToNextMirrors()
        {
            // bmclapi 挂掉时 lzu/qlu 仍能凑满两份，不能只取前两个 host 就判死
            string full = "21.1.5";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.xml"] =
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><metadata><versioning><versions>"
                + "<version>" + full + "</version></versions></versioning></metadata>";
            byte[] installerJar = MinimalForgeInstallerJar("cpw.mods.modlauncher.Launcher");
            string rel = "net/neoforged/neoforge/" + full + "/neoforge-" + full + "-installer.jar";
            _http.Blobs["https://mirrors.lzu.edu.cn/bmclapi/" + rel] = installerJar;
            _http.Blobs["https://mirrors.qlu.edu.cn/bmclapi/" + rel] = installerJar;

            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir("1.21.1"));
            File.WriteAllText(repo.VersionJsonPath("1.21.1"), "{\"id\":\"1.21.1\",\"mainClass\":\"M\",\"arguments\":{\"jvm\":[],\"game\":[]},\"libraries\":[]}");

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionLoader.NeoForge, "1.21.1", full, null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", "1.21.1-neoforge-" + full, "1.21.1-neoforge-" + full + ".json")));
        }

        [Fact]
        public async Task SingleReachableHostAbortsInstall()
        {
            string full = "1.20.1-47.2.0";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"" + full + "\"]}";
            string rel = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + rel] = MinimalForgeInstallerJar("cpw.mods.modlauncher.Launcher");

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<InvalidDataException>(
                () => installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None));
            Assert.Contains(L.Loaders.InstallerChecksumUnavailable, error.Message);
        }

        private static byte[] MinimalForgeInstallerJar(string mainClass)
        {
            return BuildZip(new Dictionary<string, string>
            {
                { "install_profile.json", "{\"json\":\"/version.json\"}" },
                { "version.json", "{\"id\":\"forge\",\"mainClass\":\"" + mainClass + "\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
            });
        }

        [Fact]
        public async Task ForgeRunsClientProcessorWithLibrariesClientDataAndVerifiedOutput()
        {
            string full = "1.20.1-47.2.0";
            string metadata = "{\"1.20.1\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            string processorPath = "example/processor/1.0/processor-1.0.jar";
            byte[] processorJar = BuildZip(new Dictionary<string, string>
            {
                { "META-INF/MANIFEST.MF", "Manifest-Version: 1.0\r\nMain-Class: example.Processor\r\n\r\n" },
            });
            byte[] installerJar = BuildZipWithBinary(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"json\":\"/version.json\",\"libraries\":[{\"name\":\"example:processor:1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + processorPath + "\",\"url\":\"\",\"sha1\":\"" + FileHash.Sha1Hex(processorJar) + "\",\"size\":" + processorJar.Length + "}}}],"
                    + "\"data\":{\"BINPATCH\":\"/data/client.lzma\"},\"processors\":[{\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:processor:1.0\"],\"args\":[\"{BINPATCH}\",\"{MINECRAFT_JAR}\",\"{ROOT}/processor-output.jar\"],\"outputs\":{\"{ROOT}/processor-output.jar\":\"" + FileHash.Sha1Hex(Encoding.UTF8.GetBytes("patched-content")) + "\"}}]}"
                },
                { "version.json", "{\"id\":\"forge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
                { "data/client.lzma", "client-data" },
            }, "maven/" + processorPath, processorJar);

            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;
            var runner = new FakeProcessorRunner();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, null, runner);

            await installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None);

            Assert.Equal("example.Processor", runner.LastRequest.MainClass);
            Assert.Single(runner.LastRequest.Classpath);
            Assert.Equal("client-data", runner.ClientDataContent);
            Assert.Equal("patched-content", File.ReadAllText(Path.Combine(_gameDir, "processor-output.jar")));
        }

        [Fact]
        public async Task ProcessorLibrariesKeepDistinctVersionsOfSameArtifact()
        {
            // Forge 的 install_profile 合法地给不同 processor 声明同一构件的不同版本（srgutils/asm 等）
            string full = "1.20.1-47.2.0";
            string metadata = "{\"1.20.1\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            byte[] dep1 = Encoding.UTF8.GetBytes("dep-1.0");
            byte[] dep2 = Encoding.UTF8.GetBytes("dep-2.0");
            string dep1Path = "example/dep/1.0/dep-1.0.jar";
            string dep2Path = "example/dep/2.0/dep-2.0.jar";
            string processorPath = "example/processor/1.0/processor-1.0.jar";
            byte[] processorJar = BuildZip(new Dictionary<string, string>
            {
                { "META-INF/MANIFEST.MF", "Manifest-Version: 1.0\r\nMain-Class: example.Processor\r\n\r\n" },
            });

            string outputHash = FileHash.Sha1Hex(Encoding.UTF8.GetBytes("patched-content"));
            string profile = "{\"json\":\"/version.json\",\"libraries\":["
                + "{\"name\":\"example:processor:1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + processorPath + "\",\"url\":\"\",\"sha1\":\"" + FileHash.Sha1Hex(processorJar) + "\",\"size\":" + processorJar.Length + "}}},"
                + "{\"name\":\"example:dep:1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + dep1Path + "\",\"url\":\"https://maven.example.com/" + dep1Path + "\",\"sha1\":\"" + FileHash.Sha1Hex(dep1) + "\",\"size\":" + dep1.Length + "}}},"
                + "{\"name\":\"example:dep:2.0\",\"downloads\":{\"artifact\":{\"path\":\"" + dep2Path + "\",\"url\":\"https://maven.example.com/" + dep2Path + "\",\"sha1\":\"" + FileHash.Sha1Hex(dep2) + "\",\"size\":" + dep2.Length + "}}}"
                + "],\"processors\":["
                + "{\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:dep:1.0\"],\"args\":[\"{MINECRAFT_JAR}\",\"{ROOT}/out-1.0.jar\"],\"outputs\":{\"{ROOT}/out-1.0.jar\":\"" + outputHash + "\"}},"
                + "{\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:dep:2.0\"],\"args\":[\"{MINECRAFT_JAR}\",\"{ROOT}/out-2.0.jar\"],\"outputs\":{\"{ROOT}/out-2.0.jar\":\"" + outputHash + "\"}}"
                + "]}";
            byte[] installerJar = BuildZipWithBinary(new Dictionary<string, string>
            {
                { "install_profile.json", profile },
                { "version.json", "{\"id\":\"forge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
            }, "maven/" + processorPath, processorJar);

            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;
            _http.Blobs["https://maven.example.com/" + dep1Path] = dep1;
            _http.Blobs["https://maven.example.com/" + dep2Path] = dep2;

            var runner = new FakeProcessorRunner();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, null, runner);

            await installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None);

            // 两个版本都下载，两个 processor 的 classpath 都能解析
            Assert.Equal("dep-1.0", File.ReadAllText(Path.Combine(_gameDir, "libraries", dep1Path.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Equal("dep-2.0", File.ReadAllText(Path.Combine(_gameDir, "libraries", dep2Path.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Equal("patched-content", File.ReadAllText(Path.Combine(_gameDir, "out-1.0.jar")));
            Assert.Equal("patched-content", File.ReadAllText(Path.Combine(_gameDir, "out-2.0.jar")));
        }

        [Fact]
        public async Task ProcessorDataSideKeyedValuesExpandClientSide()
        {
            // Forge 1.20.1 的 data 值按 side 分键；安装恒为 client 侧，server 值不得进参数
            string full = "1.20.1-47.2.0";
            string metadata = "{\"1.20.1\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            string mappingsRel = "example/mappings/1.0/mappings-1.0-mappings.txt";
            string mappingsLocal = Path.Combine(_gameDir, "libraries", mappingsRel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(mappingsLocal));
            File.WriteAllText(mappingsLocal, "mappings-content");

            string processorPath = "example/processor/1.0/processor-1.0.jar";
            byte[] processorJar = BuildZip(new Dictionary<string, string>
            {
                { "META-INF/MANIFEST.MF", "Manifest-Version: 1.0\r\nMain-Class: example.Processor\r\n\r\n" },
            });

            string outputHash = FileHash.Sha1Hex(Encoding.UTF8.GetBytes("patched-content"));
            string profile = "{\"json\":\"/version.json\",\"libraries\":["
                + "{\"name\":\"example:processor:1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + processorPath + "\",\"url\":\"\",\"sha1\":\"" + FileHash.Sha1Hex(processorJar) + "\",\"size\":" + processorJar.Length + "}}}"
                + "],\"data\":{"
                + "\"MAPPINGS\":{\"client\":\"[example:mappings:1.0:mappings@txt]\",\"server\":\"[example:mappings:1.0:mappings-server@txt]\"},"
                + "\"HASH\":{\"client\":\"'de86b035'\",\"server\":\"'ff00ff00'\"}"
                + "},\"processors\":[{"
                + "\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:processor:1.0\"],"
                + "\"args\":[\"{MAPPINGS}\",\"{HASH}\",\"{ROOT}/out.jar\"],"
                + "\"outputs\":{\"{ROOT}/out.jar\":\"" + outputHash + "\"}}]}";
            byte[] installerJar = BuildZipWithBinary(new Dictionary<string, string>
            {
                { "install_profile.json", profile },
                { "version.json", "{\"id\":\"forge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
            }, "maven/" + processorPath, processorJar);

            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var runner = new FakeProcessorRunner();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, null, runner);

            await installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None);

            // {MAPPINGS} 展开成 client 侧 maven 坐标的本地路径；FakeProcessorRunner 读到的即该文件内容
            Assert.Equal("mappings-content", runner.ClientDataContent);
            Assert.EndsWith("mappings-1.0-mappings.txt", runner.LastRequest.Arguments[0]);
            Assert.DoesNotContain("server", runner.LastRequest.Arguments[0]);
            // 成对单引号剥除
            Assert.Equal("de86b035", runner.LastRequest.Arguments[1]);
            Assert.Equal("patched-content", File.ReadAllText(Path.Combine(_gameDir, "out.jar")));
        }

        [Fact]
        public async Task ProcessorOutputsWithPlaceholderKeyAndValueValidate()
        {
            // Forge 的 outputs 声明 {"{MC_SLIM}": "{MC_SLIM_SHA}"}，键和值都是占位符
            string full = "1.20.1-47.2.0";
            string metadata = "{\"1.20.1\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            string processorPath = "example/processor/1.0/processor-1.0.jar";
            byte[] processorJar = BuildZip(new Dictionary<string, string>
            {
                { "META-INF/MANIFEST.MF", "Manifest-Version: 1.0\r\nMain-Class: example.Processor\r\n\r\n" },
            });

            string outputHash = FileHash.Sha1Hex(Encoding.UTF8.GetBytes("patched-content"));
            string profile = "{\"json\":\"/version.json\",\"libraries\":["
                + "{\"name\":\"example:processor:1.0\",\"downloads\":{\"artifact\":{\"path\":\"" + processorPath + "\",\"url\":\"\",\"sha1\":\"" + FileHash.Sha1Hex(processorJar) + "\",\"size\":" + processorJar.Length + "}}}"
                + "],\"data\":{"
                + "\"OUT\":{\"client\":\"{ROOT}/out.jar\"},"
                + "\"OUT_SHA\":{\"client\":\"" + outputHash + "\"}"
                + "},\"processors\":[{"
                + "\"jar\":\"example:processor:1.0\",\"classpath\":[\"example:processor:1.0\"],"
                + "\"args\":[\"{MINECRAFT_JAR}\",\"{OUT}\"],"
                + "\"outputs\":{\"{OUT}\":\"{OUT_SHA}\"}}]}";
            byte[] installerJar = BuildZipWithBinary(new Dictionary<string, string>
            {
                { "install_profile.json", profile },
                { "version.json", "{\"id\":\"forge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
            }, "maven/" + processorPath, processorJar);

            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var runner = new FakeProcessorRunner();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, null, runner);

            await installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None);

            Assert.Equal("patched-content", File.ReadAllText(Path.Combine(_gameDir, "out.jar")));
        }

        [Fact]
        public async Task NeoForgeMapsMcVersionToMavenVersions()
        {
            // 官方只发标准 maven-metadata.xml；bmclapi 镜像同路径
            string metadata = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><metadata><groupId>net.neoforged</groupId>"
                + "<artifactId>neoforge</artifactId><versioning><versions>"
                + "<version>20.6.1</version><version>21.0.2</version><version>21.1.5</version>"
                + "</versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.xml"] = metadata;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "21.1.5" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
            Assert.Equal(new List<string> { "20.6.1" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.20.6", CancellationToken.None));
            Assert.Empty(await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.19.2", CancellationToken.None));
        }

        [Fact]
        public async Task NeoForge1201ReadsLegacyForgeArtifactMetadata()
        {
            // 1.20.1 的 NeoForge 挂在 net.neoforged:forge 下，版本号带 MC 前缀
            string metadata = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><metadata><versioning><versions>"
                + "<version>1.20.1-47.1.105</version><version>1.20.1-47.1.106</version>"
                + "</versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/forge/maven-metadata.xml"] = metadata;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(
                new List<string> { "47.1.106", "47.1.105" },
                await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.20.1", CancellationToken.None));
        }

        [Fact]
        public async Task NeoForgeInstallUsesNeoforgeArtifactPath()
        {
            string full = "21.1.5";
            string metadata = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><metadata><versioning><versions>"
                + "<version>" + full + "</version></versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.xml"] = metadata;

            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                { "install_profile.json", "{\"json\":\"/version.json\"}" },
                { "version.json", "{\"id\":\"neoforge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
            });

            string installerUrlPath = "net/neoforged/neoforge/" + full + "/neoforge-" + full + "-installer.jar";
            string sha1 = FileHash.Sha1Hex(installerJar);
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = sha1;
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir("1.21.1"));
            File.WriteAllText(repo.VersionJsonPath("1.21.1"), "{\"id\":\"1.21.1\",\"mainClass\":\"M\",\"arguments\":{\"jvm\":[],\"game\":[]},\"libraries\":[]}");

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionLoader.NeoForge, "1.21.1", full, null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", "1.21.1-neoforge-21.1.5", "1.21.1-neoforge-21.1.5.json")));
            Assert.Contains(_http.RequestedUrls, url => url.IndexOf("net/neoforged/neoforge/" + full, StringComparison.Ordinal) >= 0 && url.EndsWith(".sha1", StringComparison.Ordinal));

            // 产品版本随版本 json 落盘，整合包导入的版本比对靠它
            var written = MoonLauncher.Core.Json.JNode.Parse(
                File.ReadAllText(Path.Combine(_gameDir, "versions", "1.21.1-neoforge-21.1.5", "1.21.1-neoforge-21.1.5.json")));
            Assert.Equal("21.1.5", written["moonlauncher:loaderVersion"].AsString());
        }

        [Fact]
        public async Task MetadataShapeMismatchFallsBackToNextSource()
        {
            // 镜像故障常返回 200 的错误页；形状不符应换下一个源而不是直接抛
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "<html>404 Not Found</html>";
            _http.Texts["https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
        }

        [Fact]
        public async Task MetadataAllSourcesInvalidThrowsListFailed()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "<html>oops</html>";
            _http.Texts["https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"unexpected\":true}";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<IOException>(
                () => installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
            Assert.Contains(L.Loaders.ListFailed, error.Message);
        }

        [Fact]
        public void ParseMetadataVersionsHandlesAllKnownShapes()
        {
            Assert.Equal(
                new List<string> { "1.20.1-47.1.0", "1.20.1-47.2.0" },
                InstallerJarLoader.ParseMetadataVersions(
                    "{\"1.20\":[\"1.20-46.0.14\"],\"1.20.1\":[\"1.20.1-47.1.0\",\"1.20.1-47.2.0\"]}", "1.20.1"));
            Assert.Equal(
                new List<string> { "21.1.5" },
                InstallerJarLoader.ParseMetadataVersions(
                    "<?xml version=\"1.0\"?><metadata><versioning><versions><version>21.1.5</version></versions></versioning></metadata>",
                    "1.21.1"));
            Assert.Equal(
                new List<string> { "47.2.0" },
                InstallerJarLoader.ParseMetadataVersions("{\"versions\":[\"47.2.0\"]}", "1.20.1"));
            Assert.Null(InstallerJarLoader.ParseMetadataVersions("<html>Not Found</html>", "1.20.1"));
            Assert.Null(InstallerJarLoader.ParseMetadataVersions("{\"other\":1}", "1.20.1"));
            Assert.Null(InstallerJarLoader.ParseMetadataVersions("not json", "1.20.1"));
            Assert.Null(InstallerJarLoader.ParseMetadataVersions(null, "1.20.1"));
            // 分键形状有效但缺该 MC 的键（bmclapi 的 forge metadata 滞后）时返回空列表而非形状不符
            Assert.Empty(InstallerJarLoader.ParseMetadataVersions("{\"1.16.1\":[\"1.16.1-32.0.0\"]}", "1.20.1"));
        }

        [Fact]
        public async Task StaleMirrorMissingMcKeyFallsBackToNextSource()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.16.1\":[\"1.16.1-32.0.0\"]}";
            _http.Texts["https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
        }

        [Fact]
        public async Task PrivateMavenMirrorIsTriedFirst()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "settings.json"));
            settings.Set("download.mavenMirror", "https://pull.example.com/maven");
            _http.Texts["https://pull.example.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings);

            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
            Assert.StartsWith("https://pull.example.com/", _http.RequestedUrls[0]);
        }

        [Fact]
        public async Task ServerErrorOnFirstCandidateFallsThrough()
        {
            _http.Texts["https://files.minecraftforge.net/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";
            var http = new StatusFailHttpClient(_http, "https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json");
            var installer = new LoaderInstaller(http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
        }

        [Fact]
        public async Task FreshCacheServesListWithoutNetwork()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));

            // 全新 http（零播种）：TTL 内命中缓存，不发任何请求
            var offlineHttp = new FakeHttpClient();
            var offline = new LoaderInstaller(offlineHttp, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "47.2.0" }, await offline.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
            Assert.Empty(offlineHttp.RequestedUrls);
        }

        [Fact]
        public async Task StaleCacheServesListWhenAllSourcesFail()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));

            AgeMetadataCache();
            var offline = new LoaderInstaller(new FakeHttpClient(), _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "47.2.0" }, await offline.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
        }

        [Fact]
        public async Task ExpiredCacheIsRefetchedFromNetwork()
        {
            string url = "https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json";
            _http.Texts[url] = "{\"1.20.1\":[\"1.20.1-47.1.0\"]}";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "47.1.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));

            AgeMetadataCache();
            _http.Texts[url] = "{\"1.20.1\":[\"1.20.1-47.2.0\"]}";
            Assert.Equal(new List<string> { "47.2.0" }, await installer.ListVersionsAsync(VersionLoader.Forge, McVersion, CancellationToken.None));
        }

        [Fact]
        public async Task NeoForgeListApiPreferredOverMavenXml()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/neoforge/list/1.21.1"] = "[\"21.1.5\",\"21.1.6\"]";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(
                new List<string> { "21.1.6", "21.1.5" },
                await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
            Assert.DoesNotContain(_http.RequestedUrls, url => url.EndsWith("maven-metadata.xml", StringComparison.Ordinal));
        }

        [Fact]
        public async Task NeoForgeListApiFailureFallsBackToMavenXml()
        {
            // API 未播种时请求失败；按序回退 maven-metadata.xml
            string xml = "<?xml version=\"1.0\"?><metadata><versioning><versions><version>21.1.5</version></versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.xml"] = xml;
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "21.1.5" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
            Assert.Contains(_http.RequestedUrls, url => url.IndexOf("/neoforge/list/", StringComparison.Ordinal) >= 0);
        }

        [Fact]
        public async Task NeoForgeListApiAcceptsObjectEntries()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/neoforge/list/1.21.1"] = "[{\"version\":\"21.1.5\"}]";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "21.1.5" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
        }

        [Fact]
        public async Task NeoForgeMetadataFallsBackToUniversityMirror()
        {
            // BMCLAPI 主站与专用 API 全灭时，高校 BMCLAPI 镜像站兜底
            string xml = "<?xml version=\"1.0\"?><metadata><versioning><versions><version>21.1.5</version></versions></versioning></metadata>";
            _http.Texts["https://mirrors.lzu.edu.cn/bmclapi/net/neoforged/neoforge/maven-metadata.xml"] = xml;
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "21.1.5" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
            Assert.Contains(_http.RequestedUrls, url => url.StartsWith("https://mirrors.lzu.edu.cn/", StringComparison.Ordinal));
        }

        [Fact]
        public async Task StaleListApiDoesNotHideNewerVersionInMavenXml()
        {
            // BMCLAPI list API 滞后（只到 47.1.105），maven xml 有 47.1.106；指定版本的存在性校验看并集
            _http.Texts["https://bmclapi2.bangbang93.com/neoforge/list/1.20.1"] = "[\"1.20.1-47.1.105\"]";
            string xml = "<?xml version=\"1.0\"?><metadata><versioning><versions>"
                + "<version>1.20.1-47.1.105</version><version>1.20.1-47.1.106</version></versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/forge/maven-metadata.xml"] = xml;

            string full = "1.20.1-47.1.106";
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                { "install_profile.json", "{\"json\":\"/version.json\"}" },
                { "version.json", "{\"id\":\"neoforge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}" },
            });
            string rel = "net/neoforged/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + rel + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + rel] = installerJar;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await installer.InstallAsync(VersionLoader.NeoForge, "1.20.1", "47.1.106", null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", "1.20.1-neoforge-47.1.106", "1.20.1-neoforge-47.1.106.json")));
        }

        [Fact]
        public async Task VersionMissingFromAllSourcesStillRejected()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/neoforge/list/1.20.1"] = "[\"1.20.1-47.1.105\"]";
            string xml = "<?xml version=\"1.0\"?><metadata><versioning><versions><version>1.20.1-47.1.105</version></versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/forge/maven-metadata.xml"] = xml;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => installer.InstallAsync(VersionLoader.NeoForge, "1.20.1", "47.1.106", null, CancellationToken.None));
            Assert.Contains(L.Loaders.VersionNotFound, error.Message);
        }

        [Fact]
        public async Task NeoForgeListApiBareEntriesMatch1201()
        {
            // list API 的 1.20.1 数据混有裸号与带前缀两种条目，裸号（47.1.x）不得丢弃
            _http.Texts["https://bmclapi2.bangbang93.com/neoforge/list/1.20.1"] = "[\"47.1.5\",\"1.20.1-47.1.105\"]";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(
                new List<string> { "47.1.105", "47.1.5" },
                await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.20.1", CancellationToken.None));
        }

        [Fact]
        public void FancymodloaderLibraryDetectsNeoForgeNotForge()
        {
            // NeoForge 1.20.1 的 json 同时含 net.minecraftforge:* 库，fancymodloader 判定必须先于 Forge
            var repo = new GameRepo(_gameDir);
            string id = "1.20.1-neoforge-47.1.106";
            Directory.CreateDirectory(repo.VersionDir(id));
            string jsonPath = repo.VersionJsonPath(id);
            File.WriteAllText(
                jsonPath,
                "{\"id\":\"" + id + "\",\"libraries\":["
                + "{\"name\":\"net.minecraftforge:accesstransformers:8.0.4\"},"
                + "{\"name\":\"net.neoforged.fancymodloader:loader:1.0.0\"}]}");

            Assert.Equal(VersionLoader.NeoForge, DetectLoader(jsonPath));
        }

        private void AgeMetadataCache()
        {
            foreach (string file in Directory.GetFiles(Path.Combine(_gameDir, "cache", "loader-meta")))
            {
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
            }
        }

        private class StatusFailHttpClient : IHttpClient
        {
            private readonly IHttpClient _inner;
            private readonly string _failUrl;

            public StatusFailHttpClient(IHttpClient inner, string failUrl)
            {
                _inner = inner;
                _failUrl = failUrl;
            }

            public Task<string> GetStringAsync(string url)
            {
                return string.Equals(url, _failUrl, StringComparison.OrdinalIgnoreCase)
                    ? Task.FromException<string>(new HttpStatusException(500, url, "boom"))
                    : _inner.GetStringAsync(url);
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url)
            {
                return _inner.GetJsonAsync(url);
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, CancellationToken cancellationToken)
            {
                return _inner.GetJsonAsync(url, cancellationToken);
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers)
            {
                return _inner.GetJsonAsync(url, headers);
            }

            public Task<MoonLauncher.Core.Json.JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                return _inner.GetJsonAsync(url, headers, cancellationToken);
            }

            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
            {
                return string.Equals(url, _failUrl, StringComparison.OrdinalIgnoreCase)
                    ? Task.FromException<string>(new HttpStatusException(500, url, "boom"))
                    : _inner.GetStringAsync(url, cancellationToken);
            }

            public Task<byte[]> GetBytesAsync(string url)
            {
                return _inner.GetBytesAsync(url);
            }

            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
            {
                return _inner.GetBytesAsync(url, cancellationToken);
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                return _inner.DownloadFileAsync(url, path, progress, cancellationToken);
            }

            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers)
            {
                return _inner.PostJsonAsync(url, body, headers);
            }

            public Task<MoonLauncher.Core.Json.JNode> PostJsonAsync(string url, MoonLauncher.Core.Json.JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                return _inner.PostJsonAsync(url, body, headers, cancellationToken);
            }

            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers)
            {
                return _inner.PostFormAsync(url, form, headers);
            }

            public Task<MoonLauncher.Core.Json.JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken)
            {
                return _inner.PostFormAsync(url, form, headers, cancellationToken);
            }

            public virtual Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                return _inner.OpenRangeStreamAsync(url, from, to, cancellationToken);
            }
        }

        [Fact]
        public async Task FabricInstallWritesProfileJsonAndDownloadsLibraries()
        {
            string listJson = "[{\"loader\":{\"version\":\"0.16.0\"}},{\"loader\":{\"version\":\"0.15.0\"}}]";
            _http.Texts["https://meta.fabricmc.net/v2/versions/loader/" + McVersion] = listJson;

            byte[] loaderJar = Encoding.UTF8.GetBytes("fabric-loader-jar");
            string libPath = "net/fabricmc/fabric-loader/0.16.0/fabric-loader-0.16.0.jar";
            string profile = "{\"id\":\"fabric-loader-0.16.0-1.20.1\",\"inheritsFrom\":\"" + McVersion + "\","
                + "\"mainClass\":\"net.fabricmc.loader.impl.launch.knot.KnotClient\","
                + "\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\",\"downloads\":{\"artifact\":{\"path\":\"" + libPath + "\",\"url\":\"https://maven.fabricmc.net/" + libPath + "\",\"sha1\":\"" + FileHash.Sha1Hex(loaderJar) + "\",\"size\":" + loaderJar.Length + "}}}],"
                + "\"arguments\":{\"jvm\":[],\"game\":[]}}";
            _http.Texts["https://meta.fabricmc.net/v2/versions/loader/" + McVersion + "/0.16.0/profile/json"] = profile;
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + libPath] = loaderJar;
            _http.Blobs["https://maven.fabricmc.net/" + libPath] = loaderJar;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "0.16.0", "0.15.0" }, await installer.ListVersionsAsync(VersionLoader.Fabric, McVersion, CancellationToken.None));

            // loaderVersion 传 null：装列表里的最新
            await installer.InstallAsync(VersionLoader.Fabric, McVersion, null, null, CancellationToken.None);

            string newId = McVersion + "-fabric-0.16.0";
            var newJson = MoonLauncher.Core.Json.JNode.Parse(
                File.ReadAllText(Path.Combine(_gameDir, "versions", newId, newId + ".json")));
            Assert.Equal(newId, newJson["id"].AsString());
            Assert.Equal(McVersion, newJson["inheritsFrom"].AsString());
            Assert.Equal("fabric-loader-jar", File.ReadAllText(Path.Combine(_gameDir, "libraries", libPath.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Equal(VersionLoader.Fabric, DetectLoader(Path.Combine(_gameDir, "versions", newId, newId + ".json")));
        }

        [Fact]
        public async Task AutoDownloadedVanillaBaseIsHiddenFromInstalledList()
        {
            SeedFabricProfile();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            string installedId = await installer.InstallAsync(VersionLoader.Fabric, McVersion, "0.16.0", null, CancellationToken.None);

            var repo = new GameRepo(_gameDir);
            List<InstalledVersion> visible = repo.ListInstalled();
            Assert.Single(visible);
            Assert.Equal(installedId, visible[0].Id);
            Assert.True(repo.IsInstalled(McVersion));
            var vanillaJson = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(repo.VersionJsonPath(McVersion)));
            Assert.True(vanillaJson[GameRepo.InternalDependencyProperty].AsBool());
        }

        [Fact]
        public async Task PreExistingVanillaStaysVisibleAfterLoaderInstall()
        {
            SeedFabricProfile();
            var vanillaInstaller = new GameInstaller(_http, _downloader, _fileDownloader, _gameDir, null);
            await vanillaInstaller.InstallAsync(McVersion, null, CancellationToken.None);
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await installer.InstallAsync(VersionLoader.Fabric, McVersion, "0.16.0", null, CancellationToken.None);

            var repo = new GameRepo(_gameDir);
            List<InstalledVersion> visible = repo.ListInstalled();
            Assert.Equal(2, visible.Count);
            Assert.Contains(visible, v => v.Id == McVersion);
            Assert.Contains(visible, v => v.Id == McVersion + "-fabric-0.16.0");
            var vanillaJson = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(repo.VersionJsonPath(McVersion)));
            Assert.False(vanillaJson[GameRepo.InternalDependencyProperty] != null && vanillaJson[GameRepo.InternalDependencyProperty].AsBool());
        }

        private void SeedFabricProfile()
        {
            _http.Texts["https://meta.fabricmc.net/v2/versions/loader/" + McVersion] = "[{\"loader\":{\"version\":\"0.16.0\"}}]";
            byte[] loaderJar = Encoding.UTF8.GetBytes("fabric-loader-jar");
            string libPath = "net/fabricmc/fabric-loader/0.16.0/fabric-loader-0.16.0.jar";
            _http.Texts["https://meta.fabricmc.net/v2/versions/loader/" + McVersion + "/0.16.0/profile/json"] =
                "{\"id\":\"fabric-loader-0.16.0-" + McVersion + "\",\"inheritsFrom\":\"" + McVersion + "\","
                + "\"mainClass\":\"net.fabricmc.loader.impl.launch.knot.KnotClient\","
                + "\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\",\"downloads\":{\"artifact\":{\"path\":\"" + libPath + "\",\"url\":\"https://maven.fabricmc.net/" + libPath + "\",\"sha1\":\"" + FileHash.Sha1Hex(loaderJar) + "\",\"size\":" + loaderJar.Length + "}}}],"
                + "\"arguments\":{\"jvm\":[],\"game\":[]}}";
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + libPath] = loaderJar;
            _http.Blobs["https://maven.fabricmc.net/" + libPath] = loaderJar;
        }

        [Fact]
        public async Task QuiltInstallUsesV3MetaApiWithMirrorFallback()
        {
            _http.Texts["https://meta.quiltmc.org/v3/versions/loader/" + McVersion] = "[{\"loader\":{\"version\":\"0.26.0\"}},{\"loader\":{\"version\":\"0.25.0\"}}]";

            string profile = "{\"id\":\"quilt-loader\",\"inheritsFrom\":\"" + McVersion + "\","
                + "\"mainClass\":\"org.quiltmc.loader.impl.launch.knot.KnotClient\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}";
            _http.Texts["https://meta.quiltmc.org/v3/versions/loader/" + McVersion + "/0.26.0/profile/json"] = profile;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "0.26.0", "0.25.0" }, await installer.ListVersionsAsync(VersionLoader.Quilt, McVersion, CancellationToken.None));

            await installer.InstallAsync(VersionLoader.Quilt, McVersion, null, null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", McVersion + "-quilt-0.26.0", McVersion + "-quilt-0.26.0.json")));
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"error\":\"mirror unavailable\"}")]
        public async Task QuiltInvalidMirrorPayloadFallsBackToOfficial(string mirrorPayload)
        {
            string mirrorUrl = "https://bmclapi2.bangbang93.com/quilt-meta/v3/versions/loader/" + McVersion;
            string officialUrl = "https://meta.quiltmc.org/v3/versions/loader/" + McVersion;
            _http.Texts[mirrorUrl] = mirrorPayload;
            _http.Texts[officialUrl] = "[{\"loader\":{\"version\":\"0.26.0\"}}]";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            List<string> versions = await installer.ListVersionsAsync(VersionLoader.Quilt, McVersion, CancellationToken.None);

            Assert.Equal(new List<string> { "0.26.0" }, versions);
            Assert.Equal(new[] { mirrorUrl, officialUrl }, _http.RequestedUrls);
        }

        [Fact]
        public async Task QuiltInvalidPayloadsFromAllSourcesThrowAllSourcesFailed()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/quilt-meta/v3/versions/loader/" + McVersion] = "[]";
            _http.Texts["https://meta.quiltmc.org/v3/versions/loader/" + McVersion] = "{\"error\":\"unavailable\"}";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            IOException error = await Assert.ThrowsAsync<IOException>(() =>
                installer.ListVersionsAsync(VersionLoader.Quilt, McVersion, CancellationToken.None));

            Assert.StartsWith(L.Http.AllSourcesFailed, error.Message);
        }

        [Fact]
        public async Task NeoForgeOfficialOnlySkipsDedicatedMirrorApi()
        {
            string officialUrl = "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml";
            _http.Texts[officialUrl] = "<?xml version=\"1.0\"?><metadata><versioning><versions><version>21.1.5</version></versions></versioning></metadata>";
            _http.Texts["https://bmclapi2.bangbang93.com/neoforge/list/1.21.1"] = "[\"21.1.6\"]";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "neoforge-official-only.json"));
            settings.Set("download.gameSource", "officialOnly");
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings);

            Assert.Equal(new List<string> { "21.1.5" }, await installer.ListVersionsAsync(
                VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
            Assert.DoesNotContain(_http.RequestedUrls, url => url.IndexOf("/neoforge/list/", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Fact]
        public async Task FabricOfficialOnlyUsesOfficialMetadata()
        {
            string officialUrl = "https://meta.fabricmc.net/v2/versions/loader/" + McVersion;
            string mirrorUrl = "https://bmclapi2.bangbang93.com/fabric-meta/v2/versions/loader/" + McVersion;
            _http.Texts[officialUrl] = "[{\"loader\":{\"version\":\"0.16.0\"}}]";
            _http.Texts[mirrorUrl] = "[{\"loader\":{\"version\":\"0.15.0\"}}]";
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "official-only.json"));
            settings.Set("download.gameSource", "officialOnly");
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings);

            Assert.Equal(new List<string> { "0.16.0" }, await installer.ListVersionsAsync(
                VersionLoader.Fabric, McVersion, CancellationToken.None));
            Assert.DoesNotContain(mirrorUrl, _http.RequestedUrls);
        }

        [Fact]
        public async Task FabricBadMirrorJsonFallsBackToOfficial()
        {
            string officialUrl = "https://meta.fabricmc.net/v2/versions/loader/" + McVersion;
            string mirrorUrl = "https://bmclapi2.bangbang93.com/fabric-meta/v2/versions/loader/" + McVersion;
            _http.Texts[officialUrl] = "[{\"loader\":{\"version\":\"0.16.0\"}}]";
            _http.Texts[mirrorUrl] = "not json";
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "0.16.0" }, await installer.ListVersionsAsync(
                VersionLoader.Fabric, McVersion, CancellationToken.None));
            Assert.Equal(new[] { mirrorUrl, officialUrl }, _http.RequestedUrls);
        }

        [Fact]
        public async Task FabricMetadataRequestHonorsInFlightCancellation()
        {
            string officialUrl = "https://meta.fabricmc.net/v2/versions/loader/" + McVersion;
            _http.Texts[officialUrl] = "[{\"loader\":{\"version\":\"0.16.0\"}}]";
            _http.MetadataDelayMilliseconds = 10000;
            _http.MetadataStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "metadata-cancel.json"));
            settings.Set("download.gameSource", "officialOnly");
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings);
            using (var source = new CancellationTokenSource())
            {
                Task<List<string>> task = installer.ListVersionsAsync(VersionLoader.Fabric, McVersion, source.Token);
                await Task.WhenAny(task, _http.MetadataStarted.Task);
                source.Cancel();

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            }
        }

        [Fact]
        public async Task OptiFineInstallBuildsLaunchWrapperVersionJson()
        {
            string legacyMc = "1.12.2";
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(legacyMc));
            File.WriteAllText(
                repo.VersionJsonPath(legacyMc),
                "{\"id\":\"" + legacyMc + "\",\"mainClass\":\"net.minecraft.client.main.Main\",\"minecraftArguments\":\"--username ${auth_player_name} --version ${version_name}\",\"libraries\":[]}");

            string downloadsHtml = "<html><h2>Minecraft 1.12.2</h2><table>"
                + "<tr class='downloadLine'>{ROWS}</tr></table>"
                + "<h2>Minecraft 1.8.9</h2><table><tr class='downloadLine preview'><td>other</td></tr></table></html>";
            string row = "<td class='colFile'><a href='adloadx?f=OptiFine_1.12.2_HD_U_I5.jar'>(Mirror)</a></td><td class='colForge'>Forge N/A</td>";
            _http.Texts["https://optifine.net/downloads"] = downloadsHtml.Replace("{ROWS}", row);

            string adloadxHtml = "<html><a href='downloadx?f=OptiFine_1.12.2_HD_U_I5.jar&amp;tkn=abc'>Download</a></html>";
            _http.Texts["https://optifine.net/adloadx?f=OptiFine_1.12.2_HD_U_I5.jar"] = adloadxHtml;

            byte[] optiFineJar = BuildZip(new Dictionary<string, string>
            {
                { "launchwrapper-of.txt", "2.3.4\n" },
                { "launchwrapper-of-2.3.4.jar", "launchwrapper-of-content" },
                { "optifine/OptiFineTweaker.class", "tweaker" },
            });
            string directUrl = "https://optifine.net/downloadx?f=OptiFine_1.12.2_HD_U_I5.jar&tkn=abc";
            _http.Blobs[directUrl] = optiFineJar;

            var patcher = new FakeProcessorRunner();
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-official-only.json"));
            settings.Set("download.gameSource", "officialOnly");
            settings.Set("optifine.sha256MetadataUrl", "https://independent-meta.example.org/optifine-sha256.json");
            _http.Texts["https://independent-meta.example.org/optifine-sha256.json"] = Sha256Hex(optiFineJar);
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings, patcher);
            Assert.Equal(new List<string> { "HD_U_I5" }, await installer.ListVersionsAsync(VersionLoader.OptiFine, legacyMc, CancellationToken.None));

            await installer.InstallAsync(VersionLoader.OptiFine, legacyMc, null, null, CancellationToken.None);
            Assert.DoesNotContain(_http.RequestedUrls, url => url.IndexOf("bmclapi2.bangbang93.com/optifine/", StringComparison.OrdinalIgnoreCase) >= 0);

            string newId = legacyMc + "-optifine-HD_U_I5";
            var newJson = MoonLauncher.Core.Json.JNode.Parse(
                File.ReadAllText(Path.Combine(_gameDir, "versions", newId, newId + ".json")));
            Assert.Equal(newId, newJson["id"].AsString());
            Assert.Equal(legacyMc, newJson["inheritsFrom"].AsString());
            Assert.Equal("net.minecraft.launchwrapper.Launch", newJson["mainClass"].AsString());
            Assert.Equal(
                "--username ${auth_player_name} --version ${version_name} --tweakClass optifine.OptiFineTweaker",
                newJson["minecraftArguments"].AsString());

            var libraries = newJson["libraries"];
            Assert.Equal(2, libraries.Count);
            Assert.Equal("optifine:OptiFine:1.12.2_HD_U_I5", libraries.Get(0)["name"].AsString());
            Assert.Equal("optifine:launchwrapper-of:2.3.4", libraries.Get(1)["name"].AsString());

            Assert.True(File.Exists(Path.Combine(_gameDir, "libraries", "optifine", "OptiFine", "1.12.2_HD_U_I5", "OptiFine-1.12.2_HD_U_I5.jar")));
            Assert.Equal(
                "launchwrapper-of-content",
                File.ReadAllText(Path.Combine(_gameDir, "libraries", "optifine", "launchwrapper-of", "2.3.4", "launchwrapper-of-2.3.4.jar")));
            Assert.Equal(VersionLoader.OptiFine, DetectLoader(Path.Combine(_gameDir, "versions", newId, newId + ".json")));
            Assert.Equal("optifine.Patcher", patcher.LastRequest.MainClass);
            Assert.Equal("patched-content", File.ReadAllText(Path.Combine(_gameDir, "libraries", "optifine", "OptiFine", "1.12.2_HD_U_I5", "OptiFine-1.12.2_HD_U_I5.jar")));
        }

        [Fact]
        public async Task OptiFineWithoutTrustedSha256NeverRunsPatcher()
        {
            const string legacyMc = "1.12.2";
            SeedLegacyOptiFinePatcherInputs(legacyMc, out byte[] jar);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-no-hash.json"));
            settings.Set("download.gameSource", "officialOnly");
            var patcher = new FakeProcessorRunner();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings, patcher);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => installer.InstallAsync(VersionLoader.OptiFine, legacyMc, null, null, CancellationToken.None));

            Assert.Null(patcher.LastRequest);
            Assert.False(Directory.Exists(new GameRepo(_gameDir).VersionDir(legacyMc + "-optifine-HD_U_I5")));
            Assert.True(jar.Length > 0);
        }

        [Fact]
        public async Task OptiFineRejectsMismatchedOrSameOriginSha256Metadata()
        {
            const string legacyMc = "1.12.2";
            SeedLegacyOptiFinePatcherInputs(legacyMc, out byte[] jar);
            string wrongMetadataUrl = "https://independent-meta.example.org/wrong.sha256";
            _http.Texts[wrongMetadataUrl] = new string('0', 64);
            var wrongSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-wrong.json"));
            wrongSettings.Set("download.gameSource", "officialOnly");
            wrongSettings.Set("optifine.sha256MetadataUrl", wrongMetadataUrl);
            var patcher = new FakeProcessorRunner();
            var wrongInstaller = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, wrongSettings, patcher);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => wrongInstaller.InstallAsync(VersionLoader.OptiFine, legacyMc, null, null, CancellationToken.None));
            Assert.Null(patcher.LastRequest);

            string sameOriginUrl = "https://optifine.net/sha256.txt";
            _http.Texts[sameOriginUrl] = Sha256Hex(jar);
            var sameOriginSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-same-origin.json"));
            sameOriginSettings.Set("download.gameSource", "officialOnly");
            sameOriginSettings.Set("optifine.sha256MetadataUrl", sameOriginUrl);
            var sameOriginInstaller = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, sameOriginSettings, patcher);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => sameOriginInstaller.InstallAsync(VersionLoader.OptiFine, legacyMc, null, null, CancellationToken.None));
            Assert.Null(patcher.LastRequest);
            Assert.False(Directory.Exists(new GameRepo(_gameDir).VersionDir(legacyMc + "-optifine-HD_U_I5")));
        }

        [Fact]
        public void OptiFineVerifyInstallerSha256RejectsMissingHashAndDeletesArtifact()
        {
            string path = Path.Combine(_gameDir, "optifine-untrusted.jar");
            File.WriteAllText(path, "payload");

            Assert.Throws<InvalidDataException>(() => OptiFineInstaller.VerifyInstallerSha256(path, null));
            Assert.False(File.Exists(path));
        }

        private void SeedLegacyOptiFinePatcherInputs(string legacyMc, out byte[] jar)
        {
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(legacyMc));
            File.WriteAllText(
                repo.VersionJsonPath(legacyMc),
                "{\"id\":\"" + legacyMc + "\",\"mainClass\":\"net.minecraft.client.main.Main\",\"minecraftArguments\":\"--username ${auth_player_name}\",\"libraries\":[]}");
            string html = "<html><h2>Minecraft " + legacyMc + "</h2><table><tr class='downloadLine'>"
                + "<td class='colFile'><a href='adloadx?f=OptiFine_1.12.2_HD_U_I5.jar'>(Mirror)</a></td>"
                + "<td class='colForge'>Forge N/A</td></tr></table></html>";
            _http.Texts["https://optifine.net/downloads"] = html;
            _http.Texts["https://optifine.net/adloadx?f=OptiFine_1.12.2_HD_U_I5.jar"] =
                "<html><a href='downloadx?f=OptiFine_1.12.2_HD_U_I5.jar&amp;tkn=abc'>Download</a></html>";
            jar = BuildZip(new Dictionary<string, string> { { "optifine/OptiFineTweaker.class", "tweaker" } });
            _http.Blobs["https://optifine.net/downloadx?f=OptiFine_1.12.2_HD_U_I5.jar&tkn=abc"] = jar;
            _http.Blobs["https://optifine.net/download?f=OptiFine_1.12.2_HD_U_I5.jar"] = jar;
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        [Fact]
        public async Task ForgeInstallerRejectsCompressionRatioBombBeforeExtracting()
        {
            const string full = "1.20.1-47.2.0";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = "{\"1.20.1\":[\"" + full + "\"]}";
            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            byte[] installerJar = BuildZipWithBinary(
                new Dictionary<string, string>
                {
                    { "install_profile.json", "{\"json\":\"/version.json\"}" },
                    { "version.json", "{\"id\":\"forge\",\"mainClass\":\"cpw.mods.modlauncher.Launcher\",\"libraries\":[]}" },
                },
                "data/bomb.bin",
                new byte[8 * 1024 * 1024]);
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;
            var runner = new FakeProcessorRunner();
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, null, runner);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => installer.InstallAsync(VersionLoader.Forge, McVersion, "47.2.0", null, CancellationToken.None));

            Assert.Null(runner.LastRequest);
            Assert.False(Directory.Exists(new GameRepo(_gameDir).VersionDir(McVersion + "-forge-47.2.0")));
        }

        [Fact]
        public async Task OptiFineListUsesBmclapiMirrorWhenAvailable()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/optifine/1.20.1"] =
                "[{\"type\":\"HD_U\",\"patch\":\"I6\",\"filename\":\"OptiFine_1.20.1_HD_U_I6.jar\",\"forge\":\"47.2.0\"}]";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            List<string> versions = await installer.ListVersionsAsync(VersionLoader.OptiFine, "1.20.1", CancellationToken.None);

            Assert.Equal(new List<string> { "HD_U_I6" }, versions);
            Assert.DoesNotContain("https://optifine.net/downloads", _http.RequestedUrls);
        }

        [Fact]
        public async Task ForgeWithOptiFineBuildsChildInheritingModernForge()
        {
            string full = "1.20.1-47.2.0";
            string metadata = "{\"1.20.1\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            string embeddedRelPath = "net/minecraftforge/forge/" + full + "/forge-" + full + ".jar";
            byte[] embeddedJar = Encoding.UTF8.GetBytes("embedded-forge-jar");
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                { "install_profile.json", "{\"json\":\"/version.json\",\"processors\":[]}" },
                {
                    "version.json",
                    "{\"id\":\"forge-" + full + "\",\"type\":\"release\",\"mainClass\":\"cpw.mods.modlauncher.LaunchServiceHandler\","
                    + "\"libraries\":[{\"name\":\"net.minecraftforge:forge:" + full + "\",\"downloads\":{\"artifact\":{\"path\":\"" + embeddedRelPath + "\",\"url\":\"\",\"sha1\":\"" + FileHash.Sha1Hex(embeddedJar) + "\",\"size\":" + embeddedJar.Length + "}}}],"
                    + "\"arguments\":{\"game\":[\"--launchTarget\",\"fmlclient\"]}}"
                },
                { "maven/" + embeddedRelPath, "embedded-forge-jar" },
            });
            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            _http.Texts["https://bmclapi2.bangbang93.com/optifine/1.20.1"] =
                "[{\"type\":\"HD_U\",\"patch\":\"I6\",\"filename\":\"OptiFine_1.20.1_HD_U_I6.jar\",\"forge\":\"47.2.0\"}]";
            byte[] optiFineJar = BuildZip(new Dictionary<string, string>
            {
                { "launchwrapper-of.txt", "2.3.4\n" },
                { "launchwrapper-of-2.3.4.jar", "launchwrapper-of-content" },
            });
            string optiFineUrl = "https://bmclapi2.bangbang93.com/optifine/1.20.1/HD_U/I6";
            _http.Blobs[optiFineUrl] = optiFineJar;

            var patcher = new FakeProcessorRunner();
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-forge.json"));
            settings.Set("optifine.sha256MetadataUrl", "https://checksums.example.com/{fileName}");
            string optiFineSha256;
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                optiFineSha256 = BitConverter.ToString(sha256.ComputeHash(optiFineJar)).Replace("-", "").ToLowerInvariant();
            }
            _http.Texts["https://checksums.example.com/OptiFine_1.20.1_HD_U_I6.jar"] = optiFineSha256;
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings, patcher);

            string combinedId = await installer.InstallAsync(VersionLoader.Forge, McVersion, null, "My Forge OptiFine", null, CancellationToken.None, withOptiFine: true);

            Assert.Equal("My Forge OptiFine", combinedId);
            var repo = new GameRepo(_gameDir);
            string combinedPath = repo.VersionJsonPath(combinedId);
            var combinedJson = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(combinedPath));
            Assert.Equal(McVersion, combinedJson["inheritsFrom"].AsString());
            Assert.Equal("cpw.mods.modlauncher.LaunchServiceHandler", combinedJson["mainClass"].AsString());
            Assert.Equal(VersionLoader.Forge, DetectLoader(combinedPath));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir(combinedId), "mods", "OptiFine_1.20.1_HD_U_I6.jar")));
            Assert.Null(patcher.LastRequest);
        }

        [Fact]
        public async Task LiteLoaderInstallsStandaloneAndOnTopOfForge()
        {
            string legacyMc = "1.12.2";
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(legacyMc));
            File.WriteAllText(
                repo.VersionJsonPath(legacyMc),
                "{\"id\":\"" + legacyMc + "\",\"mainClass\":\"net.minecraft.client.main.Main\",\"minecraftArguments\":\"--username ${auth_player_name}\",\"libraries\":[]}");

            _http.Texts["https://bmclapi2.bangbang93.com/liteloader/list"] =
                "[{\"mcversion\":\"1.12.2\",\"type\":\"RELEASE\",\"version\":\"1.12.2\",\"build\":{\"version\":\"1.12.2\",\"tweakClass\":\"com.mumfrey.liteloader.launch.LiteLoaderTweaker\",\"libraries\":[{\"name\":\"net.minecraft:launchwrapper:1.12\"},{\"name\":\"org.ow2.asm:asm-all:5.2\"}]}}]";
            _http.Blobs["https://bmclapi2.bangbang93.com/liteloader/download?version=1.12.2"] = Encoding.UTF8.GetBytes("liteloader-jar");
            _http.Blobs["https://libraries.minecraft.net/net/minecraft/launchwrapper/1.12/launchwrapper-1.12.jar"] = Encoding.UTF8.GetBytes("launchwrapper-jar");
            _http.Blobs["https://libraries.minecraft.net/org/ow2/asm/asm-all/5.2/asm-all-5.2.jar"] = Encoding.UTF8.GetBytes("asm-all-jar");

            string full = legacyMc + "-14.23.5.2860";
            string metadata = "{\"" + legacyMc + "\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            string universalEntry = "forge-" + full + "-universal.jar";
            string installPath = "net/minecraftforge/forge/" + full + "/forge-" + full + ".jar";
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"versionInfo\":{\"id\":\"forge\",\"mainClass\":\"net.minecraftforge.fml.common.launcher.FMLTweaker\","
                    + "\"libraries\":[{\"name\":\"net.minecraftforge:forge:" + full + "\",\"url\":\"https://maven.minecraftforge.net/\"}],"
                    + "\"minecraftArguments\":\"--username ${auth_player_name} --tweakClass net.minecraftforge.fml.common.launcher.FMLTweaker\"},"
                    + "\"install\":{\"filePath\":\"" + universalEntry + "\",\"path\":\"" + installPath + "\"}}"
                },
                { universalEntry, "universal-jar-content" },
            });
            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo> details =
                await installer.ListVersionDetailsAsync(VersionLoader.LiteLoader, legacyMc, CancellationToken.None);
            Assert.Single(details);
            Assert.True(details[0].IsStable);

            string standaloneId = await installer.InstallAsync(VersionLoader.LiteLoader, legacyMc, null, null, CancellationToken.None);
            Assert.Equal(legacyMc + "-liteloader-1.12.2", standaloneId);
            Assert.Equal(VersionLoader.LiteLoader, DetectLoader(repo.VersionJsonPath(standaloneId)));
            VersionInfo standalone = VersionInfo.Load(repo.VersionsDir, standaloneId);
            Assert.Equal("net.minecraft.launchwrapper.Launch", standalone.MainClass);
            Assert.Contains("com.mumfrey.liteloader.launch.LiteLoaderTweaker", standalone.LegacyArguments);

            string comboId = await installer.InstallAsync(
                VersionLoader.Forge,
                legacyMc,
                "14.23.5.2860",
                null,
                null,
                CancellationToken.None,
                checkpoint: null,
                allowExisting: false,
                options: new MoonLauncher.Core.Game.Loaders.LoaderInstallOptions { WithLiteLoader = true });
            Assert.Equal(legacyMc + "-forge-14.23.5.2860-liteloader-1.12.2", comboId);
            Assert.Equal(VersionLoader.Forge, DetectLoader(repo.VersionJsonPath(comboId)));
            VersionInfo combo = VersionInfo.Load(repo.VersionsDir, comboId);
            Assert.Equal("net.minecraftforge.fml.common.launcher.FMLTweaker", combo.MainClass);
            Assert.Contains("com.mumfrey.liteloader.launch.LiteLoaderTweaker", combo.LegacyArguments);
        }

        [Fact]
        public async Task FabricWithOptiFineOnModernMcInstallsOptiFineAndOptiFabricMods()
        {
            _http.Texts["https://bmclapi2.bangbang93.com/optifine/1.20.1"] =
                "[{\"type\":\"HD_U\",\"patch\":\"I6\",\"filename\":\"OptiFine_1.20.1_HD_U_I6.jar\",\"forge\":\"47.2.0\"}]";
            byte[] optiFineJar = Encoding.UTF8.GetBytes("optifine-mod-jar");
            _http.Blobs["https://bmclapi2.bangbang93.com/optifine/1.20.1/HD_U/I6"] = optiFineJar;
            byte[] optiFabricBytes = Encoding.UTF8.GetBytes("optifabric-mod-jar");
            string optiFabricApi = "https://api.modrinth.com/v2/project/optifabric/version?game_versions=%5B%221.20.1%22%5D&loaders=%5B%22fabric%22%5D";
            _http.Texts[optiFabricApi] = "[{\"files\":[{\"filename\":\"optifabric-1.14.3.jar\",\"url\":\"https://cdn.modrinth.com/optifabric.jar\",\"hashes\":{\"sha1\":\"" + FileHash.Sha1Hex(optiFabricBytes) + "\"},\"size\":" + optiFabricBytes.Length + "}]}]";
            _http.Blobs["https://cdn.modrinth.com/optifabric.jar"] = optiFabricBytes;

            _http.Texts["https://bmclapi2.bangbang93.com/fabric-meta/v2/versions/loader/1.20.1"] =
                "[{\"loader\":{\"version\":\"0.15.0\",\"stable\":true}}]";
            _http.Texts["https://bmclapi2.bangbang93.com/fabric-meta/v2/versions/loader/1.20.1/0.15.0/profile/json"] =
                "{\"id\":\"fabric-1.20.1\",\"inheritsFrom\":\"1.20.1\",\"mainClass\":\"net.fabricmc.loader.impl.launch.knot.KnotClient\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\",\"url\":\"https://maven.fabricmc.net/\"}]}";
            byte[] loaderBytes = Encoding.UTF8.GetBytes("fabric-loader-jar");
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/net/fabricmc/fabric-loader/0.15.0/fabric-loader-0.15.0.jar"] = loaderBytes;
            _http.Blobs["https://maven.fabricmc.net/net/fabricmc/fabric-loader/0.15.0/fabric-loader-0.15.0.jar"] = loaderBytes;

            var optiFineSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-fabric.json"));
            optiFineSettings.Set("optifine.sha256MetadataUrl", "https://checksums.example.com/{fileName}");
            string optiFineSha256;
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                optiFineSha256 = BitConverter.ToString(sha256.ComputeHash(optiFineJar)).Replace("-", "").ToLowerInvariant();
            }
            _http.Texts["https://checksums.example.com/OptiFine_1.20.1_HD_U_I6.jar"] = optiFineSha256;
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, optiFineSettings);
            string id = await installer.InstallAsync(
                VersionLoader.Fabric,
                McVersion,
                null,
                null,
                null,
                CancellationToken.None,
                checkpoint: null,
                allowExisting: false,
                options: new MoonLauncher.Core.Game.Loaders.LoaderInstallOptions { WithOptiFine = true });

            var repo = new GameRepo(_gameDir);
            Assert.Equal(VersionLoader.Fabric, DetectLoader(repo.VersionJsonPath(id)));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir(id), "mods", "OptiFine_1.20.1_HD_U_I6.jar")));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir(id), "mods", "optifabric-1.14.3.jar")));
        }

        [Fact]
        public async Task ForgeWithOptiFineAppendsTweakToLegacyArguments()
        {
            string legacyMc = "1.12.2";
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(legacyMc));
            File.WriteAllText(
                repo.VersionJsonPath(legacyMc),
                "{\"id\":\"" + legacyMc + "\",\"mainClass\":\"net.minecraft.client.main.Main\",\"minecraftArguments\":\"--username ${auth_player_name}\",\"libraries\":[]}");
            string full = legacyMc + "-14.23.5.2860";
            string metadata = "{\"" + legacyMc + "\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;
            string universalEntry = "forge-" + full + "-universal.jar";
            string installPath = "net/minecraftforge/forge/" + full + "/forge-" + full + ".jar";
            byte[] installerJar = BuildZip(new Dictionary<string, string>
            {
                {
                    "install_profile.json",
                    "{\"versionInfo\":{\"id\":\"forge\",\"mainClass\":\"net.minecraftforge.fml.common.launcher.FMLTweaker\","
                    + "\"libraries\":[{\"name\":\"net.minecraftforge:forge:" + full + "\",\"url\":\"https://maven.minecraftforge.net/\"}],"
                    + "\"minecraftArguments\":\"--username ${auth_player_name} --tweakClass net.minecraftforge.fml.common.launcher.FMLTweaker\"},"
                    + "\"install\":{\"filePath\":\"" + universalEntry + "\",\"path\":\"" + installPath + "\"}}"
                },
                { universalEntry, "universal-jar-content" },
            });
            string installerUrlPath = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath + ".sha1"] = FileHash.Sha1Hex(installerJar);
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + installerUrlPath] = installerJar;

            _http.Texts["https://bmclapi2.bangbang93.com/optifine/" + legacyMc] =
                "[{\"type\":\"HD_U\",\"patch\":\"I5\",\"filename\":\"OptiFine_1.12.2_HD_U_I5.jar\",\"forge\":\"14.23.5.2860\"}]";
            byte[] optiFineJar = BuildZip(new Dictionary<string, string>
            {
                { "META-INF/MANIFEST.MF", "Manifest-Version: 1.0\r\nTweakClass: optifine.OptiFineForgeTweaker\r\nTweakOrder: -1000\r\n\r\n" },
                { "launchwrapper-of.txt", "2.3.4\n" },
                { "launchwrapper-of-2.3.4.jar", "launchwrapper-of-content" },
            });
            _http.Blobs["https://bmclapi2.bangbang93.com/optifine/1.12.2/HD_U/I5"] = optiFineJar;

            var patcher = new FakeProcessorRunner();
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_gameDir, "optifine-legacy-forge.json"));
            settings.Set("optifine.sha256MetadataUrl", "https://independent-meta.example.org/forge-optifine-sha256.json");
            _http.Texts["https://independent-meta.example.org/forge-optifine-sha256.json"] = Sha256Hex(optiFineJar);
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, settings, patcher);

            string combinedId = await installer.InstallAsync(VersionLoader.Forge, legacyMc, "14.23.5.2860", null, null, CancellationToken.None, withOptiFine: true);

            string forgeId = legacyMc + "-forge-14.23.5.2860";
            Assert.Equal(forgeId + "-optifine-HD_U_I5", combinedId);
            VersionInfo merged = VersionInfo.Load(repo.VersionsDir, combinedId);
            Assert.Equal("net.minecraftforge.fml.common.launcher.FMLTweaker", merged.MainClass);
            Assert.Equal(
                "--username ${auth_player_name} --tweakClass net.minecraftforge.fml.common.launcher.FMLTweaker --tweakClass optifine.OptiFineForgeTweaker",
                merged.LegacyArguments);
            Assert.Equal(VersionLoader.Forge, DetectLoader(repo.VersionJsonPath(combinedId)));
        }

        [Fact]
        public async Task OptiFineDetectsDownloadsPageLayoutChange()
        {
            _http.Texts["https://optifine.net/downloads"] = "<html><h2>Minecraft 1.12.2</h2><p>no rows here</p></html>";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => installer.ListVersionsAsync(VersionLoader.OptiFine, "1.12.2", CancellationToken.None));
        }

        [Fact]
        public async Task LoaderInstallRepairsExistingVanillaJsonWithoutClientJar()
        {
            string versionDir = Path.Combine(_gameDir, "versions", McVersion);
            Directory.CreateDirectory(versionDir);
            File.WriteAllText(Path.Combine(versionDir, McVersion + ".json"), _http.Texts[VersionJsonOfficial]);
            File.WriteAllText(Path.Combine(versionDir, GameRepo.InstallingMarker), string.Empty);
            _http.Texts["https://meta.quiltmc.org/v3/versions/loader/" + McVersion] = "[{\"loader\":{\"version\":\"0.26.0\"}}]";
            _http.Texts["https://meta.quiltmc.org/v3/versions/loader/" + McVersion + "/0.26.0/profile/json"] =
                "{\"id\":\"quilt-loader\",\"inheritsFrom\":\"" + McVersion + "\",\"mainClass\":\"org.quiltmc.loader.impl.launch.knot.KnotClient\",\"libraries\":[]}";

            await new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir).InstallAsync(
                VersionLoader.Quilt, McVersion, null, null, CancellationToken.None);

            Assert.Equal("vanilla-client-jar", File.ReadAllText(Path.Combine(versionDir, McVersion + ".jar")));
            Assert.False(File.Exists(Path.Combine(versionDir, GameRepo.InstallingMarker)));
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"error\":\"mirror unavailable\"}")]
        [InlineData("not json")]
        [InlineData("{\"id\":\"quilt-loader\"}")]
        public async Task QuiltInvalidMirrorProfileFallsBackToOfficial(string mirrorPayload)
        {
            string mirrorProfileUrl = "https://bmclapi2.bangbang93.com/quilt-meta/v3/versions/loader/" + McVersion + "/0.26.0/profile/json";
            string officialProfileUrl = "https://meta.quiltmc.org/v3/versions/loader/" + McVersion + "/0.26.0/profile/json";
            _http.Texts["https://bmclapi2.bangbang93.com/quilt-meta/v3/versions/loader/" + McVersion] = "[{\"loader\":{\"version\":\"0.26.0\"}}]";
            _http.Texts[mirrorProfileUrl] = mirrorPayload;
            _http.Texts[officialProfileUrl] = "{\"id\":\"quilt-loader\",\"inheritsFrom\":\"" + McVersion + "\",\"mainClass\":\"org.quiltmc.loader.impl.launch.knot.KnotClient\",\"libraries\":[]}";

            await new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir).InstallAsync(
                VersionLoader.Quilt, McVersion, null, null, CancellationToken.None);

            Assert.Contains(mirrorProfileUrl, _http.RequestedUrls);
            Assert.Contains(officialProfileUrl, _http.RequestedUrls);
            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", McVersion + "-quilt-0.26.0", McVersion + "-quilt-0.26.0.json")));
        }

        [Fact]
        public async Task LoaderInstallRepairsSameLengthWrongHashVanillaClientJar()
        {
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(McVersion));
            File.WriteAllText(repo.VersionJsonPath(McVersion), _http.Texts[VersionJsonOfficial]);
            byte[] expected = _http.Blobs[ClientOfficial];
            File.WriteAllBytes(repo.VersionJarPath(McVersion), new byte[expected.Length]);
            File.WriteAllText(Path.Combine(repo.VersionDir(McVersion), GameRepo.CompletionMarker), string.Empty);
            _http.Texts["https://bmclapi2.bangbang93.com/quilt-meta/v3/versions/loader/" + McVersion] = "[{\"loader\":{\"version\":\"0.26.0\"}}]";
            _http.Texts["https://bmclapi2.bangbang93.com/quilt-meta/v3/versions/loader/" + McVersion + "/0.26.0/profile/json"] =
                "{\"id\":\"quilt-loader\",\"inheritsFrom\":\"" + McVersion + "\",\"mainClass\":\"org.quiltmc.loader.impl.launch.knot.KnotClient\",\"libraries\":[]}";

            await new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir).InstallAsync(
                VersionLoader.Quilt, McVersion, null, null, CancellationToken.None);

            Assert.Equal(expected, File.ReadAllBytes(repo.VersionJarPath(McVersion)));
        }

        [Fact]
        public void LoaderDownloadWaitRestoresLatestInstallerStage()
        {
            var reports = new List<InstallProgress>();
            var context = new LoaderInstallContext(
                _http, _downloader, _fileDownloader, null, new GameRepo(_gameDir), McVersion, null,
                new InstallProgressRecorder(reports), CancellationToken.None);
            context.Report(L.Loaders.StageInstaller, 0.2);

            context.Options.OnOfflineWaitChanged(true);
            context.Options.OnOfflineWaitChanged(false);

            Assert.Equal(3, reports.Count);
            Assert.Equal(L.Loaders.StageInstaller, reports[0].Stage);
            Assert.Equal(L.Game.StageWaitingNetwork, reports[1].Stage);
            Assert.Equal(L.Loaders.StageInstaller, reports[2].Stage);
            Assert.Equal(0.2, reports[2].Ratio);
        }

        [Fact]
        public async Task ConsensusDownloadPreservesOfflineWaitCallback()
        {
            string full = "1.20.1-47.2.0";
            string metadataUrl = "https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json";
            _http.Texts[metadataUrl] = "{\"1.20.1\":[\"" + full + "\"]}";
            byte[] installerJar = MinimalForgeInstallerJar("cpw.mods.modlauncher.Launcher");
            string rel = "net/minecraftforge/forge/" + full + "/forge-" + full + "-installer.jar";
            string mirrorJarUrl = "https://bmclapi2.bangbang93.com/maven/" + rel;
            _http.Blobs[mirrorJarUrl] = installerJar;
            _http.Blobs["https://maven.minecraftforge.net/" + rel] = installerJar;
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(McVersion));
            File.WriteAllText(repo.VersionJsonPath(McVersion), _http.Texts[VersionJsonOfficial]);
            var http = new TimeoutOnceHttpClient(_http, mirrorJarUrl);
            var waits = new List<bool>();
            var context = new LoaderInstallContext(
                http, _downloader, new Downloader(http, null), null, repo, McVersion, "47.2.0", null, CancellationToken.None);
            context.Options.OfflineWait = (error, cancellationToken) => Task.CompletedTask;
            context.Options.OnOfflineWaitChanged = waits.Add;

            await new ForgeInstaller().InstallAsync(context);

            Assert.Equal(new[] { true, false }, waits);
            Assert.True(File.Exists(repo.VersionJsonPath(McVersion + "-forge-47.2.0")));
        }

        private sealed class InstallProgressRecorder : IProgress<InstallProgress>
        {
            private readonly List<InstallProgress> _reports;

            public InstallProgressRecorder(List<InstallProgress> reports)
            {
                _reports = reports;
            }

            public void Report(InstallProgress value)
            {
                _reports.Add(value);
            }
        }

        private sealed class TimeoutOnceHttpClient : StatusFailHttpClient
        {
            private readonly string _timeoutUrl;
            private int _remainingTimeouts = 1;

            public TimeoutOnceHttpClient(IHttpClient inner, string timeoutUrl)
                : base(inner, null)
            {
                _timeoutUrl = timeoutUrl;
            }

            public override Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                if (string.Equals(url, _timeoutUrl, StringComparison.OrdinalIgnoreCase)
                    && Interlocked.Exchange(ref _remainingTimeouts, 0) == 1)
                {
                    throw new TimeoutException();
                }

                return base.OpenRangeStreamAsync(url, from, to, cancellationToken);
            }
        }

        [Fact]
        public async Task InstallServiceAllowExistingRepairsCustomLoaderTarget()
        {
            string customId = McVersion + " Fabric";
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(McVersion));
            File.WriteAllText(repo.VersionJsonPath(McVersion), _http.Texts[VersionJsonOfficial]);
            File.WriteAllText(repo.VersionJarPath(McVersion), "VANILLA-CLIENT-JAR");
            File.WriteAllText(Path.Combine(repo.VersionDir(McVersion), GameRepo.CompletionMarker), string.Empty);
            Directory.CreateDirectory(repo.VersionDir(customId));
            File.WriteAllText(repo.VersionJsonPath(customId), "{\"id\":\"" + customId + "\",\"inheritsFrom\":\"" + McVersion + "\"}");
            _http.Texts["https://meta.fabricmc.net/v2/versions/loader/" + McVersion] = "[{\"loader\":{\"version\":\"0.16.0\"}}]";
            byte[] loaderJar = Encoding.UTF8.GetBytes("fabric-loader-jar");
            string libPath = "net/fabricmc/fabric-loader/0.16.0/fabric-loader-0.16.0.jar";
            string profile = "{\"id\":\"fabric-loader-0.16.0-1.20.1\",\"inheritsFrom\":\"" + McVersion + "\","
                + "\"mainClass\":\"net.fabricmc.loader.impl.launch.knot.KnotClient\","
                + "\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\",\"downloads\":{\"artifact\":{\"path\":\"" + libPath + "\",\"url\":\"https://maven.fabricmc.net/" + libPath + "\",\"sha1\":\"" + FileHash.Sha1Hex(loaderJar) + "\",\"size\":" + loaderJar.Length + "}}}],"
                + "\"arguments\":{\"jvm\":[],\"game\":[]}}";
            _http.Texts["https://meta.fabricmc.net/v2/versions/loader/" + McVersion + "/0.16.0/profile/json"] = profile;
            _http.Blobs["https://bmclapi2.bangbang93.com/maven/" + libPath] = loaderJar;
            _http.Blobs["https://maven.fabricmc.net/" + libPath] = loaderJar;
            string localLib = Path.Combine(_gameDir, "libraries", libPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(localLib));
            File.WriteAllText(localLib, "FABRIC-LOADER-JAR");
            Assert.Equal(loaderJar.Length, new FileInfo(localLib).Length);
            Assert.Equal("vanilla-client-jar".Length, new FileInfo(repo.VersionJarPath(McVersion)).Length);
            var service = new InstallService(_http, _downloader, _fileDownloader, _gameDir, null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                VersionLoader.Fabric, McVersion, "0.16.0", customId, null, CancellationToken.None));
            string installedId = await service.InstallAsync(
                VersionLoader.Fabric, McVersion, "0.16.0", customId, null, CancellationToken.None, null, true);

            Assert.Equal(customId, installedId);
            Assert.Equal("vanilla-client-jar", File.ReadAllText(repo.VersionJarPath(McVersion)));
            Assert.Equal("fabric-loader-jar", File.ReadAllText(localLib));
            Assert.Equal(customId, MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(repo.VersionJsonPath(customId)))["id"].AsString());
            Assert.True(File.Exists(Path.Combine(repo.VersionDir(customId), GameRepo.CompletionMarker)));
            Assert.False(File.Exists(Path.Combine(repo.VersionDir(customId), GameRepo.InstallingMarker)));
        }

        [Fact]
        public async Task LoaderContextRejectsExistingExplicitCustomTarget()
        {
            var repo = new GameRepo(_gameDir);
            Directory.CreateDirectory(repo.VersionDir(McVersion));
            File.WriteAllText(repo.VersionJsonPath(McVersion), _http.Texts[VersionJsonOfficial]);
            Directory.CreateDirectory(repo.VersionDir("Existing"));
            File.WriteAllText(repo.VersionJsonPath("Existing"), "{\"id\":\"Existing\"}");
            var context = new LoaderInstallContext(
                _http, _downloader, _fileDownloader, null, repo, McVersion, null, null, CancellationToken.None)
            {
                CustomVersionId = "Existing",
                NewVersionId = "automatic-name",
            };

            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                context.WriteVersionJsonAsync(MoonLauncher.Core.Json.JNode.CreateObject()));

            Assert.Equal(string.Format(L.Game.VersionAlreadyExists, "Existing"), error.Message);
            Assert.Equal("{\"id\":\"Existing\"}", File.ReadAllText(repo.VersionJsonPath("Existing")));
        }

        [Fact]
        public async Task VanillaLoaderIsRejected()
        {
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            await Assert.ThrowsAsync<NotSupportedException>(
                () => installer.InstallAsync(VersionLoader.Vanilla, McVersion, null, null, CancellationToken.None));
        }

        private static VersionLoader DetectLoader(string versionJsonPath)
        {
            string versionsDir = Path.GetDirectoryName(Path.GetDirectoryName(versionJsonPath));
            var json = MoonLauncher.Core.Json.JNode.Parse(File.ReadAllText(versionJsonPath));
            return typeof(GameRepo)
                .GetMethod("DetectLoader", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                .Invoke(null, new object[] { json, versionsDir }) is VersionLoader loader ? loader : VersionLoader.Vanilla;
        }

        private sealed class FakeProcessorRunner : IProcessorRunner
        {
            public ProcessorRequest LastRequest { get; private set; }

            public string ClientDataContent { get; private set; }

            public Task RunAsync(LoaderInstallContext context, ProcessorRequest request)
            {
                LastRequest = request;
                if (request.MainClass == "example.Processor")
                {
                    ClientDataContent = File.ReadAllText(request.Arguments[0]);
                }

                string output = request.Arguments[request.Arguments.Count - 1];
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllText(output, "patched-content");
                return Task.CompletedTask;
            }
        }

        private static byte[] BuildZipWithBinary(Dictionary<string, string> entries, string binaryName, byte[] binary)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    foreach (var pair in entries)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(pair.Key);
                        using (var writer = new StreamWriter(entry.Open(), Encoding.UTF8))
                        {
                            writer.Write(pair.Value);
                        }
                    }

                    ZipArchiveEntry binaryEntry = zip.CreateEntry(binaryName);
                    using (var output = binaryEntry.Open())
                    {
                        output.Write(binary, 0, binary.Length);
                    }
                }

                return stream.ToArray();
            }
        }

        private static byte[] BuildZip(Dictionary<string, string> entries)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    foreach (var pair in entries)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(pair.Key);
                        using (var writer = new StreamWriter(entry.Open(), Encoding.UTF8))
                        {
                            writer.Write(pair.Value);
                        }
                    }
                }

                return stream.ToArray();
            }
        }
    }
}
