using System;
using MoonLauncher.Core.Game;
using MoonLauncher.ViewModels.Game;
using Xunit;

namespace MoonLauncher.Tests.ViewModels
{
    public class GameVersionIconsTests
    {
        [Fact]
        public void MapsReleaseSnapshotAndAncientTypes()
        {
            DateTime time = new DateTime(2024, 6, 10, 12, 0, 0, DateTimeKind.Utc);
            Assert.Equal(GameVersionIcons.ReleaseAsset, GameVersionIcons.AssetFor("1.21", "release", time));
            Assert.Equal(GameVersionIcons.SnapshotAsset, GameVersionIcons.AssetFor("24w21a", "snapshot", time));
            Assert.Equal(GameVersionIcons.AncientAsset, GameVersionIcons.AssetFor("rd-132211", "old_alpha", time));
            Assert.Equal(GameVersionIcons.AncientAsset, GameVersionIcons.AssetFor("b1.7.3", "old_beta", time));
        }

        [Fact]
        public void MapsKnownAprilFoolsIdsAndWikiDateFallback()
        {
            Assert.Equal(GameVersionIcons.AprilFoolsAsset, GameVersionIcons.AssetFor("20w14infinite", "snapshot", new DateTime(2020, 4, 1, 12, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(GameVersionIcons.AprilFoolsAsset, GameVersionIcons.AssetFor("24w14potato", "snapshot", new DateTime(2024, 4, 1, 10, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(GameVersionIcons.AprilFoolsAsset, GameVersionIcons.AssetFor("1.RV-Pre1", "snapshot", new DateTime(2016, 4, 1, 10, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(GameVersionIcons.SnapshotAsset, GameVersionIcons.AssetFor("20w14a", "snapshot", new DateTime(2020, 4, 1, 10, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(GameVersionIcons.ReleaseAsset, GameVersionIcons.AssetFor("26.1.1", "release", new DateTime(2026, 4, 1, 10, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public void InstalledModdedVersionUsesUnderlyingMcVersionCategory()
        {
            var installed = new InstalledVersion();
            SetInstalled(installed, "1.12.2-forge-14.23.5.2860", "1.12.2", "release");
            var manifest = new[]
            {
                new VersionEntry { Id = "1.12.2", Type = "release", ReleaseTime = new DateTime(2017, 9, 18, 0, 0, 0, DateTimeKind.Utc) },
            };

            Assert.Equal(GameVersionIcons.ReleaseAsset, GameVersionIcons.AssetForInstalled(installed, manifest));
        }

        private static void SetInstalled(InstalledVersion version, string id, string mcVersion, string type)
        {
            typeof(InstalledVersion).GetProperty("Id").SetValue(version, id, null);
            typeof(InstalledVersion).GetProperty("McVersion").SetValue(version, mcVersion, null);
            typeof(InstalledVersion).GetProperty("Type").SetValue(version, type, null);
        }
    }
}
