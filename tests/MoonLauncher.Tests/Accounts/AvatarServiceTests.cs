using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Json;
using MoonLauncher.Tests.Game;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public class AvatarServiceTests : IDisposable
    {
        private const string Uuid = "069a79f4-44e9-4726-a5be-fca90e38aaf5";
        private const string FlatUuid = "069a79f444e94726a5befca90e38aaf5";
        private const string SkinUrl = "https://textures.minecraft.net/texture/example";

        private readonly string _dir;

        public AvatarServiceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-avatar-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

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
        public async Task MicrosoftSkinUsesSessionProfileAndTextureUrl()
        {
            var fake = new FakeHttpClient();
            byte[] png = FakePng(64, 64, 1);
            fake.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            fake.Blobs[SkinUrl] = png;
            var service = new AvatarService(fake, _dir);
            var account = new MicrosoftAccount { Uuid = Uuid };

            Assert.Equal(png, await service.GetAvatarAsync(account, CancellationToken.None));
        }

        [Fact]
        public async Task YggdrasilSkinUsesAccountSessionServer()
        {
            const string baseUrl = "https://littleskin.cn/api/yggdrasil";
            var fake = new FakeHttpClient();
            byte[] png = FakePng(64, 64, 2);
            fake.Texts[baseUrl + "/sessionserver/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            fake.Blobs[SkinUrl] = png;
            var service = new AvatarService(fake, _dir);
            var account = new YggdrasilAccount { Uuid = Uuid, BaseUrl = baseUrl + "/" };

            Assert.Equal(png, await service.GetAvatarAsync(account, CancellationToken.None));
        }

        [Fact]
        public async Task NetworkFailureFallsBackToCachedSkin()
        {
            var account = new MicrosoftAccount { Uuid = Uuid };
            byte[] png = FakePng(64, 64, 3);
            var online = new FakeHttpClient();
            online.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            online.Blobs[SkinUrl] = png;
            await new AvatarService(online, _dir).GetAvatarAsync(account, CancellationToken.None);

            byte[] cached = await new AvatarService(new FakeHttpClient(), _dir).GetAvatarAsync(account, CancellationToken.None);

            Assert.Equal(png, cached);
        }

        [Fact]
        public async Task NetworkFailureFallsBackToRenderedAvatarCache()
        {
            var account = new MicrosoftAccount { Uuid = Uuid };
            byte[] avatar = { 10, 11, 12 };
            new AvatarService(new FakeHttpClient(), _dir).SaveAvatar(account, avatar);

            byte[] cached = await new AvatarService(new FakeHttpClient(), _dir).GetAvatarAsync(account, CancellationToken.None);

            Assert.Equal(avatar, cached);
        }

        [Fact]
        public async Task UnsupportedAccountAndDownloadFailureReturnNull()
        {
            var service = new AvatarService(new FakeHttpClient(), _dir);

            Assert.Null(await service.GetAvatarAsync(new OfflineAccount("Steve"), CancellationToken.None));
            Assert.Null(await service.GetAvatarAsync(new MicrosoftAccount { Uuid = "abc" }, CancellationToken.None));
        }

        [Fact]
        public async Task InvalidTexturesPropertyReturnsNull()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] =
                "{\"properties\":[{\"name\":\"textures\",\"value\":\"not-base64\"}]}";
            var service = new AvatarService(fake, _dir);

            Assert.Null(await service.GetAvatarAsync(new MicrosoftAccount { Uuid = Uuid }, CancellationToken.None));
        }

        [Fact]
        public async Task CustomAvatarPersistsAndNetworkRefreshDoesNotOverwriteIt()
        {
            var account = new MicrosoftAccount { Id = "account-1", UserName = "Notch", Uuid = Uuid };
            var other = new MicrosoftAccount { Id = "account-2", UserName = "Alex", Uuid = Uuid };
            var fake = new FakeHttpClient();
            byte[] custom = { 20, 21, 22 };
            byte[] network = { 30, 31, 32 };
            fake.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            fake.Blobs[SkinUrl] = network;
            var service = new AvatarService(fake, _dir);
            IAccount changedAccount = null;
            service.Changed += changed => changedAccount = changed;

            service.SaveCustomAvatar(account, custom);
            await service.GetAvatarAsync(account, CancellationToken.None);

            Assert.Same(account, changedAccount);
            Assert.Equal(custom, new AvatarService(new FakeHttpClient(), _dir).GetCustomAvatar(account));
            Assert.Null(service.GetCustomAvatar(other));

            service.ResetCustomAvatar(account);

            Assert.Null(service.GetCustomAvatar(account));
        }

        [Fact]
        public async Task CancellationIsNotSwallowed()
        {
            var service = new AvatarService(new FakeHttpClient(), _dir);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetAvatarAsync(
                new MicrosoftAccount { Uuid = "abc" }, new CancellationToken(true)));
        }

        [Fact]
        public async Task MicrosoftUsesAuthenticatedProfileAsFallbackWhenTokenValid()
        {
            const string liveSkin = "https://textures.minecraft.net/texture/live";
            var fake = new FakeHttpClient();
            byte[] png = FakePng(64, 64, 4);
            fake.Texts["https://api.minecraftservices.com/minecraft/profile"] =
                "{\"skins\":[{\"url\":\"https://textures.minecraft.net/texture/old\",\"state\":\"INACTIVE\"},{\"url\":\"" + liveSkin + "\",\"state\":\"ACTIVE\"}]}";
            fake.Blobs[liveSkin] = png;
            var service = new AvatarService(fake, _dir);

            byte[] result = await service.GetAvatarAsync(new MicrosoftAccount
            {
                Uuid = Uuid,
                AccessToken = "mc-token",
                ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
            }, CancellationToken.None);

            Assert.Equal(png, result);
            Assert.Equal("https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid, fake.RequestedUrls[0]);
            Assert.Equal("https://api.minecraftservices.com/minecraft/profile", fake.RequestedUrls[1]);
        }

        [Fact]
        public async Task MicrosoftUsesSessionServerDirectlyWhenTokenExpired()
        {
            var fake = new FakeHttpClient();
            byte[] png = FakePng(64, 64, 5);
            fake.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            fake.Blobs[SkinUrl] = png;
            var service = new AvatarService(fake, _dir);

            byte[] result = await service.GetAvatarAsync(new MicrosoftAccount { Uuid = Uuid, AccessToken = "expired" }, CancellationToken.None);

            Assert.Equal(png, result);
            Assert.Equal(2, fake.RequestedUrls.Count);
            Assert.Equal("https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid, fake.RequestedUrls[0]);
            Assert.DoesNotContain("https://api.minecraftservices.com/minecraft/profile", fake.RequestedUrls);
        }

        [Fact]
        public void ClearCacheRemovesSkinAndAvatarButKeepsCustom()
        {
            var account = new MicrosoftAccount { Id = "a1", UserName = "Notch", Uuid = Uuid };
            var service = new AvatarService(new FakeHttpClient(), _dir);
            service.SaveAvatar(account, new byte[] { 1, 2 });
            service.SaveCustomAvatar(account, new byte[] { 3, 4 });

            service.ClearCache(account);

            Assert.NotNull(service.GetCustomAvatar(account));
        }

        [Fact]
        public async Task FreshCacheSkipsNetwork()
        {
            var account = new MicrosoftAccount { Uuid = Uuid };
            byte[] png = FakePng(64, 64, 6);
            var online = new FakeHttpClient();
            online.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            online.Blobs[SkinUrl] = png;
            await new AvatarService(online, _dir).GetAvatarAsync(account, CancellationToken.None);

            var offline = new FakeHttpClient();
            byte[] cached = await new AvatarService(offline, _dir).GetAvatarAsync(account, CancellationToken.None);

            Assert.Equal(png, cached);
            Assert.Empty(offline.RequestedUrls);
        }

        [Fact]
        public void ParseTextureInfoAndPngValidationAreIndependent()
        {
            JNode profile = JNode.Parse(ProfileJson(SkinUrl));
            JNode properties = profile["properties"];
            Assert.True(properties != null && properties.Count > 0, "properties missing");
            JNode property = properties.Get(0);
            string name = property["name"] == null ? null : property["name"].AsString();
            Assert.Equal("textures", name);
            string encoded = property["value"] == null ? null : property["value"].AsString();
            JNode root = JNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
            JNode skin = root["textures"]["SKIN"];
            Assert.True(skin != null, "SKIN node missing");
            string url = skin["url"] == null ? null : skin["url"].AsString();
            Assert.Equal(SkinUrl, url);
            SkinTextureInfo info = AvatarService.ReadSkinTextureInfo(profile);

            Assert.NotNull(info);
            Assert.Equal(SkinUrl, info.SkinUrl);
            Assert.True(AvatarService.IsValidSkinPng(FakePng(64, 64, 1)));
        }

        [Fact]
        public async Task OfflineCustomSkinIsPreferredForAvatar()
        {
            var fake = new FakeHttpClient();
            byte[] png = FakePng(64, 64, 9);
            string source = Path.Combine(_dir, "offline-skin.png");
            File.WriteAllBytes(source, png);
            var account = new OfflineAccount("Steve") { CustomSkinPath = source };
            var service = new AvatarService(fake, _dir);

            Assert.Equal(png, await service.GetAvatarAsync(account, CancellationToken.None));
            Assert.Empty(fake.RequestedUrls);
        }

        [Fact]
        public async Task MissingOfflineCustomSkinFallsBackToNull()
        {
            var account = new OfflineAccount("Steve") { CustomSkinPath = Path.Combine(_dir, "missing.png") };
            var service = new AvatarService(new FakeHttpClient(), _dir);

            Assert.Null(await service.GetAvatarAsync(account, CancellationToken.None));
        }

        [Fact]
        public async Task RejectsNonHttpSkinUrlAndOversizedSkinPayload()
        {
            var fake = new FakeHttpClient();
            fake.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson("file:///etc/passwd");
            var service = new AvatarService(fake, _dir);

            byte[] blocked = await service.GetAvatarAsync(new MicrosoftAccount { Uuid = Uuid }, CancellationToken.None);
            Assert.Null(blocked);
            Assert.DoesNotContain("file:///etc/passwd", fake.RequestedUrls);

            var oversizedFake = new FakeHttpClient();
            oversizedFake.Texts["https://sessionserver.mojang.com/session/minecraft/profile/" + FlatUuid] = ProfileJson(SkinUrl);
            byte[] oversizedPayload = new byte[AvatarService.MaxSkinBytes + 1];
            byte[] validHeader = FakePng(64, 64, 7);
            Buffer.BlockCopy(validHeader, 0, oversizedPayload, 0, validHeader.Length);
            oversizedFake.Blobs[SkinUrl] = oversizedPayload;
            byte[] oversized = await new AvatarService(oversizedFake, _dir).GetAvatarAsync(new MicrosoftAccount { Uuid = Uuid }, CancellationToken.None);
            Assert.Null(oversized);
        }

        private static byte[] FakePng(int width, int height, byte seed)
        {
            var bytes = new byte[25];
            bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
            bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
            bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
            bytes[24] = seed;
            return bytes;
        }

        private static string ProfileJson(string skinUrl)
        {
            string textures = "{\"textures\":{\"SKIN\":{\"url\":\"" + skinUrl + "\"}}}";
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(textures));
            return "{\"properties\":[{\"name\":\"textures\",\"value\":\"" + encoded + "\"}]}";
        }
    }
}
