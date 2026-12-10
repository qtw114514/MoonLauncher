using System.Collections.Generic;
using MoonLauncher.Core.Content;
using MoonLauncher.Core.Game;
using Xunit;

namespace MoonLauncher.Tests.Content
{
    public sealed class ContentCompatibilityTests
    {
        [Fact]
        public void SelectBestCompatibleReturnsNullWithoutMatch()
        {
            var files = new List<ProjectFileEntry> { File("1.20.1", "forge") };

            ProjectFileEntry selected = ContentCompatibility.SelectBestCompatible(
                files, ContentProjectType.Mod, "1.20.1", VersionLoader.Fabric);

            Assert.Null(selected);
        }

        [Fact]
        public void QuiltTargetAcceptsFabricButFabricTargetRejectsQuilt()
        {
            ProjectFileEntry fabric = File("1.20.1", "fabric");
            ProjectFileEntry quilt = File("1.20.1", "quilt");

            Assert.True(ContentCompatibility.IsFileCompatible(fabric, ContentProjectType.Mod, "1.20.1", VersionLoader.Quilt));
            Assert.False(ContentCompatibility.IsFileCompatible(quilt, ContentProjectType.Mod, "1.20.1", VersionLoader.Fabric));
        }

        private static ProjectFileEntry File(string mcVersion, string loader)
        {
            var file = new ProjectFileEntry { FileName = loader + ".jar" };
            file.GameVersions.Add(mcVersion);
            file.Loaders.Add(loader);
            return file;
        }
    }
}
