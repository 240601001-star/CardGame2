using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using CardGame.Data;

namespace CardGame.Core
{
    /// <summary>
    /// Real-time physical card scanner. Uses fast ArUco-free visual card recognition
    /// by default (sub-millisecond pose matcher + full-frame quad locator), with optional
    /// managed ArUco DICT_4X4_50 fallback.
    /// </summary>
    public class WebCamArucoManager : MonoBehaviour
    {
        [Header("Webcam")]
        [SerializeField] private string requestedDeviceName = "";
        [SerializeField] private int requestedWidth = 1280;
        [SerializeField] private int requestedHeight = 720;
        [SerializeField] private int requestedFPS = 60;
        [Header("Display")]
        [SerializeField] private RawImage displayImage;
        [Header("Recognition Mode")]
        [Tooltip("When enabled, recognizes cards directly from artwork without ArUco markers.")]
        [SerializeField] private bool useVisualRecognition = true;
        [Tooltip("Optional legacy fallback to ArUco markers if visual recognition finds no card.")]
        [SerializeField] private bool allowArucoFallback = false;
        [Header("Detection Settings")]
        [SerializeField, Min(160)] private int analysisSize = 640;
        [SerializeField, Min(3)] private int adaptiveBlockSize = 31;
        [SerializeField] private int adaptiveC = 8;
        [SerializeField, Min(50)] private float minContourArea = 200;
        [SerializeField, Range(0.01f, 0.9f)] private float maxContourAreaFraction = 0.5f;
        [SerializeField, Min(0)] private int skipFrames = 0;
        [Tooltip("No fresh frame for this long invalidates visibility and pending confirmation.")]
        [SerializeField, Min(0.1f)] private float cameraStallTimeout = 0.25f;
        [Header("Debug")]
        [SerializeField] private bool showDebugPanel = true;

        public event Action<int, Vector2> OnMarkerDetected;
        public event Action<int> OnMarkerLost;
        /// <summary>Only emitted for a newly analyzed camera frame; count may be 0, 1 or multiple.</summary>
        public event Action<int> OnScanFrameCompleted;
        /// <summary>Every exact ID in a fresh analyzed frame. Single-card events keep their original behavior.</summary>
        public event Action<IReadOnlyList<int>> OnMarkersFrameCompleted;
        public bool BulkRegistrationMode { get; set; }
        public bool VisualExperimentOnly { get; set; }
        public bool UseVisualRecognition { get => useVisualRecognition; set => useVisualRecognition = value; }
        public event Action<Color32[], int, int, bool, int> OnColorFrameReady;
        /// <summary>While on, a small upright JPEG of the camera is delivered about eight times a second.</summary>
        public bool SharePictures { get; set; }
        public event Action<byte[]> OnPicture;
        private const float PictureInterval = .125f;
        private const int PictureLevel = 1, PictureQuality = 45;
        private float _nextPicture;
        private byte[] _picture, _pictureRows;
        private readonly List<int> frameIDs = new List<int>();
        public bool IsCameraRunning => _webCamTex != null && _webCamTex.isPlaying;
        public int DetectedMarkerID { get; private set; } = -1;
        /// <summary>How far the visible card is turned clockwise on screen; 0 is upright. Marker mode always reports 0.</summary>
        public float DetectedDegrees { get; private set; }
        public string ValidationStatus { get; private set; } = "Waiting for camera";
        public string LastError { get; private set; } = "";
        public float LastAnalysisTime { get; private set; } = -1;
        public float VisibilityTimeout => Mathf.Max(0.1f, cameraStallTimeout);

        /// <summary>Allows another mode to reuse the same scanner with its own preview.</summary>
        public void ConfigureDisplay(RawImage preview, bool debugPanel = false)
        {
            displayImage = preview;
            showDebugPanel = debugPanel;
        }

