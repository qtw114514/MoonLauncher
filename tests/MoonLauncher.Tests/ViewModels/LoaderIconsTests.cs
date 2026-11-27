using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class LoaderIconsTests
    {
        [Theory]
        [InlineData(VersionLoader.Vanilla, LoaderIcons.Vanilla)]
        [InlineData(VersionLoader.Forge, LoaderIcons.Forge)]
        [InlineData(VersionLoader.NeoForge, LoaderIcons.NeoForge)]
        [InlineData(VersionLoader.Fabric, LoaderIcons.Fabric)]
        [InlineData(VersionLoader.Quilt, LoaderIcons.Quilt)]
        [InlineData(VersionLoader.OptiFine, LoaderIcons.OptiFine)]
        public void KeyForMapsEveryLoader(VersionLoader loader, string expected)
        {
            Assert.Equal(expected, LoaderIcons.KeyFor(loader));
            Assert.False(string.IsNullOrEmpty(LoaderIcons.KeyFor(loader)));
        }

        [Fact]
        public void KeyForUnknownLoaderFallsBackToVanilla()
        {
            Assert.Equal(LoaderIcons.Vanilla, LoaderIcons.KeyFor((VersionLoader)999));
        }

        [Fact]
        public void AvailableRowPassesThroughEntryFieldsAndIconKey()
        {
            var entry = new VersionEntry { Id = "1.20.4", Type = "release" };
            var row = new VersionsViewModel.AvailableVersionRow(entry, LoaderIcons.Forge);

            Assert.Same(entry, row.Entry);
            Assert.Equal("1.20.4", row.Id);
            Assert.Equal("release", row.Type);
            Assert.Equal(entry.ReleaseTime, row.ReleaseTime);
            Assert.Equal(LoaderIcons.Forge, row.IconKey);
        }
    }
}
