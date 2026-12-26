using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CardGame.Core;
using CardGame.Data;

namespace CardGame.Online
{
    /// <summary>
    /// Plays one TrioMatch on two devices. Neither side is trusted: both run the same rules, check every
    /// message and compare fingerprints. Teams are exchanged as a sealed hash first and opened afterwards,
    /// so nobody can choose their cards after seeing the other team.
    /// Only card numbers and orders are sent, never names or device data. Camera pictures are sent only if the
    /// player shares them, and never while teams are being chosen, because they would show the cards.
    /// </summary>
    public sealed class TrioOnline : IDisposable
    {
        public enum Phase { Connecting, Picking, Sealed, Playing, Failed }
        private const string Version = "1";
        private readonly TrioLink link;
        private readonly Func<int, CardData> findCard;
        private readonly string rules;
        private bool helloSent, helloReceived, revealed, conceded, wantsRematch, rivalWantsRematch;
        private string nonce, ownTeam, rivalSeal;

        public Phase State { get; private set; } = Phase.Connecting;
        public string Error { get; private set; } = "";
        public TrioMatch Match { get; private set; }
        /// <summary>Host is side 0 on both devices.</summary>
        public int Side => link.IsHost ? 0 : 1;
        public bool RivalReady => rivalSeal != null;
        public bool WaitingForRematch => wantsRematch;
        public bool RivalWantsRematch => rivalWantsRematch;
        public event Action PickingStarted, MatchStarted;
        public event Action<IReadOnlyList<TrioEvent>> RivalPlayed;

        public TrioOnline(TrioLink link, IEnumerable<CardData> cards)
        {
            this.link = link;
            var all = cards.Where(c => c != null).GroupBy(c => c.cardID).ToDictionary(g => g.Key, g => g.First());
            findCard = id => all.TryGetValue(id, out var card) ? card : null;
            // Different card values or rules would drift apart, so they are compared before the match.
            rules = Hash(Version + ";" + TrioMatch.PowerBudget + ";" + string.Join(";", all.OrderBy(p => p.Key)
                .Select(p => p.Key + ":" + p.Value.attackPower + ":" + p.Value.health + ":" + TrioMatch.PowerOf(p.Value) + ":" + (int)CardAbilities.Of(p.Key))));
        }

        public void Update()
        {
            if (State == Phase.Failed) return;
            link.Poll();
            if (link.Connected && !helloSent) { helloSent = true; link.Send("HELLO|" + rules); }
            while (State != Phase.Failed && link.TryReceive(out var message)) Handle(message);
            if (State != Phase.Failed && link.Error.Length > 0) Fail(link.Error);
        }
        /// <summary>Pictures flow only during a match, in both directions.</summary>
        public bool PicturesAllowed => State == Phase.Playing;
        public void SendPicture(byte[] jpeg) { if (PicturesAllowed) link.SendPicture(jpeg); }
        public bool TryReceivePicture(out byte[] jpeg) => link.TryReceivePicture(out jpeg) && PicturesAllowed;
        public bool SubmitTeam(IReadOnlyList<CardData> team)
        {
            if (State != Phase.Picking || !TrioMatch.IsValidTeam(team)) return false;
            nonce = NewNonce(); ownTeam = string.Join(",", team.Select(c => c.cardID.ToString(CultureInfo.InvariantCulture)));
            State = Phase.Sealed; link.Send("SEAL|" + Hash(nonce + "|" + ownTeam)); Reveal(); return true;
        }
        /// <summary>Applies the local player's plan; null when it is not legal right now.</summary>
        public IReadOnlyList<TrioEvent> SubmitPlan(IReadOnlyList<TrioOrder> plan)
        {
            if (State != Phase.Playing || Match.IsOver || Match.CurrentPlayer != Side) return null;
            int turn = Match.Turn; var events = Match.Play(plan);
            if (events == null) return null;
            link.Send("PLAN|" + turn + "|" + Encode(plan) + "|" + Hash(Match.Fingerprint()));
            return events;
        }
        public void Concede()
        {
            if (State != Phase.Playing || Match.IsOver) return;
            conceded = true; Match.Concede(Side); link.Send("QUIT");
        }
        public void RequestRematch()
        {
            if (State != Phase.Playing || !Match.IsOver || wantsRematch) return;
            wantsRematch = true; link.Send("AGAIN"); TryRematch();
        }

