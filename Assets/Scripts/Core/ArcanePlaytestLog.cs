using System;
using System.IO;
using UnityEngine;

namespace CardGame.Core
{
    /// <summary>Local-only pacing data for physical matches: how long they take and how often scanning goes wrong.</summary>
    public sealed class ArcanePlaytestLog
    {
        public const string FileName = "playtest-log.csv";
        public int Scans, Rejected, Undos;
        private float startedAt;
        public string Summary { get; private set; } = "";

        public void Begin(float now)
        {
            startedAt = now; Scans = Rejected = Undos = 0; Summary = "";
        }

        public void Finish(MultiCardMatch match, float now)
        {
            float minutes = (now - startedAt) / 60f;
            Summary = $"{minutes:F0} dk · {match.Turn} tur · {Undos} geri alma · {Rejected} reddedilen tarama";
            try
            {
                string path = Path.Combine(Application.persistentDataPath, FileName);
                if (!File.Exists(path)) File.WriteAllText(path, "Tarih;Dakika;Tur;Kazanan;GizliEl;Tarama;Reddedilen;GeriAlma\n");
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm};{minutes:F1};{match.Turn};{match.Winner + 1};{(match.HiddenHands ? 1 : 0)};{Scans};{Rejected};{Undos}\n");
            }
            catch (Exception error) { Debug.LogWarning("[Playtest] Kayıt yazılamadı: " + error.Message); }
        }
    }
}
