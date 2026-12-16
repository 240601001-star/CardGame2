using System;
using System.Collections.Generic;
using System.IO;
using CardGame.Core;
using CardGame.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Isolated single-card visual recognition panel. Sub-second ArUco-free matching.</summary>
    public sealed class VisualRecognitionPanel : MonoBehaviour
    {
        private const float PollInterval = 0.033f; // ~30 FPS analysis
        private const float ConfirmDuration = 0.08f; // Instant lock (~2-3 frames)
        private const int ConfirmFrames = 2;

        private VisualCardMatcher matcher;
        private readonly VisualCardLocator locator = new VisualCardLocator();
        private readonly List<VisualCardLocator.Detection> quadDetections = new List<VisualCardLocator.Detection>(4);
        private WebCamArucoManager cameraSource;
        private RawImage preview;
        private RectTransform guide;
        private TMP_Text result, status;
        private float next, lastFrame, stableAt;
        private int candidate = -1, streak;
        private float cardAspect = 0.71607316f;
        private CardData[] cards;
        private readonly byte[] rgb = new byte[VisualCardMatcher.SampleWidth * VisualCardMatcher.SampleHeight * 3];
        private readonly Vector3[] corners = new Vector3[4];
        private readonly CardData[] cardsByID = new CardData[50];
        private bool horizontalFlip;
        private int previewRotation;
        private TMP_Text flipLabel;
        private RawImage samplePreview;
        private Image nearestPreview;
        private Texture2D sampleTexture;
        private Button saveButton;
        private readonly Color32[] sampleColors = new Color32[VisualCardMatcher.SampleWidth * VisualCardMatcher.SampleHeight];
        private bool sampleReady;
        private float sampledAt, noticeUntil, lastInferenceMs;
        private string capturedUtc;
        private int sampledWidth, sampledHeight, sampledRotation;
        private bool sampledMirrored;
        private VisualCardMatcher.Result lastMatch;

        [Serializable]
        private class Diagnostic
        {
            public string capturedUtc, unityVersion, reason;
            public int cameraWidth, cameraHeight, rotation, sampleWidth = 96, sampleHeight = 144, acceptedID, nearestID;
            public bool verticallyMirrored, horizontalFlip, accepted;
            public float similarity, distance, margin, minimumSimilarity, minimumMargin, inferenceMs;
        }

        public static void Open(Transform owner)
        {
            var canvas = ArcaneMainMenu.CreateCanvas("VisualRecognitionCanvas", 90);
            canvas.SetParent(owner, false);
            canvas.gameObject.AddComponent<VisualRecognitionPanel>().Build(ArcaneUIFactory.SafeContent(canvas));
        }

        private void Build(Transform root)
        {
            var background = ArcaneMainMenu.Box("VisualRecognitionPanel", root, 0, 0, 1, 1, Color.black);
            var image = background.GetComponent<Image>();
            image.sprite = null; image.color = new Color(.035f, .028f, .024f); image.raycastTarget = true;
            ArcaneMainMenu.Label("VisualTitle", background, "ARUCO'SUZ HIZLI GÖRSEL TANIMA", .04f, .88f, .80f, .98f, 26, ArcaneMainMenu.Gold);
            ArcaneMainMenu.Action("CloseVisualRecognition", background, "KAPAT", .82f, .89f, .96f, .98f, () => Destroy(gameObject));

            var area = ArcaneMainMenu.Box("VisualCameraArea", background, .04f, .17f, .68f, .86f, Color.black);
            var raw = new GameObject("VisualCameraPreview", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            raw.transform.SetParent(area, false);
            preview = raw.GetComponent<RawImage>(); preview.enabled = false; preview.raycastTarget = false;
            ArcaneMainMenu.Rect(preview.rectTransform, 0, 0, 1, 1);
            raw.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            var frame = new GameObject("VisualCardGuide", typeof(RectTransform));
            frame.transform.SetParent(area, false);
            guide = frame.GetComponent<RectTransform>();
            for (int side = 0; side < 4; side++)
            {
                var line = new GameObject("GuideEdge", typeof(RectTransform), typeof(Image));
                line.transform.SetParent(guide, false);
                var rect = line.GetComponent<RectTransform>();
                var stroke = line.GetComponent<Image>(); stroke.color = ArcaneMainMenu.Gold; stroke.raycastTarget = false;
                if (side < 2) { rect.anchorMin = new Vector2(0, side); rect.anchorMax = new Vector2(1, side); rect.sizeDelta = new Vector2(0, 3); }
                else { rect.anchorMin = new Vector2(side - 2, 0); rect.anchorMax = new Vector2(side - 2, 1); rect.sizeDelta = new Vector2(3, 0); }
                rect.anchoredPosition = Vector2.zero;
            }

            result = ArcaneMainMenu.Label("VisualRecognitionResult", background, "KART BEKLENİYOR", .71f, .64f, .96f, .83f, 22, ArcaneMainMenu.Gold);
            status = ArcaneMainMenu.Label("VisualRecognitionStatus", background, "Kartı kameraya göster — çerçeve içinde veya serbest açıda anında tanınır.", .71f, .44f, .96f, .63f, 15, Color.white);

            sampleTexture = new Texture2D(VisualCardMatcher.SampleWidth, VisualCardMatcher.SampleHeight, TextureFormat.RGBA32, false)
            { name = "VisualAnalysisSample", filterMode = FilterMode.Bilinear };
            var sampleArea = new GameObject("VisualSampleArea", typeof(RectTransform));
            sampleArea.transform.SetParent(background, false);
            ArcaneMainMenu.Rect(sampleArea.GetComponent<RectTransform>(), .71f, .27f, .81f, .43f);
            var sample = new GameObject("VisualSamplePreview", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            sample.transform.SetParent(sampleArea.transform, false);
            samplePreview = sample.GetComponent<RawImage>(); samplePreview.texture = sampleTexture; samplePreview.enabled = false; samplePreview.raycastTarget = false;
            ArcaneMainMenu.Rect(samplePreview.rectTransform, 0, 0, 1, 1);
            var sampleFit = sample.GetComponent<AspectRatioFitter>();
            sampleFit.aspectRatio = (float)VisualCardMatcher.SampleWidth / VisualCardMatcher.SampleHeight;
            sampleFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            var nearest = new GameObject("VisualNearestPreview", typeof(RectTransform), typeof(Image));
            nearest.transform.SetParent(background, false);
            nearestPreview = nearest.GetComponent<Image>(); nearestPreview.preserveAspect = true; nearestPreview.raycastTarget = false; nearestPreview.enabled = false;
            ArcaneMainMenu.Rect(nearestPreview.rectTransform, .85f, .27f, .95f, .43f);

            ArcaneMainMenu.Label("VisualSampleLabel", background, "KAMERA KESİTİ", .71f, .24f, .81f, .27f, 12, Color.white);
            ArcaneMainMenu.Label("VisualNearestLabel", background, "EN YAKIN ADAY", .85f, .24f, .95f, .27f, 12, Color.white);

            var flip = ArcaneMainMenu.Action("VisualHorizontalFlip", background, "YATAY ÇEVİR: KAPALI", .71f, .17f, .96f, .24f, ToggleHorizontalFlip);
            flipLabel = flip.GetComponentInChildren<TMP_Text>();
            saveButton = ArcaneMainMenu.Action("SaveVisualDiagnostic", background, "İNCELEME İÇİN KAYDET", .71f, .09f, .96f, .16f, SaveDiagnostic);
            saveButton.interactable = false;
            saveButton.GetComponentInChildren<TMP_Text>().fontSize = 18;
            ArcaneMainMenu.Label("VisualExperimentScope", background, "ArUco'suz anlık tanıma · Otomatik ayna ve açı düzeltme aktif\nKartı çerçeveye tutabilir veya kamerada serbestçe gösterebilirsin.", .04f, .035f, .68f, .15f, 16, Color.white);

            try
            {
                if (!VisualCardMatcher.TryLoadDefaultBank(out matcher, out cardAspect, out string err))
                    throw new InvalidOperationException(err);
                cards = Resources.LoadAll<CardData>("Cards");
                if (matcher.Count != 50 || cards.Length != 50)
                    throw new InvalidOperationException("50 kartın tamamı bulunamadı.");
                foreach (var card in cards)
                {
                    if (card.cardID < 0 || card.cardID >= 50 || cardsByID[card.cardID] != null)
                        throw new InvalidOperationException("Geçersiz veya yinelenen kart ID.");
                    cardsByID[card.cardID] = card;
                }
                var cameraObject = new GameObject("VisualExperimentCamera");
                cameraObject.transform.SetParent(transform, false);
                cameraSource = cameraObject.AddComponent<WebCamArucoManager>();
                cameraSource.VisualExperimentOnly = true;
                cameraSource.ConfigureDisplay(preview);
                cameraSource.OnColorFrameReady += Observe;
            }
            catch (Exception error) { status.text = error.Message; }
        }

        private void Observe(Color32[] pixels, int width, int height, bool mirrored, int rotation)
        {
            previewRotation = rotation;
            preview.uvRect = VisualCardSampler.PreviewUV(horizontalFlip, rotation);
            float now = Time.unscaledTime;
            if (now - lastFrame > 0.5f) { candidate = -1; streak = 0; }
            lastFrame = now;
            if (now < next) return;
            next = now + PollInterval;

            if (!VisualCardSampler.TrySample(pixels, width, height, mirrored, rotation, cardAspect, rgb, horizontalFlip))
            {
                candidate = -1; streak = 0; ClearSample();
                result.text = "GÖRÜNTÜ OKUNAMADI";
                status.text = "Kamera yönü ve görüntü boyutunu kontrol et.";
                return;
            }

            float t0 = Time.realtimeSinceStartup;
            var match = matcher.MatchImage(rgb, checkMirror: true);
            bool fromQuad = false;

            // If card is held smaller/rotated/off-center outside the guide box, locate it automatically!
            if (!match.Accepted)
            {
                locator.DetectInFrame(pixels, width, height, mirrored, rotation, cardAspect, matcher, bulkMode: true, quadDetections, horizontalFlip);
                if (quadDetections.Count == 1)
                {
                    var d = quadDetections[0];
                    match = new VisualCardMatcher.Result
                    {
                        ID = d.ID,
                        NearestID = d.ID,
                        Similarity = d.Similarity,
                        Distance = Math.Max(0f, 1f - d.Similarity),
                        Margin = d.Margin,
                        Mirrored = d.Mirrored,
                        Reason = VisualCardMatcher.Rejection.None
                    };
                    fromQuad = true;
                }
            }

            lastInferenceMs = (Time.realtimeSinceStartup - t0) * 1000f;
            UpdateSample(match, width, height, mirrored);
            string detail = MatchDetail(match, fromQuad);

            if (!match.Accepted)
            {
                candidate = -1; streak = 0;
                result.text = "EŞLEŞME YOK";
                if (now >= noticeUntil) status.text = detail;
                return;
            }

            if (candidate != match.ID)
            {
                candidate = match.ID;
                stableAt = now;
                streak = 1;
            }
            else
            {
                streak++;
            }

            var card = cardsByID[match.ID];
            bool stable = streak >= ConfirmFrames || (now - stableAt >= ConfirmDuration);
            result.text = (stable ? "TANINDI" : "DOĞRULANIYOR") + "\n" + card.cardName + "\nID " + card.cardID;
            if (now >= noticeUntil) status.text = detail;
        }

        private string MatchDetail(VisualCardMatcher.Result match, bool fromQuad)
        {
            if (match.NearestID < 0)
                return "Kart alanında yeterli görüntü/kontrast yok.\nKamera kesitini ve ışığı kontrol et.";
            string reason = match.Reason == VisualCardMatcher.Rejection.TooDifferent
                ? "Çizim benzerliği yetersiz."
                : match.Reason == VisualCardMatcher.Rejection.Ambiguous
                    ? "İki kart birbirine fazla yakın."
                    : (fromQuad ? "Otomatik kadraj eşleşti." : "Eşleşme doğrulandı.");
            return $"En yakın: ID {match.NearestID} ({lastInferenceMs:F1} ms)\nBenzerlik: {match.Similarity:F2} / en az {VisualCardMatcher.MinimumSimilarity:F2}\nAday farkı: {match.Margin:F2} / en az {VisualCardMatcher.MinimumMargin:F2}\n{reason}";
        }

        private void UpdateSample(VisualCardMatcher.Result match, int width, int height, bool mirrored)
        {
            const int rw = VisualCardMatcher.SampleWidth, rh = VisualCardMatcher.SampleHeight;
            for (int y = 0; y < rh; y++)
                for (int x = 0; x < rw; x++)
                {
                    int i = (y * rw + x) * 3;
                    sampleColors[(rh - 1 - y) * rw + x] = new Color32(rgb[i], rgb[i + 1], rgb[i + 2], 255);
                }
            sampleTexture.SetPixels32(sampleColors);
            sampleTexture.Apply(false, false);
            samplePreview.enabled = true;
            nearestPreview.sprite = match.NearestID >= 0 ? cardsByID[match.NearestID].cardIcon : null;
            nearestPreview.enabled = nearestPreview.sprite != null;
            lastMatch = match;
            sampledAt = Time.unscaledTime;
            capturedUtc = DateTime.UtcNow.ToString("o");
            sampledWidth = width; sampledHeight = height; sampledRotation = previewRotation; sampledMirrored = mirrored;
            sampleReady = true; saveButton.interactable = true;
        }

        private void ClearSample()
        {
            sampleReady = false; samplePreview.enabled = false; nearestPreview.enabled = false; saveButton.interactable = false;
        }

        private void SaveDiagnostic()
        {
            if (!sampleReady || Time.unscaledTime - sampledAt > 1) { status.text = "Önce yeni bir kamera görüntüsü bekle."; return; }
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "VisualRecognitionDiagnostics", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
                WriteDiagnostic(folder);
                noticeUntil = Time.unscaledTime + 4;
                status.text = "Kart kesiti ve rapor kaydedildi.\nKlasör konumu Unity Console'da.";
                Debug.Log("[VisualRecognition] Diagnostic saved: " + folder);
            }
            catch (Exception error)
            {
                noticeUntil = Time.unscaledTime + 4;
                status.text = "Rapor kaydedilemedi: " + error.Message;
            }
        }

        private void WriteDiagnostic(string folder)
        {
            if (!sampleReady || Time.unscaledTime - sampledAt > 1) throw new InvalidOperationException("Yeni kamera görüntüsü yok.");
            Directory.CreateDirectory(folder);
            var diagnostic = new Diagnostic
            {
                capturedUtc = capturedUtc,
                unityVersion = Application.unityVersion,
                cameraWidth = sampledWidth,
                cameraHeight = sampledHeight,
                rotation = sampledRotation,
                verticallyMirrored = sampledMirrored,
                horizontalFlip = horizontalFlip,
                accepted = lastMatch.Accepted,
                acceptedID = lastMatch.ID,
                nearestID = lastMatch.NearestID,
                reason = lastMatch.Reason.ToString(),
                similarity = lastMatch.Similarity,
                distance = float.IsInfinity(lastMatch.Distance) ? -1 : lastMatch.Distance,
                margin = lastMatch.Margin,
                minimumSimilarity = VisualCardMatcher.MinimumSimilarity,
                minimumMargin = VisualCardMatcher.MinimumMargin,
                inferenceMs = lastInferenceMs
            };
            File.WriteAllBytes(Path.Combine(folder, "camera-card.png"), sampleTexture.EncodeToPNG());
            File.WriteAllText(Path.Combine(folder, "diagnostic.json"), JsonUtility.ToJson(diagnostic, true));
        }

        private void ToggleHorizontalFlip()
        {
            horizontalFlip = !horizontalFlip; candidate = -1; streak = 0; stableAt = Time.unscaledTime; next = 0;
            ClearSample(); noticeUntil = 0;
            preview.uvRect = VisualCardSampler.PreviewUV(horizontalFlip, previewRotation);
            flipLabel.text = "YATAY ÇEVİR: " + (horizontalFlip ? "AÇIK" : "KAPALI");
            result.text = "KART BEKLENİYOR";
            status.text = "Yatay çevirme " + (horizontalFlip ? "açıldı" : "kapatıldı") + ".";
        }

        private void Update()
        {
            if (guide != null && preview != null)
            {
                preview.rectTransform.GetWorldCorners(corners);
                var parent = guide.parent as RectTransform;
                float minX = float.PositiveInfinity, minY = minX, maxX = float.NegativeInfinity, maxY = maxX;
                for (int i = 0; i < 4; i++)
                {
                    var p = parent.InverseTransformPoint(corners[i]);
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
                }
                float w = maxX - minX, h = maxY - minY;
                float ch = h * 0.84f, cw = ch * cardAspect;
                if (cw > w * 0.84f) { cw = w * 0.84f; ch = cw / cardAspect; }
                guide.anchorMin = guide.anchorMax = new Vector2(0.5f, 0.5f);
                guide.anchoredPosition = Vector2.zero;
                guide.sizeDelta = new Vector2(cw, ch);
            }
            if (cameraSource == null) return;
            if (!cameraSource.IsCameraRunning || Time.unscaledTime - lastFrame > 0.6f)
            {
                candidate = -1; streak = 0; ClearSample();
                result.text = "KAMERA BEKLENİYOR";
                status.text = string.IsNullOrEmpty(cameraSource.LastError) ? "Yeni kamera görüntüsü bekleniyor." : cameraSource.LastError;
            }
        }

        private void OnDestroy()
        {
            if (cameraSource != null) cameraSource.OnColorFrameReady -= Observe;
            if (sampleTexture != null) Destroy(sampleTexture);
        }
    }
}
