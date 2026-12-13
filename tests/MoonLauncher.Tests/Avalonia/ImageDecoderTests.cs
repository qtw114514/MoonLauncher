using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MoonLauncher.Avalonia.Services;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(MoonLauncher.Tests.Avalonia.TestAppBuilder))]

namespace MoonLauncher.Tests.Avalonia
{
    public static class TestAppBuilder
    {
        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<Application>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia();
        }
    }

    [CollectionDefinition("AvaloniaHeadless", DisableParallelization = true)]
    public sealed class AvaloniaHeadlessCollection
    {
    }

    [Collection("AvaloniaHeadless")]
    public sealed class ImageDecoderTests
    {
        [AvaloniaFact]
        public async Task DecodeScalesLargeImageProportionallyToMaxWidth()
        {
            byte[] source = CreateBitmap(256, 64);
            var decoder = new ImageDecoder();

            byte[] png = await decoder.DecodeAsync(source, 128);

            Assert.NotNull(png);
            using (var input = new MemoryStream(png))
            using (var bitmap = new Bitmap(input))
            {
                Assert.Equal(new PixelSize(128, 32), bitmap.PixelSize);
            }
        }

        [AvaloniaFact]
        public async Task DecodeReturnsNullForCorruptedImage()
        {
            var decoder = new ImageDecoder();

            byte[] png = await decoder.DecodeAsync(new byte[] { 1, 2, 3, 4 }, 128);

            Assert.Null(png);
        }

        [AvaloniaFact]
        public async Task DecodeAvatarStillCropsSkinToEightByEight()
        {
            byte[] source = CreateBitmap(64, 64);
            var decoder = new ImageDecoder();

            byte[] png = await decoder.DecodeAvatarAsync(source, false);

            Assert.NotNull(png);
            using (var input = new MemoryStream(png))
            using (var bitmap = new Bitmap(input))
            {
                Assert.Equal(new PixelSize(8, 8), bitmap.PixelSize);
            }
        }

        private static byte[] CreateBitmap(int width, int height)
        {
            using (var bitmap = new WriteableBitmap(
                new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
            using (var output = new MemoryStream())
            {
                bitmap.Save(output);
                return output.ToArray();
            }
        }
    }
}
