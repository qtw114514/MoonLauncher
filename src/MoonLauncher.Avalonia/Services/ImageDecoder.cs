using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MoonLauncher.Abstractions.Ui;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class ImageDecoder : IImageDecoder
    {
        public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
        {
            if (source == null || source.Length == 0)
            {
                return Task.FromResult<byte[]>(null);
            }

            return Task.Run(() => DecodeCore(source, maxWidth));
        }

        private static byte[] DecodeCore(byte[] source, int maxWidth)
        {
            try
            {
                using (var input = new MemoryStream(source))
                using (var bitmap = new Bitmap(input))
                using (var output = new MemoryStream())
                {
                    if (maxWidth > 0 && bitmap.PixelSize.Width > maxWidth)
                    {
                        double scale = maxWidth / (double)bitmap.PixelSize.Width;
                        var size = new PixelSize(maxWidth, Math.Max(1, (int)Math.Round(bitmap.PixelSize.Height * scale)));
                        using (Bitmap scaled = bitmap.CreateScaledBitmap(size))
                        {
                            scaled.Save(output);
                        }
                    }
                    else
                    {
                        bitmap.Save(output);
                    }

                    return output.ToArray();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public Task<byte[]> DecodeAvatarAsync(byte[] source, bool alex)
        {
            return Task.Run(() => DecodeAvatarCore(source, alex));
        }

        private static byte[] DecodeAvatarCore(byte[] source, bool alex)
        {
            try
            {
                using (Bitmap skin = LoadSkin(source, alex))
                using (var output = new MemoryStream())
                {
                    if (skin.PixelSize.Width <= 16 && skin.PixelSize.Width == skin.PixelSize.Height)
                    {
                        skin.Save(output);
                        return output.ToArray();
                    }

                    if (skin.PixelSize.Width < 48 || skin.PixelSize.Height < 16)
                    {
                        return null;
                    }

                    int width = skin.PixelSize.Width;
                    int height = skin.PixelSize.Height;
                    using (var readable = new WriteableBitmap(
                        new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
                    using (var avatar = new WriteableBitmap(
                        new PixelSize(8, 8), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul))
                    {
                        byte[] skinPixels;
                        int skinStride;
                        using (ILockedFramebuffer frame = readable.Lock())
                        {
                            skinStride = frame.RowBytes;
                            skinPixels = new byte[skinStride * height];
                            skin.CopyPixels(new PixelRect(0, 0, width, height), frame.Address, skinPixels.Length, skinStride);
                            Marshal.Copy(frame.Address, skinPixels, 0, skinPixels.Length);
                        }

                        Unpremultiply(skinPixels);
                        using (ILockedFramebuffer frame = avatar.Lock())
                        {
                            byte[] avatarPixels = ComposeAvatar(skinPixels, skinStride, frame.RowBytes, height >= 64);
                            Marshal.Copy(avatarPixels, 0, frame.Address, avatarPixels.Length);
                        }

                        avatar.Save(output);
                        return output.ToArray();
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Bitmap 解码输出预乘 BGRA；source-over 公式使用非预乘颜色
        private static void Unpremultiply(byte[] pixels)
        {
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                if (alpha == 0 || alpha == 255)
                {
                    continue;
                }

                for (int channel = 0; channel < 3; channel++)
                {
                    pixels[i + channel] = (byte)Math.Min(255, (pixels[i + channel] * 255 + alpha / 2) / alpha);
                }
            }
        }

        private static byte[] ComposeAvatar(byte[] skin, int skinStride, int avatarStride, bool hasHat)
        {
            var avatar = new byte[avatarStride * 8];
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    int sourceIndex = (y + 8) * skinStride + (x + 8) * 4;
                    int targetIndex = y * avatarStride + x * 4;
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

        private static Bitmap LoadSkin(byte[] source, bool alex)
        {
            if (source != null && source.Length > 0)
            {
                return new Bitmap(new MemoryStream(source));
            }

            string name = alex ? "alex" : "steve";
            return new Bitmap(AssetLoader.Open(new Uri("avares://MoonLauncher.Avalonia/Assets/Skins/" + name + ".png")));
        }
    }
}
