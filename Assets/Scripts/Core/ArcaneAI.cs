using System;
using System.Collections.Generic;
using CardGame.Data;

namespace CardGame.Core
{
    public enum MultiCardAIActionKind
    {
        None,
        PlayCard,
        AttackUnit,
        AttackHero,
        ExtraDraw,
        EndTurn
    }

    public readonly struct MultiCardAIAction
    {
        public readonly MultiCardAIActionKind Kind;
        public readonly int IndexA;
        public readonly int IndexB;

        public MultiCardAIAction(MultiCardAIActionKind kind, int indexA = -1, int indexB = -1)
        {
            Kind = kind;
            IndexA = indexA;
            IndexB = indexB;
        }
    }

    /// <summary>Deterministic heuristic AI for 1v1 Duel and Multi-Card modes.</summary>
    public static class ArcaneAI
    {
        public static int ChooseDuelCard(GameManager game, System.Random rng)
        {
            if (game == null) return -1;
            var deck = game.GetDeck(game.CurrentTurnPlayer);
            var available = new List<int>();
            for (int i = 0; i < deck.Count; i++)
            {
                int id = deck[i];
                if (!game.HasUsedCard(id)) available.Add(id);
            }
            if (available.Count == 0) return -1;
            return available[rng != null ? rng.Next(available.Count) : 0];
        }

        public static Tactic ChooseDuelTactic(GameManager game, System.Random rng)
        {
            if (game == null) return Tactic.Attack;
            CardData card = game.GetVisibleCard(game.CurrentTurnPlayer);
            int roll = rng != null ? rng.Next(100) : 0;
            if (card != null)
            {
                if (card.attackPower >= 60)
                {
                    if (roll < 55) return Tactic.Attack;
                    if (roll < 80) return Tactic.Focus;
                    return Tactic.Defense;
                }
                if (card.health >= 130)
                {
                    if (roll < 50) return Tactic.Defense;
                    if (roll < 80) return Tactic.Focus;
                    return Tactic.Attack;
                }
            }
            int idx = roll % 3;
            return idx == 0 ? Tactic.Attack : idx == 1 ? Tactic.Defense : Tactic.Focus;
        }

        public static MultiCardAIAction DecideMultiCardAction(MultiCardMatch match)
        {
            if (match == null || match.IsOver || !match.CanAct)
                return new MultiCardAIAction(MultiCardAIActionKind.None);

            int pIdx = match.CurrentPlayer;
            var own = match.GetPlayer(pIdx);
            var enemy = match.GetPlayer(1 - pIdx);

            // 1. Check lethal on hero if no enemy Taunt
            if (!match.HasTaunt(1 - pIdx))
            {
                int totalReadyAtk = 0;
                for (int i = 0; i < own.Board.Count; i++)
                    if (own.Board[i].Ready) totalReadyAtk += own.Board[i].Attack;
                if (totalReadyAtk >= enemy.Health && totalReadyAtk > 0)
                {
                    for (int i = 0; i < own.Board.Count; i++)
                        if (own.Board[i].Ready) return new MultiCardAIAction(MultiCardAIActionKind.AttackHero, i);
                }
            }

            // 2. Play best affordable card from hand
            int bestHand = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < own.Hand.Count; i++)
            {
                if (!match.CanPlay(i)) continue;
                var c = own.Hand[i];
                int cost = MultiCardMatch.CostOf(c);
                var ab = CardAbilities.Of(c);
                int score = cost * 12 + c.attackPower + c.health / 4;
                if (own.Health < own.MaxHealth / 2 && ab == CardAbility.Taunt) score += 45;
                if (ab == CardAbility.Charge) score += 25;
                if (score > bestScore) { bestScore = score; bestHand = i; }
            }
            if (bestHand >= 0) return new MultiCardAIAction(MultiCardAIActionKind.PlayCard, bestHand);

            // 3. Attack with ready units
            bool enemyTaunt = match.HasTaunt(1 - pIdx);
            for (int a = 0; a < own.Board.Count; a++)
            {
                var u = own.Board[a];
                if (!u.Ready) continue;

                int bestTarget = -1;
                int bestTrade = int.MinValue;
                for (int e = 0; e < enemy.Board.Count; e++)
                {
                    if (!match.CanAttackUnit(a, e)) continue;
                    var t = enemy.Board[e];
                    int trade = 0;
                    if (!t.HasShield && u.Attack >= t.Health) trade += 60 + t.Attack;
                    if (t.HasShield) trade += 10;
                    if (u.HasShield || u.Health > t.Attack) trade += 30;
                    else trade -= u.Attack;
                    if (trade > bestTrade) { bestTrade = trade; bestTarget = e; }
                }

                if (enemyTaunt && bestTarget >= 0)
                    return new MultiCardAIAction(MultiCardAIActionKind.AttackUnit, a, bestTarget);

                if (bestTarget >= 0 && bestTrade >= 25)
                    return new MultiCardAIAction(MultiCardAIActionKind.AttackUnit, a, bestTarget);

                if (!enemyTaunt)
                    return new MultiCardAIAction(MultiCardAIActionKind.AttackHero, a);
            }

            // 4. Extra draw if affordable and useful
            if (match.CanExtraDraw && own.Hand.Count < CardHand.MaxCards - 1 && own.DeckCount > 0)
                return new MultiCardAIAction(MultiCardAIActionKind.ExtraDraw);

            return new MultiCardAIAction(MultiCardAIActionKind.EndTurn);
        }
    }
}
