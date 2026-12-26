#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using CardGame.Core;
using CardGame.Data;
using CardGame.Online;
using NUnit.Framework;
using UnityEngine;

namespace CardGame.Tests
{
    public sealed class TrioTests
    {
        private static readonly TrioOrder A0 = TrioOrder.Attack(0), A1 = TrioOrder.Attack(1), D = TrioOrder.Defend, F = TrioOrder.Focus;
        // Ids: 0 lifesteal, 1 barrier, 2 charge, 4 taunt, 13 venom, 14 barrier, 16 barrier.
        private static CardData Card(int id, int attack = 40, int health = 100)
        {
            var c = ScriptableObject.CreateInstance<CardData>(); c.cardID = id; c.cardName = "K" + id; c.attackPower = attack; c.health = health; return c;
        }
        private static List<CardData> Team(params int[] ids) => ids.Select(id => Card(id)).ToList();
        private static TrioOrder[] Plan(params TrioOrder[] orders) => orders;
        /// <summary>Side 1 slot 0 carries the opening barrier in these teams.</summary>
        private static TrioMatch Ready(int[] first, params int[] second)
        {
            var match = new TrioMatch(Team(first), Team(second)); return match;
        }

        [Test]
        public void Team_NeedsThreeDifferentCardsWithinBudget()
        {
            Assert.IsTrue(TrioMatch.IsValidTeam(Team(0, 1, 2)));
            Assert.IsFalse(TrioMatch.IsValidTeam(Team(0, 1)));
            Assert.IsFalse(TrioMatch.IsValidTeam(Team(0, 1, 1)));
            Assert.IsFalse(TrioMatch.IsValidTeam(new List<CardData> { Card(0, 70, 180), Card(1, 70, 180), Card(2, 40, 100) }));
        }
        [Test]
        public void Opening_HalvesDamageAndShieldsSecondPlayersFrailestCard()
        {
            var second = new List<CardData> { Card(0), Card(2, 40, 60), Card(4) };
            var match = new TrioMatch(Team(5, 8, 9), second);
            Assert.IsFalse(match.Team(1)[0].HasShield); Assert.IsTrue(match.Team(1)[1].HasShield);
            match.Play(Plan(A0, A1, D));
            Assert.AreEqual(80, match.Team(1)[0].Health); Assert.AreEqual(60, match.Team(1)[1].Health);
        }
        [Test]
        public void Focus_MultipliesPiercesAndBreaksWhenHit()
        {
            var match = Ready(new[] { 5, 8, 9 }, 0, 10, 21);
            match.Play(Plan(F, F, D));
            match.Play(Plan(A0, D, D)); // hits the first focused card
            Assert.IsFalse(match.Team(0)[0].Focused); Assert.IsTrue(match.Team(0)[1].Focused);
            Assert.AreEqual(100, match.DamageOf(1, 1), "focused attack ignores defence");
            Assert.AreEqual(20, match.DamageOf(2, 1), "normal attack is halved");
        }
        [Test]
        public void Defence_StrikesBackAndCannotRepeat()
        {
            var match = Ready(new[] { 5, 8, 9 }, 0, 10, 21);
            match.Play(Plan(D, F, F));
            match.Play(Plan(F, A0, F));
            Assert.AreEqual(80, match.Team(0)[0].Health);
            Assert.AreEqual(100 - 20 + 15, match.Team(1)[1].Health, "lifesteal 75% of 20, counter 20");
            Assert.IsFalse(match.IsLegal(0, D)); Assert.IsTrue(match.IsLegal(1, D));
        }
        [Test]
        public void Taunt_ProtectsTeamOnlyWhileDefending()
        {
            var match = Ready(new[] { 4, 8, 9 }, 0, 10, 21);
            match.Play(Plan(D, F, F));
            Assert.IsTrue(match.IsLegal(0, A0)); Assert.IsFalse(match.IsLegal(0, A1));
            Assert.IsNull(match.Play(Plan(A1, F, F))); Assert.AreEqual(2, match.Turn);
            match.Play(Plan(F, F, F)); match.Play(Plan(F, D, D));
            Assert.IsTrue(match.IsLegal(0, A1));
        }
        [Test]
        public void VenomAndCharge()
        {
            var match = new TrioMatch(Team(13, 2, 9), Team(0, 10, 21), 1);
            match.Play(Plan(F, F, F));
            Assert.AreEqual(80, match.DamageOf(1, 1), "first charge attack is doubled");
            match.Play(Plan(A0, A1, D));
            Assert.AreEqual(100 - 40 - TrioMatch.PoisonDamage, match.Team(1)[0].Health);
            Assert.IsFalse(match.Team(0)[1].ChargeReady);
        }
        [Test]
        public void EveryAIMatchEnds()
        {
            var cards = Enumerable.Range(0, 50).Select(i => Card(i, 30 + i % 7 * 5, 70 + i % 9 * 10)).ToList(); var random = new System.Random(3);
            for (int game = 0; game < 3; game++)
            {
                var match = new TrioMatch(TrioAI.PickTeam(cards, random), TrioAI.PickTeam(cards, random), game % 2);
                while (!match.IsOver) { Assert.Less(match.Turn, 60); Assert.IsNotNull(match.Play(TrioAI.Decide(match, random))); }
            }
        }

