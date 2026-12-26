using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CardGame.Data;

namespace CardGame.Core
{
    public enum TrioOrderKind { Attack, Defend, Focus }

    /// <summary>What one card does this turn. Target is the enemy slot and only matters for attacks.</summary>
    public readonly struct TrioOrder
    {
        public readonly TrioOrderKind Kind;
        public readonly int Target;
        public TrioOrder(TrioOrderKind kind, int target = -1) { Kind = kind; Target = kind == TrioOrderKind.Attack ? target : -1; }
        public static TrioOrder Attack(int target) => new TrioOrder(TrioOrderKind.Attack, target);
        public static readonly TrioOrder Defend = new TrioOrder(TrioOrderKind.Defend);
        public static readonly TrioOrder Focus = new TrioOrder(TrioOrderKind.Focus);
    }

    public enum TrioEventKind { Defend, Focus, Hit, Counter, ShieldBroken, FocusBroken, Heal, Poisoned, PoisonDamage, Exhaustion, Death }

    /// <summary>One visible step of a turn, in the order it happened. The acting card is only set for hits and counters.</summary>
    public readonly struct TrioEvent
    {
        public readonly TrioEventKind Kind;
        public readonly int Side, Slot, FromSide, FromSlot, Amount, Health;
        public readonly bool Guarded, Focused;
        public TrioEvent(TrioEventKind kind, int side, int slot, int amount = 0, int health = 0, int fromSide = -1, int fromSlot = -1, bool guarded = false, bool focused = false)
        { Kind = kind; Side = side; Slot = slot; Amount = amount; Health = health; FromSide = fromSide; FromSlot = fromSlot; Guarded = guarded; Focused = focused; }
    }

    /// <summary>
    /// Three cards against three. Deterministic and integer only: two devices that apply the same
    /// picks and plans always hold the same match, which is what online play relies on.
    /// </summary>
    public sealed class TrioMatch
    {
        public const int TeamSize = 3;
        /// <summary>Total card power a team may use, so three giants cannot simply be picked together.</summary>
        public const int PowerBudget = 12;
        public const int GuardPercent = 50, CounterPercent = 50, FocusPercent = 250, ChargePercent = 200, LifestealPercent = 75;
        public const int PoisonDamage = 30;
        /// <summary>The opening attacks are weaker and the second player's frailest card gets a barrier; this pays for moving first.</summary>
        public const int OpeningPercent = 50;
        /// <summary>From this turn on every card loses health each turn, so no match can stall.</summary>
        public const int ExhaustionTurn = 17, ExhaustionStep = 10;

        public sealed class Unit
        {
            public CardData Card { get; internal set; }
            public int Attack { get; internal set; }
            public int MaxHealth { get; internal set; }
            public int Health { get; internal set; }
            public CardAbility Ability { get; internal set; }
            public bool HasShield { get; internal set; }
            public bool ChargeReady { get; internal set; }
            public bool Focused { get; internal set; }
            public bool Defending { get; internal set; }
            public bool Poisoned { get; internal set; }
            /// <summary>A card cannot defend on two turns in a row.</summary>
            public bool GuardTired { get; internal set; }
            public bool Alive => Health > 0;
            internal Unit() { }
            internal Unit(CardData card)
            {
                Card = card; Attack = card.attackPower; MaxHealth = Health = card.health; Ability = CardAbilities.Of(card);
                HasShield = Ability == CardAbility.Shield; ChargeReady = Ability == CardAbility.Charge;
            }
            internal Unit Copy() => (Unit)MemberwiseClone();
        }

        private readonly Unit[][] teams;
        private List<TrioEvent> events;
        public int CurrentPlayer { get; private set; }
        public int FirstPlayer { get; private set; }
        public int Turn { get; private set; } = 1;
        public int Winner { get; private set; } = -1;
        public bool IsOver => Winner >= 0;
        public IReadOnlyList<Unit> Team(int side) => teams[side];

        public static int PowerOf(CardData card) => MultiCardRules.ManaCost(card);
        public static bool IsValidTeam(IReadOnlyList<CardData> cards)
        {
            return cards != null && cards.Count == TeamSize && cards.All(c => c != null)
                && cards.Select(c => c.cardID).Distinct().Count() == TeamSize && cards.Sum(PowerOf) <= PowerBudget;
        }

