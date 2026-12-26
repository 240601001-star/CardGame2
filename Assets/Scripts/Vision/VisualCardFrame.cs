using System;
using UnityEngine;

namespace CardGame.Core
{
    /// <summary>One camera picture, turned upright, brightened when dark, and kept in several sizes. Reused; allocates only when the camera size changes.</summary>
    public sealed unsafe class VisualCardFrame
    {
        public const int Levels = 4, ShortSide = 360;
        public readonly byte[][] Rgb = new byte[Levels][];
        public readonly int[] Widths = new int[Levels], Heights = new int[Levels];
        private readonly int[] histogram = new int[256];
        private readonly byte[] tone = new byte[256];
        /// <summary>Positions and sizes of cards are measured in this many pixels of the largest level.</summary>
        public int Unit => Math.Min(Widths[0], Heights[0]);

        public void Load(Color32[] pixels, int srcW, int srcH, bool mirrored, int rotation, bool horizontalFlip)
        {
            int rot = (rotation % 360 + 360) % 360; bool quarter = rot == 90 || rot == 270;
            int dispW = quarter ? srcH : srcW, dispH = quarter ? srcW : srcH, shortSide = Math.Min(ShortSide, Math.Min(dispW, dispH));
            int w = (int)Math.Round((float)shortSide * dispW / Math.Min(dispW, dispH)), h = (int)Math.Round((float)shortSide * dispH / Math.Min(dispW, dispH));
            Size(0, w, h);
            // Which source pixel lies under each picture pixel, as a straight walk through memory.
            int Index(int x, int y)
            {
                if (horizontalFlip) x = dispW - 1 - x;
                int sx, sy;
                switch (rot) { case 90: sx = y; sy = srcH - 1 - x; break; case 180: sx = srcW - 1 - x; sy = srcH - 1 - y; break; case 270: sx = srcW - 1 - y; sy = x; break; default: sx = x; sy = y; break; }
                return (mirrored ? sy : srcH - 1 - sy) * srcW + sx;
            }
            int origin = Index(0, 0), right = Index(1, 0) - origin, below = Index(0, 1) - origin, taps = Math.Max(1, Math.Min(3, Math.Min(dispW / w, dispH / h)));
            Array.Clear(histogram, 0, 256);
            fixed (Color32* from = pixels) fixed (byte* to = Rgb[0]) fixed (int* counts = histogram) VisualCardKernel.Load((byte*)from, origin, right, below, dispW, dispH, taps, to, w, h, counts);
            Brighten(w * h);
            for (int i = 1; i < Levels; i++) Halve(i);
        }
        private void Brighten(int count)
        {
            int low = 0, high = 255, left = count / 200; while (low < 254 && (left -= histogram[low]) > 0) low++;
            left = count / 100; while (high > low + 1 && (left -= histogram[high]) > 0) high--;
            if (high >= 150) return;
            float gain = Math.Min(8f, 225f / Math.Max(12, high - low));
            for (int i = 0; i < 256; i++) tone[i] = (byte)Math.Max(0, Math.Min(255, (i - low) * gain));
            fixed (byte* rgb = Rgb[0], table = tone) VisualCardKernel.Tone(rgb, count * 3, table);
        }
        private void Size(int level, int w, int h)
        {
            if (Rgb[level] == null || Widths[level] != w || Heights[level] != h) Rgb[level] = new byte[w * h * 3];
            Widths[level] = w; Heights[level] = h;
        }
        private void Halve(int level)
        {
            int pw = Widths[level - 1], w = pw / 2, h = Heights[level - 1] / 2; Size(level, w, h);
            fixed (byte* from = Rgb[level - 1], to = Rgb[level]) VisualCardKernel.Halve(from, pw * 3, to, w, h);
        }
    }
}
