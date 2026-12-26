using System;
using System.Collections.Generic;
using System.Linq;
using CardGame.Data;

namespace CardGame.Core
{
    /// <summary>Tries every plan, answers each with the opponent's best reply and keeps the best outcome. Sees nothing a player cannot see.</summary>
    public static class TrioAI
    {
        public static List<TrioOrder[]> LegalPlans(TrioMatch match)
        {
            var options = new List<TrioOrder>[TrioMatch.TeamSize];
            var all = new[] { TrioOrder.Attack(0), TrioOrder.Attack(1), TrioOrder.Attack(2), TrioOrder.Defend, TrioOrder.Focus };
            for (int i = 0; i < options.Length; i++)
            {
                options[i] = all.Where(o => match.IsLegal(i, o)).ToList();
                if (options[i].Count == 0) options[i].Add(TrioOrder.Focus); // fallen card: ignored
            }
            var plans = new List<TrioOrder[]>();
            foreach (var a in options[0]) foreach (var b in options[1]) foreach (var c in options[2]) plans.Add(new[] { a, b, c });
            return plans;
        }
        /// <param name="mistakes">0 plays its best; larger values make the choice less exact.</param>
        public static TrioOrder[] Decide(TrioMatch match, Random random, int mistakes = 0)
        {
            int side = match.CurrentPlayer; TrioOrder[] best = null; double bestScore = double.NegativeInfinity;
            foreach (var plan in LegalPlans(match))
            {
                var after = match.Copy();
                if (!after.Apply(plan)) continue;
                double score = double.PositiveInfinity;
                if (after.IsOver) score = Score(after, side);
                else foreach (var reply in LegalPlans(after))
                {
                    var end = after.Copy(); end.Apply(reply);
                    score = Math.Min(score, Score(end, side));
                    if (score + mistakes < bestScore) break;
                }
                score += random.NextDouble() * (1 + mistakes);
                if (score > bestScore) { bestScore = score; best = plan; }
            }
            return best;
        }
        private static double Score(TrioMatch match, int side)
        {
            if (match.IsOver) return match.Winner == side ? 100000 - match.Turn : -100000 + match.Turn;
            return Value(match.Team(side)) - Value(match.Team(1 - side));
        }
        private static double Value(IReadOnlyList<TrioMatch.Unit> team)
        {
            double sum = 0;
            foreach (var u in team)
            {
                if (!u.Alive) continue;
                sum += 40 + u.Attack + u.Health;
                if (u.Focused) sum += u.Attack * 1.1;
                if (u.HasShield) sum += 35;
                if (u.ChargeReady) sum += u.Attack * .4;
                if (u.Poisoned) sum -= TrioMatch.PoisonDamage;
                if (u.GuardTired) sum -= 5;
            }
            return sum;
        }
        /// <summary>A random team that uses most of the allowed power.</summary>
        public static List<CardData> PickTeam(IEnumerable<CardData> cards, Random random, ICollection<int> taken = null)
        {
            var pool = cards.Where(c => c != null && (taken == null || !taken.Contains(c.cardID))).OrderBy(c => c.cardID).ToList();
            List<CardData> best = null; int bestPower = -1;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var team = pool.OrderBy(_ => random.Next()).Take(TrioMatch.TeamSize).ToList();
                if (!TrioMatch.IsValidTeam(team)) continue;
                int power = team.Sum(TrioMatch.PowerOf);
                if (power > bestPower) { best = team; bestPower = power; }
                if (power >= TrioMatch.PowerBudget) break;
            }
            return best;
        }
    }
}
