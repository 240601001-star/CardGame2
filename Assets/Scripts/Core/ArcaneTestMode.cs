using System;
using System.Collections.Generic;
using System.Linq;
using CardGame.Data;
using UnityEngine;

namespace CardGame.Core
{
    /// <summary>Session-scoped flags for Camera-Free UI Test Mode, AI, and Digital Quick-Start.</summary>
    public static class ArcaneTestMode
    {
        public static bool Enabled { get; set; }
        public static bool VsAI { get; set; }
        public static bool SkipHandoff { get; set; }
        public static bool DuelRandom50Decks { get; set; } = true;
        public static bool MultiCardDigital { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic()
        {
            Enabled = false;
            VsAI = false;
            SkipHandoff = false;
            DuelRandom50Decks = true;
            MultiCardDigital = false;
        }

        public static void ResetForPhysicalPlay()
        {
            Enabled = false;
            VsAI = false;
            SkipHandoff = false;
            MultiCardDigital = false;
        }
    }

    /// <summary>Persists registered 20+20 physical deck IDs in PlayerPrefs.</summary>
    public static class ArcaneDeckStorage
    {
        private const string PrefKey = "ArcaneDuel.SavedPhysicalDecks";

        [Serializable]
        private sealed class Payload
        {
            public int[] p1;
            public int[] p2;
        }

        public static bool HasSavedDecks => PlayerPrefs.HasKey(PrefKey) && !string.IsNullOrEmpty(PlayerPrefs.GetString(PrefKey, ""));

        public static void SaveDecks(IReadOnlyList<CardData> p1, IReadOnlyList<CardData> p2)
        {
            if (p1 == null || p2 == null || p1.Count != PhysicalDeckRegistry.DeckSize || p2.Count != PhysicalDeckRegistry.DeckSize) return;
            var payload = new Payload
            {
                p1 = p1.Select(c => c.cardID).ToArray(),
                p2 = p2.Select(c => c.cardID).ToArray()
            };
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(payload));
            PlayerPrefs.Save();
        }

        public static bool TryLoadDecks(IEnumerable<CardData> catalog, out List<CardData> p1, out List<CardData> p2)
        {
            p1 = null;
            p2 = null;
            if (!HasSavedDecks || catalog == null) return false;
            try
            {
                var payload = JsonUtility.FromJson<Payload>(PlayerPrefs.GetString(PrefKey, ""));
                if (payload == null || payload.p1 == null || payload.p2 == null) return false;
                if (payload.p1.Length != PhysicalDeckRegistry.DeckSize || payload.p2.Length != PhysicalDeckRegistry.DeckSize) return false;

                var byId = new Dictionary<int, CardData>();
                foreach (var c in catalog)
                {
                    if (c != null && c.cardID >= 0 && c.cardID < 50 && !byId.ContainsKey(c.cardID))
                        byId[c.cardID] = c;
                }

                var used = new HashSet<int>();
                p1 = new List<CardData>(PhysicalDeckRegistry.DeckSize);
                p2 = new List<CardData>(PhysicalDeckRegistry.DeckSize);

                foreach (int id in payload.p1)
                {
                    if (!used.Add(id) || !byId.TryGetValue(id, out var card)) return false;
                    p1.Add(card);
                }
                foreach (int id in payload.p2)
                {
                    if (!used.Add(id) || !byId.TryGetValue(id, out var card)) return false;
                    p2.Add(card);
                }
                return true;
            }
            catch
            {
                p1 = null;
                p2 = null;
                return false;
            }
        }
    }

    /// <summary>Persistent camera & recognition preferences.</summary>
    public static class ArcaneCameraPreferences
    {
        private const string DeviceKey = "ArcaneDuel.Camera.Device";
        private const string VisualKey = "ArcaneDuel.Camera.Visual";
        private const string ArucoFallbackKey = "ArcaneDuel.Camera.ArucoFallback";
        private const string FlipKey = "ArcaneDuel.Camera.HorizontalFlip";

        public static string PreferredDevice
        {
            get => PlayerPrefs.GetString(DeviceKey, "");
            set { PlayerPrefs.SetString(DeviceKey, value ?? ""); PlayerPrefs.Save(); }
        }

        public static bool UseVisualRecognition
        {
            get => PlayerPrefs.GetInt(VisualKey, 1) != 0;
            set { PlayerPrefs.SetInt(VisualKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool AllowArucoFallback
        {
            get => PlayerPrefs.GetInt(ArucoFallbackKey, 0) != 0;
            set { PlayerPrefs.SetInt(ArucoFallbackKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool HorizontalFlip
        {
            get => PlayerPrefs.GetInt(FlipKey, 0) != 0;
            set { PlayerPrefs.SetInt(FlipKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }
    }
}
