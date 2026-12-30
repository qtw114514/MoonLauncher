using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MoonLauncher.Abstractions.Ui;
using MoonLauncher.Core.Accounts;

namespace MoonLauncher.Avalonia.Services
{
    public sealed class ImageDecoder : IImageDecoder, ISkinImageDecoder
    {
        public Task<byte[]> DecodeAsync(byte[] source, int maxWidth)
        {
            if (source == null || source.Length == 0)
            {
                return Task.FromResult<byte[]>(null);
            }

            if (maxWidth > 0 && IsPngWithinWidth(source, maxWidth))
            {
                return Task.FromResult(source);
            }

            return Task.Run(() => DecodeCore(source, maxWidth));
        }

        private static bool IsPngWithinWidth(byte[] source, int maxWidth)
        {
            if (source.Length < 33
                || source[0] != 0x89 || source[1] != 0x50 || source[2] != 0x4E || source[3] != 0x47
                || source[4] != 0x0D || source[5] != 0x0A || source[6] != 0x1A || source[7] != 0x0A
                || source[12] != 0x49 || source[13] != 0x48 || source[14] != 0x44 || source[15] != 0x52)
            {
                return false;
            }

            uint width = ((uint)source[16] << 24) | ((uint)source[17] << 16) | ((uint)source[18] << 8) | source[19];
            uint height = ((uint)source[20] << 24) | ((uint)source[21] << 16) | ((uint)source[22] << 8) | source[23];
            return width > 0 && height > 0 && width <= (uint)maxWidth;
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

                    int width = skin.PixelSize.Width;
                    int height = skin.PixelSize.Height;
                    if (!AvatarComposer.IsValidSkinSize(width, height))
                    {
                        return null;
                    }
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
                            byte[] avatarPixels = AvatarComposer.ComposeAvatarBgra(skinPixels, width, height, skinStride);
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

        public Task<SkinUploadData> DecodeForUploadAsync(byte[] source)
        {
            return Task.Run(() =>
            {
                using (Bitmap skin = LoadSkin(source, false))
                {
                    int width = skin.PixelSize.Width;
                    int height = skin.PixelSize.Height;
                    if (!AvatarComposer.IsValidSkinSize(width, height))
                    {
                        return null;
                    }

                    using (var readable = new WriteableBitmap(
                        new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
                    {
                        byte[] pixels;
                        int stride;
                        using (ILockedFramebuffer frame = readable.Lock())
                        {
                            stride = frame.RowBytes;
                            pixels = new byte[stride * height];
                            skin.CopyPixels(new PixelRect(0, 0, width, height), frame.Address, pixels.Length, stride);
                            Marshal.Copy(frame.Address, pixels, 0, pixels.Length);
                        }

                        Unpremultiply(pixels);
                        byte[] normalized = SkinNormalizer.Normalize(pixels, width, height, stride);
                        if (normalized == null)
                        {
                            return null;
                        }

                        bool slim = AvatarComposer.DetectSlim(normalized, 64, 64, 64 * 4);
                        using (var output = new MemoryStream())
                        using (var target = new WriteableBitmap(
                            new PixelSize(64, 64), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul))
                        {
                            using (ILockedFramebuffer frame = target.Lock())
                            {
                                Marshal.Copy(normalized, 0, frame.Address, normalized.Length);
                            }

                            target.Save(output);
                            return new SkinUploadData { PngBytes = output.ToArray(), IsSlim = slim };
                        }
                    }
                }
            });
        }

        public Task<byte[]> EncodePreviewAsync(SkinPreviewFrame frame)
        {
            return Task.Run(() =>
            {
                if (frame == null || frame.Pixels == null || frame.Width <= 0 || frame.Height <= 0)
                {
                    return null;
                }

                using (var target = new WriteableBitmap(
                    new PixelSize(frame.Width, frame.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul))
                using (var output = new MemoryStream())
                {
                    using (ILockedFramebuffer buffer = target.Lock())
                    {
                        Marshal.Copy(frame.Pixels, 0, buffer.Address, frame.Pixels.Length);
                    }

                    target.Save(output);
                    return output.ToArray();
                }
            });
        }

        public Task<SkinPreviewFrame> DecodeForPreviewAsync(byte[] source, bool slim, int scaleFactor, double yawDegrees, double pitchDegrees)
        {
            return Task.Run(() =>
            {
                using (Bitmap skin = LoadSkin(source, false))
                {
                    int width = skin.PixelSize.Width;
                    int height = skin.PixelSize.Height;
                    if (!AvatarComposer.IsValidSkinSize(width, height))
                    {
                        return null;
                    }

                    using (var readable = new WriteableBitmap(
                        new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
                    {
                        byte[] pixels;
                        int stride;
                        using (ILockedFramebuffer frame = readable.Lock())
                        {
                            stride = frame.RowBytes;
                            pixels = new byte[stride * height];
                            skin.CopyPixels(new PixelRect(0, 0, width, height), frame.Address, pixels.Length, stride);
                            Marshal.Copy(frame.Address, pixels, 0, pixels.Length);
                        }

                        Unpremultiply(pixels);
                        byte[] normalized = SkinNormalizer.Normalize(pixels, width, height, stride);
                        return normalized == null ? null : SkinPreview3DRenderer.Render(normalized, slim, scaleFactor, yawDegrees, pitchDegrees);
                    }
                }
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
                    using (Bitmap skin = new Bitmap(new MemoryStream(source)))
                    {
                        int width = skin.PixelSize.Width;
                        int height = skin.PixelSize.Height;
                        if (!AvatarComposer.IsValidSkinSize(width, height))
                        {
                            return false;
                        }

                        using (var readable = new WriteableBitmap(
                            new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
                        {
                            byte[] pixels;
                            int stride;
                            using (ILockedFramebuffer frame = readable.Lock())
                            {
                                stride = frame.RowBytes;
                                pixels = new byte[stride * height];
                                skin.CopyPixels(new PixelRect(0, 0, width, height), frame.Address, pixels.Length, stride);
                                Marshal.Copy(frame.Address, pixels, 0, pixels.Length);
                            }

                            Unpremultiply(pixels);
                            return AvatarComposer.DetectSlim(pixels, width, height, stride);
                        }
                    }
                }
                catch (Exception)
                {
                    return false;
                }
            });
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
