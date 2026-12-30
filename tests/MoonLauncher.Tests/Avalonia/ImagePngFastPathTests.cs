using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MoonLauncher.Avalonia.Services;
using Xunit;

namespace MoonLauncher.Tests.Avalonia
{
    public sealed class ImagePngFastPathTests
    {
        [AvaloniaFact]
        public async Task SmallPngWithinLimitReturnsOriginalPngBytesWithoutReencode()
        {
            byte[] source = CreatePng(64, 64);
            var decoder = new ImageDecoder();

            byte[] result = await decoder.DecodeAsync(source, 128);

            Assert.Same(source, result);
            using (var bitmap = new Bitmap(new MemoryStream(result)))
            {
                Assert.Equal(new PixelSize(64, 64), bitmap.PixelSize);
            }
        }

        [AvaloniaFact]
        public async Task WidePngStillScalesDownToRequestedWidth()
        {
            byte[] source = CreatePng(256, 64);
            var decoder = new ImageDecoder();

            byte[] result = await decoder.DecodeAsync(source, 128);

            Assert.NotSame(source, result);
            using (var bitmap = new Bitmap(new MemoryStream(result)))
            {
                Assert.Equal(new PixelSize(128, 32), bitmap.PixelSize);
            }
        }

        private static byte[] CreatePng(int w, int h)
        {
            using (var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms);
                return ms.ToArray();
            }
        }
    }
}