        private WebCamTexture _webCamTex;
        private Color32[] _pixels;
        private byte[] _gray;
        private int _frameCounter;
        private float _lastFreshFrame;
        private bool _waitingForPermission;
        private Vector3 _displayScale = Vector3.one;
        private readonly ArucoDetector _detector = new ArucoDetector();
        private readonly List<ArucoDetector.Detection> _detections = new List<ArucoDetector.Detection>();
        private readonly VisualCardLocator _visualLocator = new VisualCardLocator();
        private readonly List<VisualCardLocator.Detection> _visualDetections = new List<VisualCardLocator.Detection>();
        private VisualCardMatcher _visualMatcher;
        private float _visualCardAspect = 0.71607316f;
        private bool _visualInitAttempted;
        // Reading runs beside the game; at most one picture at a time, results are delivered in Update.
        private Task _reading;
        private int _generation, _readingGeneration, _readW, _readH;
        private bool _readingBulk;
        private const float MissTolerance = .15f, DoubtWindow = .3f;
        private int _doubtfulID = -1;
        private float _doubtfulAt, _lastSeenAt;
        private Vector2 _lastPosition;

        private bool permissionBusy, permissionDenied, paused, started;
        // A camera that stays silent is reopened by itself, a little less often after every failed attempt.
        private const float FirstRetryDelay = 4f, LongestRetryDelay = 12f;
        private const string InterruptedText = "Kamera görüntüsü kesildi, yeniden açılıyor. Başka bir uygulama kullanıyor olabilir.";
        private float _silence, _retryDelay = FirstRetryDelay;
        private float nextMobileAnalysis;

        private System.Collections.IEnumerator Start()
        {
            started = true;
            if (displayImage != null) _displayScale = displayImage.rectTransform.localScale;
            if (!VisualExperimentOnly)
            {
                requestedDeviceName = ArcaneCameraPreferences.PreferredDevice;
                useVisualRecognition = ArcaneCameraPreferences.UseVisualRecognition;
                allowArucoFallback = ArcaneCameraPreferences.AllowArucoFallback;
            }
            if (ArcaneTestMode.Enabled && !VisualExperimentOnly)
            {
                ValidationStatus = "Test Modu (Kamera kapalı)";
                yield break;
            }
            EnsureVisualMatcher();
            yield return RequestCamera();
        }
        public void ApplyPreferencesAndRestart()
        {
            requestedDeviceName = ArcaneCameraPreferences.PreferredDevice;
            useVisualRecognition = ArcaneCameraPreferences.UseVisualRecognition;
            allowArucoFallback = ArcaneCameraPreferences.AllowArucoFallback;
            ReleaseMobileCamera();
            if (ArcaneTestMode.Enabled && !VisualExperimentOnly) { ValidationStatus = "Test Modu (Kamera kapalı)"; return; }
            EnsureVisualMatcher();
            RetryCamera();
        }

        private void EnsureVisualMatcher()
        {
            if (_visualInitAttempted || VisualExperimentOnly || !useVisualRecognition) return;
            _visualInitAttempted = true;
            if (!VisualCardMatcher.TryLoadDefaultBank(out _visualMatcher, out _visualCardAspect, out string err))
            {
                Debug.LogWarning("[WebCamScanner] " + err);
            }
        }

        public void RetryCamera() { _retryDelay = FirstRetryDelay; if (isActiveAndEnabled && !permissionBusy) StartCoroutine(RequestCamera()); }

        private System.Collections.IEnumerator RequestCamera(bool keepMessage = false)
        {
            if (ArcaneTestMode.Enabled && !VisualExperimentOnly) { ValidationStatus = "Test Modu (Kamera kapalı)"; yield break; }
            if (permissionBusy || paused) yield break;
            permissionBusy = true; _waitingForPermission = true; _silence = 0; if (!keepMessage) LastError = "";
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera)){
                bool answered=false;
                var callbacks=new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted+=_=>answered=true;callbacks.PermissionDenied+=_=>answered=true;callbacks.PermissionRequestDismissed+=_=>answered=true;
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera,callbacks);
                while(!answered)yield return null;
            }
            bool granted=UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera);
