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

        [Theory]
        [InlineData(VersionLoader.Vanilla, LoaderIcons.VanillaAsset)]
        [InlineData(VersionLoader.Fabric, LoaderIcons.FabricAsset)]
        [InlineData(VersionLoader.Forge, null)]
        [InlineData(VersionLoader.NeoForge, null)]
        [InlineData(VersionLoader.Quilt, null)]
        [InlineData(VersionLoader.OptiFine, null)]
        [InlineData((VersionLoader)999, LoaderIcons.FallbackAsset)]
        public void AssetForMapsBitmapAndVectorLoaders(VersionLoader loader, string expected)
        {
            Assert.Equal(expected, LoaderIcons.AssetFor(loader));
        }

        [Fact]
        public void AvailableRowPassesThroughEntryFieldsAndBitmapIcon()
        {
            var entry = new VersionEntry { Id = "1.20.4", Type = "release" };
            var row = new VersionsViewModel.AvailableVersionRow(entry, LoaderIcons.Fabric, LoaderIcons.FabricAsset);

            Assert.Same(entry, row.Entry);
            Assert.Equal("1.20.4", row.Id);
            Assert.Equal("release", row.Type);
            Assert.Equal(entry.ReleaseTime, row.ReleaseTime);
            Assert.Equal(LoaderIcons.Fabric, row.IconKey);
            Assert.Equal(LoaderIcons.FabricAsset, row.IconAsset);
            Assert.True(row.HasDefaultIcon);
            Assert.False(row.HasVectorIcon);
            Assert.False(row.HasIcon);
        }

        [Fact]
        public void AvailableRowWithoutBitmapUsesVectorIcon()
        {
            var entry = new VersionEntry { Id = "1.20.4", Type = "release" };
            var row = new VersionsViewModel.AvailableVersionRow(entry, LoaderIcons.Forge, LoaderIcons.AssetFor(VersionLoader.Forge));

            Assert.False(row.HasDefaultIcon);
            Assert.True(row.HasVectorIcon);
        }
    }
}
