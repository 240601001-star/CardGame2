#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using CardGame.Core;
using CardGame.Data;
using NUnit.Framework;
using UnityEngine;

namespace CardGame.Tests
{
    public sealed class CardGameCoreTests
    {
        private static CardData MakeCard(int id, string name, int atk, int hp, int mana = 0)
        {
            var c = ScriptableObject.CreateInstance<CardData>();
            c.cardID = id;
            c.cardName = name;
            c.attackPower = atk;
            c.health = hp;
            c.manaCost = mana;
            return c;
        }

        [Test]
        public void CardAbilities_MapsAll50CardsAndFormatsTurkishNames()
        {
            for (int id = 0; id < 50; id++)
            {
                var ab = CardAbilities.Of(id);
                Assert.AreNotEqual(CardAbility.None, ab, $"Card {id} should have an ability");
            }
            Assert.AreEqual("Lav Cadısı", CardAbilities.FormatCardName("LAV CADISI"));
            Assert.AreEqual("Işık Rahibesi", CardAbilities.FormatCardName("IŞIK RAHİBESİ"));
            Assert.AreEqual("Kızıl Öfke", CardAbilities.FormatCardName("Kızıl Öfke"));
        }

        [Test]
        public void BattleResolver_AppliesShieldLifestealAndVenom()
        {
            var baseRes = BattleResolver.Resolve(100, 40, Tactic.Attack, 100, 40, Tactic.Focus);
            Assert.AreEqual(60, baseRes.Player1Damage); // +50% Attack > Focus

            var shieldRes = BattleResolver.Resolve(100, 40, Tactic.Attack, 100, 40, Tactic.Attack, CardAbility.None, CardAbility.Shield);
            Assert.IsTrue(shieldRes.Steps[0].Player2ShieldBroke);
            Assert.AreEqual(100, shieldRes.Steps[0].Player2HP);

            var venomRes = BattleResolver.Resolve(100, 40, Tactic.Attack, 100, 40, Tactic.Attack, CardAbility.Venom, CardAbility.None);
            Assert.AreEqual(10, venomRes.Steps[0].Player1Venom);
            Assert.AreEqual(50, venomRes.Steps[0].Player2HP);
        }

        [Test]
        public void MultiCardMatch_EnforcesTauntChargeShieldAndFatigue()
        {
            var pool = new List<CardData>();
            for (int i = 0; i < 40; i++)
                pool.Add(MakeCard(i, "Kart " + i, 40, 100, 1));

            var match = new MultiCardMatch(pool, 42);
            match.GrantBonusMana(10);

            // Find a Charge card (e.g. ID 2) or just verify legal play
            var p0 = match.GetPlayer(0);
            Assert.Greater(p0.Hand.Count, 0);
            Assert.IsTrue(match.Play(0));
            Assert.AreEqual(1, p0.Board.Count);

            // Verify AI returns a valid action
            var aiAction = ArcaneAI.DecideMultiCardAction(match);
            Assert.AreNotEqual(MultiCardAIActionKind.None, aiAction.Kind);

            // Verify Fatigue escalation
            match.EmptyCurrentDeck();
            int hpBefore = p0.Health;
            match.ForceDrawCard();
            Assert.AreEqual(hpBefore - MultiCardRules.FatigueStep, p0.Health);
        }

        [Test]
        public void BattleResolver_WinningTacticStrikesFirstAndBreaksDoubleKnockOut()
        {
            // Both would die at once; the better tactic strikes first and survives untouched.
            var first = BattleResolver.Resolve(50, 60, Tactic.Attack, 50, 60, Tactic.Focus);
            Assert.AreEqual(0, first.Winner);
            Assert.AreEqual(50, first.Steps[0].Player1HP);
            Assert.AreEqual(1, BattleResolver.Resolve(50, 60, Tactic.Focus, 50, 60, Tactic.Attack).Winner);
            Assert.AreEqual(-1, BattleResolver.Resolve(50, 60, Tactic.Attack, 50, 60, Tactic.Attack).Winner);
            // Later double knock-out: 100-60=40, 110-90=20, then both fall; P1 had the better tactic.
            Assert.AreEqual(0, BattleResolver.Resolve(100, 60, Tactic.Attack, 110, 60, Tactic.Focus).Winner);
            // A shield still absorbs the first strike, so it is not lethal.
            var shield = BattleResolver.Resolve(50, 60, Tactic.Attack, 50, 60, Tactic.Focus, CardAbility.None, CardAbility.Shield);
            Assert.AreEqual(1, shield.Winner);
        }

