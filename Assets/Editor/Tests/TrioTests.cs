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
                host.Send("BYE"); host.Dispose(); Wait(() => guest.Error.Length > 0);
                Assert.IsNotEmpty(guest.Error);
            }
        }
    }
}
#endif
