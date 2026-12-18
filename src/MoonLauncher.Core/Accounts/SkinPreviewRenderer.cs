using System;

namespace MoonLauncher.Core.Accounts
{
    public sealed class SkinPreviewFrame
    {
        public int Width { get; set; }

        public int Height { get; set; }

        public byte[] Pixels { get; set; }
    }

    public static class SkinPreviewRenderer
    {
        public static SkinPreviewFrame RenderFront(byte[] normalizedBgra64, bool slim, int scaleFactor)
        {
            if (normalizedBgra64 == null || normalizedBgra64.Length < 64 * 4 * 64)
            {
                return null;
            }

            if (scaleFactor < 1)
            {
                scaleFactor = 1;
            }

            int armWidth = slim ? 3 : 4;
            int torsoX = armWidth;
            var canvas = new byte[16 * 32 * 4];
            DrawHead(canvas, normalizedBgra64, torsoX);
            DrawTorso(canvas, normalizedBgra64, torsoX);
            DrawArm(canvas, normalizedBgra64, slim, 0, true);
            DrawArm(canvas, normalizedBgra64, slim, armWidth + 8, false);
            DrawLeg(canvas, normalizedBgra64, torsoX, true);
            DrawLeg(canvas, normalizedBgra64, torsoX + 4, false);

            var scaled = new byte[16 * scaleFactor * 32 * scaleFactor * 4];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    int sourceIndex = (y * 16 + x) * 4;
                    for (int dy = 0; dy < scaleFactor; dy++)
                    {
                        for (int dx = 0; dx < scaleFactor; dx++)
                        {
                            int targetIndex = ((y * scaleFactor + dy) * 16 * scaleFactor + (x * scaleFactor + dx)) * 4;
                            Array.Copy(canvas, sourceIndex, scaled, targetIndex, 4);
                        }
                    }
                }
            }

            return new SkinPreviewFrame
            {
                Width = 16 * scaleFactor,
                Height = 32 * scaleFactor,
                Pixels = scaled,
            };
        }

        private static void DrawHead(byte[] canvas, byte[] skin, int x)
        {
            DrawPart(canvas, skin, 8, 8, 8, 8, x, 0, 8, 8);
            DrawPart(canvas, skin, 40, 8, 8, 8, x, 0, 8, 8);
        }

        private static void DrawTorso(byte[] canvas, byte[] skin, int x)
        {
            DrawPart(canvas, skin, 20, 20, 8, 12, x, 8, 8, 12);
            DrawPart(canvas, skin, 20, 36, 8, 12, x, 8, 8, 12);
        }

        private static void DrawArm(byte[] canvas, byte[] skin, bool slim, int x, bool right)
        {
            int width = slim ? 3 : 4;
            if (right)
            {
                DrawPart(canvas, skin, 44, 20, width, 12, x, 8, width, 12);
                DrawPart(canvas, skin, 44, 36, width, 12, x, 8, width, 12);
            }
            else
            {
                DrawPart(canvas, skin, 36, 52, width, 12, x, 8, width, 12);
                DrawPart(canvas, skin, 52, 52, width, 12, x, 8, width, 12);
            }
        }

        private static void DrawLeg(byte[] canvas, byte[] skin, int x, bool right)
        {
            if (right)
            {
                DrawPart(canvas, skin, 4, 20, 4, 12, x, 20, 4, 12);
                DrawPart(canvas, skin, 4, 36, 4, 12, x, 20, 4, 12);
            }
            else
            {
                DrawPart(canvas, skin, 20, 52, 4, 12, x, 20, 4, 12);
                DrawPart(canvas, skin, 4, 52, 4, 12, x, 20, 4, 12);
            }
        }

        private static void DrawPart(byte[] canvas, byte[] skin, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh)
        {
            for (int y = 0; y < dh; y++)
            {
                for (int x = 0; x < dw; x++)
                {
                    int sourceIndex = (sy + y) * 64 * 4 + (sx + x) * 4;
                    int targetIndex = ((dy + y) * 16 + (dx + x)) * 4;
                    byte alpha = skin[sourceIndex + 3];
                    if (alpha == 0)
                    {
                        continue;
                    }

                    int existingAlpha = canvas[targetIndex + 3];
                    if (alpha == 255 || existingAlpha == 0)
                    {
                        Array.Copy(skin, sourceIndex, canvas, targetIndex, 4);
                    }
                    else
                    {
                        BlendPixel(skin, sourceIndex, canvas, targetIndex);
                    }
                }
            }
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
