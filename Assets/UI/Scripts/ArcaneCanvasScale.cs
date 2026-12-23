using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Keeps CanvasScaler in Expand mode and attaches ArcaneResponsiveSafeArea at runtime.</summary>
    [ExecuteAlways, RequireComponent(typeof(CanvasScaler))]
    public sealed class ArcaneCanvasScale : MonoBehaviour
    {
        private Vector2 lastSize = new Vector2(-1, -1);
        private bool lastMobile;
        private bool applying;
        private bool dirty = true;

        private void OnEnable() { dirty = true; }
        private void Start() { Apply(); }
        private void OnRectTransformDimensionsChange() { dirty = true; }
        private void Update()
        {
            if (dirty || ArcaneMobile.Enabled != lastMobile) Apply();
        }

        private void Apply()
        {
            if (applying) return;
            var rt = transform as RectTransform;
            Vector2 size = rt != null ? rt.rect.size : new Vector2(Screen.width, Screen.height);
            bool mobile = ArcaneMobile.Enabled;
            if (!dirty && size == lastSize && mobile == lastMobile) return;

            applying = true;
            try
            {
                lastSize = size;
                lastMobile = mobile;

                var scaler = GetComponent<CanvasScaler>();
                if (scaler != null)
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = mobile ? new Vector2(1280, 720) : new Vector2(1920, 1080);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                }

                if (Application.isPlaying)
                {
                    var safeChild = transform.Find("AspectSafeContent");
                    if (safeChild != null)
                    {
                        var safe = safeChild.GetComponent<ArcaneResponsiveSafeArea>();
                        if (safe == null) safe = safeChild.gameObject.AddComponent<ArcaneResponsiveSafeArea>();
                        safe.ApplyNow();
                    }
                }
                dirty = false;
            }
            finally
            {
                applying = false;
            }
        }
    }
}
