using CardGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Camera device &amp; recognition mode settings modal.</summary>
    public sealed class ArcaneCameraSettingsPanel : MonoBehaviour
    {
        private WebCamDevice[] devices;
        private int deviceIndex = -1; // -1 = Auto
        private Button deviceBtn, visualBtn, arucoBtn, flipBtn;

        public static void Open(Transform owner)
        {
            var canvas = ArcaneMainMenu.CreateCanvas("CameraSettingsCanvas", 80);
            canvas.SetParent(owner, false);
            ArcaneUIFactory.FullBackdrop("CamSettingsBackdrop", canvas, new Color(0, 0, 0, 0.85f));
            canvas.gameObject.AddComponent<ArcaneCameraSettingsPanel>().Build(ArcaneUIFactory.SafeContent(canvas));
        }

        private void Build(Transform root)
        {
            devices = WebCamTexture.devices;
            string current = ArcaneCameraPreferences.PreferredDevice;
            if (!string.IsNullOrEmpty(current) && devices != null)
            {
                for (int i = 0; i < devices.Length; i++)
                    if (devices[i].name == current) { deviceIndex = i; break; }
            }

            var panel = ArcaneMainMenu.Box("CamSettingsPanel", root, 0.20f, 0.16f, 0.80f, 0.84f, ArcaneMainMenu.Panel);
            panel.gameObject.AddComponent<ArcanePanelTransition>();

            ArcaneMainMenu.Label("Title", panel, "KAMERA VE TANIMA AYARLARI", 0.06f, 0.82f, 0.94f, 0.95f, 26, ArcaneMainMenu.Gold);

            deviceBtn = ArcaneMainMenu.Action("CamDeviceBtn", panel, "", 0.08f, 0.64f, 0.92f, 0.77f, () =>
            {
                if (devices == null || devices.Length == 0) deviceIndex = -1;
                else
                {
                    deviceIndex++;
                    if (deviceIndex >= devices.Length) deviceIndex = -1;
                }
                ArcaneCameraPreferences.PreferredDevice = deviceIndex < 0 ? "" : devices[deviceIndex].name;
                WebCamArucoManager.ReleaseSharedCameraNow();
                Refresh();
            });

            visualBtn = ArcaneMainMenu.Action("CamVisualBtn", panel, "", 0.08f, 0.48f, 0.92f, 0.61f, () =>
            {
                ArcaneCameraPreferences.UseVisualRecognition = !ArcaneCameraPreferences.UseVisualRecognition;
                Refresh();
            });

            arucoBtn = ArcaneMainMenu.Action("CamArucoBtn", panel, "", 0.08f, 0.32f, 0.92f, 0.45f, () =>
            {
                ArcaneCameraPreferences.AllowArucoFallback = !ArcaneCameraPreferences.AllowArucoFallback;
                Refresh();
            });

            flipBtn = ArcaneMainMenu.Action("CamFlipBtn", panel, "", 0.08f, 0.18f, 0.92f, 0.29f, () =>
            {
                ArcaneCameraPreferences.HorizontalFlip = !ArcaneCameraPreferences.HorizontalFlip;
                Refresh();
            });

            ArcaneMainMenu.Action("CloseCamSettings", panel, "TAMAM", 0.34f, 0.04f, 0.66f, 0.14f, () => Destroy(gameObject));
            Refresh();
        }

        private void Refresh()
        {
            string devName = deviceIndex < 0 || devices == null || deviceIndex >= devices.Length
                ? "Otomatik"
                : devices[deviceIndex].name;
            deviceBtn.GetComponentInChildren<TMP_Text>().text = "KAMERA CİHAZI: " + devName;
            visualBtn.GetComponentInChildren<TMP_Text>().text = "ARUCO'SUZ GÖRSEL TANIMA: " + (ArcaneCameraPreferences.UseVisualRecognition ? "AÇIK" : "KAPALI");
            arucoBtn.GetComponentInChildren<TMP_Text>().text = "ARUCO YEDEK TARAMA: " + (ArcaneCameraPreferences.AllowArucoFallback ? "AÇIK" : "KAPALI");
            flipBtn.GetComponentInChildren<TMP_Text>().text = "YATAY AYNALAMA: " + (ArcaneCameraPreferences.HorizontalFlip ? "AÇIK" : "KAPALI");
        }
    }
}
