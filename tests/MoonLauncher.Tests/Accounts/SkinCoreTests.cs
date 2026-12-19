using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonLauncher.Core.Accounts;
using MoonLauncher.Core.Json;
using Xunit;

namespace MoonLauncher.Tests.Accounts
{
    public sealed class SkinCoreTests : IDisposable
    {
        private readonly string _dir;

        public SkinCoreTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ml-skincore-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void NormalizeConvertsLegacy64x32AndMirrorsLimbs()
        {
            byte[] legacy = new byte[64 * 4 * 32];
            FillRect(legacy, 64 * 4, 44, 16, 4, 4, 0, 0, 255, 255);
            FillRect(legacy, 64 * 4, 4, 20, 4, 12, 255, 0, 0, 255);

            byte[] normalized = SkinNormalizer.Normalize(legacy, 64, 32, 64 * 4);

            Assert.NotNull(normalized);
            Assert.Equal(64 * 4 * 64, normalized.Length);
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, PixelAt(normalized, 64 * 4, 36, 48));
            Assert.Equal(new byte[] { 255, 0, 0, 255 }, PixelAt(normalized, 64 * 4, 20, 52));
        }

        [Fact]
        public void DetectSlimUsesTransparencyOrAllBlackStrips()
        {
            byte[] wide = new byte[64 * 4 * 64];
            FillRect(wide, 64 * 4, 50, 16, 2, 4, 10, 10, 10, 255);
            FillRect(wide, 64 * 4, 54, 20, 2, 12, 10, 10, 10, 255);
            FillRect(wide, 64 * 4, 42, 48, 2, 4, 10, 10, 10, 255);
            FillRect(wide, 64 * 4, 46, 52, 2, 12, 10, 10, 10, 255);
            Assert.False(AvatarComposer.DetectSlim(wide, 64, 64, 64 * 4));

            byte[] transparent = new byte[64 * 4 * 64];
            Assert.True(AvatarComposer.DetectSlim(transparent, 64, 64, 64 * 4));

            byte[] black = new byte[64 * 4 * 64];
            FillRect(black, 64 * 4, 50, 16, 2, 4, 0, 0, 0, 255);
            FillRect(black, 64 * 4, 54, 20, 2, 12, 0, 0, 0, 255);
            FillRect(black, 64 * 4, 42, 48, 2, 4, 0, 0, 0, 255);
            FillRect(black, 64 * 4, 46, 52, 2, 12, 0, 0, 0, 255);
            Assert.True(AvatarComposer.DetectSlim(black, 64, 64, 64 * 4));
        }

        [Fact]
        public void RenderFrontProducesScaledFullBodyFrame()
        {
            byte[] skin = new byte[64 * 4 * 64];
            FillRect(skin, 64 * 4, 8, 8, 8, 8, 255, 255, 255, 255);
            FillRect(skin, 64 * 4, 20, 20, 8, 12, 0, 128, 0, 255);

            SkinPreviewFrame frame = SkinPreviewRenderer.RenderFront(skin, false, 4);

            Assert.NotNull(frame);
            Assert.Equal(64, frame.Width);
            Assert.Equal(128, frame.Height);
            Assert.Equal(64 * 128 * 4, frame.Pixels.Length);
            int headIndex = ((2 * 4 + 2) * frame.Width + (4 * 4 + 2)) * 4;
            Assert.Equal(255, frame.Pixels[headIndex + 3]);
        }

        [Fact]
        public async Task OfflineSkinStoreImportValidatesAndClears()
        {
            var account = new OfflineAccount("OfflinePlayer", false) { Id = "offline-1" };
            var store = new OfflineSkinStore(_dir);
            string source = Path.Combine(_dir, "source.png");
            File.WriteAllBytes(source, FakePng(64, 64));

            string imported = await store.ImportAsync(account, source, true, CancellationToken.None);

            Assert.True(File.Exists(imported));
            Assert.True(account.CustomSlim);
            byte[] read = await store.ReadCustomSkinAsync(account, CancellationToken.None);
            Assert.NotNull(read);

            store.ClearCustomSkin(account);
            Assert.Null(account.CustomSkinPath);
            Assert.False(File.Exists(imported));
        }