        private void Handle(string message)
        {
            if (message.Length > TrioLink.MaxMessageLength) { Fail("Rakipten geçersiz veri geldi."); return; }
            var part = message.Split('|');
            if (!helloReceived && part[0] != "HELLO") { Fail("Rakipten geçersiz veri geldi."); return; }
            switch (part[0])
            {
                case "HELLO" when part.Length == 2 && !helloReceived:
                    if (part[1] != rules) { Fail("Oyun sürümleri farklı. İkiniz de aynı sürümü kurun."); return; }
                    helloReceived = true; StartPicking(); return;
                case "SEAL" when part.Length == 2 && part[1].Length == 64:
                    if (rivalSeal != null || (State != Phase.Picking && State != Phase.Sealed)) break;
                    rivalSeal = part[1]; Reveal(); return;
                case "OPEN" when part.Length == 3 && State == Phase.Sealed && rivalSeal != null:
                    Open(part[1], part[2]); return;
                case "PLAN" when part.Length == 4 && State == Phase.Playing && !Match.IsOver && Match.CurrentPlayer != Side:
                    if (part[1] != Match.Turn.ToString(CultureInfo.InvariantCulture) || !TryDecode(part[2], out var plan)) break;
                    var events = Match.Play(plan);
                    if (events == null) { Fail("Rakip kurallara aykırı bir hamle gönderdi. Maç durduruldu."); return; }
                    if (part[3] != Hash(Match.Fingerprint())) { Fail("İki cihazdaki maç birbirini tutmuyor. Maç durduruldu."); return; }
                    RivalPlayed?.Invoke(events); return;
                case "PLAN" when State == Phase.Playing && conceded: return; // crossed with our surrender
                case "QUIT" when State == Phase.Playing:
                    if (!Match.IsOver) { Match.Concede(1 - Side); RivalPlayed?.Invoke(Array.Empty<TrioEvent>()); }
                    return;
                case "AGAIN" when State == Phase.Playing && Match.IsOver:
                    rivalWantsRematch = true; TryRematch(); return;
            }
            Fail("Rakipten geçersiz veri geldi.");
        }
        private void StartPicking()
        {
            State = Phase.Picking; Match = null; nonce = ownTeam = rivalSeal = null; revealed = conceded = wantsRematch = rivalWantsRematch = false;
            PickingStarted?.Invoke();
        }
        private void TryRematch() { if (wantsRematch && rivalWantsRematch) StartPicking(); }
        private void Reveal()
        {
            if (revealed || State != Phase.Sealed || rivalSeal == null) return;
            revealed = true; link.Send("OPEN|" + nonce + "|" + ownTeam);
        }
        private void Open(string rivalNonce, string rivalTeam)
        {
            if (rivalNonce.Length != 32 || Hash(rivalNonce + "|" + rivalTeam) != rivalSeal) { Fail("Rakip kartlarını seçimden sonra değiştirdi. Maç durduruldu."); return; }
            var rival = ParseTeam(rivalTeam); var own = ParseTeam(ownTeam);
            if (!TrioMatch.IsValidTeam(rival)) { Fail("Rakibin takımı kurallara uymuyor. Maç durduruldu."); return; }
            // Both sealed numbers decide who starts, so neither player can steer it.
            int start = (Convert.ToInt32(nonce.Substring(0, 2), 16) ^ ParseByte(rivalNonce)) & 1;
            Match = Side == 0 ? new TrioMatch(own, rival, start) : new TrioMatch(rival, own, start);
            State = Phase.Playing; MatchStarted?.Invoke();
        }
        private static int ParseByte(string hex) => int.TryParse(hex.Substring(0, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value) ? value : 0;
        private List<CardData> ParseTeam(string text)
        {
            var team = new List<CardData>();
            foreach (var item in text.Split(','))
            {
                if (team.Count >= TrioMatch.TeamSize || !int.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out int id)) return null;
                team.Add(findCard(id));
            }
            return team;
        }
        private static string Encode(IReadOnlyList<TrioOrder> plan) => string.Concat(plan.Select(o => o.Kind == TrioOrderKind.Attack ? o.Target.ToString(CultureInfo.InvariantCulture) : o.Kind == TrioOrderKind.Defend ? "D" : "F"));
        private static bool TryDecode(string text, out TrioOrder[] plan)
        {
            plan = new TrioOrder[TrioMatch.TeamSize];
            if (text.Length != plan.Length) return false;
            for (int i = 0; i < plan.Length; i++)
            {
                char c = text[i];
                if (c == 'D') plan[i] = TrioOrder.Defend; else if (c == 'F') plan[i] = TrioOrder.Focus;
                else if (c >= '0' && c < '0' + TrioMatch.TeamSize) plan[i] = TrioOrder.Attack(c - '0'); else return false;
            }
            return true;
        }
        private static string NewNonce()
        {
            var bytes = new byte[16]; using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes); return Hex(bytes);
        }
        private static string Hash(string text) { using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text))); }
        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        private void Fail(string reason) { State = Phase.Failed; Error = reason; link.Dispose(); }
        public void Dispose() { link.Dispose(); }
    }
}
