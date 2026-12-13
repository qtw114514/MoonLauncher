using System;
using System.IO;
using System.Linq;
using MoonLauncher.Core.Content;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class LocalContentServiceTests : IDisposable
    {
        private readonly string _dir = ContentTestFiles.TempDir();
        private readonly LocalContentService _service = new LocalContentService();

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
        public void ScanModsListsJarsAndDisabledJarsWithMetadataAndSize()
        {
            string mods = Path.Combine(_dir, "mods");
            Directory.CreateDirectory(mods);
            ContentTestFiles.WriteJar(
                Path.Combine(mods, "alpha.jar"),
                "fabric.mod.json",
                "{\"id\":\"alpha\",\"name\":\"Alpha Mod\"}");
            ContentTestFiles.WriteJar(
                Path.Combine(mods, "beta.jar.disabled"),
                "fabric.mod.json",
                "{\"id\":\"beta\",\"name\":\"Beta Mod\"}");
            File.WriteAllText(Path.Combine(mods, "notes.txt"), "ignore");
            ContentTestFiles.WriteZip(Path.Combine(mods, "pack.zip"));

            var items = _service.ScanMods(mods);

            Assert.Equal(2, items.Count);
            Assert.Equal(new[] { "alpha.jar", "beta.jar.disabled" }, items.Select(i => i.FileName).ToArray());
            Assert.True(items[0].Enabled);
            Assert.False(items[1].Enabled);
            Assert.Equal("Alpha Mod", items[0].DisplayName);
            Assert.True(items[0].Size > 0);
            Assert.Equal(mods, items[0].RootPath);
        }

        [Fact]
        public void SetEnabledRenamesBothWaysAndRejectsConflictWithoutOverwriting()
        {
            string mods = Path.Combine(_dir, "mods");
            Directory.CreateDirectory(mods);
            string path = Path.Combine(mods, "toggle.jar");
            ContentTestFiles.WriteJar(path, "fabric.mod.json", "{\"id\":\"toggle\"}");
            LocalContentEntry entry = _service.ScanMods(mods).Single();

            string disabled = _service.SetEnabled(entry, false);
            Assert.EndsWith(".jar.disabled", disabled, StringComparison.Ordinal);
            Assert.False(File.Exists(path));
            Assert.True(entry.Enabled == false);

            _service.SetEnabled(entry, true);
            Assert.True(File.Exists(path));

            File.WriteAllText(path + ".disabled", "existing-content");
            IOException error = Assert.Throws<IOException>(() => _service.SetEnabled(entry, false));
            Assert.Contains("toggle.jar.disabled", error.Message);
            Assert.True(File.Exists(path));
            Assert.Equal("existing-content", File.ReadAllText(path + ".disabled"));
        }

        [Fact]
        public void ScanPacksSupportsZipAndDirectoryFormsAndTogglesBoth()
        {
            string packs = Path.Combine(_dir, "resourcepacks");
            string shaders = Path.Combine(_dir, "shaderpacks");
            Directory.CreateDirectory(Path.Combine(packs, "FolderPack"));
            Directory.CreateDirectory(Path.Combine(packs, "OffFolder.disabled"));
            Directory.CreateDirectory(shaders);
            File.WriteAllBytes(Path.Combine(packs, "FolderPack", "pack.png"), new byte[10]);
            File.WriteAllBytes(Path.Combine(packs, "FolderPack", "pack.mcmeta"), new byte[5]);
            ContentTestFiles.WriteZip(Path.Combine(packs, "ZipPack.zip"));
            ContentTestFiles.WriteZip(Path.Combine(packs, "OffZip.zip.disabled"));
            ContentTestFiles.WriteZip(Path.Combine(shaders, "Shader.zip"));

            var items = _service.ScanPacks(packs, LocalContentKind.ResourcePack);
            var shaderItems = _service.ScanPacks(shaders, LocalContentKind.ShaderPack);

            Assert.Equal(4, items.Count);
            Assert.Single(shaderItems);
            Assert.Equal(LocalContentKind.ShaderPack, shaderItems[0].Kind);

            LocalContentEntry folder = items.Single(i => i.FileName == "FolderPack");
            Assert.True(folder.IsDirectory);
            Assert.Equal(15, folder.Size);
            _service.SetEnabled(folder, false);
            Assert.False(Directory.Exists(Path.Combine(packs, "FolderPack")));
            Assert.True(Directory.Exists(Path.Combine(packs, "FolderPack.disabled")));

            LocalContentEntry offFolder = items.Single(i => i.FileName == "OffFolder.disabled");
            Assert.False(offFolder.Enabled);
            _service.SetEnabled(offFolder, true);
            Assert.True(Directory.Exists(Path.Combine(packs, "OffFolder")));

            // 目录冲突同样不能覆盖
            Directory.CreateDirectory(Path.Combine(packs, "ZipPack.zip.disabled"));
            LocalContentEntry zip = items.Single(i => i.FileName == "ZipPack.zip");
            Assert.Throws<IOException>(() => _service.SetEnabled(zip, false));
            Assert.True(File.Exists(Path.Combine(packs, "ZipPack.zip")));
            Assert.True(Directory.Exists(Path.Combine(packs, "ZipPack.zip.disabled")));
        }

        [Fact]
        public void PathTraversalAndSiblingPrefixAreRejectedForDeleteAndRename()
        {
            string root = Path.Combine(_dir, "mods");
            string sibling = Path.Combine(_dir, "mods-evil");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(sibling);
            string outside = Path.Combine(sibling, "outside.jar");
            File.WriteAllText(outside, "keep");

            Assert.Throws<IOException>(() => LocalContentService.EnsureInsideRoot(root, Path.Combine(root, "..", "mods-evil", "outside.jar")));
            Assert.Throws<IOException>(() => LocalContentService.EnsureInsideRoot(root, outside));
            Assert.Throws<IOException>(() => LocalContentService.EnsureInsideRoot(root, root));

            var forged = new LocalContentEntry
            {
                RootPath = root,
                FilePath = outside,
                Kind = LocalContentKind.Mod,
                Enabled = true,
            };
            Assert.Throws<IOException>(() => _service.Delete(forged));
            Assert.Throws<IOException>(() => _service.SetEnabled(forged, false));
            Assert.True(File.Exists(outside));
        }

        [Fact]
        public void SymlinkedPackDirectoryIsSkippedAndProtected()
        {
            string packs = Path.Combine(_dir, "resourcepacks");
            string external = Path.Combine(_dir, "external-pack");
            Directory.CreateDirectory(packs);
            Directory.CreateDirectory(external);
            string externalFile = Path.Combine(external, "pack.mcmeta");
            File.WriteAllText(externalFile, "external");
            string link = Path.Combine(packs, "LinkedPack");
            if (!TryCreateDirectoryLink(link, external))
            {
                return;
            }

            var items = _service.ScanPacks(packs, LocalContentKind.ResourcePack);
            Assert.Empty(items);

            var forged = new LocalContentEntry
            {
                RootPath = packs,
                FilePath = link,
                Kind = LocalContentKind.ResourcePack,
                IsDirectory = true,
                Enabled = true,
            };
            Assert.Throws<IOException>(() => _service.Delete(forged));
            Assert.Throws<IOException>(() => _service.SetEnabled(forged, false));
            Assert.True(Directory.Exists(external));
            Assert.Equal("external", File.ReadAllText(externalFile));
        }

        [Fact]
        public void DeletingPackWithNestedSymlinkDoesNotTouchExternalTarget()
        {
            string packs = Path.Combine(_dir, "shaderpacks");
            string packDir = Path.Combine(packs, "MyShader");
            string external = Path.Combine(_dir, "external-shader");
            Directory.CreateDirectory(packDir);
            Directory.CreateDirectory(external);
            string externalFile = Path.Combine(external, "shader.frag");
            File.WriteAllText(externalFile, "shader-code");
            if (!TryCreateDirectoryLink(Path.Combine(packDir, "linked"), external))
            {
                return;
            }

            LocalContentEntry entry = _service.ScanPacks(packs, LocalContentKind.ShaderPack).Single();
            _service.Delete(entry);

            Assert.False(Directory.Exists(packDir));
            Assert.True(Directory.Exists(external));
            Assert.Equal("shader-code", File.ReadAllText(externalFile));
        }

        [Fact]
        public void RendererDetectorUsesMetadataFirstAndSafeFileNameFallback()
        {
            string mods = Path.Combine(_dir, "mods");
            Directory.CreateDirectory(mods);
            ContentTestFiles.WriteJar(Path.Combine(mods, "renamed-sodium.jar"), "fabric.mod.json", "{\"id\":\"sodium\"}");
            ContentTestFiles.WriteJar(Path.Combine(mods, "custom-iris.jar"), "quilt.mod.json", "{\"quilt_loader\":{\"id\":\"iris\"}}");
            ContentTestFiles.WriteZip(Path.Combine(mods, "OptiFine_1.20.1_HD_U_I6.jar"));
            ContentTestFiles.WriteJar(Path.Combine(mods, "sodium-extra.jar"), "fabric.mod.json", "{\"id\":\"sodium_extra\"}");

            var found = RendererDetector.Detect(mods);

            Assert.Equal(3, found.Count);
            Assert.Equal("renamed-sodium.jar", found.Single(f => f.Kind == RendererKind.Sodium).Entry.FileName);
            Assert.Equal("custom-iris.jar", found.Single(f => f.Kind == RendererKind.Iris).Entry.FileName);
            Assert.Equal("OptiFine_1.20.1_HD_U_I6.jar", found.Single(f => f.Kind == RendererKind.OptiFine).Entry.FileName);
        }

        [Fact]
        public void RendererDetectorFallsBackToFileNameWhenMetadataIsUnreadable()
        {
            string mods = Path.Combine(_dir, "mods");
            Directory.CreateDirectory(mods);
            File.WriteAllText(Path.Combine(mods, "sodium-fabric-0.5.8.jar"), "not-a-zip");
            File.WriteAllText(Path.Combine(mods, "sodium-extra.jar"), "not-a-zip");

            var found = RendererDetector.Detect(mods);

            var sodium = Assert.Single(found);
            Assert.Equal(RendererKind.Sodium, sodium.Kind);
            Assert.Equal("sodium-fabric-0.5.8.jar", sodium.Entry.FileName);
        }

        [Fact]
        public void RendererDetectorPrefersEnabledCopy()
        {
            string mods = Path.Combine(_dir, "mods");
            Directory.CreateDirectory(mods);
            ContentTestFiles.WriteJar(Path.Combine(mods, "sodium.jar.disabled"), "fabric.mod.json", "{\"id\":\"sodium\"}");
            ContentTestFiles.WriteJar(Path.Combine(mods, "sodium-copy.jar"), "fabric.mod.json", "{\"id\":\"sodium\"}");

            var found = RendererDetector.Detect(mods);

            var sodium = Assert.Single(found);
            Assert.Equal("sodium-copy.jar", sodium.Entry.FileName);
            Assert.True(sodium.Entry.Enabled);
        }

        private static bool TryCreateDirectoryLink(string linkPath, string targetPath)
        {
            try
            {
                Directory.CreateSymbolicLink(linkPath, targetPath);
                return true;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is PlatformNotSupportedException)
            {
                return false;
            }
        }
    }
}
