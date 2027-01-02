// Port of pixelmatch 8.0.0 (https://github.com/mapbox/pixelmatch), the image comparer of upstream's
// test/src/golden-utils.ts. Only the options that upstream uses are ported.
//
// ISC License
//
// Copyright (c) 2025, Mapbox
//
// Permission to use, copy, modify, and/or distribute this software for any purpose
// with or without fee is hereby granted, provided that the above copyright notice
// and this permission notice appear in all copies.
//
// THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH
// REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND
// FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
// INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS
// OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER
// TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF
// THIS SOFTWARE.
using System;
using System.Runtime.InteropServices;

namespace PuppeteerSharp.Tests
{
    internal static class Pixelmatch
    {
        private const double Alpha = 0.1;
        private const int CbrtSize = 4096;
        private const int CbrtExact = 8;
        private const double ToeK1 = 0.206;
        private const double ToeK2 = 0.03;
        private const double ToeK3 = (1 + ToeK1) / (1 + ToeK2);

        // sRGB [0..255] -> linear [0..1], padded with a 257th entry for interpolation.
        private static readonly double[] _lin = CreateLinearTable();

        // Cube root over [0..1], used with linear interpolation.
        private static readonly double[] _cbrt = CreateCubeRootTable();

        /// <summary>
        /// Compares two RGBA images of the same size, pixel by pixel. Draws the differences to
        /// <paramref name="output"/> and returns the number of mismatched pixels.
        /// </summary>
        public static int Match(
            byte[] img1,
            byte[] img2,
            byte[] output,
            int width,
            int height,
            double threshold = 0.1
        )
        {
            var len = width * height;

            if (img1.Length != len * 4 || img2.Length != len * 4 || output.Length != len * 4)
            {
                throw new ArgumentException("Image data size does not match width/height.");
            }

            var a32 = MemoryMarshal.Cast<byte, uint>(img1);
            var b32 = MemoryMarshal.Cast<byte, uint>(img2);

            var diff = 0;

            for (int i = 0, pos = 0; i < len; i++, pos += 4)
            {
                // 0 if the colors are within the threshold, ±1 if not (negative if img2 is darker).
                var delta = a32[i] == b32[i] ? 0 : ColorDelta(img1, img2, pos, threshold);

                if (delta == 0)
                {
                    DrawGrayPixel(output, pos, img1);
                    continue;
                }

                var x = i % width;
                var y = i / width;

                // Check whether it is a real rendering difference or just anti-aliasing.
                if (
                    Antialiased(img1, x, y, width, height, a32, b32)
                    || Antialiased(img2, x, y, width, height, b32, a32)
                )
                {
                    DrawPixel(output, pos, 255, 255, 0);
                }
                else
                {
                    DrawPixel(output, pos, 255, 0, 0);
                    diff++;
                }
            }

            return diff;
        }

