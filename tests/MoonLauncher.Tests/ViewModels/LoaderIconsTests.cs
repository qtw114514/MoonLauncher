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
        [InlineData(VersionLoader.Forge, LoaderIcons.ForgeAsset)]
        [InlineData(VersionLoader.NeoForge, LoaderIcons.NeoForgeAsset)]
        [InlineData(VersionLoader.Fabric, LoaderIcons.FabricAsset)]
        [InlineData(VersionLoader.Quilt, LoaderIcons.QuiltAsset)]
        [InlineData(VersionLoader.OptiFine, LoaderIcons.OptiFineAsset)]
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
        public void AvailableRowWithoutBitmapUsesGameCategoryIcon()
        {
            var entry = new VersionEntry { Id = "1.20.4", Type = "release" };
            var row = new VersionsViewModel.AvailableVersionRow(entry, LoaderIcons.Forge, null);

            Assert.True(row.HasDefaultIcon);
            Assert.False(row.HasVectorIcon);
            Assert.Equal(GameVersionIcons.ReleaseAsset, row.IconAsset);
        }
    }
}
