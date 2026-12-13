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
using MoonLauncher.ViewModels.Content;
using Xunit;
using CoreSettings = MoonLauncher.Core.Settings.Settings;

namespace MoonLauncher.Tests.Content
{
    public class ContentDirResolverTests : IDisposable
    {
        private const string VanillaId = "1.20.1-vanilla";
        private const string FabricId = "1.20.1-fabric";

        private readonly string _dir = ContentTestFiles.TempDir();
        private readonly GameRepo _repo;
        private readonly CoreSettings _settings;

        public ContentDirResolverTests()
        {
            _repo = new GameRepo(Path.Combine(_dir, "game"));
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(_repo, VanillaId, ",\"inheritsFrom\":\"1.20.1\"");
            ContentTestFiles.WriteVersion(
                _repo,
                FabricId,
                ",\"inheritsFrom\":\"1.20.1\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\"}]");
            _settings = new CoreSettings(Path.Combine(_dir, "settings.json"));
        }

        public void Dispose()
        {
            _settings.Dispose();
            try
            {
                Directory.Delete(_dir, true);
            }
            catch
            {
            }
        }

        [Fact]
        public void VersionOverrideWinsOverGlobalIsolation()
        {
            _settings.Set("launch.isolation", "modded");

            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));
            Assert.Equal(_repo.VersionDir(FabricId), ContentDirResolver.GetGameDir(_repo, _settings, FabricId));

            using (var vanillaStore = new InstanceSettingsStore(_repo, VanillaId))
            {
                vanillaStore.Isolation = "all";
                vanillaStore.SaveNow();
            }

            using (var fabricStore = new InstanceSettingsStore(_repo, FabricId))
            {
                fabricStore.Isolation = "none";
                fabricStore.SaveNow();
            }

