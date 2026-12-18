using System;

namespace MoonLauncher.Core.Accounts
{
    public static class SkinNormalizer
    {
        private const int NormalizedSize = 64;

        public static bool IsLegacy(int width, int height)
        {
            return width == height * 2;
        }

        public static byte[] Normalize(byte[] bgra, int width, int height, int stride)
        {
            if (!AvatarComposer.IsValidSkinSize(width, height))
            {
                return null;
            }

            var result = new byte[NormalizedSize * 4 * NormalizedSize];
            int scale = width / NormalizedSize;
            for (int y = 0; y < NormalizedSize; y++)
            {
                for (int x = 0; x < NormalizedSize; x++)
                {
                    int srcY = Math.Min(y * scale, height - 1);
                    int sourceIndex = srcY * stride + x * scale * 4;
                    int targetIndex = (y * NormalizedSize + x) * 4;
                    Array.Copy(bgra, sourceIndex, result, targetIndex, 4);
                }
            }

            if (IsLegacy(width, height))
            {
                ConvertLegacy(result);
            }

            return result;
        }

        private static void ConvertLegacy(byte[] pixels)
        {
            CopyRelative(pixels, 4, 16, 20, 48, 4, 4);
            CopyRelative(pixels, 8, 16, 24, 48, 4, 4);
            CopyRelative(pixels, 0, 20, 24, 52, 4, 12);
            CopyRelative(pixels, 4, 20, 20, 52, 4, 12);
            CopyRelative(pixels, 8, 20, 16, 52, 4, 12);
            CopyRelative(pixels, 12, 20, 28, 52, 4, 12);
            CopyRelative(pixels, 44, 16, 36, 48, 4, 4);
            CopyRelative(pixels, 48, 16, 40, 48, 4, 4);
            CopyRelative(pixels, 40, 20, 40, 52, 4, 12);
            CopyRelative(pixels, 44, 20, 36, 52, 4, 12);
            CopyRelative(pixels, 48, 20, 32, 52, 4, 12);
            CopyRelative(pixels, 52, 20, 44, 52, 4, 12);
        }

        private static void CopyRelative(byte[] pixels, int sx, int sy, int dx, int dy, int w, int h)
        {
            int stride = NormalizedSize * 4;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int sourceIndex = (sy + y) * stride + (sx + x) * 4;
                    int targetIndex = (dy + y) * stride + (dx + (w - x - 1)) * 4;
                    Array.Copy(pixels, sourceIndex, pixels, targetIndex, 4);
                }
            }
        }
    }
}
