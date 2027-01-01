using CardGame.Core;
using CardGame.Data;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Camera-free Test Hub &amp; VFX/SFX Studio opened from MainMenu.</summary>
    public sealed class ArcaneTestHubPanel : MonoBehaviour
    {
        private bool duelAi = true, duelRandom50 = true;
        private bool multiAi = true, multiSkipHandoff = true;
        private Button duelAiBtn, duelDeckBtn, multiAiBtn, multiHandoffBtn;
        private ArcaneUIFeedback feedback;
        private RectTransform previewCard;

        public static void Open(Transform owner)
        {
            var canvas = ArcaneMainMenu.CreateCanvas("TestHubCanvas", 75);
            canvas.SetParent(owner, false);
            ArcaneUIFactory.FullBackdrop("TestHubBackdrop", canvas, new Color(0.035f, 0.028f, 0.024f, 0.98f));
            canvas.gameObject.AddComponent<ArcaneTestHubPanel>().Build(ArcaneUIFactory.SafeContent(canvas));
        }

        private void Build(Transform root)
        {
            var bg = ArcaneMainMenu.Box("TestHubRoot", root, 0, 0, 1, 1, Color.clear);
            bg.gameObject.AddComponent<ArcanePanelTransition>();

            ArcaneMainMenu.Label("Title", bg, "HIZLI TEST · KAMERASIZ STÜDYO", 0.04f, 0.89f, 0.80f, 0.97f, 28, ArcaneMainMenu.Gold, TextAnchor.MiddleLeft);
            ArcaneMainMenu.Action("CloseHub", bg, "KAPAT", 0.83f, 0.89f, 0.96f, 0.97f, () => Destroy(gameObject));

            // Left column: 1v1 Duel Test
            var left = ArcaneMainMenu.Box("DuelTestBox", bg, 0.04f, 0.10f, 0.34f, 0.85f, ArcaneMainMenu.Panel);
            ArcaneMainMenu.Label("H1", left, "1v1 DÜELLO TESTİ", 0.06f, 0.84f, 0.94f, 0.95f, 20, ArcaneMainMenu.Gold);
            ArcaneMainMenu.Label("D1", left, "Kamera olmadan ekrandan kart seçerek 1v1 düelloyu ve gizli taktikleri test et.", 0.06f, 0.66f, 0.94f, 0.83f, 14, Color.white);
            duelAiBtn = ArcaneMainMenu.Action("DuelAiBtn", left, "", 0.08f, 0.50f, 0.92f, 0.62f, () => { duelAi = !duelAi; RefreshToggles(); });
            duelDeckBtn = ArcaneMainMenu.Action("DuelDeckBtn", left, "", 0.08f, 0.35f, 0.92f, 0.47f, () => { duelRandom50 = !duelRandom50; RefreshToggles(); });
            ArcaneMainMenu.Action("StartDuelTest", left, "1v1 TEST BAŞLAT", 0.08f, 0.08f, 0.92f, 0.23f, () =>
            {
                ArcaneTestMode.Enabled = true;
                ArcaneTestMode.VsAI = duelAi;
                ArcaneTestMode.DuelRandom50Decks = duelRandom50;
                ArcaneTestMode.MultiCardDigital = false;
                SceneManager.LoadSceneAsync(ArcaneMainMenu.DuelSceneName);
            });

            // Middle column: Multi-Card Digital Test
            var mid = ArcaneMainMenu.Box("MultiTestBox", bg, 0.36f, 0.10f, 0.66f, 0.85f, ArcaneMainMenu.Panel);
            ArcaneMainMenu.Label("H2", mid, "ÇOKLU KART MASA TESTİ", 0.06f, 0.84f, 0.94f, 0.95f, 20, ArcaneMainMenu.Gold);
            ArcaneMainMenu.Label("D2", mid, "20 kartlı dijital destelerle mana, yetenekler, +3 mana ve yorgunluk mekaniklerini test et.", 0.06f, 0.66f, 0.94f, 0.83f, 14, Color.white);
            multiAiBtn = ArcaneMainMenu.Action("MultiAiBtn", mid, "", 0.08f, 0.50f, 0.92f, 0.62f, () => { multiAi = !multiAi; RefreshToggles(); });
            multiHandoffBtn = ArcaneMainMenu.Action("MultiHandoffBtn", mid, "", 0.08f, 0.35f, 0.92f, 0.47f, () => { multiSkipHandoff = !multiSkipHandoff; RefreshToggles(); });
            ArcaneMainMenu.Action("StartMultiTest", mid, "MASA TESTİ BAŞLAT", 0.08f, 0.08f, 0.92f, 0.23f, () =>
            {
                ArcaneTestMode.Enabled = true;
                ArcaneTestMode.MultiCardDigital = true;
                ArcaneTestMode.VsAI = multiAi;
                ArcaneTestMode.SkipHandoff = multiSkipHandoff;
                SceneManager.LoadSceneAsync(MultiCardTable.SceneName);
            });

            // Right column: VFX & SFX Studio
            var right = ArcaneMainMenu.Box("StudioBox", bg, 0.68f, 0.10f, 0.96f, 0.85f, ArcaneMainMenu.Panel);
            ArcaneMainMenu.Label("H3", right, "SES & EFEKT STÜDYOSU", 0.06f, 0.86f, 0.94f, 0.96f, 19, ArcaneMainMenu.Gold);

            previewCard = ArcaneMainMenu.Box("PreviewCard", right, 0.28f, 0.54f, 0.72f, 0.84f, new Color(0.16f, 0.14f, 0.12f));
            var all = Resources.LoadAll<CardData>("Cards");
            if (all != null && all.Length > 0 && all[0].cardIcon != null)
            {
                var pImg = ArcaneMainMenu.Box("Portrait", previewCard, 0.08f, 0.22f, 0.92f, 0.92f, Color.white).GetComponent<Image>();
                pImg.sprite = all[0].cardIcon; pImg.preserveAspect = true;
                ArcaneMainMenu.Label("PreviewLbl", previewCard, CardAbilities.FormatCardName(all[0].cardName), 0.05f, 0.04f, 0.95f, 0.20f, 11, ArcaneMainMenu.Gold);
            }

            feedback = bg.gameObject.AddComponent<ArcaneUIFeedback>();

            ArcaneUIAudio.Cue[] cues = { ArcaneUIAudio.Cue.Click, ArcaneUIAudio.Cue.Card, ArcaneUIAudio.Cue.Scan, ArcaneUIAudio.Cue.Turn, ArcaneUIAudio.Cue.Swing, ArcaneUIAudio.Cue.Impact, ArcaneUIAudio.Cue.Win };
            for (int i = 0; i < cues.Length; i++)
            {
                var c = cues[i];
                int col = i % 2; int row = i / 2;
                float x0 = 0.06f + col * 0.46f;
                float y0 = 0.42f - row * 0.075f;
                var b = ArcaneMainMenu.Action("SFX_" + c, right, "SES: " + c, x0, y0, x0 + 0.42f, y0 + 0.065f, () => ArcaneUIAudio.Play(c));
                b.GetComponentInChildren<TMP_Text>().fontSize = 14;
            }

            ArcaneMainMenu.Action("VFX_Strike", right, "VFX: SALDIRI", 0.06f, 0.11f, 0.48f, 0.175f, () =>
            {
                Vector3 c = ArcaneUIFeedback.Center(previewCard);
                feedback.Strike(c + Vector3.left * 140f, c, previewCard);
                feedback.Damage(45, c, "Test");
            });
            ArcaneMainMenu.Action("VFX_Shield", right, "VFX: BARİYER", 0.52f, 0.11f, 0.94f, 0.175f, () => feedback.ShieldBreak(ArcaneUIFeedback.Center(previewCard)));
            ArcaneMainMenu.Action("VFX_Heal", right, "VFX: CAN ÇALMA", 0.06f, 0.035f, 0.48f, 0.10f, () => feedback.Heal(25, ArcaneUIFeedback.Center(previewCard)));
            ArcaneMainMenu.Action("VFX_Venom", right, "VFX: ZEHİR", 0.52f, 0.035f, 0.94f, 0.10f, () =>
            {
                feedback.Venom(15, ArcaneUIFeedback.Center(previewCard));
                feedback.DeathBurst(ArcaneUIFeedback.Center(previewCard));
            });

            RefreshToggles();
        }

        private void RefreshToggles()
        {
            if (duelAiBtn != null) duelAiBtn.GetComponentInChildren<TMP_Text>().text = "AI RAKİP: " + (duelAi ? "AÇIK" : "KAPALI");
            if (duelDeckBtn != null) duelDeckBtn.GetComponentInChildren<TMP_Text>().text = "DESTE: " + (duelRandom50 ? "50 KART RASTGELE" : "KLASİK 0-9");
            if (multiAiBtn != null) multiAiBtn.GetComponentInChildren<TMP_Text>().text = "AI RAKİP: " + (multiAi ? "AÇIK" : "KAPALI");
            if (multiHandoffBtn != null) multiHandoffBtn.GetComponentInChildren<TMP_Text>().text = "EKRAN DEVRİ: " + (multiSkipHandoff ? "ATLA" : "AÇIK");
        }
    }
}
