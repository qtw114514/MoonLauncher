using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using MoonLauncher.Core.Http;
using MoonLauncher.Core.Settings;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class ModpackSecurityHardeningTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Theory]
        [InlineData("overrides/iso-pack.json")]
        [InlineData("overrides/moonlauncher.json")]
        [InlineData("overrides/.moonlauncher-complete")]
        [InlineData("overrides/.ml-evil")]
        public async Task IsolatedPackRejectsOverridesOverwritingVersionOrMarkers(string entryName)
        {
            string gameDir = Path.Combine(_dir, Guid.NewGuid().ToString("N"));
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(repo, "iso-pack", string.Empty);
            string originalJson = File.ReadAllText(repo.VersionJsonPath("iso-pack"));

            string index = "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"P\",\"versionId\":\"1\","
                + "\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[]}";
            string packPath = Path.Combine(_dir, "iso-override.mrpack");
            ContentTestFiles.WriteZip(packPath, new KeyValuePair<string, string>("modrinth.index.json", index),
                new KeyValuePair<string, string>(entryName, "evil"));

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "iso-settings.json"));
            settings.Set("launch.isolation", "all");
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, settings);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "iso-pack", null, CancellationToken.None));

            Assert.Equal(originalJson, File.ReadAllText(repo.VersionJsonPath("iso-pack")));
            Assert.False(File.Exists(Path.Combine(repo.VersionDir("iso-pack"), "moonlauncher.json")));
            Assert.False(File.Exists(Path.Combine(repo.VersionDir("iso-pack"), ".ml-evil")));
        }

        [Theory]
        [InlineData("iso-pack.json")]
        [InlineData("moonlauncher.json")]
        [InlineData(".moonlauncher-complete")]
        [InlineData(".ml-evil")]
        public async Task IsolatedPackRejectsModrinthFilesOverwritingVersionOrMarkers(string filePath)
        {
            string gameDir = Path.Combine(_dir, Guid.NewGuid().ToString("N"));
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(repo, "iso-pack", string.Empty);
            string originalJson = File.ReadAllText(repo.VersionJsonPath("iso-pack"));

            string index = "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"P\",\"versionId\":\"1\","
                + "\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[{\"path\":\"" + filePath + "\"}]}";
            string packPath = Path.Combine(_dir, "iso-modrinth.mrpack");
            ContentTestFiles.WriteZip(packPath, new KeyValuePair<string, string>("modrinth.index.json", index));

            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "iso-settings-mr.json"));
            settings.Set("launch.isolation", "all");
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, settings);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(packPath, "iso-pack", null, CancellationToken.None));

            Assert.Equal(originalJson, File.ReadAllText(repo.VersionJsonPath("iso-pack")));
        }

        [Fact]
        public async Task IsolatedPackStillAllowsNormalRootJsonAndZipSlipStillBlocked()
        {
            string gameDir = Path.Combine(_dir, Guid.NewGuid().ToString("N"));
            var repo = new GameRepo(gameDir);
            ContentTestFiles.WriteVersion(repo, "1.20.1", string.Empty);
            ContentTestFiles.WriteVersion(repo, "iso-pack", string.Empty);
            string settingsPath = Path.Combine(_dir, "iso-ok.json");
            var settings = new MoonLauncher.Core.Settings.Settings(settingsPath);
            settings.Set("launch.isolation", "all");

            string okIndex = "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"P\",\"versionId\":\"1\","
                + "\"dependencies\":{\"minecraft\":\"1.20.1\"},\"files\":[]}";
            string okPack = Path.Combine(_dir, "iso-ok.mrpack");
            ContentTestFiles.WriteZip(okPack, new KeyValuePair<string, string>("modrinth.index.json", okIndex),
                new KeyValuePair<string, string>("overrides/options.json", "{\"ok\":true}"));
            var importer = new ModpackImporter(repo, new Downloader(new FakeHttpClient(), null), null, settings);
            await importer.ImportAsync(okPack, "iso-pack", null, CancellationToken.None);
            Assert.True(File.Exists(Path.Combine(repo.VersionDir("iso-pack"), "options.json")));

            string badPack = Path.Combine(_dir, "iso-zipslip.mrpack");
            ContentTestFiles.WriteZip(badPack, new KeyValuePair<string, string>("modrinth.index.json", okIndex),
                new KeyValuePair<string, string>("overrides/../../escape.txt", "bad"));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => importer.ImportAsync(badPack, "iso-pack", null, CancellationToken.None));
        }
    }
}
