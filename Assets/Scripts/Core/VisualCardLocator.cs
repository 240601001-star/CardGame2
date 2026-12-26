using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardGame.Core
{
    /// <summary>
    /// Reads the cards in a camera picture without markers. A card seen a moment ago is checked where it was,
    /// clear outlines are tried next, and only then the whole picture is searched for partly covered,
    /// blurred or tilted cards. May run on any single thread; allocates nothing per picture.
    /// </summary>
    public sealed class VisualCardLocator
    {
        private const int MaxWorkDim = 240;

        public struct Detection
        {
            public int ID;
            /// <summary>Normalized upright display position (0..1, 0=bottom, 1=top — matches WebCamArucoManager).</summary>
            public Vector2 Position;
            public float Similarity;
            public float Margin;
            public bool Mirrored;
            public bool FromQuad;
            /// <summary>How far the card is turned clockwise as seen on screen; 0 is upright, range 0..360.</summary>
            public float Degrees;
            /// <summary>Good enough to believe from a single picture.</summary>
            public bool Certain => Similarity >= .8f && Margin >= .3f;
        }

        private struct Pt
        {
            public float X, Y;
            public Pt(float x, float y) { X = x; Y = y; }
        }

        private struct Quad
        {
            public Pt P0, P1, P2, P3;
            public float CenterX, CenterY, MinSide;
        }

        private byte[] gray;
        private byte[] bin;
        private byte[] binDilated;
        private bool[] visited;
        private int[] queue;
        private int allocatedPixels;
        private readonly int[] histogram = new int[256];
        private readonly List<Pt> boundary = new List<Pt>(2048);
        private readonly List<Pt> hull = new List<Pt>(128);
        private readonly List<Pt> poly = new List<Pt>(128);
        private readonly List<Quad> quads = new List<Quad>(16);
        private readonly byte[] patchRgb = new byte[VisualCardMatcher.SampleWidth * VisualCardMatcher.SampleHeight * 3];

        private struct Look { public float Score; public VisualCardFinder.Pose Pose; }
        private const int MostExamined = 14, MostExaminedInBulk = 40;
        private static readonly Comparison<Look> ByScore = (a, b) => b.Score.CompareTo(a.Score);
        private readonly VisualCardFrame frame = new VisualCardFrame();
        private readonly VisualCardFinder finder = new VisualCardFinder();
        private readonly List<VisualCardFinder.Pose> places = new List<VisualCardFinder.Pose>(160), taken = new List<VisualCardFinder.Pose>(32);
        private readonly List<Look> looks = new List<Look>(320);
        private VisualCardFinder.Pose lastPose;
        private int lastID = -1;
        private bool strongEdges;

        /// <summary>The last picture, upright and without mirroring.</summary>
        public VisualCardFrame Frame => frame;
        /// <summary>Forgets where the last card was.</summary>
        public void Reset() { lastID = -1; }

        /// <summary>
        /// Detects physical cards directly from a webcam Color32[] buffer without ArUco markers.
        /// </summary>
        public void DetectInFrame(Color32[] pixels, int srcW, int srcH, bool mirrored, int rotation,
            float cardAspect, VisualCardMatcher matcher, bool bulkMode, List<Detection> results,
            bool horizontalFlip = false)
        {
            results.Clear();
            taken.Clear();
            if (pixels == null || matcher == null || matcher.Count < 2 || srcW < 32 || srcH < 32) return;
            if (pixels.Length != srcW * srcH) return;

            int rot = (rotation % 360 + 360) % 360;
            bool quarter = rot == 90 || rot == 270;
            int dispW = quarter ? srcH : srcW;
            int dispH = quarter ? srcW : srcH;

            frame.Load(pixels, srcW, srcH, mirrored, rot, horizontalFlip);
            if (!bulkMode && lastID >= 0)
            {
                var pose = lastPose; var again = matcher.Examine(frame, ref pose, cardAspect);
                if (again.NearestID == lastID && again.Similarity >= .62f && again.Margin >= .12f) { Add(results, again, pose, false); return; }
                lastID = -1;
            }

            int lw, lh;
            if (dispW >= dispH)
            {
                lw = Math.Min(MaxWorkDim, dispW);
                lh = Math.Max(32, (int)Math.Round((float)lw * dispH / dispW));
            }
            else
            {
                lh = Math.Min(MaxWorkDim, dispH);
                lw = Math.Max(32, (int)Math.Round((float)lh * dispW / dispH));
            }

            EnsureBuffers(lw * lh);
            DownscaleUprightGray(pixels, srcW, srcH, mirrored, rot, horizontalFlip, lw, lh);

            int otsu = Otsu(histogram, lw * lh);
            quads.Clear();

            // Pass 1: Edge-closed silhouette (detects cards on white, wood, gray, AND dark desks)
            Array.Clear(bin, 0, lw * lh);
            for (int y = 1; y < lh - 1; y++)
            {
                int row = y * lw;
                for (int x = 1; x < lw - 1; x++)
                {
                    int i = row + x;
                    int gx = Math.Abs(gray[i + 1] - gray[i - 1]);
                    int gy = Math.Abs(gray[i + lw] - gray[i - lw]);
                    if (gx + gy >= 26) bin[i] = 1;
                }
            }
            Dilate3x3(bin, binDilated, lw, lh);
            FindQuadsInBinary(binDilated, lw, lh, minFillRatio: 0.30f);

            // Pass 2: Solid dark-card blob on lighter surfaces
            for (int i = 0; i < lw * lh; i++) bin[i] = (byte)(gray[i] <= otsu ? 1 : 0);
            FindQuadsInBinary(bin, lw, lh, minFillRatio: 0.65f);

            for (int qIdx = 0; qIdx < quads.Count; qIdx++)
            {
                Quad q = quads[qIdx];
                WarpQuadFromColor32(pixels, srcW, srcH, mirrored, rot, horizontalFlip, q, false, patchRgb);
                float topL = RegionMeanLuma(patchRgb, 20, 82);
                float botL = RegionMeanLuma(patchRgb, 98, 136);
                bool tryFlipFirst = topL < botL, turned = tryFlipFirst;
                if (tryFlipFirst)
                    WarpQuadFromColor32(pixels, srcW, srcH, mirrored, rot, horizontalFlip, q, true, patchRgb);

                var match = matcher.MatchQuadPatch(patchRgb, checkMirror: true);
                if (!match.Accepted)
                {
                    WarpQuadFromColor32(pixels, srcW, srcH, mirrored, rot, horizontalFlip, q, !tryFlipFirst, patchRgb);
                    var match2 = matcher.MatchQuadPatch(patchRgb, checkMirror: true);
                    if (match2.Similarity > match.Similarity) { match = match2; turned = !turned; }
                }

                if (match.Accepted && !ContainsId(results, match.ID))
                {
                    float unit = Math.Min(dispW, dispH), sideX = (q.P3.X - q.P0.X + q.P2.X - q.P1.X) * .5f * dispW / unit, sideY = (q.P3.Y - q.P0.Y + q.P2.Y - q.P1.Y) * .5f * dispH / unit;
                    var pose = new VisualCardFinder.Pose { X = q.CenterX * dispW / unit, Y = q.CenterY * dispH / unit, Height = (float)Math.Sqrt(sideX * sideX + sideY * sideY),
                        Degrees = (float)(Math.Atan2(-sideX, sideY) * 180 / Math.PI) + (turned ? 180f : 0f) };
                    Add(results, match, pose, true);
                }
            }
            if (results.Count == 0 || bulkMode) SearchEverywhere(matcher, cardAspect, bulkMode, results);
        }

        private void SearchEverywhere(VisualCardMatcher matcher, float cardAspect, bool bulkMode, List<Detection> results)
        {
            finder.Find(frame.Rgb[0], frame.Widths[0], frame.Heights[0], cardAspect, strongEdges, places); looks.Clear(); strongEdges = !strongEdges;
            for (int i = 0; i < places.Count; i++)
                for (int turn = 0; turn < 2; turn++) // the outline looks the same upside down
                {
                    var pose = places[i]; pose.Degrees += turn * 180f;
                    float score = matcher.Glance(frame, pose, cardAspect, out _, out _); if (score > .4f) looks.Add(new Look { Score = score, Pose = pose });
                }
            looks.Sort(ByScore);
            var best = default(VisualCardMatcher.Result); var bestPose = default(VisualCardFinder.Pose); int most = Math.Min(looks.Count, bulkMode ? MostExaminedInBulk : MostExamined);
            for (int i = 0; i < most; i++)
            {
                var pose = looks[i].Pose; if (Overlaps(pose)) continue;
                var match = matcher.Examine(frame, ref pose, cardAspect);
                if (!VisualCardMatcher.IsConvincing(match)) continue;
                if (bulkMode) { if (!Overlaps(pose) && !ContainsId(results, match.ID)) Add(results, match, pose, false); continue; }
                if (match.Similarity <= best.Similarity) continue;
                best = match; bestPose = pose; if (match.Similarity > .8f && match.Margin > .3f) break;
            }
            if (!bulkMode && best.Similarity > 0) Add(results, best, bestPose, false);
        }
        private bool Overlaps(VisualCardFinder.Pose pose)
        {
            for (int i = 0; i < taken.Count; i++)
            {
                float dx = taken[i].X - pose.X, dy = taken[i].Y - pose.Y, reach = .4f * taken[i].Height; if (dx * dx + dy * dy < reach * reach) return true;
            }
            return false;
        }
        private void Add(List<Detection> results, VisualCardMatcher.Result match, VisualCardFinder.Pose pose, bool outline)
        {
            float unit = frame.Unit; taken.Add(pose); lastPose = pose; lastID = match.NearestID;
            results.Add(new Detection
            {
                ID = match.NearestID, Similarity = match.Similarity, Margin = match.Margin, Mirrored = match.Mirrored, FromQuad = outline,
                Position = new Vector2(Mathf.Clamp01(pose.X * unit / frame.Widths[0]), Mathf.Clamp01(1f - pose.Y * unit / frame.Heights[0])),
                Degrees = (pose.Degrees % 360f + 360f) % 360f
            });
        }

        private void EnsureBuffers(int count)
        {
            if (allocatedPixels >= count) return;
            allocatedPixels = count;
            gray = new byte[count];
            bin = new byte[count];
            binDilated = new byte[count];
            visited = new bool[count];
            queue = new int[count];
        }

        private void DownscaleUprightGray(Color32[] pixels, int srcW, int srcH, bool mirrored, int rot, bool horizontalFlip, int lw, int lh)
        {
            Array.Clear(histogram, 0, 256);
            int maxX = srcW - 1, maxY = srcH - 1;
            float invW = 1f / lw, invH = 1f / lh;
            for (int y = 0; y < lh; y++)
            {
                float v = (y + 0.5f) * invH;
                int drow = y * lw;
                for (int x = 0; x < lw; x++)
                {
                    float u = (x + 0.5f) * invW;
                    if (horizontalFlip) u = 1f - u;
                    MapUprightToSource(u, v, rot, out float su, out float sv);
                    int sx = (int)(su * srcW); if (sx < 0) sx = 0; else if (sx > maxX) sx = maxX;
                    int sy = (int)(sv * srcH); if (sy < 0) sy = 0; else if (sy > maxY) sy = maxY;
                    int rawY = mirrored ? sy : maxY - sy;
                    Color32 c = pixels[rawY * srcW + sx];
                    byte l = (byte)((c.r * 77 + c.g * 150 + c.b * 29) >> 8);
                    gray[drow + x] = l;
                    histogram[l]++;
                }
            }
        }

        private static void WarpQuadFromColor32(Color32[] pixels, int srcW, int srcH, bool mirrored, int rot,
            bool horizontalFlip, Quad q, bool flip180, byte[] dstRgb)
        {
            Pt p0 = flip180 ? q.P2 : q.P0;
            Pt p1 = flip180 ? q.P3 : q.P1;
            Pt p2 = flip180 ? q.P0 : q.P2;
            Pt p3 = flip180 ? q.P1 : q.P3;

            float dx1 = p1.X - p2.X, dx2 = p3.X - p2.X;
            float dy1 = p1.Y - p2.Y, dy2 = p3.Y - p2.Y;
            float sx = p0.X - p1.X + p2.X - p3.X;
            float sy = p0.Y - p1.Y + p2.Y - p3.Y;
            float det = dx1 * dy2 - dx2 * dy1;
            float g = Math.Abs(det) > 1e-5f ? (sx * dy2 - dx2 * sy) / det : 0f;
            float k = Math.Abs(det) > 1e-5f ? (dx1 * sy - sx * dy1) / det : 0f;

            float a = p1.X - p0.X + g * p1.X, b = p3.X - p0.X + k * p3.X, c = p0.X;
            float d = p1.Y - p0.Y + g * p1.Y, e = p3.Y - p0.Y + k * p3.Y, f = p0.Y;

            int maxX = srcW - 1, maxY = srcH - 1;
            int dst = 0;
            const int rw = VisualCardMatcher.SampleWidth, rh = VisualCardMatcher.SampleHeight;
            const float invW = 1f / rw, invH = 1f / rh;

            for (int y = 0; y < rh; y++)
            {
                float v = (y + 0.5f) * invH;
                float bx = b * v + c, by = e * v + f, kv = k * v + 1f;
                for (int x = 0; x < rw; x++)
                {
                    float u = (x + 0.5f) * invW;
                    float inv = 1f / (g * u + kv);
                    float du = (a * u + bx) * inv;
                    float dv = (d * u + by) * inv;
                    if (horizontalFlip) du = 1f - du;
                    MapUprightToSource(du, dv, rot, out float su, out float sv);
                    int ix = (int)(su * srcW); if (ix < 0) ix = 0; else if (ix > maxX) ix = maxX;
                    int iy = (int)(sv * srcH); if (iy < 0) iy = 0; else if (iy > maxY) iy = maxY;
                    int rawY = mirrored ? iy : maxY - iy;
                    Color32 col = pixels[rawY * srcW + ix];
                    dstRgb[dst++] = col.r;
                    dstRgb[dst++] = col.g;
                    dstRgb[dst++] = col.b;
                }
            }
        }

        private static void MapUprightToSource(float u, float v, int rot, out float su, out float sv)
        {
            switch (rot)
            {
                case 90: su = v; sv = 1f - u; break;
                case 180: su = 1f - u; sv = 1f - v; break;
                case 270: su = 1f - v; sv = u; break;
                default: su = u; sv = v; break;
            }
        }

        private void FindQuadsInBinary(byte[] mask, int w, int h, float minFillRatio)
        {
            int total = w * h;
            Array.Clear(visited, 0, total);
            float minArea = total * 0.015f;
            float maxArea = total * 0.85f;
            float minPixels = minArea * minFillRatio;

            for (int start = 0; start < total; start++)
            {
                if (visited[start] || mask[start] == 0) continue;
                int head = 0, tail = 1;
                queue[0] = start;
                visited[start] = true;
                boundary.Clear();

                while (head < tail)
                {
                    int idx = queue[head++];
                    int x = idx % w, y = idx / w;
                    bool isB = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    if (x > 0) { int n = idx - 1; if (mask[n] == 0) isB = true; else if (!visited[n]) { visited[n] = true; queue[tail++] = n; } }
                    if (x < w - 1) { int n = idx + 1; if (mask[n] == 0) isB = true; else if (!visited[n]) { visited[n] = true; queue[tail++] = n; } }
                    if (y > 0) { int n = idx - w; if (mask[n] == 0) isB = true; else if (!visited[n]) { visited[n] = true; queue[tail++] = n; } }
                    if (y < h - 1) { int n = idx + w; if (mask[n] == 0) isB = true; else if (!visited[n]) { visited[n] = true; queue[tail++] = n; } }
                    if (isB) boundary.Add(new Pt(x, y));
                }

                if (tail < minPixels || tail > maxArea || boundary.Count < 8) continue;

                BuildHull();
                if (hull.Count < 4) continue;

                float hullArea = PolyArea(hull);
                if (hullArea < minArea || hullArea > maxArea) continue;
                if (tail < hullArea * minFillRatio) continue;

                poly.Clear();
                poly.AddRange(hull);
                while (poly.Count > 4)
                {
                    int rem = 0;
                    float least = float.MaxValue;
                    int n = poly.Count;
                    for (int i = 0; i < n; i++)
                    {
                        float a = Math.Abs(Cross(poly[(i + n - 1) % n], poly[i], poly[(i + 1) % n]));
                        if (a < least) { least = a; rem = i; }
                    }
                    poly.RemoveAt(rem);
                }
                if (PolyArea(poly) < hullArea * 0.88f) continue;

                float s0 = Dist(poly[0], poly[1]);
                float s1 = Dist(poly[1], poly[2]);
                float s2 = Dist(poly[2], poly[3]);
                float s3 = Dist(poly[3], poly[0]);
                float minS = Math.Min(Math.Min(s0, s1), Math.Min(s2, s3));
                if (minS < 18f) continue;

                bool anglesOk = true;
                for (int i = 0; i < 4; i++)
                {
                    Pt pa = poly[i], pb = poly[(i + 1) % 4], pc = poly[(i + 2) % 4];
                    float cos = Math.Abs(((pa.X - pb.X) * (pc.X - pb.X) + (pa.Y - pb.Y) * (pc.Y - pb.Y)) /
                        Math.Max(0.001f, Dist(pa, pb) * Dist(pb, pc)));
                    if (cos > 0.55f) { anglesOk = false; break; }
                }
                if (!anglesOk) continue;

                float pairA = (s0 + s2) * 0.5f;
                float pairB = (s1 + s3) * 0.5f;
                float ratio = Math.Min(pairA, pairB) / Math.Max(pairA, pairB);
                if (ratio < 0.50f || ratio > 0.94f) continue;

                Pt p0 = poly[0], p1 = poly[1], p2 = poly[2], p3 = poly[3];
                if (Cross(p0, p1, p2) < 0) { Pt tmp = p1; p1 = p3; p3 = tmp; }
                if (Dist(p0, p1) > Dist(p1, p2)) { Pt tmp = p0; p0 = p1; p1 = p2; p2 = p3; p3 = tmp; }

                float invW = 1f / w, invH = 1f / h;
                var quad = new Quad
                {
                    P0 = new Pt(p0.X * invW, p0.Y * invH),
                    P1 = new Pt(p1.X * invW, p1.Y * invH),
                    P2 = new Pt(p2.X * invW, p2.Y * invH),
                    P3 = new Pt(p3.X * invW, p3.Y * invH),
                    CenterX = (p0.X + p1.X + p2.X + p3.X) * 0.25f * invW,
                    CenterY = (p0.Y + p1.Y + p2.Y + p3.Y) * 0.25f * invH,
                    MinSide = minS * invW
                };

                bool duplicate = false;
                for (int i = 0; i < quads.Count; i++)
                {
                    float dx = quads[i].CenterX - quad.CenterX;
                    float dy = quads[i].CenterY - quad.CenterY;
                    if (dx * dx + dy * dy < quad.MinSide * quad.MinSide * 0.25f) { duplicate = true; break; }
                }
                if (!duplicate && quads.Count < 16) quads.Add(quad);
            }
        }

        private void BuildHull()
        {
            boundary.Sort((a, b) => a.X == b.X ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            hull.Clear();
            for (int i = 0; i < boundary.Count; i++)
            {
                Pt p = boundary[i];
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            int lower = hull.Count;
            for (int i = boundary.Count - 2; i >= 0; i--)
            {
                Pt p = boundary[i];
                while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
        }

        private static void Dilate3x3(byte[] src, byte[] dst, int w, int h)
        {
            Array.Clear(dst, 0, w * h);
            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int i = row + x;
                    if (src[i] != 0 || src[i - 1] != 0 || src[i + 1] != 0 ||
                        src[i - w] != 0 || src[i + w] != 0 ||
                        src[i - w - 1] != 0 || src[i - w + 1] != 0 ||
                        src[i + w - 1] != 0 || src[i + w + 1] != 0)
                        dst[i] = 1;
                }
            }
        }

        private static float RegionMeanLuma(byte[] rgb, int y0, int y1)
        {
            long sum = 0;
            int count = 0;
            const int rw = VisualCardMatcher.SampleWidth;
            for (int y = y0; y < y1; y += 2)
                for (int x = 12; x < rw - 12; x += 2)
                {
                    int i = (y * rw + x) * 3;
                    sum += (rgb[i] * 77 + rgb[i + 1] * 150 + rgb[i + 2] * 29) >> 8;
                    count++;
                }
            return count > 0 ? (float)sum / count : 0f;
        }

        private static bool ContainsId(List<Detection> list, int id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].ID == id) return true;
            return false;
        }

        private static float Cross(Pt a, Pt b, Pt c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        private static float Dist(Pt a, Pt b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static float PolyArea(List<Pt> pts)
        {
            float area = 0f;
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                Pt a = pts[i], b = pts[(i + 1) % n];
                area += a.X * b.Y - a.Y * b.X;
            }
            return Math.Abs(area) * 0.5f;
        }

        private static int Otsu(int[] hist, int count)
        {
            double sum = 0, bgSum = 0, best = -1;
            for (int i = 0; i < 256; i++) sum += (double)i * hist[i];
            int bg = 0, thresh = 128;
            for (int i = 0; i < 256; i++)
            {
                bg += hist[i]; bgSum += (double)i * hist[i];
                int fg = count - bg;
                if (bg == 0 || fg == 0) continue;
                double delta = bgSum / bg - (sum - bgSum) / fg;
                double variance = (double)bg * fg * delta * delta;
                if (variance > best) { best = variance; thresh = i; }
            }
            return thresh;
        }
    }
}
