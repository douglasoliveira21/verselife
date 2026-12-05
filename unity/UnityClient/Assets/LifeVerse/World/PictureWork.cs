using System;
using System.Collections.Generic;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The work on a picture's pixels that does not need Unity, so it runs away from the game's thread: shrink it to the largest size allowed, turn a glTF ORM map into HDRP's mask,
    /// make the mipmaps and compress every level (BC1 when nothing is transparent, BC3 when something is). The pixels come and go as RGBA, four bytes each, the bottom row first
    /// (as Unity keeps them). The levels go one after another in one array, the way <c>Texture2D.LoadRawTextureData</c> takes them.
    /// </summary>
    public static class PictureWork
    {
        public enum Packing { Rgba32, Bc1, Bc3 }

        public sealed class Result
        {
            public int Width, Height, Levels; public Packing Packing; public byte[] Data;
            /// <summary>Where each level starts in <see cref="Data"/>, and its size in pixels.</summary>
            public int[] Offsets; public int[] LevelWidths, LevelHeights;
            /// <summary>The first level no larger than the small size asked for (the small copy is the levels from there on).</summary>
            public int SmallLevel;
        }

        /// <summary>Halves the picture (averaging 2×2 pixels) until its longer side is at most <paramref name="limit"/>.</summary>
        public static byte[] Shrink(byte[] rgba, ref int width, ref int height, int limit)
        {
            while (Math.Max(width, height) > limit) { rgba = Half(rgba, width, height, out var w, out var h); width = w; height = h; }
            return rgba;
        }

        /// <summary>glTF packs occlusion (red), roughness (green) and metal (blue); HDRP's mask wants metal (red), occlusion (green) and smoothness (alpha).</summary>
        public static void OrmToMask(byte[] rgba)
        {
            for (var i = 0; i + 3 < rgba.Length; i += 4) { byte o = rgba[i], r = rgba[i + 1], m = rgba[i + 2]; rgba[i] = m; rgba[i + 1] = o; rgba[i + 2] = 0; rgba[i + 3] = (byte)(255 - r); }
        }

        public static bool AnyTransparent(byte[] rgba) { for (var i = 3; i < rgba.Length; i += 4) if (rgba[i] < 250) return true; return false; }

        /// <summary>One level down: each pixel the average of four (an odd edge keeps its last row or column).</summary>
        public static byte[] Half(byte[] rgba, int width, int height, out int w, out int h)
        {
            w = Math.Max(1, width / 2); h = Math.Max(1, height / 2); var result = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
            {
                int y0 = Math.Min(y * 2, height - 1), y1 = Math.Min(y * 2 + 1, height - 1);
                for (var x = 0; x < w; x++)
                {
                    int x0 = Math.Min(x * 2, width - 1), x1 = Math.Min(x * 2 + 1, width - 1); var o = (y * w + x) * 4;
                    for (var c = 0; c < 4; c++) result[o + c] = (byte)((rgba[(y0 * width + x0) * 4 + c] + rgba[(y0 * width + x1) * 4 + c] + rgba[(y1 * width + x0) * 4 + c] + rgba[(y1 * width + x1) * 4 + c] + 2) >> 2);
                }
            }
            return result;
        }

        /// <summary>
        /// All of it: shrink to <paramref name="limit"/>, the ORM turn when asked, the mipmaps and the packing. Compression needs sides that are multiples of four; a picture whose sides are not
        /// stays uncompressed. <paramref name="smallSide"/> marks the first level that counts as the small copy.
        /// </summary>
        public static Result Prepare(byte[] rgba, int width, int height, int limit, bool orm, bool compress, int smallSide = 256)
        {
            rgba = Shrink(rgba, ref width, ref height, limit); if (orm) OrmToMask(rgba);
            var packing = compress && width % 4 == 0 && height % 4 == 0 ? (AnyTransparent(rgba) ? Packing.Bc3 : Packing.Bc1) : Packing.Rgba32;
            var levels = new List<(byte[] Pixels, int W, int H)> { (rgba, width, height) };
            while (levels[levels.Count - 1].W > 1 || levels[levels.Count - 1].H > 1) { var last = levels[levels.Count - 1]; var next = Half(last.Pixels, last.W, last.H, out var w, out var h); levels.Add((next, w, h)); }
            var parts = new List<byte[]>(levels.Count); var small = levels.Count - 1;
            for (var i = 0; i < levels.Count; i++)
            {
                var (pixels, w, h) = levels[i];
                parts.Add(packing == Packing.Rgba32 ? pixels : Encode(pixels, w, h, packing == Packing.Bc3));
                if (small == levels.Count - 1 && Math.Max(w, h) <= smallSide) small = i;
            }
            var result = new Result { Width = width, Height = height, Levels = levels.Count, Packing = packing, Offsets = new int[levels.Count], LevelWidths = new int[levels.Count], LevelHeights = new int[levels.Count], SmallLevel = small };
            var total = 0; for (var i = 0; i < parts.Count; i++) { result.Offsets[i] = total; result.LevelWidths[i] = levels[i].W; result.LevelHeights[i] = levels[i].H; total += parts[i].Length; }
            result.Data = new byte[total]; for (var i = 0; i < parts.Count; i++) Buffer.BlockCopy(parts[i], 0, result.Data, result.Offsets[i], parts[i].Length);
            return result;
        }

        // ---- BC1 / BC3: one 4×4 block at a time, the two end colours by the box of the block's colours ----

        public static byte[] Encode(byte[] rgba, int width, int height, bool alpha)
        {
            int bw = Math.Max(1, (width + 3) / 4), bh = Math.Max(1, (height + 3) / 4), size = alpha ? 16 : 8; var output = new byte[bw * bh * size]; var block = new byte[64];
            for (var by = 0; by < bh; by++)
                for (var bx = 0; bx < bw; bx++)
                {
                    for (var y = 0; y < 4; y++)
                        for (var x = 0; x < 4; x++)
                        {
                            var sx = Math.Min(bx * 4 + x, width - 1); var sy = Math.Min(by * 4 + y, height - 1); var s = (sy * width + sx) * 4; var d = (y * 4 + x) * 4;
                            block[d] = rgba[s]; block[d + 1] = rgba[s + 1]; block[d + 2] = rgba[s + 2]; block[d + 3] = rgba[s + 3];
                        }
                    var at = (by * bw + bx) * size;
                    if (alpha) { AlphaBlock(block, output, at); ColourBlock(block, output, at + 8); } else ColourBlock(block, output, at);
                }
            return output;
        }

        private static int To565(int r, int g, int b) => ((r * 31 + 127) / 255 << 11) | ((g * 63 + 127) / 255 << 5) | ((b * 31 + 127) / 255);
        private static void From565(int c, out int r, out int g, out int b) { r = (c >> 11 & 31) * 255 / 31; g = (c >> 5 & 63) * 255 / 63; b = (c & 31) * 255 / 31; }

        private static void ColourBlock(byte[] block, byte[] output, int at)
        {
            int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
            for (var i = 0; i < 64; i += 4) { minR = Math.Min(minR, block[i]); minG = Math.Min(minG, block[i + 1]); minB = Math.Min(minB, block[i + 2]); maxR = Math.Max(maxR, block[i]); maxG = Math.Max(maxG, block[i + 1]); maxB = Math.Max(maxB, block[i + 2]); }
            // pulled in a little from the edges of the box: the palette then sits where the colours are
            int insetR = (maxR - minR) >> 4, insetG = (maxG - minG) >> 4, insetB = (maxB - minB) >> 4;
            var c0 = To565(maxR - insetR, maxG - insetG, maxB - insetB); var c1 = To565(minR + insetR, minG + insetG, minB + insetB);
            if (c0 < c1) { var t = c0; c0 = c1; c1 = t; }
            output[at] = (byte)c0; output[at + 1] = (byte)(c0 >> 8); output[at + 2] = (byte)c1; output[at + 3] = (byte)(c1 >> 8);
            if (c0 == c1) { output[at + 4] = output[at + 5] = output[at + 6] = output[at + 7] = 0; return; }
            From565(c0, out var r0, out var g0, out var b0); From565(c1, out var r1, out var g1, out var b1);
            var palette = new[] { r0, g0, b0, r1, g1, b1, (2 * r0 + r1) / 3, (2 * g0 + g1) / 3, (2 * b0 + b1) / 3, (r0 + 2 * r1) / 3, (g0 + 2 * g1) / 3, (b0 + 2 * b1) / 3 };
            uint bits = 0;
            for (var i = 0; i < 16; i++)
            {
                int r = block[i * 4], g = block[i * 4 + 1], b = block[i * 4 + 2], best = 0, bestDistance = int.MaxValue;
                for (var p = 0; p < 4; p++) { int dr = r - palette[p * 3], dg = g - palette[p * 3 + 1], db = b - palette[p * 3 + 2]; var distance = dr * dr + dg * dg + db * db; if (distance < bestDistance) { bestDistance = distance; best = p; } }
                bits |= (uint)best << (i * 2);
            }
            output[at + 4] = (byte)bits; output[at + 5] = (byte)(bits >> 8); output[at + 6] = (byte)(bits >> 16); output[at + 7] = (byte)(bits >> 24);
        }

        private static void AlphaBlock(byte[] block, byte[] output, int at)
        {
            int min = 255, max = 0; for (var i = 3; i < 64; i += 4) { min = Math.Min(min, block[i]); max = Math.Max(max, block[i]); }
            output[at] = (byte)max; output[at + 1] = (byte)min; ulong bits = 0;
            if (max != min)
            {
                var palette = new int[8]; palette[0] = max; palette[1] = min; for (var p = 1; p < 7; p++) palette[p + 1] = ((7 - p) * max + p * min) / 7;
                for (var i = 0; i < 16; i++)
                {
                    int a = block[i * 4 + 3], best = 0, bestDistance = int.MaxValue;
                    for (var p = 0; p < 8; p++) { var distance = Math.Abs(a - palette[p]); if (distance < bestDistance) { bestDistance = distance; best = p; } }
                    bits |= (ulong)best << (i * 3);
                }
            }
            for (var i = 0; i < 6; i++) output[at + 2 + i] = (byte)(bits >> (i * 8));
        }

        /// <summary>The pixels of a Unity texture's first level in RGBA order, from the formats the picture readers give; null for any other.</summary>
        public static byte[] ToRgba(byte[] raw, int width, int height, string format)
        {
            var count = width * height; var rgba = new byte[count * 4];
            switch (format)
            {
                case "RGBA32": if (raw.Length < count * 4) return null; Buffer.BlockCopy(raw, 0, rgba, 0, count * 4); return rgba;
                case "ARGB32": if (raw.Length < count * 4) return null; for (var i = 0; i < count; i++) { rgba[i * 4] = raw[i * 4 + 1]; rgba[i * 4 + 1] = raw[i * 4 + 2]; rgba[i * 4 + 2] = raw[i * 4 + 3]; rgba[i * 4 + 3] = raw[i * 4]; } return rgba;
                case "BGRA32": if (raw.Length < count * 4) return null; for (var i = 0; i < count; i++) { rgba[i * 4] = raw[i * 4 + 2]; rgba[i * 4 + 1] = raw[i * 4 + 1]; rgba[i * 4 + 2] = raw[i * 4]; rgba[i * 4 + 3] = raw[i * 4 + 3]; } return rgba;
                case "RGB24": if (raw.Length < count * 3) return null; for (var i = 0; i < count; i++) { rgba[i * 4] = raw[i * 3]; rgba[i * 4 + 1] = raw[i * 3 + 1]; rgba[i * 4 + 2] = raw[i * 3 + 2]; rgba[i * 4 + 3] = 255; } return rgba;
                case "R8": case "Alpha8": if (raw.Length < count) return null; for (var i = 0; i < count; i++) { var v = raw[i]; rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = format == "R8" ? v : (byte)255; rgba[i * 4 + 3] = format == "R8" ? (byte)255 : v; } return rgba;
                default: return null;
            }
        }

        /// <summary>The rows turned upside down (a decoder that gives the top row first, for Unity that keeps the bottom one first).</summary>
        public static byte[] Flip(byte[] rgba, int width, int height)
        {
            var line = width * 4; var turned = new byte[rgba.Length];
            for (var y = 0; y < height; y++) Buffer.BlockCopy(rgba, y * line, turned, (height - 1 - y) * line, line);
            return turned;
        }
    }
}
