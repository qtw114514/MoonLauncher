using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class SkinChangeServiceTests
    {
        [Fact]
        public async Task MicrosoftUploadPostsMultipartVariantAndBearer()
        {
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.minecraftservices.com/minecraft/profile/skins"] =
                MoonLauncher.Core.Json.JNode.Parse("{\"skins\":[{\"url\":\"https://textures.minecraft.net/texture/new\",\"state\":\"ACTIVE\",\"variant\":\"SLIM\"}]}");
            var service = new SkinChangeService(fake);

            SkinUploadResult result = await service.UploadMicrosoftSkinAsync("mc-token", new byte[] { 1, 2, 3 }, true, CancellationToken.None);

            Assert.Equal("POST https://api.minecraftservices.com/minecraft/profile/skins", fake.RequestedUrls[0]);
            Assert.Equal("Bearer mc-token", fake.LastRawHeaders["Authorization"]);
            string body = Encoding.UTF8.GetString(fake.LastRawBody);
            Assert.Contains("name=\"variant\"\r\n\r\nslim\r\n", body);
            Assert.Contains("filename=\"skin.png\"", body);
            Assert.StartsWith("multipart/form-data; boundary=", fake.LastRawContentType);
            Assert.NotNull(result.Skin);
            Assert.Equal("https://textures.minecraft.net/texture/new", result.Skin.SkinUrl);
            Assert.True(result.Skin.IsSlim);
        }

        [Fact]
        public async Task YggdrasilUploadPutsMultipartModelToSkinEndpoint()
        {
            var fake = new FakeHttpClient();
            var service = new SkinChangeService(fake);

            await service.UploadYggdrasilSkinAsync(
                "https://littleskin.cn/api/yggdrasil/",
                "069a79f4-44e9-4726-a5be-fca90e38aaf5",
                "token",
                new byte[] { 4, 5 },
                false,
                CancellationToken.None);

            Assert.Equal("PUT https://littleskin.cn/api/yggdrasil/api/user/profile/069a79f444e94726a5befca90e38aaf5/skin", fake.RequestedUrls[0]);
            Assert.Equal("Bearer token", fake.LastRawHeaders["Authorization"]);
            string body = Encoding.UTF8.GetString(fake.LastRawBody);
            Assert.Contains("name=\"model\"\r\n\r\n\r\n", body);
        }

        [Fact]
        public async Task MicrosoftCapeListAndSwitchUseActiveCapeEndpoint()
        {
            var fake = new FakeHttpClient();
            fake.PostResponses["https://api.minecraftservices.com/minecraft/profile"] =
                MoonLauncher.Core.Json.JNode.Parse("{\"capes\":[{\"id\":\"cape-1\",\"alias\":\"Migrator\",\"state\":\"ACTIVE\",\"url\":\"https://textures.minecraft.net/cape\"},{\"id\":\"cape-2\",\"alias\":\"Cherry\",\"state\":\"INACTIVE\"}]}");
            var service = new SkinChangeService(fake);

            var capes = await service.ListMicrosoftCapesAsync("mc-token", CancellationToken.None);

            Assert.Equal(2, capes.Count);
            Assert.True(capes[0].IsActive);
            Assert.False(capes[1].IsActive);
            Assert.Equal("cape-2", capes[1].Id);

            await service.SetMicrosoftCapeAsync("mc-token", "cape-2", CancellationToken.None);
            Assert.Equal("PUT https://api.minecraftservices.com/minecraft/profile/capes/active", fake.RequestedUrls[1]);
            Assert.Equal("{\"capeId\":\"cape-2\"}", Encoding.UTF8.GetString(fake.LastRawBody));

            await service.SetMicrosoftCapeAsync("mc-token", null, CancellationToken.None);
            Assert.Equal("DELETE https://api.minecraftservices.com/minecraft/profile/capes/active", fake.RequestedUrls[2]);
        }

        [Fact]
        public void NormalizeUploadDetectsSlimFromTransparency()
        {
            byte[] bgra = new byte[64 * 4 * 64];
            byte[] normalized = SkinChangeService.NormalizeUpload(bgra, 64, 64, 64 * 4, out bool isSlim);

            Assert.NotNull(normalized);
            Assert.True(isSlim);
        }
    }
}
