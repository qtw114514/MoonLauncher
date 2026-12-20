using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Core.Settings;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ModpackImporterTests : IDisposable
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

        private string NewGameDir()
        {
            string gameDir = Path.Combine(_dir, "game-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(gameDir);
            return gameDir;
        }

        [Theory]
        [InlineData("overrides/versions/other-version/evil.json")]
        [InlineData("overrides/libraries/evil/payload.jar")]
        [InlineData("overrides/assets/objects/ab/cdef")]
        [InlineData("overrides/.minecraft/versions/other-version/evil.json")]
        public async Task NonIsolatedPackRejectsOverridesIntoSharedInternalDirectories(string entryName)
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string index =
                "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"UnsafePack\",\"versionId\":\"1.0.0\","
                + "\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[]}";
            string packPath = Path.Combine(_dir, "unsafe-overrides.mrpack");
            WritePack(packPath, "modrinth.index.json", index, new KeyValuePair<string, string>(entryName, "evil"));

            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(repo.GameDir, "libraries", "evil", "payload.jar")));
            Assert.False(File.Exists(Path.Combine(repo.GameDir, "assets", "objects", "ab", "cdef")));
            Assert.False(Directory.Exists(Path.Combine(repo.GameDir, "versions", "other-version")));
        }

        private static void WritePack(string path, string firstEntryName, string firstContent, params KeyValuePair<string, string>[] entries)
        {
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(firstEntryName, firstContent) };
            all.AddRange(entries);
            ContentTestFiles.WriteZip(path, all.ToArray());
        }

        [Fact]
        public async Task ImportsMrpackEndToEnd()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(
                repo, "1.20.1", ",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]");

            byte[] modBytes = Encoding.UTF8.GetBytes("fake sodium jar");
            string sha1 = ContentTestFiles.Sha1Hex(modBytes);
            string index =
                "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"测试整合包\",\"versionId\":\"1.0.0\","
                + "\"summary\":\"s\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.15.0\"},"
                + "\"files\":[{\"path\":\"mods/sodium.jar\",\"hashes\":{\"sha1\":\"" + sha1 + "\"},"
                + "\"fileSize\":" + modBytes.Length + ",\"downloads\":[\"https://cdn.test/sodium.jar\"],"
                + "\"env\":{\"client\":\"required\",\"server\":\"required\"}}]}";
            string packPath = Path.Combine(_dir, "test.mrpack");
            WritePack(packPath, "modrinth.index.json", index, new KeyValuePair<string, string>("overrides/config/test.cfg", "cfg=1"));

            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/sodium.jar"] = modBytes;
            string settingsPath = Path.Combine(_dir, "settings.json");
            var settings = new MoonLauncher.Core.Settings.Settings(settingsPath);
            var importer = new ModpackImporter(
                repo, new Downloader(fake, null), new CurseForgeProvider(fake, "k"), settings);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "mods", "sodium.jar")));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "config", "test.cfg")));
            Assert.Equal(ModpackFormat.Modrinth, result.Format);
            Assert.Equal("测试整合包", result.Name);
            Assert.Equal("1.20.1", result.McVersion);
            Assert.Equal(VersionLoader.Fabric, result.Loader);
            Assert.Equal("0.15.0", result.LoaderVersion);
            Assert.Equal(1, result.DownloadedFiles);
            Assert.Equal(1, result.OverriddenFiles);

            // 装完写一条 packs.installed 记录
            JNode record = settings.GetNode("packs.installed");
            Assert.NotNull(record);
            Assert.Equal(1, record.Count);
            Assert.Equal("1.20.1", record.Get(0)["versionId"].AsString());
            Assert.Equal("modrinth", record.Get(0)["format"].AsString());
        }

        [Fact]
        public async Task ImportsCurseForgePackEndToEnd()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(
                repo, "1.20.1", ",\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.2.0\"}]");

            string manifest =
                "{\"manifestType\":\"minecraftModpack\",\"manifestVersion\":1,\"name\":\"CF Pack\",\"version\":\"2.0\","
                + "\"author\":\"me\",\"minecraft\":{\"version\":\"1.20.1\","
                + "\"modLoaders\":[{\"id\":\"forge-47.2.0\",\"primary\":true}]},"
                + "\"files\":[{\"projectID\":7,\"fileID\":22,\"required\":true}],\"overrides\":\"overrides\"}";
            string packPath = Path.Combine(_dir, "cf.zip");
            WritePack(packPath, "manifest.json", manifest, new KeyValuePair<string, string>("overrides/readme.txt", "hi"));

            byte[] modBytes = Encoding.UTF8.GetBytes("fake cf mod");
            string sha1 = ContentTestFiles.Sha1Hex(modBytes);
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.curseforge.com/v1/mods/files"] = JNode.Parse(
                "{\"data\":[{\"id\":22,\"modId\":7,\"fileName\":\"mod.jar\",\"displayName\":\"mod.jar\","
                + "\"downloadUrl\":\"https://cf.test/mod.jar\",\"fileLength\":" + modBytes.Length + ","
                + "\"releaseType\":1,\"hashes\":[{\"algo\":1,\"value\":\"" + sha1 + "\"}],"
                + "\"gameVersions\":[\"1.20.1\",\"Forge\"]}]}");
            fake.Blobs["https://cf.test/mod.jar"] = modBytes;

            var importer = new ModpackImporter(repo, new Downloader(fake, null), new CurseForgeProvider(fake, "k"), null);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "mods", "mod.jar")));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "readme.txt")));
            Assert.Equal(ModpackFormat.CurseForge, result.Format);
            Assert.Equal(VersionLoader.Forge, result.Loader);
            Assert.Equal("47.2.0", result.LoaderVersion);
            Assert.Equal(1, result.DownloadedFiles);
        }

        [Fact]
        public void ReadInfoRejectsUnknownFormat()
        {
            string packPath = Path.Combine(_dir, "bad.zip");
            ContentTestFiles.WriteZip(packPath, new KeyValuePair<string, string>("readme.txt", "hi"));

            var ex = Assert.Throws<InvalidOperationException>(() => ModpackImporter.ReadInfo(packPath));
            Assert.Equal("无法识别的整合包格式：既不是 Modrinth（.mrpack）也不是 CurseForge 整合包", ex.Message);
        }

        [Fact]
        public async Task ImportRejectsMissingTargetVersion()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            string packPath = Path.Combine(_dir, "pack.mrpack");
            WritePack(packPath, "modrinth.index.json", MinimalIndex("1.20.1"));
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.Contains("1.20.1", ex.Message);
        }

        [Fact]
        public async Task ImportRejectsWhenGameVersionMissing()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20", string.Empty);
            string packPath = Path.Combine(_dir, "pack.mrpack");
            WritePack(packPath, "modrinth.index.json", MinimalIndex("1.20.1"));
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "1.20", null, CancellationToken.None));

            Assert.Contains("Minecraft 1.20.1", ex.Message);
        }

        [Fact]
        public async Task ImportRejectsWhenLoaderMissing()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string packPath = Path.Combine(_dir, "pack.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.15.0\"},\"files\":[]}");
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.Contains("Fabric", ex.Message);
        }

        [Fact]
        public async Task ImportAcceptsNeoForgeInstanceWithFancymodloaderLibrary()
        {
            // NeoForge 实例的特征库是 net.neoforged.fancymodloader:loader，loader 校验必须认它
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "1.20.1-neoforge-47.1.106",
                ",\"inheritsFrom\":\"1.20.1\",\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:47.1.106\"}]");
            string packPath = Path.Combine(_dir, "pack-neoforge.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"47.1.106\"},\"files\":[]}");
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1-neoforge-47.1.106", null, CancellationToken.None);

            Assert.Equal(VersionLoader.NeoForge, result.Loader);
        }

        [Fact]
        public async Task ImportAcceptsNeoForgeWhenProductVersionFieldPresent()
        {
            // 产品版本字段优先于一切推断；FML 库版本（4.0.45）与产品版本（47.1.106）是两套编号。
            // 实例被整合包流程改名，id 解析不可用
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "renamed-neoforge-pack",
                ",\"inheritsFrom\":\"1.20.1\",\"moonlauncher:loaderVersion\":\"47.1.106\",\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]");
            string packPath = Path.Combine(_dir, "pack-neoforge-field.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"47.1.106\"},\"files\":[]}");
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "renamed-neoforge-pack", null, CancellationToken.None);

            Assert.Equal(VersionLoader.NeoForge, result.Loader);
        }

        [Fact]
        public async Task ImportFallsBackToIdForLegacyNeoForgeInstance()
        {
            // 无字段的旧实例：从实例 id（<mc>-neoforge-<version>）解析产品版本
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "1.20.1-neoforge-47.1.106",
                ",\"inheritsFrom\":\"1.20.1\",\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]");
            string packPath = Path.Combine(_dir, "pack-neoforge-legacy.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"47.1.106\"},\"files\":[]}");
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1-neoforge-47.1.106", null, CancellationToken.None);

            Assert.Equal(VersionLoader.NeoForge, result.Loader);
        }

        [Fact]
        public async Task NeoForgeFmlVersionIsNotMistakenForProductVersion()
        {
            // 改名旧实例只剩 FML 库版本可比：4.0.45 ≠ 47.1.106，必须拒绝而不是误收
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "custom-instance",
                ",\"inheritsFrom\":\"1.20.1\",\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]");
            string packPath = Path.Combine(_dir, "pack-neoforge-fml.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"47.1.106\"},\"files\":[]}");
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "custom-instance", null, CancellationToken.None));
        }

        [Fact]
        public async Task ImportAcceptsPrefixedNeoForgeVersionDeclaration()
        {
            // 包声明带 MC 前缀（1.20.1-47.1.106）与裸号字段（47.1.106）归一化后相等
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "renamed-neoforge-pack",
                ",\"inheritsFrom\":\"1.20.1\",\"moonlauncher:loaderVersion\":\"47.1.106\",\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]");
            string packPath = Path.Combine(_dir, "pack-neoforge-prefixed.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"1.20.1-47.1.106\"},\"files\":[]}");
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "renamed-neoforge-pack", null, CancellationToken.None);

            Assert.Equal("47.1.106", result.LoaderVersion);
        }

        [Fact]
        public async Task LoaderVersionMismatchDoesNotExtractOverrides()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(
                repo, "1.20.1", ",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]");
            string index = "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.16.0\"},\"files\":[]}";
            string packPath = Path.Combine(_dir, "loader-mismatch.mrpack");
            WritePack(packPath, "modrinth.index.json", index, new KeyValuePair<string, string>("overrides/config/new.cfg", "new"));
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(gameDir, "config", "new.cfg")));
        }

        [Fact]
        public async Task DownloadFailureLeavesNoNewFilesAndPreservesOverrides()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string config = Path.Combine(gameDir, "config", "existing.cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            File.WriteAllText(config, "original");
            byte[] good = Encoding.UTF8.GetBytes("good");
            string index = "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":["
                + "{\"path\":\"mods/good.jar\",\"hashes\":{\"sha1\":\"" + ContentTestFiles.Sha1Hex(good) + "\"},\"fileSize\":" + good.Length + ",\"downloads\":[\"https://cdn.test/good.jar\"]},"
                + "{\"path\":\"mods/bad.jar\",\"hashes\":{\"sha1\":\"abc\"},\"fileSize\":3,\"downloads\":[\"https://cdn.test/bad.jar\"]}]}";
            string packPath = Path.Combine(_dir, "partial.mrpack");
            WritePack(packPath, "modrinth.index.json", index, new KeyValuePair<string, string>("overrides/config/existing.cfg", "replacement"));
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/good.jar"] = good;
            var importer = new ModpackImporter(repo, new Downloader(fake, null), null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "good.jar")));
            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "bad.jar")));
            Assert.Equal("original", File.ReadAllText(config));
        }

        [Fact]
        public async Task DownloadFailureAbortsImport()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string index =
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\"},"
                + "\"files\":[{\"path\":\"mods/x.jar\",\"hashes\":{\"sha1\":\"abc\"},\"fileSize\":3,"
                + "\"downloads\":[\"https://cdn.test/x.jar\"]}]}";
            string packPath = Path.Combine(_dir, "pack.mrpack");
            WritePack(packPath, "modrinth.index.json", index);
            var http = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(http, null), null, null);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.Contains("x.jar", ex.Message);
            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "x.jar")));
        }

        [Fact]
        public async Task ImportReportsPerFileRatioProgress()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            byte[] a = Encoding.UTF8.GetBytes("mod a");
            byte[] b = Encoding.UTF8.GetBytes("mod b");
            string index =
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":["
                + "{\"path\":\"mods/a.jar\",\"hashes\":{\"sha1\":\"" + ContentTestFiles.Sha1Hex(a) + "\"},\"fileSize\":" + a.Length + ",\"downloads\":[\"https://cdn.test/a.jar\"]},"
                + "{\"path\":\"mods/b.jar\",\"hashes\":{\"sha1\":\"" + ContentTestFiles.Sha1Hex(b) + "\"},\"fileSize\":" + b.Length + ",\"downloads\":[\"https://cdn.test/b.jar\"]}]}";
            string packPath = Path.Combine(_dir, "ratio.mrpack");
            WritePack(packPath, "modrinth.index.json", index);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/a.jar"] = a;
            fake.Blobs["https://cdn.test/b.jar"] = b;
            var importer = new ModpackImporter(repo, new Downloader(fake, null), null, null);
            var ratios = new List<double>();

            await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None, null, new SyncRatioProgress(ratios));

            Assert.Equal(new[] { 0.5, 1.0 }, ratios.ToArray());
        }

        private sealed class SyncRatioProgress : IProgress<double>
        {
            private readonly List<double> _values;

            public SyncRatioProgress(List<double> values)
            {
                _values = values;
            }

            public void Report(double value)
            {
                _values.Add(value);
            }
        }

        [Fact]
        public async Task CurseForgeFileWithoutDownloadUrlUsesForgeCdnCandidates()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(
                repo, "1.20.1", ",\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.2.0\"}]");

            string manifest =
                "{\"manifestType\":\"minecraftModpack\",\"manifestVersion\":1,\"name\":\"CF Pack\",\"version\":\"2.0\","
                + "\"minecraft\":{\"version\":\"1.20.1\","
                + "\"modLoaders\":[{\"id\":\"forge-47.2.0\",\"primary\":true}]},"
                + "\"files\":[{\"projectID\":7,\"fileID\":22,\"required\":true}],\"overrides\":\"overrides\"}";
            string packPath = Path.Combine(_dir, "cf-nodist.zip");
            WritePack(packPath, "manifest.json", manifest);

            byte[] modBytes = Encoding.UTF8.GetBytes("fake cf mod");
            string sha1 = ContentTestFiles.Sha1Hex(modBytes);
            var fake = new FakeHttpClient();
            // 作者关分发：downloadUrl 为 null，应回退 edge.forgecdn.net（备用 mediafilez）
            fake.PostResponses["https://api.curseforge.com/v1/mods/files"] = JNode.Parse(
                "{\"data\":[{\"id\":22,\"modId\":7,\"fileName\":\"mod.jar\",\"displayName\":\"mod.jar\","
                + "\"downloadUrl\":null,\"fileLength\":" + modBytes.Length + ","
                + "\"releaseType\":1,\"hashes\":[{\"algo\":1,\"value\":\"" + sha1 + "\"}],"
                + "\"gameVersions\":[\"1.20.1\",\"Forge\"]}]}");
            fake.Blobs["https://edge.forgecdn.net/files/0/22/mod.jar"] = modBytes;

            var importer = new ModpackImporter(repo, new Downloader(fake, null), new CurseForgeProvider(fake, "k"), null);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "mods", "mod.jar")));
            Assert.Equal(1, result.DownloadedFiles);
            Assert.Contains("https://edge.forgecdn.net/files/0/22/mod.jar", fake.RequestedUrls);
        }

        [Fact]
        public async Task ModrinthDownloadsHonorConfiguredParallelLimit()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            var index = new StringBuilder("{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[");
            var fake = new FakeHttpClient { OpenRangeDelayMilliseconds = 75 };
            for (int i = 0; i < 6; i++)
            {
                if (i > 0)
                {
                    index.Append(',');
                }

                byte[] bytes = Encoding.UTF8.GetBytes("mod-" + i);
                string url = "https://cdn.test/mod-" + i + ".jar";
                fake.Blobs[url] = bytes;
                index.Append("{\"path\":\"mods/mod-").Append(i).Append(".jar\",\"hashes\":{\"sha1\":\"")
                    .Append(ContentTestFiles.Sha1Hex(bytes)).Append("\"},\"fileSize\":").Append(bytes.Length)
                    .Append(",\"downloads\":[\"").Append(url).Append("\"]}");
            }

            index.Append("]}");
            string packPath = Path.Combine(_dir, "parallel.mrpack");
            WritePack(packPath, "modrinth.index.json", index.ToString());
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "parallel-settings.json"));
            settings.Set("download.threads", 2);
            var importer = new ModpackImporter(repo, new Downloader(fake, settings), null, settings);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.Equal(6, result.DownloadedFiles);
            Assert.Equal(2, fake.MaxActiveRanges);
        }

        [Fact]
        public async Task ParallelDownloadFailuresNameEveryFailedFile()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string index = "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":["
                + "{\"path\":\"mods/bad-a.jar\",\"hashes\":{\"sha1\":\"abc\"},\"fileSize\":3,\"downloads\":[\"https://cdn.test/bad-a.jar\"]},"
                + "{\"path\":\"mods/bad-b.jar\",\"hashes\":{\"sha1\":\"abc\"},\"fileSize\":3,\"downloads\":[\"https://cdn.test/bad-b.jar\"]}]}";
            string packPath = Path.Combine(_dir, "aggregate.mrpack");
            WritePack(packPath, "modrinth.index.json", index);
            var fake = new FakeHttpClient();
            var importer = new ModpackImporter(repo, new Downloader(fake, null), null, null);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));

            Assert.Contains("bad-a.jar", ex.Message);
            Assert.Contains("bad-b.jar", ex.Message);
            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "bad-a.jar")));
            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "bad-b.jar")));
        }

        private static string MinimalIndex(string mcVersion)
        {
            return "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"" + mcVersion + "\"},\"files\":[]}";
        }

        private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };

        [Fact]
        public void ReadIconReturnsRootIconPngFirst()
        {
            string packPath = Path.Combine(_dir, "icon-root.mrpack");
            ContentTestFiles.WriteZipBytes(packPath,
                new KeyValuePair<string, byte[]>("icon.png", PngBytes),
                new KeyValuePair<string, byte[]>("pack.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 9 }),
                new KeyValuePair<string, byte[]>("overrides/pack.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 8 }));

            Assert.Equal(PngBytes, ModpackImporter.ReadIcon(packPath));
        }

        [Fact]
        public void ReadIconFallsBackToOverridesPackPng()
        {
            string packPath = Path.Combine(_dir, "icon-overrides.mrpack");
            ContentTestFiles.WriteZipBytes(packPath,
                new KeyValuePair<string, byte[]>("modrinth.index.json", Encoding.UTF8.GetBytes(MinimalIndex("1.20.1"))),
                new KeyValuePair<string, byte[]>("overrides/pack.png", PngBytes));

            Assert.Equal(PngBytes, ModpackImporter.ReadIcon(packPath));
        }

        [Fact]
        public void ReadIconReturnsNullWithoutIconEntry()
        {
            string packPath = Path.Combine(_dir, "no-icon.mrpack");
            ContentTestFiles.WriteZipBytes(packPath,
                new KeyValuePair<string, byte[]>("modrinth.index.json", Encoding.UTF8.GetBytes(MinimalIndex("1.20.1"))));

            Assert.Null(ModpackImporter.ReadIcon(packPath));
        }

        [Fact]
        public void ReadIconReturnsNullForNonPngEntry()
        {
            string packPath = Path.Combine(_dir, "bad-icon.mrpack");
            ContentTestFiles.WriteZipBytes(packPath,
                new KeyValuePair<string, byte[]>("icon.png", Encoding.UTF8.GetBytes("not a png")));

            Assert.Null(ModpackImporter.ReadIcon(packPath));
        }

        [Fact]
        public async Task ImportWritesPackIconAndKeepsExistingIcon()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string firstPack = Path.Combine(_dir, "with-icon.mrpack");
            ContentTestFiles.WriteZipBytes(firstPack,
                new KeyValuePair<string, byte[]>("modrinth.index.json", Encoding.UTF8.GetBytes(MinimalIndex("1.20.1"))),
                new KeyValuePair<string, byte[]>("icon.png", PngBytes));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            await importer.ImportAsync(firstPack, "1.20.1", null, CancellationToken.None);

            string iconPath = Path.Combine(repo.VersionDir("1.20.1"), "icon.png");
            Assert.Equal(PngBytes, File.ReadAllBytes(iconPath));

            byte[] otherIcon = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9 };
            string secondPack = Path.Combine(_dir, "other-icon.mrpack");
            ContentTestFiles.WriteZipBytes(secondPack,
                new KeyValuePair<string, byte[]>("modrinth.index.json", Encoding.UTF8.GetBytes(MinimalIndex("1.20.1"))),
                new KeyValuePair<string, byte[]>("icon.png", otherIcon));

            await importer.ImportAsync(secondPack, "1.20.1", null, CancellationToken.None);

            Assert.Equal(PngBytes, File.ReadAllBytes(iconPath));
        }

        [Fact]
        public async Task IsolatedImportPlacesOverridesAndNonModFilesInInstanceDirectory()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "iso-settings.json"));
            settings.Set("launch.isolation", "all");

            string packPath = Path.Combine(_dir, "iso.mrpack");
            WritePack(packPath, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/config/app.toml", "k=1"),
                new KeyValuePair<string, string>("overrides/resourcepacks/ui.zip", "rp"),
                new KeyValuePair<string, string>("overrides/shaderpacks/s.zip", "sh"));

            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, settings);
            await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            string instanceDir = repo.VersionDir("1.20.1");
            Assert.True(File.Exists(Path.Combine(instanceDir, "config", "app.toml")));
            Assert.True(File.Exists(Path.Combine(instanceDir, "resourcepacks", "ui.zip")));
            Assert.True(File.Exists(Path.Combine(instanceDir, "shaderpacks", "s.zip")));
            Assert.False(File.Exists(Path.Combine(gameDir, "config", "app.toml")));
            Assert.False(File.Exists(Path.Combine(gameDir, "resourcepacks", "ui.zip")));
        }

        [Fact]
        public async Task ExternalForgeArgumentTakesPriorityOverMavenVersion()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "external-forge",
                ",\"inheritsFrom\":\"1.20.1\",\"arguments\":{\"game\":[\"--fml.forgeVersion\",\"47.2.0\"]},\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.1.0\"}]");
            string packPath = Path.Combine(_dir, "external-forge.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"forge\":\"47.2.0\"},\"files\":[]}");
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "external-forge", null, CancellationToken.None);

            Assert.Equal(VersionLoader.Forge, result.Loader);
            Assert.Equal("47.2.0", result.LoaderVersion);
        }

        [Fact]
        public async Task NeoForgeProductArgumentTakesPriorityOverLegacyArgumentAndMavenVersion()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "external-neoforge",
                ",\"inheritsFrom\":\"1.20.1\",\"arguments\":{\"game\":[\"--fml.forgeVersion\",\"47.1.0\",\"--fml.neoForgeVersion\",\"20.2.88\"]},\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]");
            string packPath = Path.Combine(_dir, "external-neoforge.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"20.2.88\"},\"files\":[]}");
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "external-neoforge", null, CancellationToken.None);

            Assert.Equal("20.2.88", result.LoaderVersion);
        }

        [Fact]
        public async Task LegacyNeoForgeUsesForgeArgumentBeforeFancymodloaderVersion()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                repo,
                "legacy-neoforge",
                ",\"inheritsFrom\":\"1.20.1\",\"arguments\":{\"game\":[\"--fml.forgeVersion\",\"47.1.106\"]},\"libraries\":[{\"name\":\"net.neoforged.fancymodloader:loader:4.0.45\"}]");
            string packPath = Path.Combine(_dir, "legacy-neoforge-argument.mrpack");
            WritePack(
                packPath,
                "modrinth.index.json",
                "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\",\"neoforge\":\"47.1.106\"},\"files\":[]}");
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "legacy-neoforge", null, CancellationToken.None);

            Assert.Equal("47.1.106", result.LoaderVersion);
        }

        [Fact]
        public async Task UpdateRemovesDisabledManagedFileAndKeepsUserFiles()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string firstPack = Path.Combine(_dir, "disabled-v1.mrpack");
            WritePack(firstPack, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/mods/a.jar", "old"));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);
            await importer.ImportAsync(firstPack, "1.20.1", null, CancellationToken.None);
            string managed = Path.Combine(gameDir, "mods", "a.jar");
            string disabled = managed + ".disabled";
            File.Move(managed, disabled);
            string userFile = Path.Combine(gameDir, "mods", "user.jar");
            File.WriteAllText(userFile, "user");
            string secondPack = Path.Combine(_dir, "disabled-v2.mrpack");
            WritePack(secondPack, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/mods/b.jar", "new"));

            await importer.ImportAsync(secondPack, "1.20.1", null, CancellationToken.None);

            Assert.False(File.Exists(disabled));
            Assert.Equal("new", File.ReadAllText(Path.Combine(gameDir, "mods", "b.jar")));
            Assert.Equal("user", File.ReadAllText(userFile));
        }

        [Fact]
        public async Task ManifestWriteFailureRestoresFilesDisabledFileAndPreviousManifest()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string firstPack = Path.Combine(_dir, "rollback-v1.mrpack");
            WritePack(firstPack, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/mods/a.jar", "old"));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);
            await importer.ImportAsync(firstPack, "1.20.1", null, CancellationToken.None);
            string managed = Path.Combine(gameDir, "mods", "a.jar");
            string disabled = managed + ".disabled";
            File.Move(managed, disabled);
            string userFile = Path.Combine(gameDir, "mods", "user.jar");
            File.WriteAllText(userFile, "user");
            string manifest = Path.Combine(repo.VersionDir("1.20.1"), ".moonlauncher-modpack-files.json");
            string previousManifest = File.ReadAllText(manifest);
            string secondPack = Path.Combine(_dir, "rollback-v2.mrpack");
            WritePack(secondPack, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/mods/b.jar", "new"));
            importer.BeforeWriteManagedFiles = () => { throw new IOException("simulated manifest write failure"); };

            await Assert.ThrowsAnyAsync<Exception>(() => importer.ImportAsync(secondPack, "1.20.1", null, CancellationToken.None));

            Assert.Equal(previousManifest, File.ReadAllText(manifest));
            Assert.Equal("old", File.ReadAllText(disabled));
            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "b.jar")));
            Assert.Equal("user", File.ReadAllText(userFile));
        }

        [Fact]
        public async Task ReimportingPackRemovesObsoleteModsAndConfigs()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);

            string packV1 = Path.Combine(_dir, "pack-v1.mrpack");
            WritePack(packV1, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/mods/old-mod.jar", "old"),
                new KeyValuePair<string, string>("overrides/config/removed.cfg", "gone"),
                new KeyValuePair<string, string>("overrides/config/kept.cfg", "v1"));

            string packV2 = Path.Combine(_dir, "pack-v2.mrpack");
            WritePack(packV2, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/mods/new-mod.jar", "new"),
                new KeyValuePair<string, string>("overrides/config/kept.cfg", "v2"));

            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);
            await importer.ImportAsync(packV1, "1.20.1", null, CancellationToken.None);
            Assert.True(File.Exists(Path.Combine(gameDir, "mods", "old-mod.jar")));
            Assert.True(File.Exists(Path.Combine(gameDir, "config", "removed.cfg")));

            await importer.ImportAsync(packV2, "1.20.1", null, CancellationToken.None);
            Assert.False(File.Exists(Path.Combine(gameDir, "mods", "old-mod.jar")));
            Assert.False(File.Exists(Path.Combine(gameDir, "config", "removed.cfg")));
            Assert.True(File.Exists(Path.Combine(gameDir, "mods", "new-mod.jar")));
            Assert.Equal("v2", File.ReadAllText(Path.Combine(gameDir, "config", "kept.cfg")));
        }

        [Fact]
        public async Task CurseForgeImportRoutesZipFilesByProjectClassIdAndRejectsUnknownZip()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", ",\"libraries\":[{\"name\":\"net.minecraftforge:forge:1.20.1-47.2.0\"}]");

            string manifest =
                "{\"manifestType\":\"minecraftModpack\",\"manifestVersion\":1,\"name\":\"CF Zip\",\"version\":\"1.0\","
                + "\"minecraft\":{\"version\":\"1.20.1\",\"modLoaders\":[{\"id\":\"forge-47.2.0\",\"primary\":true}]},"
                + "\"files\":[{\"projectID\":101,\"fileID\":1001,\"required\":true},{\"projectID\":102,\"fileID\":1002,\"required\":true}],\"overrides\":\"overrides\"}";
            string packPath = Path.Combine(_dir, "cf-zip.zip");
            WritePack(packPath, "manifest.json", manifest);

            byte[] modZip = Encoding.UTF8.GetBytes("legacy-zip-mod");
            byte[] shaderZip = Encoding.UTF8.GetBytes("shader-pack");
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.curseforge.com/v1/mods/files"] = JNode.Parse(
                "{\"data\":["
                + "{\"id\":1001,\"modId\":101,\"fileName\":\"oldmod.zip\",\"downloadUrl\":\"https://cf.test/oldmod.zip\",\"fileLength\":" + modZip.Length + ",\"hashes\":[{\"algo\":1,\"value\":\"" + ContentTestFiles.Sha1Hex(modZip) + "\"}]},"
                + "{\"id\":1002,\"modId\":102,\"fileName\":\"bsl.zip\",\"downloadUrl\":\"https://cf.test/bsl.zip\",\"fileLength\":" + shaderZip.Length + ",\"hashes\":[{\"algo\":1,\"value\":\"" + ContentTestFiles.Sha1Hex(shaderZip) + "\"}]}"
                + "]}");
            fake.PostResponses["https://api.curseforge.com/v1/mods"] = JNode.Parse(
                "{\"data\":[{\"id\":101,\"classId\":6},{\"id\":102,\"classId\":6552}]}");
            fake.Blobs["https://cf.test/oldmod.zip"] = modZip;
            fake.Blobs["https://cf.test/bsl.zip"] = shaderZip;

            var importer = new ModpackImporter(repo, new Downloader(fake, null), new CurseForgeProvider(fake, "k"), null);
            await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "mods", "oldmod.zip")));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "shaderpacks", "bsl.zip")));
            Assert.False(File.Exists(Path.Combine(repo.VersionDir("1.20.1"), "resourcepacks", "oldmod.zip")));

            fake.PostResponses["https://api.curseforge.com/v1/mods"] = JNode.Parse("{\"data\":[{\"id\":101,\"classId\":9999}]}");
            await Assert.ThrowsAsync<InvalidOperationException>(() => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));
        }

        [Fact]
        public async Task WrapperFolderPackStripsMinecraftPrefixAndAppliesClientOverridesLast()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string packPath = Path.Combine(_dir, "wrapped.mrpack");
            WritePack(
                packPath,
                "MyPack/modrinth.index.json",
                MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("MyPack/overrides/.minecraft/config/a.cfg", "base"),
                new KeyValuePair<string, string>("MyPack/client-overrides/config/a.cfg", "client"),
                new KeyValuePair<string, string>("MyPack/overrides/config/b.cfg", "b"));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.Equal(3, result.OverriddenFiles);
            Assert.Equal("client", File.ReadAllText(Path.Combine(gameDir, "config", "a.cfg")));
            Assert.Equal("b", File.ReadAllText(Path.Combine(gameDir, "config", "b.cfg")));
            Assert.False(Directory.Exists(Path.Combine(gameDir, ".minecraft")));
        }

        [Theory]
        [InlineData("overrides/config/CON.txt")]
        [InlineData("overrides/config/foo.")]
        [InlineData("overrides/config/COM1.jar")]
        [InlineData("overrides/config/a//b.cfg")]
        public async Task UnsafeWindowsPathsAreRejected(string entryName)
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string packPath = Path.Combine(_dir, "unsafe.mrpack");
            WritePack(packPath, "modrinth.index.json", MinimalIndex("1.20.1"), new KeyValuePair<string, string>(entryName, "x"));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None));
        }

        [Fact]
        public async Task DownloadWithoutHashOrSizeSucceeds()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            byte[] bytes = Encoding.UTF8.GetBytes("no hash mod");
            string index = "{\"name\":\"p\",\"versionId\":\"1\",\"dependencies\":{\"minecraft\":\"1.20.1\"},"
                + "\"files\":[{\"path\":\"mods/nohash.jar\",\"downloads\":[\"https://cdn.test/nohash.jar\"]}]}";
            string packPath = Path.Combine(_dir, "nohash.mrpack");
            WritePack(packPath, "modrinth.index.json", index);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/nohash.jar"] = bytes;
            var importer = new ModpackImporter(repo, new Downloader(fake, null), null, null);

            ImportedPack result = await importer.ImportAsync(packPath, "1.20.1", null, CancellationToken.None);

            Assert.Equal(1, result.DownloadedFiles);
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(gameDir, "mods", "nohash.jar")));
        }

        [Fact]
        public async Task UpdatePreservesUserModifiedAndDeletedFiles()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string packV1 = Path.Combine(_dir, "user-v1.mrpack");
            WritePack(
                packV1,
                "modrinth.index.json",
                MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/config/keep.cfg", "v1"),
                new KeyValuePair<string, string>("overrides/config/edit.cfg", "orig"),
                new KeyValuePair<string, string>("overrides/config/delete.cfg", "del"));
            string packV2 = Path.Combine(_dir, "user-v2.mrpack");
            WritePack(
                packV2,
                "modrinth.index.json",
                MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/config/keep.cfg", "v2"),
                new KeyValuePair<string, string>("overrides/config/edit.cfg", "changed"),
                new KeyValuePair<string, string>("overrides/config/delete.cfg", "del2"));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, null);

            await importer.ImportAsync(packV1, "1.20.1", null, CancellationToken.None);
            File.WriteAllText(Path.Combine(gameDir, "config", "edit.cfg"), "mine");
            File.Delete(Path.Combine(gameDir, "config", "delete.cfg"));

            await importer.ImportAsync(packV2, "1.20.1", null, CancellationToken.None);

            Assert.Equal("v2", File.ReadAllText(Path.Combine(gameDir, "config", "keep.cfg")));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(gameDir, "config", "edit.cfg")));
            Assert.False(File.Exists(Path.Combine(gameDir, "config", "delete.cfg")));

            string packV3 = Path.Combine(_dir, "user-v3.mrpack");
            WritePack(packV3, "modrinth.index.json", MinimalIndex("1.20.1"),
                new KeyValuePair<string, string>("overrides/config/keep.cfg", "v3"));
            await importer.ImportAsync(packV3, "1.20.1", null, CancellationToken.None);
            Assert.Equal("mine", File.ReadAllText(Path.Combine(gameDir, "config", "edit.cfg")));
        }

        [Fact]
        public async Task ReimportReplacesInstalledPackRecord()
        {
            string gameDir = NewGameDir();
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            string settingsPath = Path.Combine(_dir, "records.json");
            var settings = new MoonLauncher.Core.Settings.Settings(settingsPath);
            string packV1 = Path.Combine(_dir, "rec-v1.mrpack");
            WritePack(packV1, "modrinth.index.json", "{\"name\":\"p\",\"versionId\":\"1.0.0\",\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[]}");
            string packV2 = Path.Combine(_dir, "rec-v2.mrpack");
            WritePack(packV2, "modrinth.index.json", "{\"name\":\"p\",\"versionId\":\"2.0.0\",\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[]}");
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, settings);

            await importer.ImportAsync(packV1, "1.20.1", null, CancellationToken.None);
            await importer.ImportAsync(packV2, "1.20.1", null, CancellationToken.None);

            JNode records = settings.GetNode("packs.installed");
            Assert.Equal(1, records.Count);
            Assert.Equal("2.0.0", records.Get(0)["packVersion"].AsString());
        }
    }
}
