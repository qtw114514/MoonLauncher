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
            string metadata = "{\"versions\":[\"1.20.1-47.1.0\",\"" + full + "\"]}";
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
            Assert.Equal(new List<string> { "47.1.0", bare }, versions);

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
            string metadata = "{\"versions\":[\"" + full + "\"]}";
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
        public async Task ForgeRejectsInstallWhenSha1SidecarUnavailable()
        {
            string full = "1.20.1-47.1.0";
            string metadata = "{\"versions\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.json"] = metadata;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            var error = await Assert.ThrowsAsync<IOException>(
                () => installer.InstallAsync(VersionLoader.Forge, McVersion, "47.1.0", null, CancellationToken.None));
            Assert.Contains(L.Loaders.InstallerChecksumUnavailable, error.Message);
        }

        [Fact]
        public async Task ForgeRunsClientProcessorWithLibrariesClientDataAndVerifiedOutput()
        {
            string full = "1.20.1-47.2.0";
            string metadata = "{\"versions\":[\"" + full + "\"]}";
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
        public async Task NeoForgeMapsMcVersionToMavenVersions()
        {
            string metadata = "{\"versions\":[\"1.20.1-47.1.106\",\"20.6.1\",\"21.0.2\",\"21.1.5\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.json"] = metadata;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            Assert.Equal(new List<string> { "21.1.5" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.21.1", CancellationToken.None));
            Assert.Equal(new List<string> { "20.6.1" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.20.6", CancellationToken.None));
            Assert.Equal(new List<string> { "47.1.106" }, await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.20.1", CancellationToken.None));
            Assert.Empty(await installer.ListVersionsAsync(VersionLoader.NeoForge, "1.19.2", CancellationToken.None));
        }

        [Fact]
        public async Task NeoForgeInstallUsesNeoforgeArtifactPath()
        {
            string full = "21.1.5";
            string metadata = "{\"versions\":[\"" + full + "\"]}";
            _http.Texts["https://bmclapi2.bangbang93.com/maven/net/neoforged/neoforge/maven-metadata.json"] = metadata;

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
        public async Task QuiltInstallParsesWrappedLoaderList()
        {
            _http.Texts["https://v1.quiltmc.org/api/loader/" + McVersion] = "{\"loaders\":[{\"version\":\"0.26.0\"},{\"loader\":{\"version\":\"0.25.0\"}}]}";

            string profile = "{\"id\":\"quilt-loader\",\"inheritsFrom\":\"" + McVersion + "\","
                + "\"mainClass\":\"org.quiltmc.loader.impl.launch.knot.KnotClient\",\"libraries\":[],\"arguments\":{\"jvm\":[],\"game\":[]}}";
            _http.Texts["https://v1.quiltmc.org/api/loader/" + McVersion + "/0.26.0/profile/json"] = profile;

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);
            Assert.Equal(new List<string> { "0.26.0", "0.25.0" }, await installer.ListVersionsAsync(VersionLoader.Quilt, McVersion, CancellationToken.None));

            await installer.InstallAsync(VersionLoader.Quilt, McVersion, null, null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(_gameDir, "versions", McVersion + "-quilt-0.26.0", McVersion + "-quilt-0.26.0.json")));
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
            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir, null, patcher);
            Assert.Equal(new List<string> { "HD_U_I5" }, await installer.ListVersionsAsync(VersionLoader.OptiFine, legacyMc, CancellationToken.None));

            await installer.InstallAsync(VersionLoader.OptiFine, legacyMc, null, null, CancellationToken.None);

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
        public async Task OptiFineDetectsDownloadsPageLayoutChange()
        {
            _http.Texts["https://optifine.net/downloads"] = "<html><h2>Minecraft 1.12.2</h2><p>no rows here</p></html>";

            var installer = new LoaderInstaller(_http, _downloader, _fileDownloader, _gameDir);

            await Assert.ThrowsAsync<InvalidDataException>(
                () => installer.ListVersionsAsync(VersionLoader.OptiFine, "1.12.2", CancellationToken.None));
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