            Assert.Equal(_repo.VersionDir(VanillaId), ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));
            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings, FabricId));

            _settings.Set("launch.isolation", "all");
            using (var vanillaStore = new InstanceSettingsStore(_repo, VanillaId))
            {
                vanillaStore.Isolation = "modded";
                vanillaStore.SaveNow();
            }

            using (var fabricStore = new InstanceSettingsStore(_repo, FabricId))
            {
                fabricStore.Isolation = "modded";
                fabricStore.SaveNow();
            }

            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));
            Assert.Equal(_repo.VersionDir(FabricId), ContentDirResolver.GetGameDir(_repo, _settings, FabricId));
        }

        [Fact]
        public void MissingInstanceOverrideFallsBackToGlobalThenDefault()
        {
            Assert.Equal(_repo.VersionDir(FabricId), ContentDirResolver.GetGameDir(_repo, _settings, FabricId));
            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));

            _settings.Set("launch.isolation", "all");
            Assert.Equal(_repo.VersionDir(VanillaId), ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));

            using (var store = new InstanceSettingsStore(_repo, VanillaId))
            {
                store.Isolation = string.Empty;
                store.SaveNow();
            }

            Assert.Equal(_repo.VersionDir(VanillaId), ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));
        }

        [Fact]
        public void MissingVersionIdUsesSelectedVersionAndDetectsLoaderFromJson()
        {
            _settings.Set("launch.isolation", "modded");
            _settings.Set("game.selectedVersion", FabricId);

            Assert.Equal(_repo.VersionDir(FabricId), ContentDirResolver.GetGameDir(_repo, _settings));
            Assert.Equal(Path.Combine(_repo.VersionDir(FabricId), "mods"), ContentDirResolver.GetModsDir(_repo, _settings));

            using (var store = new InstanceSettingsStore(_repo, FabricId))
            {
                store.Isolation = "none";
                store.SaveNow();
            }

            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings));
            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings, VanillaId));
        }

        [Fact]
        public void MissingSelectedVersionUsesSharedRoot()
        {
            _settings.Set("launch.isolation", "all");

            Assert.Equal(_repo.GameDir, ContentDirResolver.GetGameDir(_repo, _settings));
            Assert.Equal(Path.Combine(_repo.GameDir, "resourcepacks"), ContentDirResolver.GetResourcePacksDir(_repo, _settings));
        }

        [Fact]
        public void LaunchServiceUsesInstanceIsolationOverride()
        {
            string json = "{\"id\":\"" + FabricId + "\",\"mainClass\":\"M\",\"minecraftArguments\":\"--gameDir ${game_directory}\",\"libraries\":[]}";
            VersionInfo info = VersionInfo.FromJson(FabricId, JNode.Parse(json));
            var launcher = new LaunchService(_repo.GameDir, _settings);
            _settings.Set("launch.isolation", "none");

            using (var store = new InstanceSettingsStore(_repo, FabricId))
            {
                store.Isolation = "all";
                store.SaveNow();
            }

            List<string> isolatedArgs = launcher.BuildArguments(info, new OfflineGameSession("Player"), new LaunchOptions());
            Assert.Equal(_repo.VersionDir(FabricId), isolatedArgs[isolatedArgs.IndexOf("--gameDir") + 1]);

            using (var store = new InstanceSettingsStore(_repo, FabricId))
            {
                store.Isolation = "none";
                store.SaveNow();
            }

            _settings.Set("launch.isolation", "all");
            List<string> sharedArgs = launcher.BuildArguments(info, new OfflineGameSession("Player"), new LaunchOptions());
            Assert.Equal(_repo.GameDir, sharedArgs[sharedArgs.IndexOf("--gameDir") + 1]);
        }

        [Fact]
        public async Task ContentConsumersResolveExplicitTargetInsteadOfSelectedVersion()
        {
            _settings.Set("launch.isolation", "none");
            _settings.Set("game.selectedVersion", VanillaId);
            using (var store = new InstanceSettingsStore(_repo, FabricId))
            {
                store.Isolation = "all";
                store.SaveNow();
            }

            var targetService = new CoreContentTargetService(_repo, _settings);
            Assert.Equal(
                Path.Combine(_repo.VersionDir(FabricId), "mods"),
                targetService.GetLocalDirectory(ContentProjectType.Mod, FabricId, VersionLoader.Vanilla, null));

            byte[] bytes = Encoding.UTF8.GetBytes("mod-bytes");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/sodium.jar"] = bytes;
            var downloader = new ContentDownloadService(_repo, fake, new Downloader(fake, null), _settings);
            var entry = new ProjectFileEntry
            {
                FileName = "sodium.jar",
                Url = "https://cdn.test/sodium.jar",
                Sha1 = ContentTestFiles.Sha1Hex(bytes),
                Size = bytes.Length,
            };

            string installed = await downloader.InstallAsync(
                entry, ContentProjectType.Mod, FabricId, VersionLoader.Fabric, null, null, CancellationToken.None);

            Assert.Equal(Path.Combine(_repo.VersionDir(FabricId), "mods", "sodium.jar"), installed);
            Assert.False(File.Exists(Path.Combine(_repo.GameDir, "mods", "sodium.jar")));
            Assert.False(File.Exists(Path.Combine(_repo.VersionDir(VanillaId), "mods", "sodium.jar")));

            var exporter = new ModpackExporter(_repo, new ModrinthProvider(fake), _settings);
            string packPath = Path.Combine(_dir, "export.mrpack");
            await exporter.ExportMrpackAsync(FabricId, new ModpackInfo
            {
                Name = "Fabric Pack",
                Version = "1.0.0",
                McVersion = "1.20.1",
                Loader = VersionLoader.Fabric,
            }, packPath, null, CancellationToken.None);

            using (var zip = System.IO.Compression.ZipFile.OpenRead(packPath))
            {
                Assert.NotNull(zip.GetEntry("overrides/mods/sodium.jar"));
            }

            string importPack = Path.Combine(_dir, "import.mrpack");
            ContentTestFiles.WriteZip(
                importPack,
                new KeyValuePair<string, string>(
                    "modrinth.index.json",
                    "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"Pack\",\"versionId\":\"1.0.0\","
                    + "\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.16.0\"},\"files\":[]}"),
                new KeyValuePair<string, string>("overrides/config/instance.toml", "k=1"));
            var importer = new ModpackImporter(_repo, new Downloader(fake, null), null, _settings);
            await importer.ImportAsync(importPack, FabricId, null, CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(_repo.VersionDir(FabricId), "config", "instance.toml")));
            Assert.False(File.Exists(Path.Combine(_repo.GameDir, "config", "instance.toml")));
        }
    }
}
