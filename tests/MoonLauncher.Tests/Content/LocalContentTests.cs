using System;
using System.IO;
using System.Linq;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public class LocalContentTests : IDisposable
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

        [Fact]
        public void ScanReadsFabricMetadata()
        {
            ContentTestFiles.WriteJar(
                Path.Combine(_dir, "sodium.jar"),
                "fabric.mod.json",
                "{\"id\":\"sodium\",\"name\":\"Sodium\",\"version\":\"0.5.0\",\"description\":\"fast\"}");

            var item = Assert.Single(LocalContent.Scan(_dir));

            Assert.Equal("Sodium", item.DisplayName);
            Assert.Equal("0.5.0", item.Version);
            Assert.Equal("fast", item.Description);
            Assert.Equal("fabric", item.Loader);
            Assert.True(item.Enabled);
            Assert.Null(item.LoadError);
        }

        [Fact]
        public void ScanReadsForgeModsToml()
        {
            ContentTestFiles.WriteJar(
                Path.Combine(_dir, "create.jar"),
                "META-INF/mods.toml",
                "modLoader=\"javafml\"\n[[mods]]\nmodId=\"create\"\ndisplayName=\"Create\"\nversion=\"0.5.1\"\ndescription=\"rotation\"\nauthors=\"simibubi\"\n");

            var item = Assert.Single(LocalContent.Scan(_dir));

            Assert.Equal("Create", item.DisplayName);
            Assert.Equal("0.5.1", item.Version);
            Assert.Equal("forge", item.Loader);
        }

        [Fact]
        public void ModsTomlVersionPlaceholderFallsBackToManifest()
        {
            string path = Path.Combine(_dir, "placeholder.jar");
            using (var stream = new FileStream(path, FileMode.Create))
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
            {
                WriteEntry(zip, "META-INF/mods.toml", "[[mods]]\nmodId=\"testmod\"\ndisplayName=\"Test Mod\"\nversion=\"${file.jarVersion}\"\n");
                WriteEntry(zip, "META-INF/MANIFEST.MF", "Manifest-Version: 1.0\r\nImplementation-Version: 2.0.0\r\n\r\n");
            }

            var item = Assert.Single(LocalContent.Scan(_dir));

            Assert.Equal("Test Mod", item.DisplayName);
            Assert.Equal("2.0.0", item.Version);
        }

        [Fact]
        public void ScanReadsLegacyMcmodInfo()
        {
            ContentTestFiles.WriteJar(
                Path.Combine(_dir, "jei.jar"),
                "mcmod.info",
                "[{\"modid\":\"jei\",\"name\":\"Just Enough Items\",\"version\":\"15.2.0\",\"description\":\"items\"}]");

            var item = Assert.Single(LocalContent.Scan(_dir));

            Assert.Equal("Just Enough Items", item.DisplayName);
            Assert.Equal("15.2.0", item.Version);
            Assert.Equal("forge", item.Loader);
        }

        [Fact]
        public void BrokenJarFallsBackToFileName()
        {
            File.WriteAllText(Path.Combine(_dir, "mystery.jar"), "not a zip");

            var item = Assert.Single(LocalContent.Scan(_dir));

            Assert.Equal("mystery", item.DisplayName);
            Assert.NotNull(item.LoadError);
        }

        [Fact]
        public void DisabledFileIsListedAsDisabled()
        {
            ContentTestFiles.WriteJar(
                Path.Combine(_dir, "off.jar.disabled"),
                "fabric.mod.json",
                "{\"id\":\"off\",\"version\":\"1.0\"}");

            var item = Assert.Single(LocalContent.Scan(_dir));

            Assert.False(item.Enabled);
            Assert.Equal("off", item.DisplayName);
            Assert.EndsWith(".jar.disabled", item.FileName, StringComparison.Ordinal);
        }

        [Fact]
        public void SetEnabledRenamesBothWays()
        {
            string path = Path.Combine(_dir, "toggle.jar");
            ContentTestFiles.WriteJar(path, "fabric.mod.json", "{\"id\":\"toggle\"}");
            var item = LocalContent.ReadFile(path);

            string disabled = LocalContent.SetEnabled(item, false);
            Assert.EndsWith(".jar.disabled", disabled, StringComparison.Ordinal);
            Assert.False(File.Exists(path));
            Assert.True(File.Exists(disabled));
            Assert.False(item.Enabled);

            string enabled = LocalContent.SetEnabled(item, true);
            Assert.Equal(path, enabled);
            Assert.True(File.Exists(path));
            Assert.True(item.Enabled);
        }

        [Fact]
        public void SetEnabledConflictsWithExistingFile()
        {
            string path = Path.Combine(_dir, "dup.jar");
            ContentTestFiles.WriteJar(path, "fabric.mod.json", "{\"id\":\"dup\"}");
            File.WriteAllText(path + ".disabled", "occupied");
            var item = LocalContent.ReadFile(path);

            Assert.Throws<IOException>(() => LocalContent.SetEnabled(item, false));
        }

        [Fact]
        public void DeleteRemovesFile()
        {
            string path = Path.Combine(_dir, "gone.jar");
            ContentTestFiles.WriteJar(path, "fabric.mod.json", "{\"id\":\"gone\"}");
            var item = LocalContent.ReadFile(path);

            LocalContent.Delete(item);

            Assert.False(File.Exists(path));
        }

        [Fact]
        public void ScanSortsByDisplayName()
        {
            ContentTestFiles.WriteJar(Path.Combine(_dir, "b.jar"), "fabric.mod.json", "{\"id\":\"b\",\"name\":\"Beta\"}");
            ContentTestFiles.WriteJar(Path.Combine(_dir, "a.jar"), "fabric.mod.json", "{\"id\":\"a\",\"name\":\"Alpha\"}");

            var items = LocalContent.Scan(_dir);

            Assert.Equal(new[] { "Alpha", "Beta" }, items.Select(i => i.DisplayName).ToArray());
        }

        [Fact]
        public void ReadsNativeQuiltModMetadataAndModId()
        {
            string path = Path.Combine(_dir, "quilt-native.jar");
            ContentTestFiles.WriteJar(
                path,
                "quilt.mod.json",
                "{\"schema_version\":1,\"quilt_loader\":{\"id\":\"quilt_demo\",\"version\":\"2.3.4\",\"metadata\":{\"name\":\"Quilt Demo\",\"description\":\"Native Quilt mod\"}}}");

            LocalModItem item = LocalContent.ReadFile(path);

            Assert.Equal("quilt", item.Loader);
            Assert.Equal("Quilt Demo", item.DisplayName);
            Assert.Equal("2.3.4", item.Version);
            Assert.Equal("Native Quilt mod", item.Description);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
            {
                Assert.Equal("quilt_demo", ModJarMeta.ReadModId(zip));
            }
        }

        [Fact]
        public void ModJarMetaStopsReadingMetadataLargerThanOneMiB()
        {
            string path = Path.Combine(_dir, "oversized-fabric.jar");
            string oversized = "{\"id\":\"huge_mod\",\"name\":\""
                + new string('a', 1024 * 1024)
                + "\"}";
            ContentTestFiles.WriteJar(path, "fabric.mod.json", oversized);

            LocalModItem item = LocalContent.ReadFile(path);

            Assert.NotEqual("fabric", item.Loader);
            Assert.NotEqual("huge_mod", item.DisplayName);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
            {
                Assert.Null(ModJarMeta.ReadModId(zip));
            }
        }

        private static void WriteEntry(System.IO.Compression.ZipArchive zip, string name, string content)
        {
            System.IO.Compression.ZipArchiveEntry entry = zip.CreateEntry(name);
            using (var writer = new StreamWriter(entry.Open()))
            {
                writer.Write(content);
            }
        }
    }
}
