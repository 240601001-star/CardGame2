using System;
using System.Collections.Generic;

namespace CardGame.Core
{
    /// <summary>
    /// Proposes where cards could be by letting the four straight sides of a card vote separately, so fingers
    /// over an edge, a busy background or blur do not hide it. It never decides which card it is, or whether
    /// it is one at all; VisualCardMatcher does.
    /// </summary>
    public sealed unsafe class VisualCardFinder
    {
        /// <summary>Centre and height in units of the shorter picture side. Degrees turn clockwise.</summary>
        public struct Pose { public float X, Y, Height, Degrees, Score; }

        private const int Angles = 15, PerLevel = 48;
        private const float AngleStep = 6f, SizeStep = 1.07f, LowestScore = 1.7f, LeastSides = .8f;
        // A big card is searched in a smaller picture, so one pixel of slack means about the same everywhere.
        private static readonly int[] LevelHeights = { 144, 84, 50 };
        private static readonly float[] LevelSizes = { .17f, .32f, .56f, 1.36f };
        private readonly List<Pose> peaks = new List<Pose>(PerLevel);
        // The best box per neighbourhood of place, size and turn; the strongest separate ones become candidates.
        private const int SizeBins = 4, TurnBins = 10;
        private float[] bins = new float[0];
        private int binsX, binsY; private float binSize;
        private readonly List<Pose> strongest = new List<Pose>(4096);
        private static readonly Comparison<Pose> ByScore = (a, b) => b.Score.CompareTo(a.Score);
        private byte[] small = new byte[0], turned = new byte[0];
        private int[] column = new int[0];
        private short[] down = new short[0], across = new short[0];
        private readonly int[] histogram = new int[256];

        /// <summary>
        /// Works for any turn of the card, but cannot tell top from bottom. Faint edges help in poor light and with
        /// covered cards, only strong ones in bright, detailed pictures; callers alternate between the two.
        /// </summary>
        public void Find(byte[] rgb, int width, int height, float aspect, bool onlyStrongEdges, List<Pose> found)
        {
            found.Clear();
            for (int level = 0; level < LevelHeights.Length; level++)
            {
                int unit = Math.Min(Math.Min(width, height), LevelHeights[level]), shortSide = Math.Min(width, height), w = (int)Math.Round((float)unit * width / shortSide), h = (int)Math.Round((float)unit * height / shortSide);
                if (small.Length < w * h) small = new byte[w * h];
                fixed (byte* from = rgb, to = small) VisualCardKernel.Gray(from, width, height, to, w, h);
                int threshold = Math.Min(EdgeThreshold(w, h), onlyStrongEdges ? 60 : 24);
                OpenBins(w, h, unit, LevelSizes[level]);
                for (int a = 0; a < Angles; a++) Vote(w, h, aspect, (a - Angles / 2) * AngleStep, threshold, LevelSizes[level], LevelSizes[level + 1]);
                CollectBins(); found.AddRange(peaks);
            }
        }
        /// <summary>Keeps about the strongest seventh of the picture as edges, whatever the light is like.</summary>
        private int EdgeThreshold(int w, int h)
        {
            Array.Clear(histogram, 0, 256); int n = 0;
            for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++) { int i = y * w + x; histogram[Math.Min(255, Math.Max(Math.Abs(small[i + 1] - small[i - 1]), Math.Abs(small[i + w] - small[i - w])))]++; n++; }
            int left = n / 7, t = 255; while (t > 4 && (left -= histogram[t]) > 0) t--;
            return t;
        }
        private void Vote(int w, int h, float aspect, float degrees, int threshold, float smallest, float largest)
        {
            double a = degrees * Math.PI / 180; float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
            int tw = (int)(Math.Abs(cos) * w + Math.Abs(sin) * h) + 2, th = (int)(Math.Abs(sin) * w + Math.Abs(cos) * h) + 2, size = tw * th;
            if (turned.Length < size) { turned = new byte[size]; down = new short[size]; across = new short[size]; }
            if (column.Length < tw) column = new int[tw];
            var search = new VisualCardKernel.Search { W = w, H = h, TurnedW = tw, TurnedH = th, Threshold = threshold, BinsX = binsX, BinsY = binsY, SizeBins = SizeBins, TurnBins = TurnBins,
                Aspect = aspect, Degrees = degrees, Cos = cos, Sin = sin, Smallest = smallest, Largest = largest, SizeStep = SizeStep, LeastSides = LeastSides, LowestScore = LowestScore, BinSize = binSize };
            fixed (byte* g = small, t = turned) fixed (short* d = down, x = across) fixed (int* c = column) fixed (float* b = bins) VisualCardKernel.Vote(ref search, g, t, d, x, c, b);
        }
        private void OpenBins(int w, int h, int unit, float smallest)
        {
            binSize = smallest * .16f; binsX = (int)((float)w / unit / binSize) + 1; binsY = (int)((float)h / unit / binSize) + 1;
            int count = binsX * binsY * SizeBins * TurnBins * 5; if (bins.Length < count) bins = new float[count]; else Array.Clear(bins, 0, count);
        }
        private void CollectBins()
        {
            strongest.Clear(); peaks.Clear(); int count = binsX * binsY * SizeBins * TurnBins * 5;
            for (int i = 0; i < count; i += 5) if (bins[i + 4] > 0) strongest.Add(new Pose { X = bins[i], Y = bins[i + 1], Height = bins[i + 2], Degrees = bins[i + 3], Score = bins[i + 4] });
            strongest.Sort(ByScore);
            for (int i = 0; i < strongest.Count && peaks.Count < PerLevel; i++)
            {
                var p = strongest[i]; bool near = false;
                for (int k = 0; k < peaks.Count && !near; k++)
                {
                    var o = peaks[k]; float dx = o.X - p.X, dy = o.Y - p.Y, reach = .10f * p.Height;
                    near = dx * dx + dy * dy <= reach * reach && Math.Abs(o.Height - p.Height) <= .13f * p.Height && Math.Abs(o.Degrees - p.Degrees) <= 8f;
                }
                if (!near) peaks.Add(p);
            }
        }
    }
}