        public TrioMatch(IReadOnlyList<CardData> first, IReadOnlyList<CardData> second, int startingPlayer = 0)
        {
            if (!IsValidTeam(first) || !IsValidTeam(second)) throw new ArgumentException("Takım geçersiz.");
            if (startingPlayer < 0 || startingPlayer > 1) throw new ArgumentOutOfRangeException(nameof(startingPlayer));
            teams = new[] { first.Select(c => new Unit(c)).ToArray(), second.Select(c => new Unit(c)).ToArray() };
            CurrentPlayer = FirstPlayer = startingPlayer;
            var frail = teams[1 - startingPlayer].Where(u => !u.HasShield).OrderBy(u => u.Health).FirstOrDefault();
            if (frail != null) frail.HasShield = true;
        }
        private TrioMatch(TrioMatch other)
        {
            teams = new[] { Array.ConvertAll(other.teams[0], u => u.Copy()), Array.ConvertAll(other.teams[1], u => u.Copy()) };
            CurrentPlayer = other.CurrentPlayer; FirstPlayer = other.FirstPlayer; Turn = other.Turn; Winner = other.Winner;
        }
        public TrioMatch Copy() => new TrioMatch(this);

        /// <summary>A defending KALKAN card must be attacked before its team mates.</summary>
        public bool MustTargetTaunt(int side) => teams[side].Any(u => u.Alive && u.Defending && u.Ability == CardAbility.Taunt);
        public bool CanTarget(int enemySlot)
        {
            if (IsOver || enemySlot < 0 || enemySlot >= TeamSize) return false;
            int side = 1 - CurrentPlayer; var unit = teams[side][enemySlot];
            return unit.Alive && (!MustTargetTaunt(side) || (unit.Defending && unit.Ability == CardAbility.Taunt));
        }
        public bool IsLegal(int slot, TrioOrder order)
        {
            if (IsOver || slot < 0 || slot >= TeamSize) return false;
            var unit = teams[CurrentPlayer][slot];
            if (!unit.Alive) return false;
            switch (order.Kind)
            {
                case TrioOrderKind.Attack: return CanTarget(order.Target);
                case TrioOrderKind.Defend: return !unit.GuardTired;
                case TrioOrderKind.Focus: return !unit.Focused;
                default: return false;
            }
        }
        /// <summary>Orders are given per slot; entries of fallen cards are ignored.</summary>
        public bool IsLegalPlan(IReadOnlyList<TrioOrder> plan)
        {
            if (IsOver || plan == null || plan.Count != TeamSize) return false;
            for (int i = 0; i < TeamSize; i++) if (teams[CurrentPlayer][i].Alive && !IsLegal(i, plan[i])) return false;
            return true;
        }

        /// <summary>Damage before the target's BARİYER; also used by the UI to preview an attack.</summary>
        public int DamageOf(int slot, int targetSlot)
        {
            var unit = teams[CurrentPlayer][slot]; var target = teams[1 - CurrentPlayer][targetSlot];
            int damage = unit.Attack;
            if (unit.Focused) damage = damage * FocusPercent / 100;
            if (unit.ChargeReady) damage = damage * ChargePercent / 100;
            if (Turn == 1) damage = damage * OpeningPercent / 100;
            if (target.Defending && !unit.Focused) damage = damage * (100 - GuardPercent) / 100;
            return Math.Max(1, damage);
        }

        /// <summary>Applies the whole plan, passes the turn and returns everything that happened; null if the plan is illegal.</summary>
        public IReadOnlyList<TrioEvent> Play(IReadOnlyList<TrioOrder> plan)
        {
            events = new List<TrioEvent>();
            if (!Apply(plan)) { events = null; return null; }
            var result = events; events = null; return result;
        }
        internal bool Apply(IReadOnlyList<TrioOrder> plan)
        {
            if (!IsLegalPlan(plan)) return false;
            int side = CurrentPlayer; var own = teams[side];
            for (int i = 0; i < TeamSize; i++)
            {
                if (!own[i].Alive) continue;
                if (plan[i].Kind == TrioOrderKind.Defend) { own[i].Defending = true; Log(new TrioEvent(TrioEventKind.Defend, side, i)); }
                else if (plan[i].Kind == TrioOrderKind.Focus) { own[i].Focused = true; Log(new TrioEvent(TrioEventKind.Focus, side, i)); }
            }
            for (int i = 0; i < TeamSize && !IsOver; i++)
                if (own[i].Alive && plan[i].Kind == TrioOrderKind.Attack) Strike(side, i, plan[i].Target);
            if (!IsOver) NextTurn();
            return true;
        }
        private void Log(TrioEvent e) { if (events != null) events.Add(e); }

