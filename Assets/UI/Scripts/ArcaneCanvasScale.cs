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
        private bool normalizedImages;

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
                        LiftBackgroundTint(safeChild);
                    }
                    LiftBackgroundTint(transform);
                    if (!normalizedImages)
                    {
                        normalizedImages = true;
                        NormalizeImages(transform);
                    }
                }
                dirty = false;
            }
            finally
            {
                applying = false;
            }
        }

        private static void LiftBackgroundTint(Transform root)
        {
            var bg = root.Find("Background");
            if (bg == null) return;
            var img = bg.GetComponent<Image>();
            if (img == null || img.sprite == null || img.sprite.name != "Leather") return;
            if (img.color.r < 0.35f && img.color.g < 0.35f && img.color.b < 0.35f)
                img.color = new Color(0.82f, 0.80f, 0.78f, img.color.a);
            ArcaneUIFactory.ApplyCoverAspect(bg.gameObject, 16f / 9f);
        }

        private static void NormalizeImages(Transform root)
        {
            var images = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                if (img == null || img.sprite == null) continue;
                string sname = img.sprite.name;
                if (sname == "Leather")
                {
                    if (img.color.r < 0.35f && img.color.g < 0.35f && img.color.b < 0.35f)
                        img.color = new Color(0.82f, 0.80f, 0.78f, img.color.a);
                    ArcaneUIFactory.ApplyCoverAspect(img.gameObject, 16f / 9f);
                }
                else if (img.sprite.border != Vector4.zero && img.type == Image.Type.Simple)
                {
                    img.type = Image.Type.Sliced;
                }
                else if (sname.StartsWith("Brand") || sname.StartsWith("Divider") || sname.StartsWith("Tactic") ||
                         sname.StartsWith("Icon") || sname.StartsWith("ATKBadge"))
                {
                    img.preserveAspect = true;
                }
            }
        }
    }
}
