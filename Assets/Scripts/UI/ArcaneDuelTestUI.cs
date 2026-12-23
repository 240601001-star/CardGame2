using System.Collections;
using System.Collections.Generic;
using CardGame.Core;
using CardGame.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Camera-free UI Test Mode overlay for SampleScene (1v1 Duel) with collapsible panels + AI bot driver.</summary>
    public sealed class ArcaneDuelTestUI : MonoBehaviour
    {
        private Transform canvas;
        private GameObject testRoot, toolsDrawer, pickerPanel, logPanel;
        private Button toggleTestButton, toolsToggleButton, pickerToggleButton, logToggleButton, aiButton;
        private TMP_Text logText, pickerHeader;
        private readonly List<string> logs = new List<string>(8);
        private readonly System.Random rng = new System.Random();
        private GameManager boundGame;
        private bool aiBusy;
        private bool toolsOpen;
        private bool pickerCollapsedThisTurn;
        private bool logOpen;
        private DuelState? lastLoggedState;

        private void Awake()
        {
            canvas = ArcaneMainMenu.CreateCanvas("DuelTestCanvas", 40);
            canvas.SetParent(transform, false);
            var safe = ArcaneUIFactory.SafeContent(canvas);

            toggleTestButton = ArcaneMainMenu.Action("EnterTestModeButton", safe, "TEST MODU", 0.02f, 0.02f, 0.16f, 0.08f, ToggleTestMode);
            toggleTestButton.GetComponentInChildren<TMP_Text>().fontSize = 18;

            testRoot = new GameObject("DuelTestRoot", typeof(RectTransform));
            testRoot.transform.SetParent(safe, false);
            ArcaneUIFactory.Rect(testRoot.GetComponent<RectTransform>(), 0, 0, 1, 1);

            // Top-center collapsible Test Tools button (fits strictly between Brand and Score)
            toolsToggleButton = ArcaneMainMenu.Action("TestToolsToggle", testRoot.transform, "TEST ARAÇLARI ▼", 0.35f, 0.91f, 0.61f, 0.975f, () =>
            {
                toolsOpen = !toolsOpen;
                RefreshDrawers();
            });
            toolsToggleButton.GetComponentInChildren<TMP_Text>().fontSize = 16;

            toolsDrawer = ArcaneMainMenu.Box("TestToolsDrawer", testRoot.transform, 0.32f, 0.46f, 0.68f, 0.90f, ArcaneMainMenu.Panel).gameObject;
            toolsDrawer.GetComponent<Image>().raycastTarget = true;
            aiButton = ArcaneMainMenu.Action("ToggleAIButton", toolsDrawer.transform, "", 0.06f, 0.80f, 0.94f, 0.94f, () =>
            {
                ArcaneTestMode.VsAI = !ArcaneTestMode.VsAI;
                RefreshBar();
            });
            ArcaneMainMenu.Action("Random50Button", toolsDrawer.transform, "50 KART RASTGELE", 0.06f, 0.64f, 0.94f, 0.78f, () =>
            {
                ArcaneTestMode.DuelRandom50Decks = true;
                GameManager.Instance?.RandomizeDecksFromCatalog(System.Environment.TickCount);
                AddLog("50 karttan yeni rastgele desteler dağıtıldı.");
            });
            ArcaneMainMenu.Action("Classic10Button", toolsDrawer.transform, "KLASİK 0-9 DESTE", 0.06f, 0.48f, 0.94f, 0.62f, () =>
            {
                ArcaneTestMode.DuelRandom50Decks = false;
                GameManager.Instance?.ConfigureDecks(new[] { 0, 2, 4, 7, 8 }, new[] { 1, 3, 5, 6, 9 });
                AddLog("Klasik 0-9 desteleri yüklendi.");
            });
            ArcaneMainMenu.Action("TestFeedbackButton", toolsDrawer.transform, "SES / VFX TEST", 0.06f, 0.32f, 0.94f, 0.46f, () =>
            {
                ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Win);
                ArcaneHaptics.Impact();
                AddLog("Ses & titreşim testi tetiklendi.");
            });
            ArcaneMainMenu.Action("ExitTestButton", toolsDrawer.transform, "KAMERA MODUNA DÖN", 0.06f, 0.16f, 0.94f, 0.30f, ToggleTestMode);
            ArcaneMainMenu.Action("CloseToolsDrawer", toolsDrawer.transform, "KAPAT", 0.06f, 0.03f, 0.94f, 0.14f, () =>
            {
                toolsOpen = false;
                RefreshDrawers();
            });

            // Collapsible Card Picker
            pickerToggleButton = ArcaneMainMenu.Action("PickerToggleButton", testRoot.transform, "KARTLARIM ▲", 0.36f, 0.02f, 0.64f, 0.08f, () =>
            {
                pickerCollapsedThisTurn = !pickerCollapsedThisTurn;
                RebuildPicker();
            });

            pickerPanel = ArcaneMainMenu.Box("TestCardPicker", testRoot.transform, 0.14f, 0.09f, 0.86f, 0.39f, ArcaneMainMenu.Panel).gameObject;
            pickerPanel.GetComponent<Image>().raycastTarget = true;
            pickerHeader = ArcaneMainMenu.Label("PickerHeader", pickerPanel.transform, "KARTINI SEÇ", 0.03f, 0.80f, 0.82f, 0.96f, 18, ArcaneMainMenu.Gold, TextAnchor.MiddleLeft);
            ArcaneMainMenu.Action("HidePickerButton", pickerPanel.transform, "GİZLE ▼", 0.84f, 0.80f, 0.98f, 0.96f, () =>
            {
                pickerCollapsedThisTurn = true;
                RebuildPicker();
            });

            // Collapsible Combat Log
            logToggleButton = ArcaneMainMenu.Action("LogToggleButton", testRoot.transform, "GÜNLÜK ▲", 0.02f, 0.02f, 0.16f, 0.08f, () =>
            {
                logOpen = !logOpen;
                RefreshDrawers();
            });
            logPanel = ArcaneMainMenu.Box("TestMiniLog", testRoot.transform, 0.02f, 0.09f, 0.34f, 0.34f, new Color(0.06f, 0.06f, 0.08f, 0.95f)).gameObject;
            logPanel.GetComponent<Image>().raycastTarget = true;
            ArcaneMainMenu.Label("LogTitle", logPanel.transform, "SAVAŞ GÜNLÜĞÜ", 0.05f, 0.82f, 0.78f, 0.96f, 14, ArcaneMainMenu.Gold, TextAnchor.MiddleLeft);
            ArcaneMainMenu.Action("CloseLogBtn", logPanel.transform, "×", 0.82f, 0.82f, 0.96f, 0.96f, () => { logOpen = false; RefreshDrawers(); });
            logText = ArcaneMainMenu.Label("LogText", logPanel.transform, "Test Modu Hazır", 0.05f, 0.06f, 0.95f, 0.80f, 12, Color.white, TextAnchor.UpperLeft);

            BindGame();
            RefreshModeVisibility();
            RefreshBar();
            RefreshDrawers();
            RebuildPicker();
        }

        private void ToggleTestMode()
        {
            ArcaneTestMode.Enabled = !ArcaneTestMode.Enabled;
            toolsOpen = false;
            logOpen = false;
            pickerCollapsedThisTurn = false;
            RefreshModeVisibility();
            RefreshBar();
            RefreshDrawers();
            var gm = GameManager.Instance;
            if (gm != null) gm.RestartGame();
        }

        private void RefreshModeVisibility()
        {
            if (testRoot != null) testRoot.SetActive(ArcaneTestMode.Enabled);
            if (toggleTestButton != null) toggleTestButton.gameObject.SetActive(!ArcaneTestMode.Enabled);
        }

        private void RefreshDrawers()
        {
            if (toolsDrawer != null) toolsDrawer.SetActive(toolsOpen);
            if (toolsToggleButton != null) toolsToggleButton.GetComponentInChildren<TMP_Text>().text = toolsOpen ? "TEST ARAÇLARI ▲" : "TEST ARAÇLARI ▼";
            if (logPanel != null) logPanel.SetActive(logOpen);
            if (logToggleButton != null) logToggleButton.GetComponentInChildren<TMP_Text>().text = logOpen ? "GÜNLÜK ▼" : "GÜNLÜK ▲";
        }

        private void RefreshBar()
        {
            if (aiButton != null)
                aiButton.GetComponentInChildren<TMP_Text>().text = "AI RAKİP: " + (ArcaneTestMode.VsAI ? "AÇIK" : "KAPALI");
        }

        private void BindGame()
        {
            var gm = GameManager.Instance;
            if (boundGame == gm) return;
            if (boundGame != null) boundGame.OnDuelChanged -= OnDuelChanged;
            boundGame = gm;
            if (boundGame != null) boundGame.OnDuelChanged += OnDuelChanged;
        }

        private void OnDuelChanged()
        {
            if (boundGame != null && lastLoggedState != boundGame.State)
            {
                lastLoggedState = boundGame.State;
                pickerCollapsedThisTurn = false;
                if (!string.IsNullOrEmpty(boundGame.StatusMessage)) AddLog(boundGame.StatusMessage);
            }
            RebuildPicker();
        }

        private void RebuildPicker()
        {
            if (pickerPanel == null) return;
            if (!ArcaneTestMode.Enabled || boundGame == null)
            {
                pickerPanel.SetActive(false);
                if (pickerToggleButton != null) pickerToggleButton.gameObject.SetActive(false);
                return;
            }

            bool isCardPick = boundGame.State == DuelState.WaitingForPlayer1Card || boundGame.State == DuelState.WaitingForPlayer2Card;
            bool aiTurn = ArcaneTestMode.VsAI && boundGame.CurrentTurnPlayer == 1;
            bool canShow = isCardPick && !aiTurn;

            if (pickerToggleButton != null)
            {
                pickerToggleButton.gameObject.SetActive(canShow);
                pickerToggleButton.GetComponentInChildren<TMP_Text>().text = pickerCollapsedThisTurn ? "KARTLARIM ▲" : "KARTLARIM ▼";
            }

            pickerPanel.SetActive(canShow && !pickerCollapsedThisTurn);
            if (!pickerPanel.activeSelf) return;

            for (int i = pickerPanel.transform.childCount - 1; i >= 0; i--)
            {
                var child = pickerPanel.transform.GetChild(i).gameObject;
                if (child.name.StartsWith("PickCard_")) Destroy(child);
            }

            int player = boundGame.CurrentTurnPlayer;
            pickerHeader.text = $"OYUNCU {player + 1} — EKRANDAN KART SEÇ (KAMERASIZ)";
            var deck = boundGame.GetDeck(player);
            int count = deck.Count;
            if (count == 0) return;

            float slotW = 0.96f / count;
            for (int i = 0; i < count; i++)
            {
                int cardId = deck[i];
                CardData card = CardDatabaseManager.Instance != null ? CardDatabaseManager.Instance.GetCardByID(cardId) : null;
                bool used = boundGame.HasUsedCard(cardId);
                float x0 = 0.02f + i * slotW;
                float x1 = x0 + slotW - 0.012f;

                var btn = ArcaneMainMenu.Action("PickCard_" + cardId, pickerPanel.transform, "", x0, 0.06f, x1, 0.78f, () =>
                {
                    if (boundGame != null && boundGame.PlayCardDirect(cardId))
                        ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Card);
                });
                btn.interactable = !used;
                btn.GetComponent<Image>().color = used ? new Color(0.25f, 0.25f, 0.25f, 0.5f) : Color.white;

                if (card != null)
                {
                    var art = ArcaneMainMenu.Box("Portrait", btn.transform, 0.08f, 0.36f, 0.92f, 0.94f, Color.white).GetComponent<Image>();
                    art.sprite = card.cardIcon;
                    art.preserveAspect = true;
                    art.enabled = art.sprite != null;

                    ArcaneMainMenu.Label("Name", btn.transform, CardAbilities.FormatCardName(card.cardName), 0.04f, 0.19f, 0.96f, 0.35f, 11, Color.white);
                    ArcaneMainMenu.Label("Stats", btn.transform, $"{card.attackPower} ATK / {card.health} HP", 0.04f, 0.03f, 0.96f, 0.18f, 10, ArcaneMainMenu.Gold);

                    var ab = CardAbilities.Of(card);
                    if (ab != CardAbility.None)
                    {
                        var badge = ArcaneMainMenu.Box("Cost", btn.transform, 0.04f, 0.76f, 0.96f, 0.95f, CardAbilities.BadgeColor(ab));
                        ArcaneMainMenu.Label("AbLabel", badge, CardAbilities.Label(ab), 0, 0, 1, 1, 9, Color.white);
                    }
                }
            }
        }

        private void Update()
        {
            BindGame();
            if (!ArcaneTestMode.Enabled || !ArcaneTestMode.VsAI || aiBusy || boundGame == null || !boundGame.IsGameActive) return;
            if (boundGame.CurrentTurnPlayer == 1 &&
                (boundGame.State == DuelState.WaitingForPlayer2Card || boundGame.State == DuelState.WaitingForPlayer2Tactic))
            {
                StartCoroutine(RunAITurn());
            }
        }

        private IEnumerator RunAITurn()
        {
            aiBusy = true;
            yield return new WaitForSecondsRealtime(0.45f);
            if (boundGame != null && ArcaneTestMode.VsAI && boundGame.CurrentTurnPlayer == 1)
            {
                if (boundGame.State == DuelState.WaitingForPlayer2Card)
                {
                    int id = ArcaneAI.ChooseDuelCard(boundGame, rng);
                    if (id >= 0) boundGame.PlayCardDirect(id);
                }
                else if (boundGame.State == DuelState.WaitingForPlayer2Tactic)
                {
                    boundGame.SelectTactic(ArcaneAI.ChooseDuelTactic(boundGame, rng));
                }
            }
            aiBusy = false;
        }

        private void AddLog(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            logs.Add("• " + msg);
            if (logs.Count > 8) logs.RemoveAt(0);
            if (logText != null) logText.text = string.Join("\n", logs);
        }

        private void OnDestroy()
        {
            if (boundGame != null) boundGame.OnDuelChanged -= OnDuelChanged;
        }
    }
}