        private void Strike(int side, int slot, int targetSlot)
        {
            int enemy = 1 - side; var unit = teams[side][slot];
            // An earlier attack may already have felled the target: hit the next legal card instead of the air.
            if (!CanTarget(targetSlot)) { targetSlot = Array.FindIndex(new[] { 0, 1, 2 }, CanTarget); if (targetSlot < 0) return; }
            var target = teams[enemy][targetSlot];
            int damage = DamageOf(slot, targetSlot);
            bool focused = unit.Focused, guarded = target.Defending && !focused;
            unit.Focused = false; unit.ChargeReady = false;
            int dealt = Hurt(TrioEventKind.Hit, enemy, targetSlot, damage, side, slot, guarded, focused);
            if (dealt > 0 && unit.Ability == CardAbility.Lifesteal)
            {
                // May rise above the printed health: these cards are the most fragile ones.
                int healed = Math.Max(1, dealt * LifestealPercent / 100);
                unit.Health += healed; Log(new TrioEvent(TrioEventKind.Heal, side, slot, healed, unit.Health));
            }
            if (dealt > 0 && unit.Ability == CardAbility.Venom && target.Alive && !target.Poisoned)
            { target.Poisoned = true; Log(new TrioEvent(TrioEventKind.Poisoned, enemy, targetSlot)); }
            if (guarded && target.Alive) Hurt(TrioEventKind.Counter, side, slot, Math.Max(1, target.Attack * CounterPercent / 100), enemy, targetSlot, false, false);
            CheckWinner(side);
        }
        private int Hurt(TrioEventKind kind, int side, int slot, int damage, int fromSide, int fromSlot, bool guarded, bool focused)
        {
            var unit = teams[side][slot];
            if (unit.HasShield && (kind == TrioEventKind.Hit || kind == TrioEventKind.Counter))
            {
                unit.HasShield = false;
                Log(new TrioEvent(TrioEventKind.ShieldBroken, side, slot, 0, unit.Health, fromSide, fromSlot, guarded, focused));
                return 0;
            }
            int dealt = Math.Min(unit.Health, damage);
            unit.Health -= dealt;
            Log(new TrioEvent(kind, side, slot, damage, unit.Health, fromSide, fromSlot, guarded, focused));
            if (!unit.Alive)
            {
                unit.Defending = unit.Focused = unit.Poisoned = false;
                Log(new TrioEvent(TrioEventKind.Death, side, slot));
            }
            // Only an enemy attack breaks concentration.
            else if (kind == TrioEventKind.Hit && unit.Focused) { unit.Focused = false; Log(new TrioEvent(TrioEventKind.FocusBroken, side, slot)); }
            return dealt;
        }
        private void NextTurn()
        {
            CurrentPlayer = 1 - CurrentPlayer; Turn++;
            int side = CurrentPlayer;
            for (int i = 0; i < TeamSize; i++)
            {
                var unit = teams[side][i];
                unit.GuardTired = unit.Defending; unit.Defending = false;
                if (!unit.Alive) continue;
                if (unit.Poisoned) { unit.Poisoned = false; Hurt(TrioEventKind.PoisonDamage, side, i, PoisonDamage, -1, -1, false, false); }
                if (unit.Alive && Turn >= ExhaustionTurn)
                    Hurt(TrioEventKind.Exhaustion, side, i, ExhaustionStep * ((Turn - ExhaustionTurn) / 2 + 1), -1, -1, false, false);
            }
            CheckWinner(1 - side);
        }
        private void CheckWinner(int preferred)
        {
            bool enemyAlive = teams[1 - preferred].Any(u => u.Alive), ownAlive = teams[preferred].Any(u => u.Alive);
            if (!enemyAlive) Winner = preferred; else if (!ownAlive) Winner = 1 - preferred;
        }

        /// <summary>The running player gives up.</summary>
        public void Concede(int side) { if (!IsOver) Winner = 1 - side; }

        /// <summary>Identical on both devices as long as they agree on the whole match.</summary>
        public string Fingerprint()
        {
            var text = new StringBuilder().Append(Turn).Append('/').Append(CurrentPlayer).Append('/').Append(Winner);
            foreach (var team in teams) foreach (var u in team)
                text.Append('|').Append(u.Card.cardID).Append(',').Append(u.Health).Append(',')
                    .Append((u.HasShield ? 1 : 0) + (u.ChargeReady ? 2 : 0) + (u.Focused ? 4 : 0) + (u.Defending ? 8 : 0) + (u.Poisoned ? 16 : 0) + (u.GuardTired ? 32 : 0));
            return text.ToString();
        }
    }
}
