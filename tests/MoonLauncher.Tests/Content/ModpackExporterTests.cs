using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ModpackExporterTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();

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

        private string NewGameDirWithFiles(out byte[] modBytes, out string sha1)
        {
            string gameDir = Path.Combine(_dir, "game-" + Guid.NewGuid().ToString("N"));
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);

            modBytes = Encoding.UTF8.GetBytes("sodium jar content");
            sha1 = ContentTestFiles.Sha1Hex(modBytes);
            Directory.CreateDirectory(Path.Combine(gameDir, "mods"));
            File.WriteAllBytes(Path.Combine(gameDir, "mods", "sodium.jar"), modBytes);
            Directory.CreateDirectory(Path.Combine(gameDir, "resourcepacks"));
            File.WriteAllBytes(Path.Combine(gameDir, "resourcepacks", "pack.zip"), Encoding.UTF8.GetBytes("rp"));
            Directory.CreateDirectory(Path.Combine(gameDir, "config"));
            File.WriteAllText(Path.Combine(gameDir, "config", "test.cfg"), "cfg=1");
            return gameDir;
        }

        private static ModpackInfo NewInfo()
        {
            return new ModpackInfo
            {
                Name = "导出测试",
                Version = "1.0.0",
                Summary = "s",
                McVersion = "1.20.1",
                Loader = VersionLoader.Vanilla,
            };
        }

        [Fact]
        public async Task ExportWritesMrpackWithReferencesAndOverrides()
        {
            byte[] modBytes;
            string sha1;
            string gameDir = NewGameDirWithFiles(out modBytes, out sha1);
            var repo = new GameRepo(gameDir);

            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.modrinth.com/v2/version_files"] = JNode.Parse(
                "{\"" + sha1 + "\":{\"files\":[{\"hashes\":{\"sha1\":\"" + sha1 + "\"},"
                + "\"url\":\"https://cdn.test/sodium.jar\"}]}}");
            var exporter = new ModpackExporter(repo, new ModrinthProvider(fake), null);

            string output = Path.Combine(_dir, "out.mrpack");
            MrpackExportResult result = await exporter.ExportMrpackAsync(
                "1.20.1", NewInfo(), output, null, CancellationToken.None);

            Assert.Equal(1, result.ReferencedFiles);
            Assert.Equal(2, result.OverriddenFiles);
            Assert.True(File.Exists(output));

            using (var zip = System.IO.Compression.ZipFile.OpenRead(output))
            {
                Assert.NotNull(zip.GetEntry("modrinth.index.json"));
                Assert.NotNull(zip.GetEntry("overrides/config/test.cfg"));
                Assert.NotNull(zip.GetEntry("overrides/resourcepacks/pack.zip"));
                Assert.Null(zip.GetEntry("overrides/mods/sodium.jar"));

                string indexText;
                using (var reader = new StreamReader(zip.GetEntry("modrinth.index.json").Open()))
                {
                    indexText = reader.ReadToEnd();
                }

                JNode index = JNode.Parse(indexText);
                Assert.Equal("minecraft", index["game"].AsString());
                Assert.Equal("导出测试", index["name"].AsString());
                Assert.Equal("1.20.1", index["dependencies"]["minecraft"].AsString());
                Assert.Equal(1, index["dependencies"].Count);

                JNode files = index["files"];
                Assert.Equal(1, files.Count);
                Assert.Equal("mods/sodium.jar", files.Get(0)["path"].AsString());
                Assert.Equal(sha1, files.Get(0)["hashes"]["sha1"].AsString());
                Assert.Equal("https://cdn.test/sodium.jar", files.Get(0)["downloads"].Get(0).AsString());
                Assert.Equal(modBytes.Length, (long)files.Get(0)["fileSize"].AsNumber());
            }
        }

        [Fact]
        public async Task OfflineExportPutsEverythingIntoOverrides()
        {
            byte[] modBytes;
            string sha1;
            string gameDir = NewGameDirWithFiles(out modBytes, out sha1);
            var repo = new GameRepo(gameDir);

            // 无 PostResponses：哈希查询失败，导出不应中断
            var exporter = new ModpackExporter(repo, new ModrinthProvider(new FakeHttpClient()), null);

            string output = Path.Combine(_dir, "offline.mrpack");
            MrpackExportResult result = await exporter.ExportMrpackAsync(
                "1.20.1", NewInfo(), output, null, CancellationToken.None);

            Assert.Equal(0, result.ReferencedFiles);
            Assert.Equal(3, result.OverriddenFiles);

            using (var zip = System.IO.Compression.ZipFile.OpenRead(output))
            {
                JNode index;
                using (var reader = new StreamReader(zip.GetEntry("modrinth.index.json").Open()))
                {
                    index = JNode.Parse(reader.ReadToEnd());
                }

                Assert.Equal(0, index["files"].Count);
                Assert.NotNull(zip.GetEntry("overrides/mods/sodium.jar"));
            }
        }

        [Theory]
        [InlineData(VersionLoader.Forge, "forge", "47.2.0", ",\"inheritsFrom\":\"1.20.1\",\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.2.0\"}]")]
        [InlineData(VersionLoader.Forge, "forge", "47.2.0", ",\"inheritsFrom\":\"1.20.1\",\"arguments\":{\"game\":[\"--fml.forgeVersion\",\"47.2.0\"]},\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.1.0\"}]")]
        [InlineData(VersionLoader.NeoForge, "neoforge", "20.2.88", ",\"inheritsFrom\":\"1.20.1\",\"arguments\":{\"game\":[\"--fml.neoForgeVersion\",\"20.2.88\"]},\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]")]
        [InlineData(VersionLoader.NeoForge, "neoforge", "47.1.106", ",\"inheritsFrom\":\"1.20.1\",\"arguments\":{\"game\":[\"--fml.forgeVersion\",\"47.1.106\"]},\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]")]
        public async Task ExportUsesInstalledArgumentsAndNormalizedMavenVersion(
            VersionLoader loader, string dependencyKey, string expectedVersion, string extraJson)
        {
            string gameDir = Path.Combine(_dir, "loader-" + Guid.NewGuid().ToString("N"));
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(repo, "loader-target", extraJson);
            var exporter = new ModpackExporter(repo, new ModrinthProvider(new FakeHttpClient()), null);
            var info = new ModpackInfo
            {
                Name = "Loader Pack",
                Version = "1.0.0",
                McVersion = "1.20.1",
                Loader = loader,
            };
            string output = Path.Combine(_dir, dependencyKey + "-" + Guid.NewGuid().ToString("N") + ".mrpack");

            await exporter.ExportMrpackAsync("loader-target", info, output, null, CancellationToken.None);

            using (var zip = System.IO.Compression.ZipFile.OpenRead(output))
            using (var reader = new StreamReader(zip.GetEntry("modrinth.index.json").Open()))
            {
                JNode index = JNode.Parse(reader.ReadToEnd());
                Assert.Equal(expectedVersion, index["dependencies"][dependencyKey].AsString());
            }
        }

        [Fact]
        public async Task ExportResolvesLoaderVersionAndIncludesIsolatedShaderpacks()
        {
            string gameDir = Path.Combine(_dir, "game-isolated");
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(
                repo,
                "1.20.1-fabric",
                ",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.9\"}]");

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "iso-export.json"));
            settings.Set("launch.isolation", "all");

            string instanceDir = repo.VersionDir("1.20.1-fabric");
            Directory.CreateDirectory(Path.Combine(instanceDir, "shaderpacks"));
            Directory.CreateDirectory(Path.Combine(instanceDir, "resourcepacks"));
            File.WriteAllBytes(Path.Combine(instanceDir, "shaderpacks", "complementary.zip"), Encoding.UTF8.GetBytes("shader"));
            File.WriteAllBytes(Path.Combine(instanceDir, "resourcepacks", "rp.zip"), Encoding.UTF8.GetBytes("rp"));

            var exporter = new ModpackExporter(repo, new ModrinthProvider(new FakeHttpClient()), settings);
            var info = new ModpackInfo
            {
                Name = "Fabric Pack",
                Version = "1.0.0",
                McVersion = "1.20.1",
                Loader = VersionLoader.Fabric,
                LoaderVersion = null,
            };

            string output = Path.Combine(_dir, "fabric-isolated.mrpack");
            await exporter.ExportMrpackAsync("1.20.1-fabric", info, output, null, CancellationToken.None);

            using (var zip = System.IO.Compression.ZipFile.OpenRead(output))
            {
                Assert.NotNull(zip.GetEntry("overrides/shaderpacks/complementary.zip"));
                Assert.NotNull(zip.GetEntry("overrides/resourcepacks/rp.zip"));
                JNode index;
                using (var reader = new StreamReader(zip.GetEntry("modrinth.index.json").Open()))
                {
                    index = JNode.Parse(reader.ReadToEnd());
                }

                Assert.Equal("0.16.9", index["dependencies"]["fabric-loader"].AsString());
            }
        }
    }
}
