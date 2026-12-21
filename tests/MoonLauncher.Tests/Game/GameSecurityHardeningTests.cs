using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Game.Loaders;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Game
{
    public sealed class GameSecurityHardeningTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "ml-sec-" + Guid.NewGuid().ToString("N"));
        private readonly FakeHttpClient _http = new FakeHttpClient();

        public GameSecurityHardeningTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Theory]
        [InlineData("1.20.1")]
        [InlineData("1.20.1-fabric-0.16.5")]
        [InlineData("My Forge OptiFine")]
        [InlineData("snapshot-rc.1")]
        public void GameRepoAcceptsNormalVersionIds(string id)
        {
            Assert.True(GameRepo.IsValidVersionId(id));
            var repo = new GameRepo(Path.Combine(_dir, "game"));
            Assert.Equal(Path.Combine(repo.VersionsDir, id), repo.VersionDir(id));
            Assert.Equal(Path.Combine(repo.VersionsDir, id, id + ".json"), repo.VersionJsonPath(id));
            Assert.Equal(Path.Combine(repo.VersionsDir, id, id + ".jar"), repo.VersionJarPath(id));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("../evil")]
        [InlineData("a/b")]
        [InlineData("a\\b")]
        [InlineData("C:evil")]
        [InlineData("/abs")]
        [InlineData(".hidden")]
        [InlineData("name.")]
        [InlineData(" name")]
        [InlineData("name ")]
        [InlineData("a:b")]
        public void GameRepoRejectsUnsafeVersionIds(string id)
        {
            Assert.False(GameRepo.IsValidVersionId(id));
            var repo = new GameRepo(Path.Combine(_dir, "game"));
            Assert.Throws<ArgumentException>(() => repo.VersionDir(id));
            Assert.Throws<ArgumentException>(() => repo.VersionJsonPath(id));
            Assert.Throws<ArgumentException>(() => repo.VersionJarPath(id));
            Assert.Throws<ArgumentException>(() => repo.NativesDir(id));
            Assert.False(repo.IsInstalled(id));
        }

        [Fact]
        public void VersionInfoLoadWithChildRejectsEscapingInheritsFrom()
        {
            string versionsDir = Path.Combine(_dir, "versions");
            string outsideDir = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(outsideDir);
            File.WriteAllText(Path.Combine(outsideDir, "outside.json"), "{\"id\":\"outside\",\"mainClass\":\"evil.Main\"}");

            JNode child = JNode.Parse("{\"id\":\"child\",\"inheritsFrom\":\"../outside\"}");
            Assert.Throws<InvalidDataException>(() => VersionInfo.LoadWithChild(versionsDir, "child", child));

            JNode absoluteChild = JNode.Parse("{\"id\":\"child\",\"inheritsFrom\":\"/tmp/outside\"}");
            Assert.Throws<InvalidDataException>(() => VersionInfo.LoadWithChild(versionsDir, "child", absoluteChild));
        }

        [Fact]
        public void VersionInfoLoadWithChildStillMergesValidParent()
        {
            string versionsDir = Path.Combine(_dir, "versions");
            Directory.CreateDirectory(Path.Combine(versionsDir, "1.20.1"));
            File.WriteAllText(Path.Combine(versionsDir, "1.20.1", "1.20.1.json"), "{\"id\":\"1.20.1\",\"mainClass\":\"base.Main\"}");
            Directory.CreateDirectory(Path.Combine(versionsDir, "child"));
            File.WriteAllText(Path.Combine(versionsDir, "child", "child.json"), "{\"id\":\"child\",\"inheritsFrom\":\"1.20.1\"}");

            VersionInfo info = VersionInfo.Load(versionsDir, "child");
            Assert.Equal("base.Main", info.MainClass);
            Assert.Equal(2, info.Chain.Count);
        }

        [Fact]
        public async Task EnsureVersionFilesSkipsInvalidChainIdsWhenWritingMarkers()
        {
            string gameDir = Path.Combine(_dir, "game-markers");
            var repo = new GameRepo(gameDir);
            Directory.CreateDirectory(repo.VersionDir("child"));
            Directory.CreateDirectory(repo.VersionDir("base"));
            string outsideDir = Path.Combine(gameDir, "escape");
            Directory.CreateDirectory(outsideDir);

            var installer = new GameInstaller(_http, new RacingDownloader(), new Downloader(_http, null), gameDir);
            VersionInfo info = VersionInfo.FromJson("child", JNode.Parse("{\"mainClass\":\"x.Main\"}"));
            info.Chain.Add("../escape");
            info.Chain.Add("base");

            await installer.EnsureVersionFilesAsync(info, null, CancellationToken.None, false);

            Assert.False(File.Exists(Path.Combine(outsideDir, GameRepo.CompletionMarker)));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir("child"), GameRepo.CompletionMarker)));
            Assert.True(File.Exists(Path.Combine(repo.VersionDir("base"), GameRepo.CompletionMarker)));
        }

        [Fact]
        public async Task GameInstallerRejectsUnsafeVersionIdsBeforeNetwork()
        {
            string gameDir = Path.Combine(_dir, "game-install");
            var installer = new GameInstaller(_http, new RacingDownloader(), new Downloader(_http, null), gameDir);

            await Assert.ThrowsAsync<ArgumentException>(
                () => installer.InstallAsync("../escape", null, CancellationToken.None));
            Assert.Empty(_http.RequestedUrls);
        }

        [Fact]
        public async Task LoaderContextRejectsUnsafeNewVersionId()
        {
            var repo = new GameRepo(Path.Combine(_dir, "loader-ctx"));
            var context = new LoaderInstallContext(_http, null, new Downloader(_http, null), null, repo, "1.20.1", null, null, CancellationToken.None)
            {
                NewVersionId = "../escape",
            };

            await Assert.ThrowsAsync<ArgumentException>(() => context.WriteVersionJsonAsync(JNode.CreateObject()));
            Assert.False(Directory.Exists(Path.Combine(repo.GameDir, "escape")));
        }

        [Fact]
        public async Task FabricInstallerRejectsMaliciousLoaderVersionFromMetadata()
        {
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "fabric-settings.json"));
            settings.Set("download.gameSource", "officialOnly");
            const string listUrl = "https://meta.fabricmc.net/v2/versions/loader/1.20.1";
            _http.Texts[listUrl] = "[{\"loader\":{\"version\":\"../evil\"},\"stable\":true}]";
            var repo = new GameRepo(Path.Combine(_dir, "fabric-game"));
            var context = new LoaderInstallContext(_http, null, new Downloader(_http, null), settings, repo, "1.20.1", null, null, CancellationToken.None);

            await Assert.ThrowsAsync<ArgumentException>(() => new FabricInstaller().InstallAsync(context));
            Assert.Null(context.NewVersionId);
            Assert.DoesNotContain(_http.RequestedUrls, url => url.Contains("profile/json"));
        }

        [Theory]
        [InlineData("../evil.jar")]
        [InlineData("..\\evil.jar")]
        [InlineData("/abs/evil.jar")]
        [InlineData("sub/evil.jar")]
        [InlineData("C:evil.jar")]
        [InlineData(".evil.jar")]
        [InlineData("evil.jar.")]
        [InlineData("evil.jar ")]
        public async Task OptiFineRejectsUnsafeFileNameBeforeAnyInstallerDownload(string fileName)
        {
            SeedBmclOptiFineList(fileName);
            var context = CreateOptiFineContext(new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "of-name.json")), "1.20.1");
            string tempDir = Path.Combine(_dir, "of-temp");
            Directory.CreateDirectory(tempDir);

            await Assert.ThrowsAsync<InvalidDataException>(() => new OptiFineInstaller().ResolveInstallerJarAsync(context, tempDir));
            Assert.Empty(Directory.GetFiles(tempDir));
            Assert.False(File.Exists(Path.Combine(_dir, "evil.jar")));
            Assert.False(File.Exists(Path.Combine(_dir, "abs", "evil.jar")));
        }

        [Fact]
        public async Task OptiFineInstallRejectsUnsafeFileNameBeforePatching()
        {
            SeedBmclOptiFineList("../escape.jar");
            var context = CreateOptiFineContext(new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "of-install.json")), "1.20.1");

            await Assert.ThrowsAsync<InvalidDataException>(() => new OptiFineInstaller().InstallAsync(context));
            Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "escape.jar")));
            Assert.Empty(context.Repo.ListInstalled());
        }

        [Fact]
        public async Task OptiFineResolveJarWithoutTrustedSha256DeletesDownloadedFile()
        {
            const string fileName = "OptiFine_1.20.1_HD_U_I6.jar";
            byte[] jar = Encoding.UTF8.GetBytes("optifine-jar-bytes");
            SeedBmclOptiFineList(fileName);
            string mirrorUrl = "https://bmclapi2.bangbang93.com/optifine/1.20.1/HD_U/I6";
            _http.Blobs[mirrorUrl] = jar;
            string tempDir = Path.Combine(_dir, "of-nohash-temp");
            Directory.CreateDirectory(tempDir);
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "of-nohash.json"));
            var context = CreateOptiFineContext(settings, "1.20.1");

            await Assert.ThrowsAsync<InvalidDataException>(() => new OptiFineInstaller().ResolveInstallerJarAsync(context, tempDir));
            Assert.False(File.Exists(Path.Combine(tempDir, fileName)));
        }

        [Fact]
        public async Task OptiFineResolveJarMirrorBranchVerifiesSha256AndCleansMismatch()
        {
            const string fileName = "OptiFine_1.20.1_HD_U_I6.jar";
            byte[] jar = Encoding.UTF8.GetBytes("optifine-jar-bytes");
            SeedBmclOptiFineList(fileName);
            string mirrorUrl = "https://bmclapi2.bangbang93.com/optifine/1.20.1/HD_U/I6";
            _http.Blobs[mirrorUrl] = jar;
            const string metadataUrl = "https://independent-meta.example.org/optifine-sha256.json";
            string tempDir = Path.Combine(_dir, "of-hash-temp");
            Directory.CreateDirectory(tempDir);

            var badSettings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "of-bad-hash.json"));
            badSettings.Set("optifine.sha256MetadataUrl", metadataUrl);
            _http.Texts[metadataUrl] = new string('0', 64);
            var badContext = CreateOptiFineContext(badSettings, "1.20.1");

            await Assert.ThrowsAsync<InvalidDataException>(() => new OptiFineInstaller().ResolveInstallerJarAsync(badContext, tempDir));
            Assert.False(File.Exists(Path.Combine(tempDir, fileName)));

            _http.Texts[metadataUrl] = Sha256Hex(jar);
            string jarPath = await new OptiFineInstaller().ResolveInstallerJarAsync(CreateOptiFineContext(badSettings, "1.20.1"), tempDir);
            Assert.True(File.Exists(jarPath));
            Assert.Equal(jar.Length, new FileInfo(jarPath).Length);
        }

        private LoaderInstallContext CreateOptiFineContext(MoonLauncher.Core.Settings.Settings settings, string mcVersion)
        {
            var repo = new GameRepo(Path.Combine(_dir, "optifine-game"));
            return new LoaderInstallContext(_http, null, new Downloader(_http, null), settings, repo, mcVersion, null, null, CancellationToken.None);
        }

        private void SeedBmclOptiFineList(string fileName)
        {
            string json = "[{\"type\":\"HD_U\",\"patch\":\"I6\",\"filename\":\"" + fileName.Replace("\\", "\\\\") + "\"}]";
            _http.Texts["https://bmclapi2.bangbang93.com/optifine/1.20.1"] = json;
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }
    }
}
