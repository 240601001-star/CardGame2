using System;
using Unity.Burst;

namespace CardGame.Core
{
    /// <summary>The number crunching of card reading, compiled by Burst. Plain C# gives the same results, only slower.</summary>
    [BurstCompile(FloatMode = FloatMode.Fast)]
    public static unsafe class VisualCardKernel
    {
        /// <summary>Averages taps×taps source pixels per picture pixel. Pixels are RGBA, 4 bytes each.</summary>
        [BurstCompile(FloatMode = FloatMode.Fast)]
        internal static void Load(byte* source, int origin, int right, int below, int fromW, int fromH, int taps, byte* rgb, int w, int h, int* histogram)
        {
            int square = taps * taps, o = 0;
            for (int y = 0; y < h; y++)
            {
                int row = origin + below * Math.Min(fromH - taps, y * fromH / h);
                for (int x = 0; x < w; x++)
                {
                    int at = row + right * Math.Min(fromW - taps, x * fromW / w), r = 0, g = 0, b = 0;
                    for (int v = 0; v < taps; v++) for (int u = 0; u < taps; u++) { byte* c = source + (at + v * below + u * right) * 4; r += c[0]; g += c[1]; b += c[2]; }
                    r /= square; g /= square; b /= square; rgb[o++] = (byte)r; rgb[o++] = (byte)g; rgb[o++] = (byte)b; histogram[(r * 77 + g * 150 + b * 29) >> 8]++;
                }
            }
        }
        [BurstCompile]
        internal static void Tone(byte* rgb, int length, byte* tone) { for (int i = 0; i < length; i++) rgb[i] = tone[rgb[i]]; }
        [BurstCompile]
        internal static void Halve(byte* from, int stride, byte* to, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                byte* line = from + y * 2 * stride; byte* o = to + y * w * 3;
                for (int x = 0; x < w; x++, line += 6, o += 3) for (int k = 0; k < 3; k++) o[k] = (byte)((line[k] + line[3 + k] + line[stride + k] + line[stride + 3 + k] + 2) >> 2);
            }
        }
        [BurstCompile]
        internal static void Gray(byte* rgb, int width, int height, byte* small, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                int y0 = y * height / h, y1 = Math.Max(y0 + 1, (y + 1) * height / h);
                for (int x = 0; x < w; x++)
                {
                    int x0 = x * width / w, x1 = Math.Max(x0 + 1, (x + 1) * width / w), sum = 0;
                    for (int sy = y0; sy < y1; sy++) for (int i = (sy * width + x0) * 3, end = (sy * width + x1) * 3; i < end; i += 3) sum += rgb[i] * 77 + rgb[i + 1] * 150 + rgb[i + 2] * 29;
                    small[y * w + x] = (byte)(sum / ((y1 - y0) * (x1 - x0)) >> 8);
                }
            }
        }

        internal struct Search
        {
            public int W, H, TurnedW, TurnedH, Threshold, BinsX, BinsY, SizeBins, TurnBins;
            public float Aspect, Degrees, Cos, Sin, Smallest, Largest, SizeStep, LeastSides, LowestScore, BinSize;
        }
        /// <summary>Tries every card-shaped box at one angle. The best box per neighbourhood is kept in bins (5 numbers each).</summary>
        [BurstCompile(FloatMode = FloatMode.Fast)]
        internal static void Vote(ref Search s, byte* small, byte* turned, short* down, short* across, int* column, float* bins)
        {
            int w = s.W, h = s.H, tw = s.TurnedW, th = s.TurnedH, size = tw * th, threshold = s.Threshold, unit = Math.Min(w, h); float cos = s.Cos, sin = s.Sin;
            float cx = w * .5f, cy = h * .5f, tx = tw * .5f, ty = th * .5f;
            for (int y = 0; y < th; y++)
            {
                float rx = .5f - tx, ry = y + .5f - ty, fx = cx + cos * rx - sin * ry, fy = cy + sin * rx + cos * ry;
                for (int x = 0; x < tw; x++)
                {
                    int ix = (int)(fx + x * cos), iy = (int)(fy + x * sin); ix = Math.Max(0, Math.Min(w - 1, ix)); iy = Math.Max(0, Math.Min(h - 1, iy));
                    turned[y * tw + x] = small[iy * w + ix];
                }
            }
            // Running counts of edge pixels, so one side of a box costs two lookups.
            for (int i = 0; i < size; i++) { down[i] = 0; across[i] = 0; }
            for (int y = 1; y < th - 1; y++) for (int x = 1; x < tw - 1; x++)
            {
                int i = y * tw + x, gx = Math.Abs(turned[i + 1] - turned[i - 1]), gy = Math.Abs(turned[i + tw] - turned[i - tw]);
                down[i] = (short)(down[i - tw] + (gx >= threshold && gx * 2 > gy ? 1 : 0));
                across[i] = (short)(across[i - 1] + (gy >= threshold && gy * 2 > gx ? 1 : 0));
            }
            for (float card = s.Smallest; card < s.Largest; card *= s.SizeStep)
                for (int lying = 0; lying < 2; lying++)
                {
                    float longSide = card * unit, shortSide = longSide * s.Aspect; int bw = (int)(lying == 0 ? shortSide : longSide), bh = (int)(lying == 0 ? longSide : shortSide);
                    if (bw >= tw - 3 || bh >= th - 3) continue;
                    int cutX = bw / 12, cutY = bh / 12, sideX = bw - cutX * 2, sideY = bh - cutY * 2; float perX = 1f / sideX, perY = 1f / sideY; // rounded corners do not count
                    int least = (int)Math.Ceiling(s.LeastSides * sideY);
                    for (int y = 1; y + bh < th - 1; y += 2)
                    {
                        short* from = down + (y + cutY) * tw; short* to = from + sideY * tw;
                        for (int x = 0; x < tw; x++) column[x] = to[x] - from[x];
                        for (int x = 1; x + bw < tw - 1; x += 2)
                        {
                            int l = Math.Max(column[x], column[x + 1]), r = Math.Max(column[x + bw], column[x + bw + 1]);
                            if (l + r < least) continue;
                            float left = l * perY, right = r * perY; short* u0 = across + y * tw + x + cutX; short* u1 = u0 + sideX; short* v0 = u0 + bh * tw; short* v1 = v0 + sideX;
                            float top = Math.Max(u1[0] - u0[0], u1[tw] - u0[tw]) * perX, bottom = Math.Max(v1[0] - v0[0], v1[tw] - v0[tw]) * perX;
                            float score = left + right + top + bottom - .5f * Math.Min(Math.Min(left, right), Math.Min(top, bottom));
                            if (score < s.LowestScore) continue;
                            float px = x + bw * .5f + .5f - tx, py = y + bh * .5f + .5f - ty, atX = (cx + cos * px - sin * py) / unit, atY = (cy + sin * px + cos * py) / unit;
                            if (atX < 0 || atY < 0) continue;
                            int binX = (int)(atX / s.BinSize), binY = (int)(atY / s.BinSize); if (binX >= s.BinsX || binY >= s.BinsY) continue;
                            float degrees = s.Degrees + lying * 90;
                            int sizeBin = Math.Min(s.SizeBins - 1, (int)((card / s.Smallest - 1) * 5.5f)), turnBin = Math.Min(s.TurnBins - 1, (int)((degrees + 45f) / 18f));
                            float* bin = bins + (((binY * s.BinsX + binX) * s.SizeBins + sizeBin) * s.TurnBins + turnBin) * 5;
                            if (score > bin[4]) { bin[0] = atX; bin[1] = atY; bin[2] = card; bin[3] = degrees; bin[4] = score; }
                        }
                    }
                }
        }

        /// <summary>Average colour of a grid of cells inside a turned rectangle: brightness, red-green and yellow-blue.</summary>
        [BurstCompile(FloatMode = FloatMode.Fast)]
        internal static void Sample(byte* rgb, int width, int height, float cx, float cy, float cos, float sin, float u0, float v0, float du, float dv, int cols, int rows, float* lum, float* rg, float* yb)
        {
            int cell = 0;
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++, cell++)
            {
                int sr = 0, sg = 0, sb = 0;
                for (int k = 0; k < 4; k++)
                {
                    float u = u0 + (c * 2 + (k & 1) + .5f) * du, v = v0 + (r * 2 + (k >> 1) + .5f) * dv; int x = (int)(cx + cos * u - sin * v), y = (int)(cy + sin * u + cos * v);
                    x = Math.Max(0, Math.Min(width - 1, x)); y = Math.Max(0, Math.Min(height - 1, y));
                    byte* p = rgb + (y * width + x) * 3; sr += p[0]; sg += p[1]; sb += p[2];
                }
                float rf = sr * .25f, gf = sg * .25f, bf = sb * .25f, light = .299f * rf + .587f * gf + .114f * bf, d = 1f / (light + 32f);
                lum[cell] = light; rg[cell] = (rf - gf) * d; yb[cell] = (.5f * (rf + gf) - bf) * d;
            }
        }
        /// <summary>Dot product of one description with each of count descriptions stored back to back.</summary>
        [BurstCompile(FloatMode = FloatMode.Fast)]
        internal static void Compare(float* one, float* many, int length, int count, float* scores)
        {
            for (int t = 0; t < count; t++, many += length) { float sum = 0; for (int i = 0; i < length; i++) sum += one[i] * many[i]; scores[t] = sum; }
        }

        // Array versions for code that is compiled without pointers.
        public static void Sample(VisualCardFrame frame, int level, float cx, float cy, float cos, float sin, float u0, float v0, float du, float dv, int cols, int rows, float[] lum, float[] rg, float[] yb)
        {
            if (lum.Length < cols * rows || rg.Length < cols * rows || yb.Length < cols * rows) throw new ArgumentException("Buffers too small.");
            fixed (byte* rgb = frame.Rgb[level]) fixed (float* l = lum, a = rg, b = yb) Sample(rgb, frame.Widths[level], frame.Heights[level], cx, cy, cos, sin, u0, v0, du, dv, cols, rows, l, a, b);
        }
        public static void Compare(float[] one, float[] many, int count, float[] scores)
        {
            if (many.Length < one.Length * count || scores.Length < count) throw new ArgumentException("Buffers too small.");
            fixed (float* o = one, m = many, s = scores) Compare(o, m, one.Length, count, s);
        }
    }
}
