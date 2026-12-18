using System;

namespace MoonLauncher.Core.Accounts
{
    public static class AvatarComposer
    {
        public static bool IsValidSkinSize(int width, int height)
        {
            return width >= 64 && width % 64 == 0 && (height == width || height * 2 == width);
        }

        public static byte[] ComposeAvatarBgra(byte[] bgra, int width, int height, int stride)
        {
            if (!IsValidSkinSize(width, height) || stride < width * 4 || bgra == null || bgra.Length < stride * height)
            {
                return null;
            }

            int scale = width / 64;
            bool hasHat = HasVisibleHat(bgra, width, height, stride, scale);
            var avatar = new byte[8 * 4 * 8];
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    int faceIndex = (8 * scale + y * scale) * stride + (8 * scale + x * scale) * 4;
                    int targetIndex = (y * 8 + x) * 4;
                    Array.Copy(bgra, faceIndex, avatar, targetIndex, 4);
                    if (hasHat)
                    {
                        int hatIndex = (8 * scale + y * scale) * stride + (40 * scale + x * scale) * 4;
                        BlendPixel(bgra, hatIndex, avatar, targetIndex);
                    }
                }
            }

            return avatar;
        }

        public static bool DetectSlim(byte[] bgra, int width, int height, int stride)
        {
            if (!IsValidSkinSize(width, height) || height < width || stride < width * 4 || bgra == null || bgra.Length < stride * height)
            {
                return false;
            }

            int scale = width / 64;
            return ArmStripHasTransparency(bgra, stride, 50 * scale, 16 * scale, 2 * scale, 4 * scale)
                || ArmStripHasTransparency(bgra, stride, 54 * scale, 20 * scale, 2 * scale, 12 * scale)
                || ArmStripHasTransparency(bgra, stride, 42 * scale, 48 * scale, 2 * scale, 4 * scale)
                || ArmStripHasTransparency(bgra, stride, 46 * scale, 52 * scale, 2 * scale, 12 * scale)
                || (ArmStripAllBlack(bgra, stride, 50 * scale, 16 * scale, 2 * scale, 4 * scale)
                    && ArmStripAllBlack(bgra, stride, 54 * scale, 20 * scale, 2 * scale, 12 * scale)
                    && ArmStripAllBlack(bgra, stride, 42 * scale, 48 * scale, 2 * scale, 4 * scale)
                    && ArmStripAllBlack(bgra, stride, 46 * scale, 52 * scale, 2 * scale, 12 * scale));
        }

        private static bool ArmStripHasTransparency(byte[] bgra, int stride, int x0, int y0, int w, int h)
        {
            for (int y = y0; y < y0 + h; y++)
            {
                for (int x = x0; x < x0 + w; x++)
                {
                    if (bgra[y * stride + x * 4 + 3] != 255)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool ArmStripAllBlack(byte[] bgra, int stride, int x0, int y0, int w, int h)
        {
            for (int y = y0; y < y0 + h; y++)
            {
                for (int x = x0; x < x0 + w; x++)
                {
                    int index = y * stride + x * 4;
                    if (bgra[index + 3] != 255 || bgra[index] != 0 || bgra[index + 1] != 0 || bgra[index + 2] != 0)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool HasVisibleHat(byte[] bgra, int width, int height, int stride, int scale)
        {
            bool legacy = height * 2 == width;
            bool allBlack = true;
            for (int y = 8 * scale; y < 16 * scale; y++)
            {
                for (int x = 40 * scale; x < 48 * scale; x++)
                {
                    int index = y * stride + x * 4;
                    byte alpha = bgra[index + 3];
                    if (legacy && alpha < 255)
                    {
                        return true;
                    }

                    if (alpha != 255 || bgra[index] != 0 || bgra[index + 1] != 0 || bgra[index + 2] != 0)
                    {
                        allBlack = false;
                    }
                }
            }

            return !legacy && !allBlack;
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
    }
}
