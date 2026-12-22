using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class ContentDownloadServiceTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();
        private readonly GameRepo _repo;

        public ContentDownloadServiceTests()
        {
            _repo = new GameRepo(Path.Combine(_dir, "game"));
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
        public async Task InstallsModWithVerifiedFileNameAndHash()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("mod.jar", bytes, ContentTestFiles.Sha1Hex(bytes)),
                ContentProjectType.Mod,
                "1.20.1-fabric",
                VersionLoader.Fabric,
                null,
                null,
                CancellationToken.None);

            Assert.Equal(Path.Combine(_repo.VersionDir("1.20.1-fabric"), "mods", "mod.jar"), installed);
            Assert.Equal(bytes, File.ReadAllBytes(installed));
        }

        [Fact]
        public async Task ParallelServicesSerializeSameTargetAndPreserveCommittedFile()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            fake.FirstRangeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.FirstRangeRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstService = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);
            var secondService = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);
            ProjectFileEntry entry = Entry("mod.jar", bytes, ContentTestFiles.Sha1Hex(bytes));

            Task<string> first = firstService.InstallAsync(entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None);
            await fake.FirstRangeStarted.Task;
            Task<string> second = secondService.InstallAsync(entry, ContentProjectType.Mod, "v2", VersionLoader.Vanilla, null, null, CancellationToken.None);
            await Task.Delay(100);

            Assert.False(second.IsCompleted);
            Assert.Equal(1, fake.MaxActiveRanges);
            fake.FirstRangeRelease.SetResult(true);
            await first;
            await Assert.ThrowsAsync<InvalidOperationException>(() => second);

            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_repo.GameDir, "mods", "mod.jar")));
        }

        [Fact]
        public async Task InstallsResourcePackInSharedDirectory()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("resource");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.zip"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("pack.zip", bytes, null),
                ContentProjectType.ResourcePack,
                null,
                VersionLoader.Vanilla,
                null,
                null,
                CancellationToken.None);

            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_repo.GameDir, "resourcepacks", "pack.zip")));
            Assert.Equal(Path.Combine(_repo.GameDir, "resourcepacks", "pack.zip"), installed);
        }

        [Theory]
        [InlineData(ContentProjectType.Mod, "mods", "mod.jar")]
        [InlineData(ContentProjectType.ResourcePack, "resourcepacks", "pack.zip")]
        public async Task ModdedIsolationUsesInstalledLoaderWhenCallerPassesVanilla(ContentProjectType type, string directory, string fileName)
        {
            const string versionId = "fabric-instance";
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(
                _repo,
                versionId,
                ",\"inheritsFrom\":\"1.20.1\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\"}]");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "modded-settings.json"));
            settings.Set("launch.isolation", "modded");
            byte[] bytes = Encoding.UTF8.GetBytes("content");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/" + fileName] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), settings);
            ProjectFileEntry entry = Entry(fileName, bytes, null);
            entry.GameVersions.Add("1.20.1");
            entry.Loaders.Add("fabric");

            string installed = await service.InstallAsync(
                entry, type, versionId, VersionLoader.Vanilla, null, null, CancellationToken.None);

            Assert.Equal(Path.Combine(_repo.VersionDir(versionId), directory, fileName), installed);
            Assert.Equal(bytes, File.ReadAllBytes(installed));
            Assert.False(File.Exists(Path.Combine(_repo.GameDir, directory, fileName)));
        }

        [Fact]
        public async Task InstallsOnlyValidDatapackIntoSelectedWorld()
        {
            string source = Path.Combine(_dir, "source.zip");
            ContentTestFiles.WriteZip(source, new KeyValuePair<string, string>("pack.mcmeta", "{}"));
            byte[] bytes = File.ReadAllBytes(source);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/data.zip"] = bytes;
            string world = Path.Combine(_repo.GameDir, "saves", "world");
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("data.zip", bytes, ContentTestFiles.Sha1Hex(bytes)),
                ContentProjectType.DataPack,
                null,
                VersionLoader.Vanilla,
                world,
                null,
                CancellationToken.None);

            Assert.Equal(bytes, File.ReadAllBytes(installed));
            Assert.Equal(Path.Combine(world, "datapacks", "data.zip"), installed);
        }

        [Theory]
        [InlineData("../escape.jar")]
        [InlineData("folder/mod.jar")]
        [InlineData("/absolute.jar")]
        public async Task RejectsUnsafeFileNameBeforeDownload(string fileName)
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            ProjectFileEntry entry = Entry("mod.jar", bytes, null);
            entry.FileName = fileName;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None));

            Assert.False(File.Exists(Path.Combine(_repo.GameDir, "escape.jar")));
        }

        [Fact]
        public async Task RejectsIncompatibleModVersionOrLoaderBeforeDownload()
        {
            ContentTestFiles.WriteVersion(_repo, "1.20.1-fabric", ",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.16.0\"}]");
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/wrong.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            ProjectFileEntry wrongLoader = Entry("wrong.jar", bytes, null);
            wrongLoader.GameVersions.Add("1.20.1");
            wrongLoader.Loaders.Add("forge");
            InvalidOperationException loaderEx = await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                wrongLoader, ContentProjectType.Mod, "1.20.1-fabric", VersionLoader.Fabric, null, null, CancellationToken.None));
            Assert.Equal(MoonLauncher.Core.Localization.L.Content.Mod.Incompatible, loaderEx.Message);
            Assert.Empty(fake.RequestedUrls);

            ProjectFileEntry wrongMc = Entry("wrong.jar", bytes, null);
            wrongMc.GameVersions.Add("1.19.4");
            wrongMc.Loaders.Add("fabric");
            InvalidOperationException mcEx = await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                wrongMc, ContentProjectType.Mod, "1.20.1-fabric", VersionLoader.Fabric, null, null, CancellationToken.None));
            Assert.Equal(MoonLauncher.Core.Localization.L.Content.Mod.Incompatible, mcEx.Message);
            Assert.Empty(fake.RequestedUrls);
        }

        [Fact]
        public async Task ConflictKeepsExistingFile()
        {
            string mods = Path.Combine(_repo.GameDir, "mods");
            Directory.CreateDirectory(mods);
            string target = Path.Combine(mods, "mod.jar");
            File.WriteAllText(target, "original");
            byte[] bytes = Encoding.UTF8.GetBytes("replacement");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                Entry("mod.jar", bytes, null), ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None));

            Assert.Equal("original", File.ReadAllText(target));
        }

        [Fact]
        public async Task InstallingNewModVersionReplacesOldJarWithSameModId()
        {
            string mods = Path.Combine(_repo.VersionDir("v"), "mods");
            Directory.CreateDirectory(mods);
            string oldPath = Path.Combine(mods, "sodium-0.5.7.jar");
            ContentTestFiles.WriteZip(oldPath, new KeyValuePair<string, string>("fabric.mod.json", "{\"id\":\"sodium\",\"version\":\"0.5.7\"}"));
            string otherPath = Path.Combine(mods, "lithium-0.11.jar");
            ContentTestFiles.WriteZip(otherPath, new KeyValuePair<string, string>("fabric.mod.json", "{\"id\":\"lithium\",\"version\":\"0.11\"}"));

            string newZip = Path.Combine(_dir, "sodium-0.5.8.jar");
            ContentTestFiles.WriteZip(newZip, new KeyValuePair<string, string>("fabric.mod.json", "{\"id\":\"sodium\",\"version\":\"0.5.8\"}"));
            byte[] bytes = File.ReadAllBytes(newZip);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/sodium-0.5.8.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("sodium-0.5.8.jar", bytes, ContentTestFiles.Sha1Hex(bytes)),
                ContentProjectType.Mod, "v", VersionLoader.Fabric, null, null, CancellationToken.None);

            Assert.True(File.Exists(installed));
            Assert.False(File.Exists(oldPath));
            Assert.True(File.Exists(otherPath));
        }

        [Fact]
        public async Task InstallingNewModVersionReplacesOldJarByFileNameStem()
        {
            string mods = Path.Combine(_repo.VersionDir("v"), "mods");
            Directory.CreateDirectory(mods);
            string oldPath = Path.Combine(mods, "jei-1.20.1-forge-15.2.0.27.jar");
            File.WriteAllText(oldPath, "old");
            byte[] bytes = Encoding.UTF8.GetBytes("new");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/jei-1.20.1-forge-15.3.0.4.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            string installed = await service.InstallAsync(
                Entry("jei-1.20.1-forge-15.3.0.4.jar", bytes, null),
                ContentProjectType.Mod, "v", VersionLoader.Forge, null, null, CancellationToken.None);

            Assert.True(File.Exists(installed));
            Assert.False(File.Exists(oldPath));
        }

        [Fact]
        public async Task HashMismatchDeletesTemporaryDownload()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod.jar"] = bytes;
            ProjectFileEntry entry = Entry("mod.jar", bytes, new string('0', 40));
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None));

            string mods = Path.Combine(_repo.GameDir, "mods");
            Assert.False(File.Exists(Path.Combine(mods, "mod.jar")));
            Assert.Empty(Directory.GetFiles(mods, "*.download"));
        }

        [Fact]
        public async Task CancellationDeletesTemporaryDownload()
        {
            var fake = new CancelAfterDownloadHttpClient(Encoding.UTF8.GetBytes("mod"));
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.InstallAsync(
                Entry("mod.jar", fake.Bytes, null), ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, fake.Token));

            string mods = Path.Combine(_repo.GameDir, "mods");
            Assert.False(File.Exists(Path.Combine(mods, "mod.jar")));
            Assert.Empty(Directory.GetFiles(mods));
        }

        [Fact]
        public async Task CancelledContentDownloadResumesSameTemporaryFileOnRetry()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("resume-content");
            var http = new ResumeOnceHttpClient(bytes);
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null);
            ProjectFileEntry entry = Entry("mod.jar", bytes, ContentTestFiles.Sha1Hex(bytes));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.InstallAsync(
                entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, http.Token));

            string mods = Path.Combine(_repo.GameDir, "mods");
            Assert.Single(Directory.GetFiles(mods, "*.mltmp"));

            string installed = await service.InstallAsync(
                entry, ContentProjectType.Mod, "v", VersionLoader.Vanilla, null, null, CancellationToken.None);

            Assert.Equal(bytes, File.ReadAllBytes(installed));
            Assert.Equal(new long[] { 0, 5 }, http.RangeFroms);
            Assert.Empty(Directory.GetFiles(mods, "*.mltmp"));
            Assert.Empty(Directory.GetFiles(mods, "*.download"));
        }

        [Fact]
        public async Task RejectsDatapackOutsideSaves()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("data");
            var http = new FakeHttpClient();
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                Entry("data.zip", bytes, null), ContentProjectType.DataPack, null, VersionLoader.Vanilla,
                Path.Combine(_dir, "outside"), null, CancellationToken.None));

            Assert.False(Directory.Exists(Path.Combine(_dir, "outside", "datapacks")));
        }

        [Fact]
        public async Task AltUrlsAreTriedWhenPrimaryFails()
        {
            byte[] bytes = Encoding.UTF8.GetBytes("mod");
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/mod-alt.jar"] = bytes;
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null);
            ProjectFileEntry entry = Entry("mod.jar", bytes, ContentTestFiles.Sha1Hex(bytes));
            entry.AltUrls.Add("https://cdn.test/mod-alt.jar");

            string installed = await service.InstallAsync(
                entry, ContentProjectType.Mod, "1.20.1-fabric", VersionLoader.Fabric, null, null, CancellationToken.None);

            Assert.Equal(bytes, File.ReadAllBytes(installed));
        }

        [Fact]
        public async Task ModpackCreatesMissingInstanceAndImports()
        {
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
                InstallVanilla = true,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            string installed = await service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true);

            Tuple<VersionLoader, string, string> call = Assert.Single(installer.InstallCalls);
            Assert.Equal(VersionLoader.Fabric, call.Item1);
            Assert.Equal("1.20.1", call.Item2);
            Assert.Equal("0.15.0", call.Item3);
            Assert.Equal(_repo.VersionDir("Cool Pack"), installed);
            Assert.True(File.Exists(Path.Combine(_repo.VersionDir("Cool Pack"), "mods", "a.jar")));
            Assert.False(File.Exists(Path.Combine(_repo.GameDir, "mods", "a.jar")));
            Assert.Equal("all", ContentDirResolver.ResolveIsolation(_repo, null, "Cool Pack"));
            Assert.Contains("\"id\":\"Cool Pack\"", File.ReadAllText(_repo.VersionJsonPath("Cool Pack")));
            Assert.False(Directory.Exists(_repo.VersionDir("1.20.1-fabric-0.15.0")));
            Assert.True(_repo.IsInstalled("1.20.1"));
            Assert.DoesNotContain(_repo.ListInstalled(), version => version.Id == "1.20.1");
            Assert.Contains(_repo.ListInstalled(), version => version.Id == "Cool Pack");
        }

        [Fact]
        public async Task ModpackCollisionWithSameNameIsRejectedInsteadOfReusing()
        {
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(_repo, "Cool Pack", FabricLibraries);
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo);
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            var error = await Assert.ThrowsAsync<ModpackNameConflictException>(() => service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true));

            Assert.Equal("Cool Pack", error.RequestedName);
            Assert.Empty(installer.InstallCalls);
            Assert.False(File.Exists(Path.Combine(_repo.VersionDir("Cool Pack"), "mods", "a.jar")));
            Assert.False(Directory.Exists(_repo.VersionDir("Cool Pack (1)")));
        }


        [Fact]
        public async Task ModpackCollisionDoesNotAutoRename()
        {
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(_repo, "Cool Pack", string.Empty);
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo);
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            await Assert.ThrowsAsync<ModpackNameConflictException>(() => service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true));

            Assert.Empty(installer.InstallCalls);
            Assert.False(Directory.Exists(_repo.VersionDir("Cool Pack (1)")));
            Assert.DoesNotContain("fabric", File.ReadAllText(_repo.VersionJsonPath("Cool Pack")));
            Assert.False(File.Exists(Path.Combine(_repo.GameDir, "mods", "a.jar")));
            Assert.Contains(_repo.ListInstalled(), version => version.Id == "Cool Pack");
        }


        [Fact]
        public async Task ModpackImportFailureDeletesCreatedInstance()
        {
            byte[] packBytes = FabricPackZip(Encoding.UTF8.GetBytes("pack mod"));
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
                InstallVanilla = true,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true));

            Assert.Single(installer.InstallCalls);
            Assert.False(Directory.Exists(_repo.VersionDir("Cool Pack")));
            Assert.False(Directory.Exists(_repo.VersionDir("1.20.1")));
            Assert.False(_repo.IsInstalled("1.20.1"));
        }

        [Fact]
        public async Task LocalModpackCollisionPromptsRenameAndCustomPreferredNameSucceeds()
        {
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(_repo, "Cool Pack", string.Empty);
            byte[] modBytes = Encoding.UTF8.GetBytes("local mod");
            byte[] packBytes = FabricPackZip(modBytes);
            string packPath = Path.Combine(_dir, "local.mrpack");
            File.WriteAllBytes(packPath, packBytes);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            await Assert.ThrowsAsync<ModpackNameConflictException>(() =>
                service.ImportLocalModpackAsync(packPath, null, null, CancellationToken.None));

            Assert.False(Directory.Exists(_repo.VersionDir("Cool Pack (1)")));
            Assert.Empty(installer.InstallCalls);

            ImportedPack imported = await service.ImportLocalModpackAsync(packPath, "Cool Pack Renamed", null, CancellationToken.None);

            Assert.Equal("Cool Pack Renamed", imported.VersionId);
            Assert.True(File.Exists(Path.Combine(_repo.VersionDir("Cool Pack Renamed"), "mods", "a.jar")));
            Assert.Equal("all", ContentDirResolver.ResolveIsolation(_repo, null, "Cool Pack Renamed"));
            Assert.Single(installer.InstallCalls);
        }


        [Fact]
        public async Task ModpackInstallReportsPhasedRatioProgress()
        {
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
                InstallVanilla = true,
                ReportRatio = 0.5,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);
            var values = new List<double>();

            await service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, new SyncProgress(values),
                CancellationToken.None, null, true);

            Assert.Contains(values, v => Math.Abs(v - 0.4) < 1e-9);
            Assert.Contains(values, v => Math.Abs(v - 0.7) < 1e-9);
            Assert.Equal(1.0, values[values.Count - 1]);
            for (int i = 1; i < values.Count; i++)
            {
                Assert.True(values[i] >= values[i - 1], "progress must not go backwards");
            }
        }

        private sealed class SyncProgress : IProgress<double>
        {
            private readonly List<double> _values;

            public SyncProgress(List<double> values)
            {
                _values = values;
            }

            public void Report(double value)
            {
                _values.Add(value);
            }
        }

        private const string FabricLibraries = ",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:0.15.0\"}]";

        private static readonly byte[] PackIconPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1 };
        private static readonly byte[] RequestIconPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 2 };
        private static readonly byte[] UserIconPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 3 };

        [Fact]
        public async Task ModpackInstallWritesPackIconIntoNewInstance()
        {
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes, PackIconPng);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
                InstallVanilla = true,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            string installed = await service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true, null, RequestIconPng);

            Assert.Equal(_repo.VersionDir("Cool Pack"), installed);
            Assert.Equal(PackIconPng, File.ReadAllBytes(Path.Combine(installed, "icon.png")));
        }

        [Fact]
        public async Task ModpackInstallWritesRequestIconWhenPackHasNone()
        {
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
                InstallVanilla = true,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            string installed = await service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true, null, RequestIconPng);

            Assert.Equal(RequestIconPng, File.ReadAllBytes(Path.Combine(installed, "icon.png")));
        }

        [Fact]
        public async Task ModpackInstallKeepsOtherInstanceIconUntouched()
        {
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(_repo, "Other Pack", FabricLibraries);
            string iconPath = Path.Combine(_repo.VersionDir("Other Pack"), "icon.png");
            File.WriteAllBytes(iconPath, UserIconPng);
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = FabricPackZip(modBytes, PackIconPng);
            var fake = new FakeHttpClient();
            fake.Blobs["https://cdn.test/pack.mrpack"] = packBytes;
            fake.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new FakeInstallService(_repo)
            {
                CreatedId = "1.20.1-fabric-0.15.0",
                ExtraJson = FabricLibraries,
                InstallVanilla = true,
            };
            var service = new ContentDownloadService(_repo, fake, new Downloader(fake, null), null, installer);

            string installed = await service.InstallAsync(
                Entry("pack.mrpack", packBytes, ContentTestFiles.Sha1Hex(packBytes)),
                ContentProjectType.Modpack, null, VersionLoader.Vanilla, null, null, CancellationToken.None,
                null, true, null, RequestIconPng);

            Assert.Equal(_repo.VersionDir("Cool Pack"), installed);
            Assert.Equal(UserIconPng, File.ReadAllBytes(iconPath));
            Assert.True(File.Exists(Path.Combine(_repo.VersionDir("Cool Pack"), "icon.png")));
        }


        private byte[] FabricPackZip(byte[] modBytes)
        {
            return FabricPackZip(modBytes, null);
        }

        private byte[] FabricPackZip(byte[] modBytes, byte[] iconPng)
        {
            string index =
                "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"Cool Pack\",\"versionId\":\"1.0\","
                + "\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.15.0\"},"
                + "\"files\":[{\"path\":\"mods/a.jar\",\"hashes\":{\"sha1\":\"" + ContentTestFiles.Sha1Hex(modBytes) + "\"},"
                + "\"fileSize\":" + modBytes.Length + ",\"downloads\":[\"https://cdn.test/a.jar\"]}]}";
            string path = Path.Combine(_dir, "pack-" + Guid.NewGuid().ToString("N") + ".mrpack");
            var entries = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("modrinth.index.json", Encoding.UTF8.GetBytes(index)),
            };
            if (iconPng != null)
            {
                entries.Add(new KeyValuePair<string, byte[]>("icon.png", iconPng));
            }

            ContentTestFiles.WriteZipBytes(path, entries.ToArray());
            return File.ReadAllBytes(path);
        }

        private sealed class FakeInstallService : IInstallService
        {
            private readonly GameRepo _repo;

            internal FakeInstallService(GameRepo repo)
            {
                _repo = repo;
            }

            internal string CreatedId { get; set; }
            internal string ExtraJson { get; set; }
            internal bool InstallVanilla { get; set; }
            internal double ReportRatio { get; set; }
            internal readonly List<Tuple<VersionLoader, string, string>> InstallCalls = new List<Tuple<VersionLoader, string, string>>();

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                return InstallAsync(loader, mcVersion, loaderVersion, null, progress, cancellationToken, checkpoint);
            }

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false, bool withOptiFine = false)
            {
                InstallCalls.Add(Tuple.Create(loader, mcVersion, loaderVersion));
                if (progress != null && ReportRatio >= 0)
                {
                    progress.Report(new InstallProgressInfo { Ratio = ReportRatio });
                }

                if (InstallVanilla && !string.IsNullOrEmpty(mcVersion))
                {
                    ContentTestFiles.WriteVersion(_repo, mcVersion, string.Empty);
                }

                ContentTestFiles.WriteVersion(_repo, CreatedId, ExtraJson ?? string.Empty);
                return Task.FromResult(CreatedId);
            }

            public Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null, bool allowExisting = false,
                MoonLauncher.Core.Game.Loaders.LoaderInstallOptions options = null)
            {
                return InstallAsync(loader, mcVersion, loaderVersion, customVersionId, progress, cancellationToken, checkpoint, allowExisting, options != null && options.WithOptiFine);
            }

            public Task<List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<MoonLauncher.Core.Game.Loaders.LoaderVersionInfo>());
            }

            public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void RemoveOptiFineMod(string versionId, VersionLoader loader)
            {
            }

            public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<string>());
            }

            public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task DeleteVersionAsync(string versionId)
            {
                return Task.CompletedTask;
            }
        }

        private static ProjectFileEntry Entry(string fileName, byte[] bytes, string sha1)
        {
            return new ProjectFileEntry
            {
                FileName = fileName,
                Url = "https://cdn.test/" + fileName,
                Size = bytes.Length,
                Sha1 = sha1,
            };
        }

        private sealed class ResumeOnceHttpClient : IHttpClient
        {
            private readonly byte[] _bytes;
            private readonly CancellationTokenSource _source = new CancellationTokenSource();
            private bool _cancelled;

            internal ResumeOnceHttpClient(byte[] bytes)
            {
                _bytes = bytes;
            }

            internal CancellationToken Token { get { return _source.Token; } }
            internal readonly List<long> RangeFroms = new List<long>();

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                RangeFroms.Add(from);
                if (!_cancelled)
                {
                    _cancelled = true;
                    return Task.FromResult(new RangeStreamResult(
                        new CancelAfterFirstReadStream(_bytes, 5, _source), 206, _bytes.LongLength, true, "application/octet-stream"));
                }

                var remaining = new byte[_bytes.LongLength - from];
                Array.Copy(_bytes, from, remaining, 0, remaining.Length);
                return Task.FromResult(new RangeStreamResult(
                    new MemoryStream(remaining), 206, _bytes.LongLength, true, "application/octet-stream"));
            }

            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }

        private sealed class CancelAfterFirstReadStream : Stream
        {
            private readonly byte[] _bytes;
            private readonly int _count;
            private readonly CancellationTokenSource _source;
            private bool _read;

            internal CancelAfterFirstReadStream(byte[] bytes, int count, CancellationTokenSource source)
            {
                _bytes = bytes;
                _count = count;
                _source = source;
            }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return _bytes.LongLength; } }
            public override long Position { get { return 0; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                if (_read)
                {
                    _source.Cancel();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                _read = true;
                Array.Copy(_bytes, 0, buffer, offset, _count);
                return Task.FromResult(_count);
            }
        }

        private sealed class CancelAfterDownloadHttpClient : IHttpClient
        {
            private readonly CancellationTokenSource _source = new CancellationTokenSource();

            internal CancelAfterDownloadHttpClient(byte[] bytes)
            {
                Bytes = bytes;
            }

            internal byte[] Bytes { get; private set; }

            internal CancellationToken Token
            {
                get { return _source.Token; }
            }

            public Task<RangeStreamResult> OpenRangeStreamAsync(string url, long from, long to, CancellationToken cancellationToken)
            {
                _source.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                throw new OperationCanceledException(cancellationToken);
            }

            public Task DownloadFileAsync(string url, string path, IProgress<long> progress, CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<JNode> GetJsonAsync(string url) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> GetJsonAsync(string url, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url) { throw new NotSupportedException(); }
            public Task<string> GetStringAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url) { throw new NotSupportedException(); }
            public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostJsonAsync(string url, JNode body, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers) { throw new NotSupportedException(); }
            public Task<JNode> PostFormAsync(string url, Dictionary<string, string> form, Dictionary<string, string> headers, CancellationToken cancellationToken) { throw new NotSupportedException(); }
        }
    }
}
