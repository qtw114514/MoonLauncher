using MoonLauncher.Core.Accounts;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class SkinServiceTests
    {
        [Theory]
        [InlineData("00000000-0000-0000-0000-000000000000", SkinService.Steve)]
        [InlineData("00000000-0000-0000-0000-000000000001", SkinService.Alex)]
        [InlineData("ffffffff-ffff-ffff-ffff-ffffffffffff", SkinService.Steve)]
        public void DefaultSkinUsesJavaUuidHashParity(string uuid, string expected)
        {
            var account = new MicrosoftAccount { Uuid = uuid };

            Assert.Equal(expected, SkinService.GetDefaultSkin(account));
        }

        [Fact]
        public void OfflineSelectionOverridesUuidDefault()
        {
            var account = new OfflineAccount("Player") { Skin = SkinService.Alex };

            Assert.Equal(SkinService.Alex, SkinService.GetDefaultSkin(account));

            account.Skin = SkinService.Steve;
            Assert.Equal(SkinService.Steve, SkinService.GetDefaultSkin(account));
        }

        [Fact]
        public void OfflineAccountWithoutSelectionUsesOfflineUuid()
        {
            var account = new OfflineAccount("Player");
            string uuid = account.ToSession().Uuid;
            string expected = SkinService.IsAlexUuid(uuid) ? SkinService.Alex : SkinService.Steve;

            Assert.Equal(expected, SkinService.GetDefaultSkin(account));
        }

        [Fact]
        public void SkinSiteRemovesYggdrasilApiSuffix()
        {
            var account = new YggdrasilAccount { BaseUrl = "https://littleskin.cn/api/yggdrasil/" };

            Assert.Equal("https://littleskin.cn", SkinService.GetSkinSiteUrl(account));
        }
    }
}
