using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>
    /// Drives any AspectSafeContent RectTransform using pure normalized anchors so UI never clips
    /// outside any screen size, docked Game View, ultrawide, 4:3, or notched mobile display.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class ArcaneResponsiveSafeArea : MonoBehaviour
    {
        private const float PadX = 0.012f;
        private const float PadY = 0.018f;
        private const float TargetAspect = 16f / 9f;

        private Rect lastSafe;
        private Vector2 lastParentSize;
        private bool lastMobile;
        private bool applying;
        private bool dirty = true;

        private void OnEnable() { dirty = true; }
        private void Start() { ApplyNow(); }
        private void OnRectTransformDimensionsChange() { dirty = true; }
        private void LateUpdate()
        {
            if (dirty || Screen.safeArea != lastSafe || ArcaneMobile.Enabled != lastMobile)
                ApplyNow();
        }

        public void ApplyNow()
        {
            if (applying) return;
            var rect = transform as RectTransform;
            var parent = rect != null ? rect.parent as RectTransform : null;
            if (rect == null || parent == null) return;

            Vector2 parentSize = parent.rect.size;
            if (parentSize.x <= 1f || parentSize.y <= 1f) return;

            Rect safe = Screen.safeArea;
            bool mobile = ArcaneMobile.Enabled;
            if (!dirty && safe == lastSafe && parentSize == lastParentSize && mobile == lastMobile &&
                rect.offsetMin == Vector2.zero && rect.offsetMax == Vector2.zero)
                return;

            applying = true;
            try
            {
                var fitter = GetComponent<AspectRatioFitter>();
                if (fitter != null && fitter.enabled) fitter.enabled = false;

                lastSafe = safe;
                lastParentSize = parentSize;
                lastMobile = mobile;

                Rect normSafe = ArcaneMobileSafeArea.Normalize(safe, Screen.width, Screen.height);
                float minX = Mathf.Clamp01(normSafe.xMin + PadX);
                float maxX = Mathf.Clamp01(normSafe.xMax - PadX);
                float minY = Mathf.Clamp01(normSafe.yMin + PadY);
                float maxY = Mathf.Clamp01(normSafe.yMax - PadY);
                if (maxX <= minX + 0.05f) { minX = PadX; maxX = 1f - PadX; }
                if (maxY <= minY + 0.05f) { minY = PadY; maxY = 1f - PadY; }

                if (!mobile)
                {
                    float availW = (maxX - minX) * parentSize.x;
                    float availH = (maxY - minY) * parentSize.y;
                    float fitW = availW;
                    float fitH = fitW / TargetAspect;
                    if (fitH > availH)
                    {
                        fitH = availH;
                        fitW = fitH * TargetAspect;
                    }
                    float wNorm = fitW / parentSize.x;
                    float hNorm = fitH / parentSize.y;
                    float cx = (minX + maxX) * 0.5f;
                    float cy = (minY + maxY) * 0.5f;
                    minX = cx - wNorm * 0.5f;
                    maxX = cx + wNorm * 0.5f;
                    minY = cy - hNorm * 0.5f;
                    maxY = cy + hNorm * 0.5f;
                }

                Vector2 newMin = new Vector2(minX, minY);
                Vector2 newMax = new Vector2(maxX, maxY);
                Vector2 newPivot = new Vector2(0.5f, 0.5f);
                if (rect.pivot != newPivot) rect.pivot = newPivot;
                if (rect.anchorMin != newMin) rect.anchorMin = newMin;
                if (rect.anchorMax != newMax) rect.anchorMax = newMax;
                if (rect.offsetMin != Vector2.zero) rect.offsetMin = Vector2.zero;
                if (rect.offsetMax != Vector2.zero) rect.offsetMax = Vector2.zero;
                dirty = false;
            }
            finally
            {
                applying = false;
            }
        }
    }
}