        [Fact]
        public void AccountStoreRoundtripPersistsOfflineCustomSkin()
        {
            string path = Path.Combine(_dir, "accounts.json");
            var settings = new MoonLauncher.Core.Settings.Settings(Path.Combine(_dir, "settings.json"));
            var store = new AccountStore(settings, new PlainCipher(), path);
            var account = new OfflineAccount("OfflinePlayer", false)
            {
                Id = "offline-1",
                Skin = "alex",
                CustomSkinPath = Path.Combine(_dir, "custom.png"),
                CustomSlim = true,
                CustomCapePath = Path.Combine(_dir, "cape.png"),
            };
            store.Add(account);
            store.Save();

            var reloaded = new AccountStore(settings, new PlainCipher(), path);
            OfflineAccount offline = null;
            foreach (IAccount item in reloaded.List())
            {
                if (item.Id == "offline-1")
                {
                    offline = item as OfflineAccount;
                }
            }

            Assert.NotNull(offline);
            Assert.Equal("alex", offline.Skin);
            Assert.Equal(account.CustomSkinPath, offline.CustomSkinPath);
            Assert.True(offline.CustomSlim);
            Assert.Equal(account.CustomCapePath, offline.CustomCapePath);
        }

        [Fact]
        public void Render3DProducesOpaqueBodyAndRotationChangesPixels()
        {
            byte[] skin = new byte[64 * 4 * 64];
            FillRect(skin, 64 * 4, 0, 0, 64, 64, 20, 120, 220, 255);

            SkinPreviewFrame front = SkinPreview3DRenderer.Render(skin, false, 4, 0, 0);
            SkinPreviewFrame rotated = SkinPreview3DRenderer.Render(skin, false, 4, 90, 0);

            Assert.NotNull(front);
            Assert.Equal(64, front.Width);
            Assert.Equal(128, front.Height);
            Assert.NotEqual(front.Pixels, rotated.Pixels);
            int center = ((16 * 4) * front.Width + 8 * 4) * 4;
            Assert.Equal(255, front.Pixels[center + 3]);
            Assert.Equal(220, front.Pixels[center + 2]);
        }

        [Fact]
        public void YggdrasilWebsiteUrlStripsApiSuffix()
        {
            Assert.Equal("https://littleskin.cn", new YggdrasilAccount { BaseUrl = "https://littleskin.cn/api/yggdrasil" }.WebsiteUrl);
            Assert.Equal("https://littleskin.cn", new YggdrasilAccount { BaseUrl = "https://littleskin.cn/api/yggdrasil/" }.WebsiteUrl);
            Assert.Equal("https://skin.example.org", new YggdrasilAccount { BaseUrl = "https://skin.example.org" }.WebsiteUrl);
        }

        private sealed class PlainCipher : IAccountCipher
        {
            public bool TryProtect(string plainText, out string protectedText)
            {
                protectedText = plainText;
                return plainText != null;
            }

            public bool TryUnprotect(string protectedText, out string plainText)
            {
                plainText = protectedText;
                return protectedText != null;
            }
        }

        private static byte[] FakePng(int width, int height)
        {
            var bytes = new byte[25];
            bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
            bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
            bytes[19] = (byte)width;
            bytes[23] = (byte)height;
            return bytes;
        }

        private static void FillRect(byte[] pixels, int stride, int x, int y, int w, int h, byte b, byte g, byte r, byte a)
        {
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    int index = (y + dy) * stride + (x + dx) * 4;
                    pixels[index] = b;
                    pixels[index + 1] = g;
                    pixels[index + 2] = r;
                    pixels[index + 3] = a;
                }
            }
        }

        private static byte[] PixelAt(byte[] pixels, int stride, int x, int y)
        {
            int index = y * stride + x * 4;
            var result = new byte[4];
            Array.Copy(pixels, index, result, 0, 4);
            return result;
        }
    }
}
