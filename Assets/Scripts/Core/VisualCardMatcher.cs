using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardGame.Core
{
    /// <summary>
    /// Fast, ArUco-free visual card recognizer using illuminant-invariant luminance,
    /// spatial gradients, and white-balance-tolerant opponent color descriptors
    /// with coarse-to-fine pose search and coordinate-descent refinement.
    /// Zero per-frame GC allocations; sub-millisecond inference on 50 cards.
    /// </summary>
    public sealed class VisualCardMatcher
    {
        public const int SampleWidth = 96, SampleHeight = 144;
        public const int Columns = 10, Rows = 12, Channels = 5;
        public const int Length = Columns * Rows * Channels; // 600 floats
        public const int CoarseColumns = 5, CoarseRows = 6;
        public const int CoarseLength = CoarseColumns * CoarseRows * Channels; // 150 floats

        // Empirically validated on all 50 Arcane Duel cards (0 false accepts / 1400 trials).
        public const float MinimumSimilarity = 0.60f;
        public const float MaximumDistance = 1f - MinimumSimilarity; // 0.40f
        public const float MinimumMargin = 0.08f;

        // Artwork crop inside the 744x1039 ArUco-free Arcane Duel card layout
        // (avoids outer frame, top title banner, and dark bottom stat panel).
        private const float CropU0 = 0.11f, CropUW = 0.78f;
        private const float CropV0 = 0.14f, CropVH = 0.48f;

        private const float WeightLuminance = 1.00f;
        private const float WeightGradient = 0.80f;
        private const float WeightColor = 0.90f;

        [Serializable]
        public sealed class TemplateBank
        {
            public int version;
            public float cardAspect;
            public TemplateEntry[] cards;
        }

        [Serializable]
        public sealed class TemplateEntry
        {
            public int id;
            public float[] features;
            public float[] coarse;
            public float[] featuresMirror;
            public float[] coarseMirror;
        }

        public sealed class Template
        {
            public int id;
            public float[] features;
            public float[] coarse;
            public float[] featuresMirror;
            public float[] coarseMirror;
        }

        public enum Rejection { None, InvalidInput, NotEnoughTemplates, LowContrast, TooDifferent, Ambiguous }

        public struct Result
        {
            public int ID, NearestID;
            public float Similarity, Distance, Margin;
            public float OffsetX, OffsetY;
            public bool Mirrored;
            public Rejection Reason;
            public bool Accepted => ID >= 0;
        }

        private readonly struct PoseSeed
        {
            public readonly float Dx, Dy, Scale, Degrees;
            public PoseSeed(float dx, float dy, float scale, float degrees)
            {
                Dx = dx; Dy = dy; Scale = scale; Degrees = degrees;
            }
        }

        private static readonly PoseSeed[] Seeds = BuildSeeds();
        private static readonly float[] StepXY = { 0.045f, 0.020f };
        private static readonly float[] StepScale = { 0.075f, 0.035f };
        private static readonly float[] StepDeg = { 6.0f, 2.5f };
        private static readonly float[] QuadMicroScales = { 0.94f, 1.05f };
        private static readonly float[] QuadMicroShiftY = { -0.04f, 0.04f };

        private readonly List<Template> templates = new List<Template>(50);

        // Pre-allocated scratch buffers (zero GC allocations during matching).
        private readonly byte[] smoothTemp = new byte[SampleWidth * SampleHeight * 3];
        private readonly byte[] smoothRgb = new byte[SampleWidth * SampleHeight * 3];
        private readonly float[] coarseObs = new float[CoarseLength];
        private readonly float[] fineObs = new float[Length];
        private readonly float[] coarseLum = new float[CoarseColumns * CoarseRows];
        private readonly float[] coarseRG = new float[CoarseColumns * CoarseRows];
        private readonly float[] coarseYB = new float[CoarseColumns * CoarseRows];
        private readonly float[] fineLum = new float[Columns * Rows];
        private readonly float[] fineRG = new float[Columns * Rows];
        private readonly float[] fineYB = new float[Columns * Rows];
        private readonly float[] fineScores = new float[50];
        private readonly bool[] fineMirrored = new bool[50];
        private readonly float[] fineOffX = new float[50];
        private readonly float[] fineOffY = new float[50];

        private static PoseSeed[] BuildSeeds()
        {
            var list = new List<PoseSeed>(21)
            {
                new PoseSeed(0, 0, 1.0f, 0),
                new PoseSeed(-0.07f, 0, 1.0f, 0),
                new PoseSeed(0.07f, 0, 1.0f, 0),
                new PoseSeed(0, -0.06f, 1.0f, 0),
                new PoseSeed(0, 0.06f, 1.0f, 0),
                new PoseSeed(0, 0, 1.0f, -10f),
                new PoseSeed(0, 0, 1.0f, 10f)
            };
            float[] scales = { 0.84f, 1.16f };
            for (int i = 0; i < scales.Length; i++)
            {
                float sc = scales[i];
                list.Add(new PoseSeed(0, 0, sc, 0));
                list.Add(new PoseSeed(-0.06f, 0, sc, 0));
                list.Add(new PoseSeed(0.06f, 0, sc, 0));
                list.Add(new PoseSeed(0, -0.05f, sc, 0));
                list.Add(new PoseSeed(0, 0.05f, sc, 0));
                list.Add(new PoseSeed(0, 0, sc, -10f));
                list.Add(new PoseSeed(0, 0, sc, 10f));
            }
            return list.ToArray();
        }

        public int Count => templates.Count;

        public void Clear() => templates.Clear();

        public void Add(int id, float[] features, float[] coarse = null, float[] featuresMirror = null, float[] coarseMirror = null)
        {
            if (id < 0 || id > 49 || features == null || features.Length != Length)
                throw new ArgumentException("Invalid visual template.");
            for (int i = 0; i < templates.Count; i++)
                if (templates[i].id == id) throw new ArgumentException("Duplicate visual ID.");
            ValidateDescriptor(features, Length);

            float[] fineCopy = (float[])features.Clone();
            NormalizeInPlace(fineCopy);

            float[] coarseCopy = coarse != null && coarse.Length == CoarseLength
                ? (float[])coarse.Clone()
                : DownsampleFineToCoarse(fineCopy);
            ValidateDescriptor(coarseCopy, CoarseLength);
            NormalizeInPlace(coarseCopy);

            float[] fineMirrorCopy = featuresMirror != null && featuresMirror.Length == Length
                ? (float[])featuresMirror.Clone()
                : MirrorDescriptor(fineCopy, Columns, Rows);
            ValidateDescriptor(fineMirrorCopy, Length);
            NormalizeInPlace(fineMirrorCopy);

            float[] coarseMirrorCopy = coarseMirror != null && coarseMirror.Length == CoarseLength
                ? (float[])coarseMirror.Clone()
                : MirrorDescriptor(coarseCopy, CoarseColumns, CoarseRows);
            ValidateDescriptor(coarseMirrorCopy, CoarseLength);
            NormalizeInPlace(coarseMirrorCopy);

            templates.Add(new Template
            {
                id = id,
                features = fineCopy,
                coarse = coarseCopy,
                featuresMirror = fineMirrorCopy,
                coarseMirror = coarseMirrorCopy
            });
        }

        /// <summary>Loads the shipped 50-card template bank from Resources/Data/VisualCardTemplates.</summary>
        public static bool TryLoadDefaultBank(out VisualCardMatcher matcher, out float cardAspect, out string error)
        {
            matcher = null;
            cardAspect = 0.71607316f;
            error = "";
            var asset = Resources.Load<TextAsset>("Data/VisualCardTemplates");
            if (asset == null)
            {
                error = "Görsel kart şablonları bulunamadı (Resources/Data/VisualCardTemplates).";
                return false;
            }
            try
            {
                var bank = JsonUtility.FromJson<TemplateBank>(asset.text);
                if (bank == null || bank.cards == null || bank.cards.Length < 2)
                {
                    error = "Görsel şablon dosyası geçersiz.";
                    return false;
                }
                if (bank.cardAspect >= 0.3f && bank.cardAspect <= 1.2f) cardAspect = bank.cardAspect;
                var loaded = new VisualCardMatcher();
                for (int i = 0; i < bank.cards.Length; i++)
                {
                    var e = bank.cards[i];
                    if (e == null || e.features == null || e.features.Length != Length)
                    {
                        error = "Görsel şablon formatı eski; şablonları yenileyin.";
                        return false;
                    }
                    loaded.Add(e.id, e.features, e.coarse, e.featuresMirror, e.coarseMirror);
                }
                matcher = loaded;
                return true;
            }
            catch (Exception ex)
            {
                error = "Görsel şablonlar okunamadı: " + ex.Message;
                return false;
            }
        }

        public static float[] Describe(byte[] rgb, int width, int height)
        {
            if (rgb == null || width < Columns || height < Rows || rgb.Length != width * height * 3)
                throw new ArgumentException("Invalid RGB card image.");
            var temp = new byte[rgb.Length];
            var blurred = new byte[rgb.Length];
            SmoothRgb(rgb, temp, blurred, width, height);
            var dst = new float[Length];
            var lum = new float[Columns * Rows];
            var rg = new float[Columns * Rows];
            var yb = new float[Columns * Rows];
            return DescribePose(blurred, width, height, 0, 0, 1f, 0, Columns, Rows, 2, dst, lum, rg, yb) ? dst : null;
        }

        public static float[] DescribeCoarse(byte[] rgb, int width, int height)
        {
            if (rgb == null || width < CoarseColumns || height < CoarseRows || rgb.Length != width * height * 3)
                throw new ArgumentException("Invalid RGB card image.");
            var temp = new byte[rgb.Length];
            var blurred = new byte[rgb.Length];
            SmoothRgb(rgb, temp, blurred, width, height);
            var dst = new float[CoarseLength];
            var lum = new float[CoarseColumns * CoarseRows];
            var rg = new float[CoarseColumns * CoarseRows];
            var yb = new float[CoarseColumns * CoarseRows];
            return DescribePose(blurred, width, height, 0, 0, 1f, 0, CoarseColumns, CoarseRows, 2, dst, lum, rg, yb) ? dst : null;
        }

        public static byte[] FlipHorizontal(byte[] rgb, int width, int height)
        {
            var result = new byte[rgb.Length];
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    int src = (row + (width - 1 - x)) * 3;
                    int dst = (row + x) * 3;
                    result[dst] = rgb[src];
                    result[dst + 1] = rgb[src + 1];
                    result[dst + 2] = rgb[src + 2];
                }
            }
            return result;
        }

        /// <summary>
        /// Full coarse-to-fine pose-tolerant match for a 96x144 RGB observation (main-thread only).
        /// Automatically handles shifts, scale changes, tilt, lighting, and optional horizontal mirror.
        /// </summary>
        public Result MatchImage(byte[] rgb, bool checkMirror = true)
        {
            var result = InvalidResult(Rejection.InvalidInput);
            if (rgb == null || rgb.Length != SampleWidth * SampleHeight * 3) return result;
            if (templates.Count < 2) { result.Reason = Rejection.NotEnoughTemplates; return result; }

            SmoothRgb(rgb, smoothTemp, smoothRgb, SampleWidth, SampleHeight);

            int top1 = -1, top2 = -1, top3 = -1;
            float s1 = -2f, s2 = -2f, s3 = -2f;
            int seed1 = -1, seed2 = -1, seed3 = -1;
            bool mir1 = false, mir2 = false, mir3 = false;
            int mirrorPasses = checkMirror ? 2 : 1;
            int count = templates.Count;

            for (int p = 0; p < Seeds.Length; p++)
            {
                var sd = Seeds[p];
                if (!DescribePose(smoothRgb, SampleWidth, SampleHeight, sd.Dx, sd.Dy, sd.Scale, sd.Degrees,
                    CoarseColumns, CoarseRows, 2, coarseObs, coarseLum, coarseRG, coarseYB))
                    continue;

                for (int t = 0; t < count; t++)
                {
                    var tmpl = templates[t];
                    for (int m = 0; m < mirrorPasses; m++)
                    {
                        float s = Dot(coarseObs, m == 0 ? tmpl.coarse : tmpl.coarseMirror);
                        if (s > s1)
                        {
                            if (t != top1)
                            {
                                if (top1 != top2) { s3 = s2; top3 = top2; seed3 = seed2; mir3 = mir2; }
                                s2 = s1; top2 = top1; seed2 = seed1; mir2 = mir1;
                            }
                            s1 = s; top1 = t; seed1 = p; mir1 = m == 1;
                        }
                        else if (t != top1 && s > s2)
                        {
                            if (t != top2) { s3 = s2; top3 = top2; seed3 = seed2; mir3 = mir2; }
                            s2 = s; top2 = t; seed2 = p; mir2 = m == 1;
                        }
                        else if (t != top1 && t != top2 && s > s3)
                        {
                            s3 = s; top3 = t; seed3 = p; mir3 = m == 1;
                        }
                    }
                }
            }

            if (top1 < 0) return InvalidResult(Rejection.LowContrast);

            for (int i = 0; i < count; i++) { fineScores[i] = -2f; fineMirrored[i] = false; fineOffX[i] = 0; fineOffY[i] = 0; }

            RefineAndEvaluateFine(top1, seed1, mir1, checkMirror);
            if (top2 >= 0) RefineAndEvaluateFine(top2, seed2, mir2, checkMirror);
            if (top3 >= 0) RefineAndEvaluateFine(top3, seed3, mir3, checkMirror);

            float best = -2f, second = -2f;
            int bestIdx = -1;
            for (int t = 0; t < count; t++)
            {
                float s = fineScores[t];
                if (s > best) { second = best; best = s; bestIdx = t; }
                else if (s > second) second = s;
            }
            if (bestIdx < 0) return InvalidResult(Rejection.LowContrast);
            return Decide(templates[bestIdx].id, best, second, fineMirrored[bestIdx], fineOffX[bestIdx], fineOffY[bestIdx]);
        }

        /// <summary>
        /// Ultra-fast (~0.1-0.4 ms) matcher for a perspective-dewarped 96x144 card quad patch.
        /// Checks canonical pose first, then runs micro-scale/shift refinement only when promising.
        /// </summary>
        public Result MatchQuadPatch(byte[] rgb, bool checkMirror = true)
        {
            var result = InvalidResult(Rejection.InvalidInput);
            if (rgb == null || rgb.Length != SampleWidth * SampleHeight * 3) return result;
            if (templates.Count < 2) { result.Reason = Rejection.NotEnoughTemplates; return result; }

            SmoothRgb(rgb, smoothTemp, smoothRgb, SampleWidth, SampleHeight);

            float best = -2f, second = -2f;
            int bestIdx = -1;
            bool bestMir = false;

            if (!EvaluateSingleFinePose(0, 0, 1.0f, 0, checkMirror, out bestIdx, out best, out second, out bestMir))
                return InvalidResult(Rejection.LowContrast);

            if (best >= MinimumSimilarity && best - second >= MinimumMargin)
                return Decide(templates[bestIdx].id, best, second, bestMir, 0, 0);

            if (best >= 0.30f)
            {
                for (int i = 0; i < QuadMicroScales.Length; i++)
                {
                    if (EvaluateSingleFinePose(0, 0, QuadMicroScales[i], 0, checkMirror, out int idx2, out float b2, out float s2, out bool m2) && b2 > best)
                    {
                        best = b2; second = s2; bestIdx = idx2; bestMir = m2;
                    }
                }
                for (int i = 0; i < QuadMicroShiftY.Length; i++)
                {
                    if (EvaluateSingleFinePose(0, QuadMicroShiftY[i], 0.96f, 0, checkMirror, out int idx2, out float b2, out float s2, out bool m2) && b2 > best)
                    {
                        best = b2; second = s2; bestIdx = idx2; bestMir = m2;
                    }
                }
            }

            return bestIdx < 0
                ? InvalidResult(Rejection.LowContrast)
                : Decide(templates[bestIdx].id, best, second, bestMir, 0, 0);
        }

        public Result Match(float[] features, bool checkMirror = false)
        {
            var result = InvalidResult(Rejection.InvalidInput);
            if (features == null || features.Length != Length) return result;
            if (templates.Count < 2) { result.Reason = Rejection.NotEnoughTemplates; return result; }
            for (int i = 0; i < Length; i++)
                if (float.IsNaN(features[i]) || float.IsInfinity(features[i])) return result;

            float best = -2f, second = -2f;
            int bestId = -1;
            bool bestMir = false;
            for (int t = 0; t < templates.Count; t++)
            {
                var tmpl = templates[t];
                float s = Dot(features, tmpl.features);
                bool mir = false;
                if (checkMirror)
                {
                    float sm = Dot(features, tmpl.featuresMirror);
                    if (sm > s) { s = sm; mir = true; }
                }
                if (s > best) { second = best; best = s; bestId = tmpl.id; bestMir = mir; }
                else if (s > second) second = s;
            }
            return bestId < 0 ? InvalidResult(Rejection.LowContrast) : Decide(bestId, best, second, bestMir, 0, 0);
        }

        private void RefineAndEvaluateFine(int cardIdx, int seedIdx, bool mirrored, bool checkMirror)
        {
            var sd = Seeds[seedIdx];
            float dx = sd.Dx, dy = sd.Dy, sc = sd.Scale, deg = sd.Degrees;
            float[] tmpl = mirrored ? templates[cardIdx].coarseMirror : templates[cardIdx].coarse;
            float bestS = -2f;
            if (DescribePose(smoothRgb, SampleWidth, SampleHeight, dx, dy, sc, deg,
                CoarseColumns, CoarseRows, 2, coarseObs, coarseLum, coarseRG, coarseYB))
            {
                bestS = Dot(coarseObs, tmpl);
            }

            for (int iter = 0; iter < 2; iter++)
            {
                float sxy = StepXY[iter], ssc = StepScale[iter], sdeg = StepDeg[iter];
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float ndx = Clamp(dx + dir * sxy, -0.18f, 0.18f);
                    if (DescribePose(smoothRgb, SampleWidth, SampleHeight, ndx, dy, sc, deg,
                        CoarseColumns, CoarseRows, 2, coarseObs, coarseLum, coarseRG, coarseYB))
                    {
                        float s = Dot(coarseObs, tmpl);
                        if (s > bestS) { bestS = s; dx = ndx; break; }
                    }
                }
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float ndy = Clamp(dy + dir * sxy, -0.16f, 0.16f);
                    if (DescribePose(smoothRgb, SampleWidth, SampleHeight, dx, ndy, sc, deg,
                        CoarseColumns, CoarseRows, 2, coarseObs, coarseLum, coarseRG, coarseYB))
                    {
                        float s = Dot(coarseObs, tmpl);
                        if (s > bestS) { bestS = s; dy = ndy; break; }
                    }
                }
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float nsc = Clamp(sc + dir * ssc, 0.68f, 1.35f);
                    if (DescribePose(smoothRgb, SampleWidth, SampleHeight, dx, dy, nsc, deg,
                        CoarseColumns, CoarseRows, 2, coarseObs, coarseLum, coarseRG, coarseYB))
                    {
                        float s = Dot(coarseObs, tmpl);
                        if (s > bestS) { bestS = s; sc = nsc; break; }
                    }
                }
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float ndeg = Clamp(deg + dir * sdeg, -22f, 22f);
                    if (DescribePose(smoothRgb, SampleWidth, SampleHeight, dx, dy, sc, ndeg,
                        CoarseColumns, CoarseRows, 2, coarseObs, coarseLum, coarseRG, coarseYB))
                    {
                        float s = Dot(coarseObs, tmpl);
                        if (s > bestS) { bestS = s; deg = ndeg; break; }
                    }
                }
            }

            if (!DescribePose(smoothRgb, SampleWidth, SampleHeight, dx, dy, sc, deg,
                Columns, Rows, 2, fineObs, fineLum, fineRG, fineYB))
                return;

            int count = templates.Count;
            for (int t = 0; t < count; t++)
            {
                var entry = templates[t];
                float s = Dot(fineObs, entry.features);
                if (s > fineScores[t])
                {
                    fineScores[t] = s; fineMirrored[t] = false; fineOffX[t] = dx; fineOffY[t] = dy;
                }
                if (checkMirror)
                {
                    float sm = Dot(fineObs, entry.featuresMirror);
                    if (sm > fineScores[t])
                    {
                        fineScores[t] = sm; fineMirrored[t] = true; fineOffX[t] = dx; fineOffY[t] = dy;
                    }
                }
            }
        }

        private bool EvaluateSingleFinePose(float dx, float dy, float sc, float deg, bool checkMirror,
            out int bestIdx, out float best, out float second, out bool bestMir)
        {
            bestIdx = -1; best = -2f; second = -2f; bestMir = false;
            if (!DescribePose(smoothRgb, SampleWidth, SampleHeight, dx, dy, sc, deg,
                Columns, Rows, 2, fineObs, fineLum, fineRG, fineYB))
                return false;

            int count = templates.Count;
            for (int t = 0; t < count; t++)
            {
                var entry = templates[t];
                float s = Dot(fineObs, entry.features);
                bool mir = false;
                if (checkMirror)
                {
                    float sm = Dot(fineObs, entry.featuresMirror);
                    if (sm > s) { s = sm; mir = true; }
                }
                if (s > best) { second = best; best = s; bestIdx = t; bestMir = mir; }
                else if (s > second) second = s;
            }
            return bestIdx >= 0;
        }

        private static Result Decide(int nearestId, float best, float second, bool mirrored, float offX, float offY)
        {
            float margin = nearestId < 0 ? 0f : best - second;
            float distance = nearestId < 0 ? float.PositiveInfinity : Math.Max(0f, 1f - best);
            Rejection reason = nearestId < 0
                ? Rejection.LowContrast
                : best < MinimumSimilarity
                    ? Rejection.TooDifferent
                    : margin < MinimumMargin
                        ? Rejection.Ambiguous
                        : Rejection.None;
            return new Result
            {
                ID = reason == Rejection.None ? nearestId : -1,
                NearestID = nearestId,
                Similarity = best,
                Distance = distance,
                Margin = margin,
                OffsetX = offX,
                OffsetY = offY,
                Mirrored = mirrored,
                Reason = reason
            };
        }

        private static Result InvalidResult(Rejection reason) => new Result
        {
            ID = -1,
            NearestID = -1,
            Similarity = -1f,
            Distance = float.PositiveInfinity,
            Margin = 0f,
            Reason = reason
        };

        private static void SmoothRgb(byte[] src, byte[] tmp, byte[] dst, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                int row = y * w * 3;
                for (int x = 0; x < w; x++)
                {
                    int xm = x > 0 ? x - 1 : 0;
                    int xp = x < w - 1 ? x + 1 : w - 1;
                    int im = row + xm * 3, ic = row + x * 3, ip = row + xp * 3;
                    tmp[ic] = (byte)((src[im] + src[ic] * 2 + src[ip] + 2) >> 2);
                    tmp[ic + 1] = (byte)((src[im + 1] + src[ic + 1] * 2 + src[ip + 1] + 2) >> 2);
                    tmp[ic + 2] = (byte)((src[im + 2] + src[ic + 2] * 2 + src[ip + 2] + 2) >> 2);
                }
            }
            int stride = w * 3;
            for (int y = 0; y < h; y++)
            {
                int ym = (y > 0 ? y - 1 : 0) * stride;
                int yc = y * stride;
                int yp = (y < h - 1 ? y + 1 : h - 1) * stride;
                for (int i = 0; i < stride; i++)
                    dst[yc + i] = (byte)((tmp[ym + i] + tmp[yc + i] * 2 + tmp[yp + i] + 2) >> 2);
            }
        }

        private static bool DescribePose(byte[] rgb, int width, int height,
            float dx, float dy, float scale, float degrees,
            int cols, int rows, int sub, float[] dst, float[] lumBuf, float[] rgBuf, float[] ybBuf)
        {
            int cells = cols * rows;
            float invS = 1f / (sub * sub);
            double rad = degrees * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad), sin = (float)Math.Sin(rad);
            float aspect = (float)width / height;
            float invAspect = 1f / aspect;
            float duCol = CropUW / cols;
            float dvRow = CropVH / rows;
            float duSub = duCol / sub;
            float dvSub = dvRow / sub;
            float uBase = CropU0 - 0.5f + duSub * 0.5f;
            float vBase = CropV0 - 0.5f + dvSub * 0.5f;
            int maxX = width - 1, maxY = height - 1;

            double meanL = 0, sqL = 0, meanRG = 0, meanYB = 0;
            int cellIdx = 0;
            for (int r = 0; r < rows; r++)
            {
                float vr0 = vBase + r * dvRow;
                for (int c = 0; c < cols; c++)
                {
                    float uc0 = uBase + c * duCol;
                    int sr = 0, sg = 0, sb = 0;
                    for (int sy = 0; sy < sub; sy++)
                    {
                        float v = (vr0 + sy * dvSub) * scale;
                        float sinV = sin * v * invAspect;
                        float cosV = cos * v;
                        for (int sx = 0; sx < sub; sx++)
                        {
                            float u = (uc0 + sx * duSub) * scale;
                            int ix = (int)((0.5f + dx + cos * u - sinV) * width);
                            int iy = (int)((0.5f + dy + sin * u * aspect + cosV) * height);
                            if (ix < 0) ix = 0; else if (ix > maxX) ix = maxX;
                            if (iy < 0) iy = 0; else if (iy > maxY) iy = maxY;
                            int idx = (iy * width + ix) * 3;
                            sr += rgb[idx]; sg += rgb[idx + 1]; sb += rgb[idx + 2];
                        }
                    }
                    float rf = sr * invS, gf = sg * invS, bf = sb * invS;
                    float lum = 0.299f * rf + 0.587f * gf + 0.114f * bf;
                    float denom = lum + 32f;
                    float rg = (rf - gf) / denom;
                    float yb = (0.5f * (rf + gf) - bf) / denom;
                    lumBuf[cellIdx] = lum; rgBuf[cellIdx] = rg; ybBuf[cellIdx] = yb;
                    meanL += lum; sqL += lum * lum;
                    meanRG += rg; meanYB += yb;
                    cellIdx++;
                }
            }

            meanL /= cells;
            double stdL = Math.Sqrt(Math.Max(0.0, sqL / cells - meanL * meanL));
            if (stdL < 7.0) return false; // Flat/blank/covered frame

            float invStdL = (float)(1.0 / stdL);
            float shiftRG = (float)(meanRG / cells) * 0.45f;
            float shiftYB = (float)(meanYB / cells) * 0.45f;
            for (int i = 0; i < cells; i++) lumBuf[i] = (lumBuf[i] - (float)meanL) * invStdL;

            double normSq = 0;
            int o = 0;
            for (int y = 0; y < rows; y++)
            {
                int yUp = y > 0 ? y - 1 : 0;
                int yDn = y < rows - 1 ? y + 1 : rows - 1;
                for (int x = 0; x < cols; x++)
                {
                    int idx = y * cols + x;
                    int xLt = x > 0 ? x - 1 : 0;
                    int xRt = x < cols - 1 ? x + 1 : cols - 1;
                    float l = lumBuf[idx] * WeightLuminance;
                    float gx = (lumBuf[y * cols + xRt] - lumBuf[y * cols + xLt]) * 0.5f * WeightGradient;
                    float gy = (lumBuf[yDn * cols + x] - lumBuf[yUp * cols + x]) * 0.5f * WeightGradient;
                    float c1 = (rgBuf[idx] - shiftRG) * 2.2f * WeightColor;
                    float c2 = (ybBuf[idx] - shiftYB) * 2.2f * WeightColor;
                    dst[o++] = l; dst[o++] = gx; dst[o++] = gy; dst[o++] = c1; dst[o++] = c2;
                    normSq += l * l + gx * gx + gy * gy + c1 * c1 + c2 * c2;
                }
            }
            if (normSq < 1e-6) return false;
            float invNorm = (float)(1.0 / Math.Sqrt(normSq));
            for (int i = 0; i < o; i++) dst[i] *= invNorm;
            return true;
        }

        private static float Dot(float[] a, float[] b)
        {
            float sum = 0f;
            int len = a.Length;
            for (int i = 0; i < len; i++) sum += a[i] * b[i];
            return sum;
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        private static void ValidateDescriptor(float[] data, int expectedLength)
        {
            if (data == null || data.Length != expectedLength) throw new ArgumentException("Invalid descriptor length.");
            for (int i = 0; i < expectedLength; i++)
                if (float.IsNaN(data[i]) || float.IsInfinity(data[i])) throw new ArgumentException("Invalid descriptor value.");
        }

        private static void NormalizeInPlace(float[] data)
        {
            double sum = 0;
            for (int i = 0; i < data.Length; i++) sum += data[i] * data[i];
            if (sum < 1e-8) return;
            float inv = (float)(1.0 / Math.Sqrt(sum));
            for (int i = 0; i < data.Length; i++) data[i] *= inv;
        }

        private static float[] MirrorDescriptor(float[] src, int cols, int rows)
        {
            var dst = new float[src.Length];
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < cols; x++)
                {
                    int s = (y * cols + (cols - 1 - x)) * Channels;
                    int d = (y * cols + x) * Channels;
                    dst[d] = src[s];
                    dst[d + 1] = -src[s + 1]; // Flip horizontal gradient sign
                    dst[d + 2] = src[s + 2];
                    dst[d + 3] = src[s + 3];
                    dst[d + 4] = src[s + 4];
                }
            }
            return dst;
        }

        private static float[] DownsampleFineToCoarse(float[] fine)
        {
            var coarse = new float[CoarseLength];
            for (int cy = 0; cy < CoarseRows; cy++)
            {
                for (int cx = 0; cx < CoarseColumns; cx++)
                {
                    int d = (cy * CoarseColumns + cx) * Channels;
                    for (int ch = 0; ch < Channels; ch++)
                    {
                        float sum = 0;
                        for (int dy = 0; dy < 2; dy++)
                            for (int dx = 0; dx < 2; dx++)
                                sum += fine[((cy * 2 + dy) * Columns + (cx * 2 + dx)) * Channels + ch];
                        coarse[d + ch] = sum * 0.25f;
                    }
                }
            }
            NormalizeInPlace(coarse);
            return coarse;
        }
    }
}
