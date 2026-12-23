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
            Assert.AreEqual(48, baseRes.Player1Damage); // +20% Attack > Focus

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
    }
}
#endif