        private static List<CardData> Pool() => Enumerable.Range(0, 50).Select(i => Card(i)).ToList();
        private static void Pump(params TrioOnline[] ends) { for (int i = 0; i < 6; i++) foreach (var end in ends) end.Update(); }
        private static (TrioOnline a, TrioOnline b, TrioMemoryLink la, TrioMemoryLink lb) Connect()
        {
            var (la, lb) = TrioMemoryLink.Pair(); var a = new TrioOnline(la, Pool()); var b = new TrioOnline(lb, Pool()); Pump(a, b); return (a, b, la, lb);
        }
        [Test]
        public void Online_PlaysWholeMatchesInStepAndRematches()
        {
            var (a, b, _, _) = Connect(); var random = new System.Random(5); var pool = Pool();
            for (int game = 0; game < 2; game++)
            {
                Assert.AreEqual(TrioOnline.Phase.Picking, a.State);
                Assert.IsTrue(a.SubmitTeam(TrioAI.PickTeam(pool, random))); Pump(a, b);
                Assert.IsTrue(b.RivalReady); Assert.IsNull(b.Match, "the first team stays sealed");
                Assert.IsTrue(b.SubmitTeam(TrioAI.PickTeam(pool, random))); Pump(a, b);
                Assert.AreEqual(TrioOnline.Phase.Playing, a.State);
                while (!a.Match.IsOver)
                {
                    var mover = a.Match.CurrentPlayer == 0 ? a : b; var waiting = mover == a ? b : a;
                    var plan = TrioAI.Decide(mover.Match, random);
                    Assert.IsNull(waiting.SubmitPlan(plan), "only the player whose turn it is may move");
                    Assert.IsNotNull(mover.SubmitPlan(plan)); Pump(a, b);
                    Assert.AreEqual(a.Match.Fingerprint(), b.Match.Fingerprint()); Assert.AreEqual("", a.Error + b.Error);
                }
                a.RequestRematch(); Pump(a, b); Assert.IsTrue(b.RivalWantsRematch); b.RequestRematch(); Pump(a, b);
            }
        }
        [Test]
        public void Online_StopsCheatsAndGarbage()
        {
            void Expect(Func<string, string> tamper, string because)
            {
                var (a, b, la, _) = Connect(); la.Tamper = tamper;
                a.SubmitTeam(Team(0, 1, 2)); b.SubmitTeam(Team(4, 5, 8)); Pump(a, b);
                if (b.State == TrioOnline.Phase.Playing)
                {
                    if (b.Match.CurrentPlayer == 1) { b.SubmitPlan(Plan(F, F, F)); Pump(a, b); }
                    a.SubmitPlan(Plan(A0, A0, A0)); Pump(a, b);
                }
                Assert.AreEqual(TrioOnline.Phase.Failed, b.State, because); Assert.IsNotEmpty(b.Error);
            }
            Expect(m => m.StartsWith("OPEN") ? m.Substring(0, m.LastIndexOf('|')) + "|0,1,6" : m, "swapped team after sealing");
            Expect(m => m.StartsWith("PLAN") ? m.Replace("|000|", "|009|") : m, "impossible target");
            Expect(m => m.StartsWith("PLAN") ? m.Replace("|000|", "|FFF|") : m, "different result");
            Expect(m => m.StartsWith("PLAN") ? "PLAN|99|000|x" : m, "wrong turn");
            Expect(m => m.StartsWith("SEAL") ? new string('x', 5000) : m, "oversized message");
            Expect(m => m.StartsWith("SEAL") ? "OPEN|1|2" : m, "message out of order");
        }
        [Test]
        public void Online_RefusesDifferentVersionsAndReportsLeaving()
        {
            var (la, lb) = TrioMemoryLink.Pair(); var other = Pool(); other[3].attackPower += 5;
            var a = new TrioOnline(la, Pool()); var b = new TrioOnline(lb, other); Pump(a, b);
            Assert.AreEqual(TrioOnline.Phase.Failed, a.State); Assert.AreEqual(TrioOnline.Phase.Failed, b.State);
            var (c, d, _, _) = Connect(); c.Dispose(); Pump(d); Assert.AreEqual(TrioOnline.Phase.Failed, d.State);
        }
        [Test]
        public void Online_SurrenderCrossingAMoveIsHarmless()
        {
            var (a, b, _, _) = Connect(); a.SubmitTeam(Team(0, 1, 2)); b.SubmitTeam(Team(4, 5, 8)); Pump(a, b);
            var mover = a.Match.CurrentPlayer == 0 ? a : b; var other = mover == a ? b : a;
            mover.SubmitPlan(Plan(F, F, F)); other.Concede(); Pump(a, b);
            Assert.AreEqual("", a.Error + b.Error); Assert.AreEqual(mover.Side, a.Match.Winner); Assert.AreEqual(mover.Side, b.Match.Winner);
        }
        private static byte[] Jpeg(int width, int height, int length)
        {
            var data = new byte[length]; new System.Random(1).NextBytes(data);
            new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, 0xFF, 0xC0, 0, 11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width }.CopyTo(data, 0); return data;
        }
        [Test]
        public void Picture_SurvivesLossAndRefusesTraps()
        {
            var picture = Jpeg(320, 180, 5400); var collector = new TrioPicture.Collector(); byte[] result = null;
            for (int i = 5; i >= 0; i--) collector.Add(TrioPicture.Piece(picture, 7, i), out result);
            CollectionAssert.AreEqual(picture, result, "pieces may arrive in any order");
            for (int i = 0; i < 5; i++) Assert.IsFalse(collector.Add(TrioPicture.Piece(picture, 8, i), out _), "one piece is missing");
            for (int i = 0; i < 6; i++) collector.Add(TrioPicture.Piece(picture, 9, i), out result);
            CollectionAssert.AreEqual(picture, result); Assert.IsFalse(collector.Add(TrioPicture.Piece(picture, 8, 5), out _), "too late");
            Assert.IsTrue(TrioPicture.IsAcceptable(picture)); Assert.IsFalse(TrioPicture.IsAcceptable(Jpeg(20000, 20000, 5400)));
            Assert.IsFalse(TrioPicture.IsAcceptable(Jpeg(320, 180, 40000))); Assert.IsFalse(TrioPicture.IsAcceptable(new byte[5400]));
            var random = new System.Random(2); for (int i = 0; i < 2000; i++) { var junk = new byte[random.Next(0, 1200)]; random.NextBytes(junk); if (junk.Length > 0) junk[0] = 0x56; collector.Add(junk, out _); TrioPicture.IsAcceptable(junk); }
        }
        [Test]
        public void Picture_FlowsOnlyDuringTheMatch()
        {
            var (a, b, _, _) = Connect(); var picture = Jpeg(320, 180, 5400);
            a.SendPicture(picture); Pump(a, b); Assert.IsFalse(b.TryReceivePicture(out _), "would show the cards being chosen");
            a.SubmitTeam(Team(0, 1, 2)); b.SubmitTeam(Team(4, 5, 8)); Pump(a, b);
            a.SendPicture(picture); Pump(a, b); Assert.IsTrue(b.TryReceivePicture(out var got)); Assert.AreEqual(picture, got); Assert.IsFalse(b.TryReceivePicture(out _));
        }
        [Test]
        public void CardTurn_GivesOneOrderPerWayUp()
        {
            var gate = new CardTurnGate(); float now = 0; CardTurnGate.Turn turn = default;
            int Hold(int id, float degrees, float seconds) { int count = 0; for (float end = now + seconds; now < end; now += .033f) if (gate.Observe(id, degrees, now, true, out var t)) { count++; turn = t; } return count; }
            void Empty(float seconds) { for (float end = now + seconds; now < end; now += .033f) gate.Frame(0, now); }
            Assert.AreEqual(0, Hold(3, 0, .5f), "a card already in view waits"); Empty(.2f);
            Assert.AreEqual(1, Hold(3, 8, .5f)); Assert.AreEqual(CardTurnGate.Turn.Upright, turn);
            Assert.AreEqual(0, Hold(3, 90, .2f), "pulled away sideways"); Empty(.2f);
            Assert.AreEqual(1, Hold(3, 265, .6f)); Assert.AreEqual(CardTurnGate.Turn.Sideways, turn);
            Assert.AreEqual(1, Hold(3, 184, .6f), "turned without leaving"); Assert.AreEqual(CardTurnGate.Turn.UpsideDown, turn);
            Assert.AreEqual(1, Hold(9, 2, .3f), "another card follows at once"); Assert.AreEqual(0, Hold(9, 45, 1f), "neither way");
        }
        [Test]
        public void Reader_FindsCoveredTurnedAndDarkCards()
        {
            Assert.IsTrue(VisualCardMatcher.TryLoadDefaultBank(out var matcher, out float aspect, out string error), error);
            const int W = 1280, H = 720; var pixels = new Color32[W * H]; var locator = new VisualCardLocator(); var found = new List<VisualCardLocator.Detection>(); int right = 0, tries = 0;
            foreach (int id in new[] { 2, 11, 23, 37, 44 })
            {
                var face = new Texture2D(2, 2); face.LoadImage(System.IO.File.ReadAllBytes("Assets/CardFaces/" + id.ToString("00") + "_ArcaneDuel.png")); var art = face.GetPixels32(); int fw = face.width, fh = face.height; UnityEngine.Object.DestroyImmediate(face);
                foreach (float degrees in new[] { 5f, 92f, 178f }) foreach (float light in new[] { 1f, .25f })
                {
                    double a = degrees * Math.PI / 180; float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a), h = 380, w = h * fw / fh; var random = new System.Random(id);
                    for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                    {
                        float dx = x - 700, dy = 340 - y, u = (cos * dx + sin * dy) / w + .5f, v = (-sin * dx + cos * dy) / h + .5f; Color32 c = (x / 160 + y / 120) % 2 == 0 ? new Color32(150, 130, 110, 255) : new Color32(95, 110, 125, 255);
                        if (u >= 0 && u < 1 && v >= 0 && v < 1) c = art[(int)((1 - v) * (fh - 1)) * fw + (int)(u * fw)];
                        if (v > .78f && v < 1.5f && (Math.Abs(u - .3f) < .09f || Math.Abs(u - .7f) < .09f)) c = new Color32(205, 155, 125, 255); // two fingers over the edge
                        int n = random.Next(-4, 5); byte Q(byte k) => (byte)Math.Max(0, Math.Min(255, k * light + n)); pixels[y * W + x] = new Color32(Q(c.r), Q(c.g), Q(c.b), 255);
                    }
                    locator.Reset(); for (int frame = 0; frame < 2 && (frame == 0 || found.Count == 0); frame++) locator.DetectInFrame(pixels, W, H, false, 0, aspect, matcher, false, found);
                    tries++;
                    if (found.Count == 0) continue;
                    Assert.AreEqual(1, found.Count); Assert.AreEqual(id, found[0].ID, "a wrong card is worse than none"); Assert.Less(Math.Abs(Mathf.DeltaAngle(found[0].Degrees, degrees)), 12f); right++;
                }
            }
            Assert.GreaterOrEqual(right, tries * 9 / 10, right + " / " + tries);
        }
        [Test]
        public void Transport_CarriesMessagesInOrder()
        {
            const ushort port = 47831;
            using (var host = TrioRelayLink.Loopback(true, port)) using (var guest = TrioRelayLink.Loopback(false, port))
            {
                void Wait(Func<bool> done) { var until = DateTime.UtcNow.AddSeconds(5); while (!done() && DateTime.UtcNow < until) { host.Poll(); guest.Poll(); System.Threading.Thread.Sleep(5); } }
                Wait(() => host.Connected && guest.Connected); Assert.IsTrue(host.Connected && guest.Connected);
                for (int i = 0; i < 20; i++) guest.Send("M" + i);
                var got = new List<string>(); Wait(() => { while (host.TryReceive(out var m)) got.Add(m); return got.Count == 20; });
                CollectionAssert.AreEqual(Enumerable.Range(0, 20).Select(i => "M" + i), got);
                var picture = Jpeg(320, 180, 7300); byte[] seen = null;
                for (int i = 0; i < 5 && seen == null; i++) { host.SendPicture(picture); Wait(() => guest.TryReceivePicture(out seen)); }
                CollectionAssert.AreEqual(picture, seen);
                host.Send("BYE"); host.Dispose(); Wait(() => guest.Error.Length > 0);
                Assert.IsNotEmpty(guest.Error);
            }
        }
    }
}
#endif