        private static double[] CreateLinearTable()
        {
            var table = new double[257];
            for (var i = 0; i < 256; i++)
            {
                var c = i / 255.0;
                table[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            table[256] = table[255];
            return table;
        }

        private static double[] CreateCubeRootTable()
        {
            var table = new double[CbrtSize + 2];
            for (var i = 0; i <= CbrtSize + 1; i++)
            {
                table[i] = Math.Cbrt((double)i / CbrtSize);
            }

            return table;
        }

        // Anti-aliased pixel detector, based on the "Anti-aliased Pixel and Intensity Slope
        // Detector" paper by V. Vysniauskas, 2009.
        private static bool Antialiased(
            byte[] img,
            int x1,
            int y1,
            int width,
            int height,
            ReadOnlySpan<uint> a32,
            ReadOnlySpan<uint> b32
        )
        {
            var x0 = Math.Max(x1 - 1, 0);
            var y0 = Math.Max(y1 - 1, 0);
            var x2 = Math.Min(x1 + 1, width - 1);
            var y2 = Math.Min(y1 + 1, height - 1);
            var pos4 = ((y1 * width) + x1) * 4;
            var zeroes = x1 == x0 || x1 == x2 || y1 == y0 || y1 == y2 ? 1 : 0;
            var min = 0.0;
            var max = 0.0;
            var minX = 0;
            var minY = 0;
            var maxX = 0;
            var maxY = 0;

            // Go through the 8 adjacent pixels.
            for (var x = x0; x <= x2; x++)
            {
                for (var y = y0; y <= y2; y++)
                {
                    if (x == x1 && y == y1)
                    {
                        continue;
                    }

                    var delta = BrightnessDelta(img, ((y * width) + x) * 4, pos4);

                    if (delta == 0)
                    {
                        // More than 2 equal siblings: definitely not anti-aliasing.
                        if (++zeroes > 2)
                        {
                            return false;
                        }
                    }
                    else if (delta < min)
                    {
                        min = delta;
                        minX = x;
                        minY = y;
                    }
                    else if (delta > max)
                    {
                        max = delta;
                        maxX = x;
                        maxY = y;
                    }
                }
            }

            // Without both darker and brighter siblings it is not anti-aliasing.
            if (min == 0 || max == 0)
            {
                return false;
            }

            return (
                    HasManySiblings(a32, minX, minY, width, height)
                    && HasManySiblings(b32, minX, minY, width, height)
                )
                || (
                    HasManySiblings(a32, maxX, maxY, width, height)
                    && HasManySiblings(b32, maxX, maxY, width, height)
                );
        }

        private static bool HasManySiblings(
            ReadOnlySpan<uint> img,
            int x1,
            int y1,
            int width,
            int height
        )
        {
            var val = img[(y1 * width) + x1];
            var x0 = Math.Max(x1 - 1, 0);
            var y0 = Math.Max(y1 - 1, 0);
            var x2 = Math.Min(x1 + 1, width - 1);
            var y2 = Math.Min(y1 + 1, height - 1);
            var zeroes = x1 == x0 || x1 == x2 || y1 == y0 || y1 == y2 ? 1 : 0;

            for (var x = x0; x <= x2; x++)
            {
                for (var y = y0; y <= y2; y++)
                {
                    if (x == x1 && y == y1)
                    {
                        continue;
                    }

                    if (val == img[(y * width) + x] && ++zeroes > 2)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static double LinearLookup(double x)
        {
            var i = (int)x;
            return _lin[i] + ((_lin[i + 1] - _lin[i]) * (x - i));
        }

        private static double CubeRootLookup(double x)
        {
            var t = x * CbrtSize;
            var i = (int)t;

            // The table is too coarse right above zero.
            if (i < CbrtExact)
            {
                return Math.Cbrt(x);
            }

            return _cbrt[i] + ((_cbrt[i + 1] - _cbrt[i]) * (t - i));
        }

        // Perceptual color difference in the OKLab color space with the HyAB metric.
        private static int ColorDelta(byte[] img1, byte[] img2, int k, double maxDelta)
        {
            double r1 = img1[k];
            double g1 = img1[k + 1];
            double b1 = img1[k + 2];
            double a1 = img1[k + 3];
            double r2 = img2[k];
            double g2 = img2[k + 1];
            double b2 = img2[k + 2];
            double a2 = img2[k + 3];

            if (a1 < 255 || a2 < 255)
            {
                // Blend with a checkerboard background, picked by a hash of the pixel index.
                var h = unchecked((uint)(k >> 2) * 0x9e3779b1);
                var rb = 48 + (159 * (h >> 31));
                var gb = 48 + (159 * ((h >> 30) & 1));
                var bb = 48 + (159 * ((h >> 29) & 1));

                r1 = ((r1 * a1) + (rb * (255 - a1))) / 255;
                g1 = ((g1 * a1) + (gb * (255 - a1))) / 255;
                b1 = ((b1 * a1) + (bb * (255 - a1))) / 255;
                r2 = ((r2 * a2) + (rb * (255 - a2))) / 255;
                g2 = ((g2 * a2) + (gb * (255 - a2))) / 255;
                b2 = ((b2 * a2) + (bb * (255 - a2))) / 255;
            }

            var (l1, m1, s1) = ToLms(r1, g1, b1);
            var (l2, m2, s2) = ToLms(r2, g2, b2);
            var dLr = Lightness(l1, m1, s1) - Lightness(l2, m2, s2);
            var dl = l1 - l2;
            var dm = m1 - m2;
            var ds = s1 - s2;

            // HyAB distance = |dLr| + sqrt(da^2 + db^2), compared without the square root.
            var rest = maxDelta - Math.Abs(dLr);
            if (rest >= 0)
            {
                var da = (1.9779984951 * dl) - (2.4285922050 * dm) + (0.4505937099 * ds);
                var db = (0.0259040371 * dl) + (0.7827717662 * dm) - (0.8086757660 * ds);
                if ((da * da) + (db * db) <= rest * rest)
                {
                    return 0;
                }
            }

            return dLr > 0 ? -1 : 1;
        }

        // Cube-rooted LMS values of an sRGB color.
        private static (double L, double M, double S) ToLms(double r, double g, double b)
        {
            var lr = LinearLookup(r);
            var lg = LinearLookup(g);
            var lb = LinearLookup(b);

            return (
                CubeRootLookup((0.4122214708 * lr) + (0.5363325363 * lg) + (0.0514459929 * lb)),
                CubeRootLookup((0.2119034982 * lr) + (0.6806995451 * lg) + (0.1073969566 * lb)),
                CubeRootLookup((0.0883024619 * lr) + (0.2817188376 * lg) + (0.6299787005 * lb))
            );
        }

        // Toe-corrected OKLab lightness (Lr) from cube-rooted LMS values.
        private static double Lightness(double l, double m, double s)
        {
            var lightness = (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s);
            var x = (ToeK3 * lightness) - ToeK1;
            return 0.5 * (x + Math.Sqrt((x * x) + (4 * ToeK2 * ToeK3 * lightness)));
        }

        // Brightness difference between the center pixel and a neighbor, for the anti-aliasing detector.
        private static double BrightnessDelta(byte[] img, int neighbor, int center)
        {
            int r1 = img[center],
                g1 = img[center + 1],
                b1 = img[center + 2],
                a1 = img[center + 3];
            int r2 = img[neighbor],
                g2 = img[neighbor + 1],
                b2 = img[neighbor + 2],
                a2 = img[neighbor + 3];

            double dr = r1 - r2;
            double dg = g1 - g2;
            double db = b1 - b2;
            var da = a1 - a2;

            if (dr == 0 && dg == 0 && db == 0 && da == 0)
            {
                return 0;
            }

            if (a1 < 255 || a2 < 255)
            {
                dr = ((r1 * a1) - (r2 * a2) - (255 * da)) / 255.0;
                dg = ((g1 * a1) - (g2 * a2) - (255 * da)) / 255.0;
                db = ((b1 * a1) - (b2 * a2) - (255 * da)) / 255.0;
                var d = (dr * 0.29889531) + (dg * 0.58662247) + (db * 0.11448223);
                return d == 0 && da != 0 ? da / 2.0 : d;
            }

            return (dr * 0.29889531) + (dg * 0.58662247) + (db * 0.11448223);
        }

        private static void DrawPixel(byte[] output, int pos, byte r, byte g, byte b)
        {
            output[pos] = r;
            output[pos + 1] = g;
            output[pos + 2] = b;
            output[pos + 3] = 255;
        }

        private static void DrawGrayPixel(byte[] output, int i, byte[] img)
        {
            var luma =
                (img[i] * 0.29889531) + (img[i + 1] * 0.58662247) + (img[i + 2] * 0.11448223);
            var val = (byte)(255 + ((luma - 255) * Alpha * img[i + 3] / 255));
            DrawPixel(output, i, val, val, val);
        }
    }
}
