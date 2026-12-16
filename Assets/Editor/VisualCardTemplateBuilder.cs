#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using CardGame.Core;
using CardGame.Data;
using UnityEditor;
using UnityEngine;

namespace CardGame.Editor
{
    public static class VisualCardTemplateBuilder
    {
        [MenuItem("Arcane Duel/Deneysel/Görsel şablonları yenile")]
        public static void Generate()
        {
            var cards = Resources.LoadAll<CardData>("Cards").OrderBy(c => c.cardID).ToArray();
            if (cards.Length != 50 || !cards.Select(c => c.cardID).SequenceEqual(Enumerable.Range(0, 50)))
                throw new InvalidOperationException("Şablon üretimi 0–49 arası 50 kart gerektirir.");

            var bank = new VisualCardMatcher.TemplateBank
            {
                version = 2,
                cards = new VisualCardMatcher.TemplateEntry[50]
            };
            var aspects = new float[50];
            const int rw = VisualCardMatcher.SampleWidth, rh = VisualCardMatcher.SampleHeight;

            for (int index = 0; index < cards.Length; index++)
            {
                var card = cards[index];
                if (card.cardIcon == null) throw new InvalidOperationException("Kart görseli yok: " + card.cardID);
                string path = AssetDatabase.GetAssetPath(card.cardIcon);
                var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                try
                {
                    if (!texture.LoadImage(File.ReadAllBytes(path)))
                        throw new InvalidOperationException("PNG okunamadı: " + path);
                    aspects[index] = (float)texture.width / texture.height;
                    var rgb = new byte[rw * rh * 3];
                    for (int y = 0; y < rh; y++)
                        for (int x = 0; x < rw; x++)
                        {
                            var c = texture.GetPixelBilinear((x + 0.5f) / rw, 1f - (y + 0.5f) / rh);
                            int i = (y * rw + x) * 3;
                            rgb[i] = (byte)Mathf.RoundToInt(c.r * 255f);
                            rgb[i + 1] = (byte)Mathf.RoundToInt(c.g * 255f);
                            rgb[i + 2] = (byte)Mathf.RoundToInt(c.b * 255f);
                        }

                    var mirroredRgb = VisualCardMatcher.FlipHorizontal(rgb, rw, rh);
                    var fine = VisualCardMatcher.Describe(rgb, rw, rh);
                    var coarse = VisualCardMatcher.DescribeCoarse(rgb, rw, rh);
                    var fineMirror = VisualCardMatcher.Describe(mirroredRgb, rw, rh);
                    var coarseMirror = VisualCardMatcher.DescribeCoarse(mirroredRgb, rw, rh);
                    if (fine == null || coarse == null || fineMirror == null || coarseMirror == null)
                        throw new InvalidOperationException("Kart çizimi yeterli kontrast içermiyor: " + card.cardID);

                    bank.cards[index] = new VisualCardMatcher.TemplateEntry
                    {
                        id = card.cardID,
                        features = fine,
                        coarse = coarse,
                        featuresMirror = fineMirror,
                        coarseMirror = coarseMirror
                    };
                }
                finally { UnityEngine.Object.DestroyImmediate(texture); }
            }

            Array.Sort(aspects);
            bank.cardAspect = (aspects[24] + aspects[25]) * 0.5f;
            const string target = "Assets/Resources/Data/VisualCardTemplates.json";
            File.WriteAllText(target, JsonUtility.ToJson(bank));
            AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("50 ArUco'suz görsel şablon (v2) güncellendi.");
        }
    }
}
#endif
