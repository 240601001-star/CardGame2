using System;
using System.Collections.Generic;

namespace CardGame.Core
{
    public enum Tactic { Attack, Defense, Focus }
    public enum DuelState
    {
        WaitingForPlayer1Card, WaitingForPlayer1Tactic,
        WaitingForPlayer2Card, WaitingForPlayer2Tactic,
        ResolvingBattle, RoundResult, GameOver
    }

    public readonly struct BattleStep
    {
        public readonly int Player1HP, Player2HP;
        public readonly int Player1Dealt, Player2Dealt;
        public readonly int Player1Healed, Player2Healed;
        public readonly bool Player1ShieldBroke, Player2ShieldBroke;
        public readonly int Player1Venom, Player2Venom;

        public BattleStep(int hp1, int hp2)
            : this(hp1, hp2, 0, 0, 0, 0, false, false, 0, 0) { }

        public BattleStep(int hp1, int hp2, int dealt1, int dealt2, int healed1, int healed2,
            bool shieldBroke1, bool shieldBroke2, int venom1, int venom2)
        {
            Player1HP = hp1;
            Player2HP = hp2;
            Player1Dealt = dealt1;
            Player2Dealt = dealt2;
            Player1Healed = healed1;
            Player2Healed = healed2;
            Player1ShieldBroke = shieldBroke1;
            Player2ShieldBroke = shieldBroke2;
            Player1Venom = venom1;
            Player2Venom = venom2;
        }
    }

    public sealed class BattleResult
    {
        public int Winner { get; } // -1 = draw, 0 = P1, 1 = P2
        public int Player1Damage { get; }
        public int Player2Damage { get; }
        public bool SafetyLimitReached { get; }
        public IReadOnlyList<BattleStep> Steps { get; }
        internal BattleResult(int winner, int damage1, int damage2, bool limited, List<BattleStep> steps)
        {
            Winner = winner; Player1Damage = damage1; Player2Damage = damage2;
            SafetyLimitReached = limited; Steps = steps.AsReadOnly();
        }
    }

    /// <summary>Deterministic battle rules; no Unity objects, timers, UI or animations.</summary>
    public static class BattleResolver
    {
        public const int MaxExchanges = 1024;
        /// <summary>Damage bonus for the player whose tactic beats the other one.</summary>
        public const int TacticBonusPercent = 50;
        public static bool IsValid(Tactic tactic) => tactic >= Tactic.Attack && tactic <= Tactic.Focus;
        public static bool Beats(Tactic own, Tactic other)
        {
            if (!IsValid(own) || !IsValid(other)) throw new ArgumentOutOfRangeException(nameof(own));
            return (own == Tactic.Attack && other == Tactic.Focus) ||
                   (own == Tactic.Focus && other == Tactic.Defense) ||
                   (own == Tactic.Defense && other == Tactic.Attack);
        }
        public static int Damage(int attack, Tactic own, Tactic other)
        {
            if (attack < 0) throw new ArgumentOutOfRangeException(nameof(attack));
            long damage = Beats(own, other) ? (long)attack * (100 + TacticBonusPercent) / 100 : attack;
            return (int)Math.Min(int.MaxValue, Math.Max(1, damage));
        }
        public static BattleResult Resolve(int hp1, int atk1, Tactic tactic1, int hp2, int atk2, Tactic tactic2)
        {
            return Resolve(hp1, atk1, tactic1, hp2, atk2, tactic2, CardAbility.None, CardAbility.None);
        }

