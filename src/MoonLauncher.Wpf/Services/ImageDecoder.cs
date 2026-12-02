using System;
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

        public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
        {
            return Task.Run(() => DecodeAvatarCore(source, alex));
        }

        private static byte[] DecodeCore(byte[] source, int maxWidth)
        {
            if (source == null || source.Length == 0)
            {
                return null;
            }

            try
            {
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

                return Encode(frame);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static byte[] DecodeAvatarCore(byte[] source, bool alex)
        {
            try
            {
                BitmapSource skin = LoadSkin(source, alex);
                if (skin.PixelWidth <= 16 && skin.PixelWidth == skin.PixelHeight)
                {
                    return Encode(skin);
                }

                if (skin.PixelWidth < 48 || skin.PixelHeight < 16)
                {
                    return null;
                }

                BitmapSource bgra = ToBgra32(skin);
                int stride = bgra.PixelWidth * 4;
                var skinPixels = new byte[stride * bgra.PixelHeight];
                bgra.CopyPixels(skinPixels, stride, 0);
                var avatar = new WriteableBitmap(8, 8, 96, 96, PixelFormats.Bgra32, null);
                avatar.WritePixels(new System.Windows.Int32Rect(0, 0, 8, 8),
                    ComposeAvatar(skinPixels, stride, bgra.PixelHeight >= 64), 32, 0);
                avatar.Freeze();
                return Encode(avatar);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static BitmapSource ToBgra32(BitmapSource source)
        {
            if (source.Format == PixelFormats.Bgra32)
            {
                return source;
            }

            var converted = new FormatConvertedBitmap();
            converted.BeginInit();
            converted.Source = source;
            converted.DestinationFormat = PixelFormats.Bgra32;
            converted.EndInit();
            converted.Freeze();
            return converted;
        }

        private static byte[] ComposeAvatar(byte[] skin, int skinStride, bool hasHat)
        {
            var avatar = new byte[8 * 4 * 8];
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    int sourceIndex = (y + 8) * skinStride + (x + 8) * 4;
                    int targetIndex = (y * 8 + x) * 4;
                    Array.Copy(skin, sourceIndex, avatar, targetIndex, 4);
                    if (hasHat)
                    {
                        BlendPixel(skin, (y + 8) * skinStride + (x + 40) * 4, avatar, targetIndex);
                    }
                }
            }

            return avatar;
        }

        private static void BlendPixel(byte[] source, int sourceIndex, byte[] target, int targetIndex)
        {
            int sourceAlpha = source[sourceIndex + 3];
            if (sourceAlpha == 0)
            {
                return;
            }

            int targetAlpha = target[targetIndex + 3];
            int outputAlpha = sourceAlpha + (targetAlpha * (255 - sourceAlpha) + 127) / 255;
            for (int channel = 0; channel < 3; channel++)
            {
                int numerator = source[sourceIndex + channel] * sourceAlpha * 255
                    + target[targetIndex + channel] * targetAlpha * (255 - sourceAlpha);
                int denominator = outputAlpha * 255;
                target[targetIndex + channel] = denominator == 0
                    ? (byte)0
                    : (byte)((numerator + denominator / 2) / denominator);
            }

            target[targetIndex + 3] = (byte)outputAlpha;
        }

        private static BitmapSource LoadSkin(byte[] source, bool alex)
        {
            if (source != null && source.Length > 0)
            {
                var image = new BitmapImage();
                using (var stream = new MemoryStream(source))
                {
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                    return image;
                }
            }

            string name = alex ? "alex" : "steve";
            return BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Skins/" + name + ".png", UriKind.Absolute));
        }

        private static byte[] Encode(BitmapSource frame)
        {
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
