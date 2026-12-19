using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Accounts
{
    public static class SkinPreview3DRenderer
    {
        private const int SkinSize = 64;
        private const int CanvasWidth = 16;
        private const int CanvasHeight = 32;
        private const double ModelCenterX = 8;
        private const double ModelCenterY = 16;

        private sealed class Face
        {
            public double[] X = new double[4];
            public double[] Y = new double[4];
            public double[] Z = new double[4];
            public int U;
            public int V;
            public int Width;
            public int Height;
        }

        public static SkinPreviewFrame Render(byte[] normalizedBgra64, bool slim, int scaleFactor, double yawDegrees, double pitchDegrees)
        {
            if (normalizedBgra64 == null || normalizedBgra64.Length < SkinSize * SkinSize * 4 || scaleFactor <= 0)
            {
                return null;
            }

            List<Face> faces = BuildModel(slim);
            int width = CanvasWidth * scaleFactor;
            int height = CanvasHeight * scaleFactor;
            var pixels = new byte[width * height * 4];
            var depth = new double[width * height];
            for (int i = 0; i < depth.Length; i++)
            {
                depth[i] = double.NegativeInfinity;
            }

            double yaw = yawDegrees * Math.PI / 180.0;
            double pitch = pitchDegrees * Math.PI / 180.0;
            double cosY = Math.Cos(yaw);
            double sinY = Math.Sin(yaw);
            double cosP = Math.Cos(pitch);
            double sinP = Math.Sin(pitch);

            for (int f = 0; f < faces.Count; f++)
            {
                Rasterize(faces[f], normalizedBgra64, pixels, depth, width, height, scaleFactor, cosY, sinY, cosP, sinP);
            }

            return new SkinPreviewFrame { Width = width, Height = height, Pixels = pixels };
        }

        private static void Rasterize(Face face, byte[] skin, byte[] pixels, double[] depth, int width, int height, int scale, double cosY, double sinY, double cosP, double sinP)
        {
            var px = new double[4];
            var py = new double[4];
            var pz = new double[4];
            for (int i = 0; i < 4; i++)
            {
                double x = face.X[i] - ModelCenterX;
                double y = face.Y[i] - ModelCenterY;
                double z = face.Z[i];
                double rx = x * cosY + z * sinY;
                double rz = -x * sinY + z * cosY;
                double ry = y * cosP - rz * sinP;
                rz = y * sinP + rz * cosP;
                px[i] = (rx + ModelCenterX) * scale;
                py[i] = (ry + ModelCenterY) * scale;
                pz[i] = rz;
            }

            RasterizeTriangle(face, skin, pixels, depth, width, height, px, py, pz, 0, 1, 2, 0, 0, face.Width, 0, face.Width, face.Height);
            RasterizeTriangle(face, skin, pixels, depth, width, height, px, py, pz, 0, 2, 3, 0, 0, face.Width, face.Height, 0, face.Height);
        }

        private static void RasterizeTriangle(Face face, byte[] skin, byte[] pixels, double[] depth, int width, int height, double[] px, double[] py, double[] pz, int a, int b, int c, int ua, int va, int ub, int vb, int uc, int vc)
        {
            double area = (px[b] - px[a]) * (py[c] - py[a]) - (py[b] - py[a]) * (px[c] - px[a]);
            if (Math.Abs(area) < 0.000001)
            {
                return;
            }

            int minX = Math.Max(0, (int)Math.Floor(Math.Min(px[a], Math.Min(px[b], px[c]))));
            int maxX = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(px[a], Math.Max(px[b], px[c]))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(py[a], Math.Min(py[b], py[c]))));
            int maxY = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(py[a], Math.Max(py[b], py[c]))));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    double sx = x + 0.5;
                    double sy = y + 0.5;
                    double w0 = ((px[b] - sx) * (py[c] - sy) - (py[b] - sy) * (px[c] - sx)) / area;
                    double w1 = ((px[c] - sx) * (py[a] - sy) - (py[c] - sy) * (px[a] - sx)) / area;
                    double w2 = 1.0 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0)
                    {
                        continue;
                    }

                    double z = w0 * pz[a] + w1 * pz[b] + w2 * pz[c];
                    int target = y * width + x;
                    if (z <= depth[target] - 0.0001)
                    {
                        continue;
                    }

                    int u = face.U + Math.Min(face.Width - 1, Math.Max(0, (int)(w0 * ua + w1 * ub + w2 * uc)));
                    int v = face.V + Math.Min(face.Height - 1, Math.Max(0, (int)(w0 * va + w1 * vb + w2 * vc)));
                    int source = (v * SkinSize + u) * 4;
                    byte alpha = skin[source + 3];
                    if (alpha == 0)
                    {
                        continue;
                    }

                    int output = target * 4;
                    if (alpha == 255 || pixels[output + 3] == 0)
                    {
                        pixels[output] = skin[source];
                        pixels[output + 1] = skin[source + 1];
                        pixels[output + 2] = skin[source + 2];
                        pixels[output + 3] = alpha;
                    }
                    else
                    {
                        pixels[output] = (byte)((skin[source] * alpha + pixels[output] * (255 - alpha)) / 255);
                        pixels[output + 1] = (byte)((skin[source + 1] * alpha + pixels[output + 1] * (255 - alpha)) / 255);
                        pixels[output + 2] = (byte)((skin[source + 2] * alpha + pixels[output + 2] * (255 - alpha)) / 255);
                        pixels[output + 3] = (byte)Math.Max(pixels[output + 3], alpha);
                    }

                    if (alpha >= 128)
                    {
                        depth[target] = z;
                    }
                }
            }
        }

        private static List<Face> BuildModel(bool slim)
        {
            int arm = slim ? 3 : 4;
            var faces = new List<Face>();
            AddBox(faces, 4, 0, -4, 8, 8, 8, 0, 0, 8, 8, 8);
            AddBox(faces, 4, 8, -2, 8, 12, 4, 16, 16, 8, 4, 12);
            AddBox(faces, 0, 8, -2, arm, 12, 4, 40, 16, arm, 4, 12);
            AddBox(faces, 16 - arm, 8, -2, arm, 12, 4, 32, 48, arm, 4, 12);
            AddBox(faces, 4, 20, -2, 4, 12, 4, 0, 16, 4, 4, 12);
            AddBox(faces, 8, 20, -2, 4, 12, 4, 16, 48, 4, 4, 12);
            AddBox(faces, 3.75, -0.25, -4.25, 8.5, 8.5, 8.5, 32, 0, 8, 8, 8);
            AddBox(faces, 3.75, 7.75, -2.25, 8.5, 12.5, 4.5, 16, 32, 8, 4, 12);
            AddBox(faces, -0.25, 7.75, -2.25, arm + 0.5, 12.5, 4.5, 40, 32, arm, 4, 12);
            AddBox(faces, 15.75 - arm, 7.75, -2.25, arm + 0.5, 12.5, 4.5, 48, 48, arm, 4, 12);
            AddBox(faces, 3.75, 19.75, -2.25, 4.5, 12.5, 4.5, 0, 32, 4, 4, 12);
            AddBox(faces, 7.75, 19.75, -2.25, 4.5, 12.5, 4.5, 0, 48, 4, 4, 12);
            return faces;
        }

        private static void AddBox(List<Face> faces, double x, double y, double z, double w, double h, double d, int u, int v, int width, int depth, int height)
        {
            double mx = x;
            double my = y;
            double mz = z;
            double xx = x + w;
            double yy = y + h;
            double zz = z + d;
            AddFace(faces, u + depth, v + depth, width, height,
                new[] { mx, xx, xx, mx }, new[] { my, my, yy, yy }, new[] { zz, zz, zz, zz });
            AddFace(faces, u + depth + width + depth, v + depth, width, height,
                new[] { xx, mx, mx, xx }, new[] { my, my, yy, yy }, new[] { mz, mz, mz, mz });
            AddFace(faces, u, v + depth, depth, height,
                new[] { mx, mx, mx, mx }, new[] { my, my, yy, yy }, new[] { zz, mz, mz, zz });
            AddFace(faces, u + depth + width, v + depth, depth, height,
                new[] { xx, xx, xx, xx }, new[] { my, my, yy, yy }, new[] { mz, zz, zz, mz });
            AddFace(faces, u + depth, v, width, depth,
                new[] { mx, xx, xx, mx }, new[] { my, my, my, my }, new[] { mz, mz, zz, zz });
            AddFace(faces, u + depth + width, v, width, depth,
                new[] { mx, xx, xx, mx }, new[] { yy, yy, yy, yy }, new[] { zz, zz, mz, mz });
        }

        private static void AddFace(List<Face> faces, int u, int v, int width, int height, double[] x, double[] y, double[] z)
        {
            faces.Add(new Face { U = u, V = v, Width = width, Height = height, X = x, Y = y, Z = z });
        }
    }
}
