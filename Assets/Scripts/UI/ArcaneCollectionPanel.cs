using System.Collections.Generic;
using System.Linq;
using CardGame.Core;
using CardGame.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Scrollable 50-card collection gallery with ability filters and detail view.</summary>
    public sealed class ArcaneCollectionPanel : MonoBehaviour
    {
        private CardData[] allCards;
        private Transform gridContent;
        private Image detailArt;
        private TMP_Text detailTitle, detailStats, detailAbility;
        private CardAbility? activeFilter;

        private GridLayoutGroup grid;
        private RectTransform viewportRect;
        private float lastViewportWidth = -1f;

        public static void Open(Transform owner)
        {
            var canvas = ArcaneMainMenu.CreateCanvas("CollectionCanvas", 70);
            canvas.SetParent(owner, false);
            ArcaneUIFactory.FullBackdrop("CollectionBackdrop", canvas, new Color(0.035f, 0.028f, 0.024f, 0.98f));
            canvas.gameObject.AddComponent<ArcaneCollectionPanel>().Build(ArcaneUIFactory.SafeContent(canvas));
        }

        private void Build(Transform root)
        {
            allCards = Resources.LoadAll<CardData>("Cards").OrderBy(c => c.cardID).ToArray();
            var bg = ArcaneMainMenu.Box("CollectionRoot", root, 0, 0, 1, 1, Color.clear);
            bg.gameObject.AddComponent<ArcanePanelTransition>();

            ArcaneMainMenu.Label("Title", bg, "KART KOLEKSİYONU (50 KART)", 0.04f, 0.89f, 0.80f, 0.97f, 26, ArcaneMainMenu.Gold, TextAnchor.MiddleLeft);
            ArcaneMainMenu.Action("CloseCol", bg, "KAPAT", 0.84f, 0.89f, 0.96f, 0.97f, () => Destroy(gameObject));

            // Filter bar
            CardAbility?[] filters = { null, CardAbility.Taunt, CardAbility.Charge, CardAbility.Lifesteal, CardAbility.Shield, CardAbility.Venom };
            string[] labels = { "TÜMÜ", "KALKAN", "HÜCUM", "CAN ÇALMA", "BARİYER", "ZEHİR" };
            for (int i = 0; i < filters.Length; i++)
            {
                var f = filters[i];
                float x0 = 0.04f + i * 0.105f;
                var btn = ArcaneMainMenu.Action("Filter_" + labels[i], bg, labels[i], x0, 0.81f, x0 + 0.098f, 0.87f, () =>
                {
                    activeFilter = f;
                    RebuildGrid();
                });
                btn.GetComponentInChildren<TMP_Text>().fontSize = 14;
            }

            // Scrollable grid on left
            var scrollBox = ArcaneMainMenu.Box("GridBox", bg, 0.04f, 0.05f, 0.67f, 0.79f, ArcaneMainMenu.Panel);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(scrollBox, false);
            ArcaneUIFactory.Rect(viewport.GetComponent<RectTransform>(), 0.02f, 0.02f, 0.98f, 0.98f);
            viewport.GetComponent<Image>().color = Color.clear;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewport.transform, false);
            viewportRect = viewport.GetComponent<RectTransform>();
            var contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0, 1); contentRect.anchorMax = new Vector2(1, 1); contentRect.pivot = new Vector2(0.5f, 1);
            grid = contentGo.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(180, 230);
            grid.spacing = new Vector2(12, 12);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            gridContent = contentGo.transform;

            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.viewport = viewport.GetComponent<RectTransform>();
            scroll.content = contentRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 35;

            // Detail panel on right
            var detail = ArcaneMainMenu.Box("DetailBox", bg, 0.69f, 0.05f, 0.96f, 0.87f, ArcaneMainMenu.Panel);
            detailArt = ArcaneMainMenu.Box("DetailArt", detail, 0.14f, 0.42f, 0.86f, 0.95f, Color.white).GetComponent<Image>();
            detailArt.preserveAspect = true;
            detailTitle = ArcaneMainMenu.Label("DetailTitle", detail, "", 0.06f, 0.30f, 0.94f, 0.40f, 20, ArcaneMainMenu.Gold);
            detailStats = ArcaneMainMenu.Label("DetailStats", detail, "", 0.06f, 0.21f, 0.94f, 0.30f, 15, Color.white);
            detailAbility = ArcaneMainMenu.Label("DetailAb", detail, "", 0.06f, 0.04f, 0.94f, 0.20f, 13, new Color(0.88f, 0.88f, 0.88f));

            RebuildGrid();
            if (allCards.Length > 0) SelectCard(allCards[0]);
        }

        private void RebuildGrid()
        {
            for (int i = gridContent.childCount - 1; i >= 0; i--) Destroy(gridContent.GetChild(i).gameObject);
            foreach (var c in allCards)
            {
                var ab = CardAbilities.Of(c);
                if (activeFilter.HasValue && ab != activeFilter.Value) continue;
                var card = c;
                var btn = ArcaneMainMenu.Action("ColCard_" + card.cardID, gridContent, "", 0, 0, 1, 1, () => SelectCard(card));
                var art = ArcaneMainMenu.Box("Portrait", btn.transform, 0.08f, 0.30f, 0.92f, 0.94f, Color.white).GetComponent<Image>();
                art.sprite = card.cardIcon; art.preserveAspect = true; art.enabled = art.sprite != null;
                ArcaneMainMenu.Label("Name", btn.transform, $"#{card.cardID} {CardAbilities.FormatCardName(card.cardName)}", 0.04f, 0.14f, 0.96f, 0.29f, 11, Color.white);
                ArcaneMainMenu.Label("Stats", btn.transform, $"{card.attackPower} ATK • {card.health} HP", 0.04f, 0.02f, 0.96f, 0.14f, 10, ArcaneMainMenu.Gold);
                if (ab != CardAbility.None)
                {
                    var badge = ArcaneMainMenu.Box("Cost", btn.transform, 0.06f, 0.80f, 0.94f, 0.95f, CardAbilities.BadgeColor(ab));
                    ArcaneMainMenu.Label("Ab", badge, CardAbilities.Label(ab), 0, 0, 1, 1, 9, Color.white);
                }
            }
        }

        private void Update()
        {
            if (grid == null || viewportRect == null) return;
            float w = viewportRect.rect.width;
            if (w > 50f && !Mathf.Approximately(w, lastViewportWidth))
            {
                lastViewportWidth = w;
                const int cols = 4;
                float spacing = grid.spacing.x;
                float cellW = Mathf.Max(110f, (w - spacing * (cols - 1) - 16f) / cols);
                grid.cellSize = new Vector2(cellW, cellW * 1.28f);
            }
        }

        private void SelectCard(CardData card)
        {
            if (card == null) return;
            detailArt.sprite = card.cardIcon;
            detailArt.enabled = detailArt.sprite != null;
            detailTitle.text = $"#{card.cardID}  {CardAbilities.FormatCardName(card.cardName)}";
            detailStats.text = $"ATK: {card.attackPower}   •   HP: {card.health}   •   MASA MANA: {MultiCardMatch.CostOf(card)}";
            detailAbility.text = CardAbilities.Description(CardAbilities.Of(card));
        }
    }
}