        public static BattleResult Resolve(int hp1, int atk1, Tactic tactic1, int hp2, int atk2, Tactic tactic2,
            CardAbility ability1, CardAbility ability2)
        {
            if (hp1 < 1 || hp2 < 1) throw new ArgumentOutOfRangeException(nameof(hp1));
            int maxHp1 = hp1, maxHp2 = hp2;
            int baseDamage1 = Damage(atk1, tactic1, tactic2), baseDamage2 = Damage(atk2, tactic2, tactic1);
            bool first1 = Beats(tactic1, tactic2), first2 = Beats(tactic2, tactic1);
            bool shield1 = ability1 == CardAbility.Shield;
            bool shield2 = ability2 == CardAbility.Shield;
            var steps = new List<BattleStep>();
            for (int exchange = 0; exchange < MaxExchanges; exchange++)
            {
                int dmg1 = baseDamage1;
                int dmg2 = baseDamage2;
                if (exchange == 0 && ability1 == CardAbility.Charge) dmg1 = Math.Max(1, dmg1 * 110 / 100);
                if (exchange == 0 && ability2 == CardAbility.Charge) dmg2 = Math.Max(1, dmg2 * 110 / 100);
                if (ability2 == CardAbility.Taunt) dmg1 = Math.Max(1, dmg1 * 85 / 100);
                if (ability1 == CardAbility.Taunt) dmg2 = Math.Max(1, dmg2 * 85 / 100);

                bool broke1 = false, broke2 = false;
                int dealt1 = 0, dealt2 = 0, venom1 = 0, venom2 = 0;

                if (shield2)
                {
                    shield2 = false;
                    broke2 = true;
                }
                else
                {
                    dealt1 = dmg1;
                    if (ability1 == CardAbility.Venom) { venom1 = 10; dealt1 += venom1; }
                }

                if (shield1)
                {
                    shield1 = false;
                    broke1 = true;
                }
                else
                {
                    dealt2 = dmg2;
                    if (ability2 == CardAbility.Venom) { venom2 = 10; dealt2 += venom2; }
                }

                // The winning tactic strikes first in the OPENING exchange: a lethal first strike is never answered.
                // Every other exchange is simultaneous and uses the state at its start.
                if (exchange == 0 && first1 && dealt1 >= hp2) { dealt2 = venom2 = 0; broke1 = false; }
                else if (exchange == 0 && first2 && dealt2 >= hp1) { dealt1 = venom1 = 0; broke2 = false; }
                hp1 = Math.Max(0, hp1 - dealt2);
                hp2 = Math.Max(0, hp2 - dealt1);

                int healed1 = 0, healed2 = 0;
                if (hp1 > 0 && ability1 == CardAbility.Lifesteal && dealt1 > 0)
                {
                    int before = hp1;
                    hp1 = Math.Min(maxHp1, hp1 + Math.Max(1, dealt1 * 30 / 100));
                    healed1 = hp1 - before;
                }
                if (hp2 > 0 && ability2 == CardAbility.Lifesteal && dealt2 > 0)
                {
                    int before = hp2;
                    hp2 = Math.Min(maxHp2, hp2 + Math.Max(1, dealt2 * 30 / 100));
                    healed2 = hp2 - before;
                }

                steps.Add(new BattleStep(hp1, hp2, dealt1, dealt2, healed1, healed2, broke1, broke2, venom1, venom2));
                if (hp1 == 0 || hp2 == 0)
                    // A double knock-out goes to the better tactic; equal tactics stay a draw.
                    return new BattleResult(hp1 == 0 && hp2 == 0 ? (first1 ? 0 : first2 ? 1 : -1) : hp2 == 0 ? 0 : 1,
                        baseDamage1, baseDamage2, false, steps);
            }
            // Abnormal data cannot hang the game; a safety-limited battle awards no point.
            return new BattleResult(-1, baseDamage1, baseDamage2, true, steps);
        }
    }

    /// <summary>Five rounds, first to three wins; draws consume a round without awarding a point.</summary>
    public sealed class MatchScore
    {
        public const int MaxRounds = 5;
        public const int WinsRequired = 3;
        public int Player1 { get; private set; }
        public int Player2 { get; private set; }
        public int CompletedRounds { get; private set; }
        public bool IsOver => Player1 >= WinsRequired || Player2 >= WinsRequired || CompletedRounds >= MaxRounds;
        public int Winner => !IsOver ? -2 : Player1 == Player2 ? -1 : Player1 > Player2 ? 0 : 1;
        public void RecordRound(int winner)
        {
            if (winner < -1 || winner > 1) throw new ArgumentOutOfRangeException(nameof(winner));
            if (IsOver) throw new InvalidOperationException("Match has already ended.");
            CompletedRounds++;
            if (winner == 0) Player1++;
            if (winner == 1) Player2++;
        }
    }
}
