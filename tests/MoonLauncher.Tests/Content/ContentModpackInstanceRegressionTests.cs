using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Http;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class ContentModpackInstanceRegressionTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        private readonly GameRepo _repo;

        public ContentModpackInstanceRegressionTests()
        {
            Directory.CreateDirectory(_dir);
            _repo = new GameRepo(Path.Combine(_dir, "game"));
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_dir))
                {
                    Directory.Delete(_dir, true);
                }
            }
            catch
            {
            }
        }

        [Fact]
        public async Task PreexistingDefaultLoaderIdIsNotMovedOrOverwritten()
        {
            const string defaultId = "1.20.1-fabric-0.15.0";
            ContentTestFiles.WriteVersion(_repo, defaultId, string.Empty);
            string markerPath = Path.Combine(_repo.VersionDir(defaultId), "user-marker.txt");
            File.WriteAllText(markerPath, "keep-me");
            string defaultJsonBefore = File.ReadAllText(_repo.VersionJsonPath(defaultId));
            byte[] modBytes = Encoding.UTF8.GetBytes("pack mod");
            byte[] packBytes = WritePack("Cool Pack", "fabric-loader", "0.15.0", modBytes, "https://cdn.test/a.jar");
            var http = new FakeHttpClient();
            http.Blobs["https://cdn.test/a.jar"] = modBytes;
            var installer = new RecordingModpackInstallService(_repo);
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null, installer);
            string packPath = Path.Combine(_dir, "fabric.mrpack");
            File.WriteAllBytes(packPath, packBytes);

            ImportedPack imported = await service.ImportLocalModpackAsync(packPath, "Cool Pack", null, CancellationToken.None);

            Assert.Equal("Cool Pack", imported.VersionId);
            Assert.Equal(defaultJsonBefore, File.ReadAllText(_repo.VersionJsonPath(defaultId)));
            Assert.Equal("keep-me", File.ReadAllText(markerPath));
            Assert.True(File.Exists(Path.Combine(_repo.VersionDir("Cool Pack"), "mods", "a.jar")));
            Assert.False(installer.AllowExistingValues[0]);
            Assert.Equal("Cool Pack", installer.CustomIds[0]);
        }

        [Fact]
        public async Task VanillaImportFailureNeverDeletesPreexistingMinecraftVersion()
        {
            ContentTestFiles.WriteVersion(_repo, "1.20.1", string.Empty);
            string markerPath = Path.Combine(_repo.VersionDir("1.20.1"), "vanilla-marker.txt");
            File.WriteAllText(markerPath, "vanilla-user-data");
            byte[] packBytes = WritePack("Vanilla Pack", null, null, Encoding.UTF8.GetBytes("missing"), "https://cdn.test/missing.jar");
            var http = new FakeHttpClient();
            var installer = new RecordingModpackInstallService(_repo);
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null, installer);
            string packPath = Path.Combine(_dir, "vanilla-failure.mrpack");
            File.WriteAllBytes(packPath, packBytes);

            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.ImportLocalModpackAsync(packPath, "Vanilla Pack", null, CancellationToken.None));

            Assert.True(File.Exists(_repo.VersionJsonPath("1.20.1")));
            Assert.Equal("vanilla-user-data", File.ReadAllText(markerPath));
            Assert.False(Directory.Exists(_repo.VersionDir("Vanilla Pack")));
        }

        [Fact]
        public async Task InstallStageExceptionCleansPartialTargetAndPropagates()
        {
            byte[] packBytes = WritePack("Broken Pack", "fabric-loader", "0.15.0", Encoding.UTF8.GetBytes("pack mod"), "https://cdn.test/a.jar");
            var http = new FakeHttpClient();
            var installer = new RecordingModpackInstallService(_repo) { ThrowDuringInstall = true };
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null, installer);
            string packPath = Path.Combine(_dir, "install-failure.mrpack");
            File.WriteAllBytes(packPath, packBytes);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.ImportLocalModpackAsync(packPath, "Broken Pack", null, CancellationToken.None));

            Assert.Equal("install boom", error.Message);
            Assert.Single(installer.CustomIds);
            Assert.Equal("Broken Pack", installer.CustomIds[0]);
            Assert.False(installer.AllowExistingValues[0]);
            Assert.False(Directory.Exists(_repo.VersionDir("Broken Pack")));
            Assert.False(Directory.Exists(_repo.VersionDir("1.20.1")));
        }

        [Fact]
        public async Task VanillaPackInstallsUnderTargetIdWithoutBaseVersionDirectory()
        {
            byte[] packBytes = WritePack("Vanilla Pack", null, null, null, null);
            var http = new FakeHttpClient();
            var installer = new RecordingModpackInstallService(_repo);
            var service = new ContentDownloadService(_repo, http, new Downloader(http, null), null, installer);
            string packPath = Path.Combine(_dir, "vanilla-success.mrpack");
            File.WriteAllBytes(packPath, packBytes);

            ImportedPack imported = await service.ImportLocalModpackAsync(packPath, "Vanilla Pack", null, CancellationToken.None);

            Assert.Equal("Vanilla Pack", imported.VersionId);
            Assert.True(_repo.IsInstalled("Vanilla Pack"));
            Assert.False(_repo.IsInstalled("1.20.1"));
            Assert.False(Directory.Exists(_repo.VersionDir("1.20.1")));
        }

        private static byte[] WritePack(string name, string loaderKey, string loaderVersion, byte[] modBytes, string downloadUrl)
        {
            string dependencies = string.IsNullOrEmpty(loaderKey)
                ? "\"minecraft\":\"1.20.1\""
                : "\"minecraft\":\"1.20.1\",\"" + loaderKey + "\":\"" + loaderVersion + "\"";
            string files = modBytes == null
                ? "[]"
                : "[{\"path\":\"mods/a.jar\",\"hashes\":{\"sha1\":\"" + ContentTestFiles.Sha1Hex(modBytes) + "\"},\"fileSize\":"
                    + modBytes.Length + ",\"downloads\":[\"" + downloadUrl + "\"]}]";
            string index = "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"" + name
                + "\",\"versionId\":\"1.0\",\"dependencies\":{" + dependencies + "},\"files\":" + files + "}";
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".mrpack");
            try
            {
                ContentTestFiles.WriteZipBytes(path, new KeyValuePair<string, byte[]>("modrinth.index.json", Encoding.UTF8.GetBytes(index)));
                return File.ReadAllBytes(path);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        private sealed class RecordingModpackInstallService : IInstallService
        {
            private readonly GameRepo _repo;

            public RecordingModpackInstallService(GameRepo repo)
            {
                _repo = repo;
            }

            public bool ThrowDuringInstall { get; set; }
            public readonly List<string> CustomIds = new List<string>();
            public readonly List<bool> AllowExistingValues = new List<bool>();

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null)
            {
                return InstallAsync(loader, mcVersion, loaderVersion, null, progress, cancellationToken, checkpoint);
            }

            public Task<string> InstallAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null,
                bool allowExisting = false, bool withOptiFine = false)
            {
                string id = customVersionId ?? (loader == VersionLoader.Vanilla ? mcVersion : mcVersion + "-fabric-" + loaderVersion);
                CustomIds.Add(customVersionId);
                AllowExistingValues.Add(allowExisting);
                if (loader != VersionLoader.Vanilla && !_repo.IsInstalled(mcVersion))
                {
                    WriteVersion(mcVersion, mcVersion, null, null);
                    _repo.SetInternalDependency(mcVersion, true);
                }

                WriteVersion(id, mcVersion, loader, loaderVersion);
                if (ThrowDuringInstall)
                {
                    throw new InvalidOperationException("install boom");
                }

                return Task.FromResult(id);
            }

            private void WriteVersion(string id, string mcVersion, VersionLoader? loader, string loaderVersion)
            {
                Directory.CreateDirectory(_repo.VersionDir(id));
                string extra = loader.HasValue && loader.Value != VersionLoader.Vanilla
                    ? ",\"inheritsFrom\":\"" + mcVersion + "\",\"libraries\":[{\"name\":\"net.fabricmc:fabric-loader:" + loaderVersion + "\"}]"
                    : ",\"moonlauncher:mcVersion\":\"" + mcVersion + "\"";
                File.WriteAllText(_repo.VersionJsonPath(id), "{\"id\":\"" + id + "\",\"type\":\"release\"" + extra + "}");
            }

            public Task<string> InstallWithOptionsAsync(VersionLoader loader, string mcVersion, string loaderVersion, string customVersionId,
                IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken, Action checkpoint = null,
                bool allowExisting = false, LoaderInstallOptions options = null)
            {
                return InstallAsync(loader, mcVersion, loaderVersion, customVersionId, progress, cancellationToken, checkpoint, allowExisting);
            }

            public Task RepairVersionAsync(string versionId, IProgress<InstallProgressInfo> progress, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task<List<string>> ListLoaderVersionsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<string>());
            }

            public Task<List<LoaderVersionInfo>> ListLoaderVersionDetailsAsync(VersionLoader loader, string mcVersion, CancellationToken cancellationToken)
            {
                return Task.FromResult(new List<LoaderVersionInfo>());
            }

            public Task InstallFabricApiAsync(string mcVersion, string versionId, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task InstallModDependencyAsync(string projectId, string mcVersion, string versionId, VersionLoader loader, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public void RemoveOptiFineMod(string versionId, VersionLoader loader)
            {
            }

            public Task DeleteVersionAsync(string versionId)
            {
                return Task.CompletedTask;
            }
        }
    }
}
