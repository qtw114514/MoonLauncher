using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Wpf.Services
{
    public sealed class ImageDecoder : IImageDecoder
    {
        public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
        {
            return Task.Run(() => DecodeCore(source, maxWidth));
        }

        private static byte[] DecodeCore(byte[] source, int maxWidth)
        {
            if (source == null || source.Length == 0)
            {
                return null;
            }

            var image = new BitmapImage();
            using (var stream = new MemoryStream(source))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
            }

            BitmapSource frame = image;
            if (maxWidth > 0 && image.PixelWidth > maxWidth)
            {
                double scale = maxWidth / (double)image.PixelWidth;
                frame = BitmapFrame.Create(new TransformedBitmap(image, new ScaleTransform(scale, scale)));
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frame));
            using (var output = new MemoryStream())
            {
                encoder.Save(output);
                return output.ToArray();
            }
        }
    }
}
