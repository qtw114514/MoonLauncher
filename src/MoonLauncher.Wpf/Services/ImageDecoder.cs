using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.Wpf.Services
{
    public sealed class ImageDecoder : IImageDecoder, ISkinImageDecoder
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

                if (!AvatarComposer.IsValidSkinSize(skin.PixelWidth, skin.PixelHeight))
                {
                    return null;
                }

                BitmapSource bgra = ToBgra32(skin);
                int stride = bgra.PixelWidth * 4;
                var skinPixels = new byte[stride * bgra.PixelHeight];
                bgra.CopyPixels(skinPixels, stride, 0);
                var avatar = new WriteableBitmap(8, 8, 96, 96, PixelFormats.Bgra32, null);
                avatar.WritePixels(new System.Windows.Int32Rect(0, 0, 8, 8),
                    AvatarComposer.ComposeAvatarBgra(skinPixels, bgra.PixelWidth, bgra.PixelHeight, stride), 32, 0);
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

        public Task<SkinUploadData> DecodeForUploadAsync(byte[] source)
        {
            return Task.Run(() =>
            {
                BitmapSource skin = LoadSkin(source, false);
                if (!AvatarComposer.IsValidSkinSize(skin.PixelWidth, skin.PixelHeight))
                {
                    return null;
                }

                BitmapSource bgra = ToBgra32(skin);
                int stride = bgra.PixelWidth * 4;
                var pixels = new byte[stride * bgra.PixelHeight];
                bgra.CopyPixels(pixels, stride, 0);
                byte[] normalized = SkinNormalizer.Normalize(pixels, bgra.PixelWidth, bgra.PixelHeight, stride);
                if (normalized == null)
                {
                    return null;
                }

                bool slim = AvatarComposer.DetectSlim(normalized, 64, 64, 64 * 4);
                var normalizedBitmap = new WriteableBitmap(64, 64, 96, 96, PixelFormats.Bgra32, null);
                normalizedBitmap.WritePixels(new System.Windows.Int32Rect(0, 0, 64, 64), normalized, 64 * 4, 0);
                normalizedBitmap.Freeze();
                return new SkinUploadData { PngBytes = Encode(normalizedBitmap), IsSlim = slim };
            });
        }

        public Task<SkinPreviewFrame> DecodeForPreviewAsync(byte[] source, bool slim, int scaleFactor, double yawDegrees, double pitchDegrees)
        {
            return Task.Run(() =>
            {
                BitmapSource skin = LoadSkin(source, false);
                if (!AvatarComposer.IsValidSkinSize(skin.PixelWidth, skin.PixelHeight))
                {
                    return null;
                }

                BitmapSource bgra = ToBgra32(skin);
                int stride = bgra.PixelWidth * 4;
                var pixels = new byte[stride * bgra.PixelHeight];
                bgra.CopyPixels(pixels, stride, 0);
                byte[] normalized = SkinNormalizer.Normalize(pixels, bgra.PixelWidth, bgra.PixelHeight, stride);
                return normalized == null ? null : SkinPreview3DRenderer.Render(normalized, slim, scaleFactor, yawDegrees, pitchDegrees);
            });
        }

        public Task<bool> DetectSlimAsync(byte[] source)
        {
            return Task.Run(() =>
            {
                if (source == null || source.Length == 0)
                {
                    return false;
                }

                try
                {
                    BitmapSource skin = LoadSkin(source, false);
                    if (!AvatarComposer.IsValidSkinSize(skin.PixelWidth, skin.PixelHeight))
                    {
                        return false;
                    }

                    BitmapSource bgra = ToBgra32(skin);
                    int stride = bgra.PixelWidth * 4;
                    var pixels = new byte[stride * bgra.PixelHeight];
                    bgra.CopyPixels(pixels, stride, 0);
                    return AvatarComposer.DetectSlim(pixels, bgra.PixelWidth, bgra.PixelHeight, stride);
                }
                catch (Exception)
                {
                    return false;
                }
            });
        }

        public Task<byte[]> EncodePreviewAsync(SkinPreviewFrame frame)
        {
            if (frame == null || frame.Pixels == null || frame.Width <= 0 || frame.Height <= 0)
            {
                return Task.FromResult<byte[]>(null);
            }

            var bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null);
            bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, frame.Width, frame.Height), frame.Pixels, frame.Width * 4, 0);
            bitmap.Freeze();
            return Task.FromResult(Encode(bitmap));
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