#else
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam)) yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            bool granted = Application.HasUserAuthorization(UserAuthorization.WebCam);
#endif
            permissionBusy = false; _waitingForPermission = false; permissionDenied = !granted;
            if (!granted) { SetError("Kamera izni verilmedi. Telefon ayarlarından kamera iznini açıp KAMERAYI DENE'ye bas."); yield break; }
            if (paused || !isActiveAndEnabled) yield break;
            ReleaseMobileCamera(); yield return null; StartCamera();
        }

        /// <summary>Counts only time the game really ran, so returning from another window is not taken for a lost camera.</summary>
        private void WatchCamera()
        {
            if (!started || permissionBusy || permissionDenied || (ArcaneTestMode.Enabled && !VisualExperimentOnly)) return;
            if (IsCameraRunning && _webCamTex.didUpdateThisFrame) { _silence = 0; _retryDelay = FirstRetryDelay; return; }
            _silence += Mathf.Min(Time.unscaledDeltaTime, .1f);
            if (_silence < _retryDelay) return;
            _retryDelay = Mathf.Min(_retryDelay * 2, LongestRetryDelay);
            if (LastError.Length == 0) { LastError = InterruptedText; Debug.LogWarning("[WebCamScanner] Camera went silent; reopening it."); }
            StartCoroutine(RequestCamera(true));
        }

        private void MarkAnalyzed() { LastAnalysisTime = Time.unscaledTime; LastError = ""; }

        private void OnApplicationPause(bool value)
        {
            if (!CardGame.UI.ArcaneMobile.Enabled) return;
            paused = value;
            if (value) ReleaseMobileCamera();
            else if (started && isActiveAndEnabled && !permissionBusy) StartCoroutine(RequestCamera());
        }

        private void OnEnable()
        {
            if (started && CardGame.UI.ArcaneMobile.Enabled && !permissionBusy) StartCoroutine(RequestCamera());
        }

        private void ReleaseMobileCamera()
        {
            InvalidateDetection(); LastAnalysisTime = -1; _generation++;
            if (_webCamTex == null) return;
            if (_webCamTex.isPlaying) _webCamTex.Stop();
            Destroy(_webCamTex); _webCamTex = null;
            if (displayImage != null) { displayImage.texture = null; displayImage.enabled = false; }
        }

        private void StartCamera()
        {
            if (paused || _webCamTex != null) return; // left meanwhile, or another request was faster
            try
            {
                WebCamDevice[] devices = WebCamTexture.devices;
                if (devices.Length == 0) { SetError("Kamera bulunamadı."); return; }
                var names = new string[devices.Length]; var fronts = new bool[devices.Length];
                for (int i = 0; i < devices.Length; i++) { names[i] = devices[i].name; fronts[i] = devices[i].isFrontFacing; }
                int selected = PhysicalCameraPolicy.Select(names, fronts, requestedDeviceName, CardGame.UI.ArcaneMobile.Enabled);
                if (selected < 0) selected = PhysicalCameraPolicy.Select(names, fronts, "", CardGame.UI.ArcaneMobile.Enabled); // the saved camera is unplugged
                string device = devices[selected].name;
                _webCamTex = new WebCamTexture(device, requestedWidth, requestedHeight, requestedFPS);
                _webCamTex.Play();
                Screen.sleepTimeout = SleepTimeout.NeverSleep; // cards are shown without touching the screen
                _lastFreshFrame = Time.unscaledTime;
                ValidationStatus = "Waiting for first frame";
            }
            catch (Exception error) { SetError(error.Message); }
        }

        private void Update()
        {
            if (paused) return;
            FinishReading();
            WatchCamera();
            if (!IsCameraRunning)
            {
                if (displayImage != null) displayImage.enabled = false;
                InvalidateDetection();
                return;
            }
            if (displayImage != null)
            {
                displayImage.enabled = _webCamTex.width >= 32 && _webCamTex.height >= 32;
                displayImage.texture = _webCamTex;
                var fit = displayImage.GetComponent<AspectRatioFitter>();
                if (fit != null && _webCamTex.height >= 32 && _webCamTex.width >= 32)
                {
                    if (CardGame.UI.ArcaneMobile.Enabled)
                    {
                        fit.enabled = false;
                        bool sideways = PhysicalCameraPolicy.IsQuarterTurn(_webCamTex.videoRotationAngle);
                        var parent = displayImage.rectTransform.parent as RectTransform;
                        float width = sideways ? _webCamTex.height : _webCamTex.width;
                        float height = sideways ? _webCamTex.width : _webCamTex.height;
                        float scale = Mathf.Min(parent.rect.width / width, parent.rect.height / height);
                        var rect = displayImage.rectTransform;
                        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                        rect.anchoredPosition = Vector2.zero;
                        rect.sizeDelta = new Vector2(_webCamTex.width * scale, _webCamTex.height * scale);
                    }
                    else fit.aspectRatio = (float)_webCamTex.width / _webCamTex.height;
                }

                displayImage.rectTransform.localEulerAngles = new Vector3(0, 0, -_webCamTex.videoRotationAngle);
                displayImage.rectTransform.localScale = new Vector3(_displayScale.x,
                    _displayScale.y * (_webCamTex.videoVerticallyMirrored ? -1 : 1), _displayScale.z);
            }
            if (!_webCamTex.didUpdateThisFrame)
            {
                if (Time.unscaledTime - _lastFreshFrame > VisibilityTimeout)
                {
                    ValidationStatus = "Camera frame stalled";
                    InvalidateDetection();
                }
                return;
            }
            _lastFreshFrame = Time.unscaledTime;
            if (_reading != null) return; // still busy with the previous picture
            if (_frameCounter++ % (Mathf.Max(0, skipFrames) + 1) != 0) return;
            if (CardGame.UI.ArcaneMobile.Enabled)
            {
                if (Time.unscaledTime < nextMobileAnalysis) return;
                nextMobileAnalysis = Time.unscaledTime + 0.04f;
            }
            try { DetectMarkers(); }
            catch (Exception error) { SetError(error.Message); InvalidateDetection(); }
        }

        private void DetectMarkers()
        {
            int srcW = _webCamTex.width, srcH = _webCamTex.height;
            if (srcW < 32 || srcH < 32) { InvalidateDetection(); return; }
            if (_pixels == null || _pixels.Length != srcW * srcH) _pixels = new Color32[srcW * srcH];
            _webCamTex.GetPixels32(_pixels);
            OnColorFrameReady?.Invoke(_pixels, srcW, srcH, _webCamTex.videoVerticallyMirrored, _webCamTex.videoRotationAngle);
            if (VisualExperimentOnly) { MarkAnalyzed(); return; }

            if (useVisualRecognition)
            {
                EnsureVisualMatcher();
                if (_visualMatcher != null) { StartReading(srcW, srcH); return; }
            }

            DetectAruco(srcW, srcH);
        }

        private void StartReading(int w, int h)
        {
            bool mirrored = _webCamTex.videoVerticallyMirrored, bulk = BulkRegistrationMode, fresh = _readingGeneration != _generation; int rotation = _webCamTex.videoRotationAngle;
            _readW = w; _readH = h; _readingBulk = bulk; _readingGeneration = _generation;
            bool picture = SharePictures && Time.unscaledTime >= _nextPicture; if (picture) _nextPicture = Time.unscaledTime + PictureInterval;
            void Read()
            {
                _picture = null;
                if (fresh) _visualLocator.Reset();
                _visualLocator.DetectInFrame(_pixels, w, h, mirrored, rotation, _visualCardAspect, _visualMatcher, bulk, _visualDetections);
                if (picture) _picture = EncodePicture(_visualLocator.Frame);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            Read(); _reading = Task.CompletedTask; FinishReading();
#else
            _reading = Task.Run(Read);
#endif
        }
        private byte[] EncodePicture(VisualCardFrame frame)
        {
            int w = frame.Widths[PictureLevel], h = frame.Heights[PictureLevel], row = w * 3; var rgb = frame.Rgb[PictureLevel];
            if (_pictureRows == null || _pictureRows.Length != row * h) _pictureRows = new byte[row * h];
            for (int y = 0; y < h; y++) Buffer.BlockCopy(rgb, y * row, _pictureRows, (h - 1 - y) * row, row); // the encoder starts at the bottom
            return ImageConversion.EncodeArrayToJPG(_pictureRows, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8_SRGB, (uint)w, (uint)h, (uint)row, PictureQuality);
        }
        private void FinishReading()
        {
            if (_reading == null || !_reading.IsCompleted) return;
            var done = _reading; _reading = null;
            if (done.IsFaulted) { SetError(done.Exception.GetBaseException().Message); InvalidateDetection(); return; }
            if (_readingGeneration != _generation || !IsCameraRunning) return; // belongs to a camera that was closed meanwhile
            MarkAnalyzed();
            if (_picture != null && SharePictures) OnPicture?.Invoke(_picture);
            if (_visualDetections.Count == 0 && allowArucoFallback && _pixels.Length == _readW * _readH) { DetectAruco(_readW, _readH); return; }
            if (_readingBulk) PublishAll(); else PublishOne();
        }
        private void PublishAll()
        {
            frameIDs.Clear();
            for (int i = 0; i < _visualDetections.Count; i++) frameIDs.Add(_visualDetections[i].ID);
            OnMarkersFrameCompleted?.Invoke(frameIDs.AsReadOnly());
            if (_visualDetections.Count == 1) { Show(_visualDetections[0]); return; }
            ValidationStatus = _visualDetections.Count == 0 ? "Kart bekleniyor" : _visualDetections.Count + " kart görünüyor";
            InvalidateDetection(); OnScanFrameCompleted?.Invoke(_visualDetections.Count);
        }
        /// <summary>A doubtful card must be read twice; a card already shown survives a few missed pictures.</summary>
        private void PublishOne()
        {
            float now = Time.unscaledTime; int count = _visualDetections.Count;
            if (count == 1)
            {
                var card = _visualDetections[0];
                bool known = card.ID == DetectedMarkerID || card.Certain || (card.ID == _doubtfulID && now - _doubtfulAt < DoubtWindow);
                _doubtfulID = card.ID; _doubtfulAt = now;
                if (known) { Report(1); Show(card); return; }
            }
            if (count <= 1 && DetectedMarkerID >= 0 && now - _lastSeenAt < MissTolerance)
            {
                Report(1); OnMarkerDetected?.Invoke(DetectedMarkerID, _lastPosition); OnScanFrameCompleted?.Invoke(1); return;
            }
            if (count == 1) { ValidationStatus = "Kart doğrulanıyor"; return; } // neither empty nor sure yet
            Report(0);
            ValidationStatus = count == 0 ? "Kart bekleniyor" : "Birden fazla kart: tek kart göster";
            InvalidateDetection(); OnScanFrameCompleted?.Invoke(count);
        }
        private void Report(int shown)
        {
            frameIDs.Clear();
            if (_visualDetections.Count > 0) for (int i = 0; i < _visualDetections.Count; i++) frameIDs.Add(_visualDetections[i].ID);
            else if (shown > 0) frameIDs.Add(DetectedMarkerID);
            OnMarkersFrameCompleted?.Invoke(frameIDs.AsReadOnly());
        }
        private void Show(VisualCardLocator.Detection card)
        {
            if (DetectedMarkerID != card.ID) InvalidateDetection();
            DetectedMarkerID = card.ID; DetectedDegrees = card.Degrees; _lastSeenAt = Time.unscaledTime; _lastPosition = card.Position;
            ValidationStatus = $"Kart okundu: benzerlik {card.Similarity:F2}, fark {card.Margin:F2}";
            OnMarkerDetected?.Invoke(card.ID, card.Position); OnScanFrameCompleted?.Invoke(1);
        }

        private void DetectAruco(int srcW, int srcH)
        {
            int w = Mathf.Clamp(BulkRegistrationMode ? Mathf.Max(analysisSize, 1280) : analysisSize, 160, srcW);
            int h = Mathf.Max(12, Mathf.RoundToInt((float)w * srcH / srcW));
            if (_gray == null || _gray.Length != w * h) _gray = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int rawY = y * srcH / h;
                    if (!_webCamTex.videoVerticallyMirrored) rawY = srcH - 1 - rawY;
                    Color32 pixel = _pixels[rawY * srcW + x * srcW / w];
                    _gray[y * w + x] = (byte)((pixel.r * 77 + pixel.g * 150 + pixel.b * 29) >> 8);
                }
            _detector.Detect(_gray, w, h, Mathf.Max(3, adaptiveBlockSize) | 1, adaptiveC,
                Mathf.Max(50, minContourArea), Mathf.Clamp(maxContourAreaFraction, 0.01f, 0.9f), _detections);
            MarkAnalyzed();
            frameIDs.Clear();
            foreach (var found in _detections) frameIDs.Add(found.ID);
            OnMarkersFrameCompleted?.Invoke(frameIDs.AsReadOnly());
            if (_detections.Count != 1)
            {
                ValidationStatus = _detections.Count == 0 ? "No valid marker (exact match required)" : "Multiple markers: scan one card";
                InvalidateDetection();
                OnScanFrameCompleted?.Invoke(_detections.Count);
                return;
            }
            ArucoDetector.Detection detection = _detections[0];
            if (DetectedMarkerID != detection.ID) InvalidateDetection();
            DetectedMarkerID = detection.ID; DetectedDegrees = 0; _lastSeenAt = Time.unscaledTime;
            ValidationStatus = $"Exact dictionary match; border/margin OK; contrast {detection.Contrast:F0}/255";
            Vector2 position = new Vector2(detection.Center.X / w, 1 - detection.Center.Y / h);
            switch ((_webCamTex.videoRotationAngle % 360 + 360) % 360)
            {
                case 90: position = new Vector2(position.y, 1 - position.x); break;
                case 180: position = Vector2.one - position; break;
                case 270: position = new Vector2(1 - position.y, position.x); break;
            }
            OnMarkerDetected?.Invoke(detection.ID, position);
            OnScanFrameCompleted?.Invoke(1);
        }

        private void InvalidateDetection()
        {
            if (DetectedMarkerID < 0) return;
            int previous = DetectedMarkerID;
            DetectedMarkerID = -1;
            OnMarkerLost?.Invoke(previous);
        }

        private void SetError(string error)
        {
            if (LastError != error) Debug.LogError("[WebCamAruco] " + error);
            LastError = error;
            ValidationStatus = "Camera/detection error";
        }

        private void OnDisable() { Screen.sleepTimeout = SleepTimeout.SystemSetting; InvalidateDetection(); if (CardGame.UI.ArcaneMobile.Enabled) ReleaseMobileCamera(); }

        private void OnDestroy()
        {
            InvalidateDetection();
            if (_webCamTex == null) return;
            if (_webCamTex.isPlaying) _webCamTex.Stop();
            Destroy(_webCamTex);
        }

        private void OnGUI()
        {
            if (!showDebugPanel) return;
            GUILayout.BeginArea(new Rect(12, 12, 470, 240), GUI.skin.box);
            GUILayout.Label(useVisualRecognition && _visualMatcher != null
                ? "Visual Card Scanner (ArUco-free) — 0–49"
                : "ArUco Card Scanner — DICT_4X4_50 / 0–49");
            GUILayout.Label("Webcam: " + (_waitingForPermission ? "Permission pending" : IsCameraRunning ?
                (Time.unscaledTime - _lastFreshFrame <= VisibilityTimeout ? "Receiving frames" : "No fresh frame") : "Stopped / unavailable"));
            GUILayout.Label("Card ID: " + (DetectedMarkerID < 0 ? "—" : DetectedMarkerID.ToString()));
            CardData card = CardDatabaseManager.Instance?.GetCardByID(DetectedMarkerID);
            GUILayout.Label("Card: " + (card != null ? card.cardName : "—"));
            GUILayout.Label("Validation: " + ValidationStatus);
            GUILayout.Label("Gameplay: " + (GameManager.Instance != null ?
                GameManager.Instance.GetMarkerStatus(DetectedMarkerID) : "GameManager missing"));
            GUILayout.Label("Last error: " + (string.IsNullOrEmpty(LastError) ? "—" : LastError));
            if (GUILayout.Button("Hide debug panel")) showDebugPanel = false;
            GUILayout.EndArea();
        }
    }
}