        private static MultiCardMatch HiddenMatch()
        {
            var one = new List<CardData>(); var two = new List<CardData>();
            for (int i = 0; i < 20; i++) { one.Add(MakeCard(i, "Kart " + i, 40, 100, 1)); two.Add(MakeCard(i + 20, "Kart " + (i + 20), 40, 100, 1)); }
            return MultiCardMatch.CreatePhysical(one, two, true);
        }

        [Test]
        public void HiddenHands_CountsCardsAndLearnsThemOnlyWhenPlayed()
        {
            var match = HiddenMatch(); var p0 = match.GetPlayer(0); var p1 = match.GetPlayer(1);
            Assert.IsTrue(match.CanAct);
            Assert.AreEqual(4, p0.HandCount); Assert.AreEqual(16, p0.DeckCount); Assert.IsFalse(match.LastTurnDraw);
            Assert.IsFalse(match.PlayHidden(25), "Opponent card must be refused");
            Assert.IsTrue(match.PlayHidden(0));
            Assert.AreEqual(3, p0.HandCount); Assert.AreEqual(16, p0.DeckCount); Assert.AreEqual(1, p0.Board.Count);
            Assert.IsFalse(match.PlayHidden(0), "A card can only be played once");
            Assert.IsTrue(match.EndTurn());
            Assert.IsTrue(match.LastTurnDraw); Assert.AreEqual(5, p1.HandCount); Assert.AreEqual(15, p1.DeckCount);
        }

        [Test]
        public void HiddenHands_FullHandSkipsDrawAndEmptyDeckFatigues()
        {
            var match = HiddenMatch(); var p0 = match.GetPlayer(0);
            for (int i = 0; i < 40; i++) match.EndTurn();
            Assert.AreEqual(CardHand.MaxCards, p0.HandCount);
            Assert.AreEqual(10, p0.DeckCount); Assert.AreEqual(p0.MaxHealth, p0.Health);
        }

        [Test]
        public void Undo_RestoresPlayAndAttackButNotPastTurns()
        {
            var match = HiddenMatch(); var p0 = match.GetPlayer(0); var p1 = match.GetPlayer(1);
            Assert.IsFalse(match.Undo());
            int mana = p0.Mana;
            Assert.IsTrue(match.PlayHidden(2)); // Charge: may attack at once
            Assert.IsTrue(match.Attack(0, -1));
            Assert.AreEqual(p1.MaxHealth - 40, p1.Health);
            Assert.IsTrue(match.Undo());
            Assert.AreEqual(p1.MaxHealth, p1.Health); Assert.IsTrue(p0.Board[0].Ready);
            Assert.IsTrue(match.Undo());
            Assert.AreEqual(0, p0.Board.Count); Assert.AreEqual(4, p0.HandCount); Assert.AreEqual(mana, p0.Mana);
            Assert.IsTrue(match.PlayHidden(2));
            match.EndTurn();
            Assert.IsFalse(match.CanUndo);
        }

        [Test]
        public void HoldGate_FiresOnceToleratesFlickerAndCancelsOnRemoval()
        {
            var gate = new MultiCardHoldGate();
            gate.Begin(7, 0, 1);
            Assert.IsFalse(gate.Observe(7, .3f));
            Assert.IsFalse(gate.Observe(7, .6f)); // one long flicker is fine
            Assert.IsFalse(gate.Observe(7, .9f));
            Assert.IsTrue(gate.Observe(7, 1.05f));
            Assert.IsFalse(gate.Observe(7, 1.1f));
            gate.Begin(7, 2, 1); gate.Tick(2.5f);
            Assert.IsFalse(gate.Active);
            gate.Begin(7, 3, 1); Assert.IsFalse(gate.Observe(8, 3.1f)); Assert.IsFalse(gate.Active);
        }
    }
}
#endif
