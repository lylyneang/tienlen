using System.Collections.Generic; using System.Linq;
namespace TienLen.Core
{
    public enum ComboType { None, Single, Pair, Triple, Straight, ConsecutivePairs, FourOfAKind }

    public class Combo
    {
        public ComboType Type = ComboType.None;
        public List<Card> Cards = new List<Card>();
        public Card HighCard;          // highest card used to compare
        public int Length { get { return Cards.Count; } }
        public bool IsBomb { get { return Type == ComboType.FourOfAKind || Type == ComboType.ConsecutivePairs; } }
        // Bomb power: 3 consecutive pairs = 1, FourOfAKind = 2, 4 consecutive pairs = 3, longer = higher
        public int BombPower
        {
            get {
                if (Type == ComboType.FourOfAKind) return 2;
                if (Type == ComboType.ConsecutivePairs) return Cards.Count / 2 == 3 ? 1 : 3 + (Cards.Count / 2 - 4);
                return 0;
            }
        }
        public bool IsValid { get { return Type != ComboType.None; } }
    }

    public static class HandEvaluator
    {
        // ---------- Evaluate a played set ----------
        public static Combo Evaluate(List<Card> input)
        {
            var combo = new Combo();
            if (input == null || input.Count == 0) return combo;
            var cards = input.OrderBy(c => c.Strength).ToList();
            combo.Cards = cards; combo.HighCard = cards[cards.Count - 1];
            int n = cards.Count;
            var ranks = cards.Select(c => c.Rank).ToList();
            bool sameRank = ranks.All(r => r == ranks[0]);

            if (n == 1) { combo.Type = ComboType.Single; return combo; }
            if (n == 2 && sameRank) { combo.Type = ComboType.Pair; return combo; }
            if (n == 3 && sameRank) { combo.Type = ComboType.Triple; return combo; }
            if (n == 4 && sameRank) { combo.Type = ComboType.FourOfAKind; return combo; }
            // Southern Tien Len has NO triple+single (3+1) combo: a triple
            // with a kicker is not a valid play and falls through to None.
            if (n >= 3 && !ranks.Contains(15)) // no 2s in straights / consecutive pairs
            {
                var distinct = ranks.Distinct().OrderBy(r => r).ToList();
                bool consecutive = distinct.Count == n;
                for (int i = 1; i < distinct.Count && consecutive; i++) if (distinct[i] != distinct[0] + i) consecutive = false;
                if (consecutive) { combo.Type = ComboType.Straight; return combo; }

                if (n >= 6 && n % 2 == 0)
                {
                    var groups = cards.GroupBy(c => c.Rank).OrderBy(g => g.Key).ToList();
                    if (groups.All(g => g.Count() == 2))
                    {
                        bool seq = true;
                        for (int i = 1; i < groups.Count; i++) if (groups[i].Key != groups[0].Key + i) seq = false;
                        if (seq && groups.Count >= 3) { combo.Type = ComboType.ConsecutivePairs; return combo; }
                    }
                }
            }
            combo.Type = ComboType.None; return combo;
        }

        // ---------- Beating rules ----------
        // Standard (documented) rules used by this game:
        //  * Normally: same type + same length, higher HighCard wins.
        //  * Bombs chop 2s: 3 ConsecutivePairs beats a Single 2.
        //    FourOfAKind OR 4 ConsecutivePairs beats a Single 2 or a Pair of 2s.
        //  * A stronger bomb beats a weaker bomb (see BombPower).
        public static bool CanBeat(Combo next, Combo current)
        {
            if (next == null || !next.IsValid) return false;
            if (current == null || !current.IsValid) return true; // leading a new round: any valid combo
            if (next.IsBomb && current.IsBomb)
            {
                // Equal bomb power: the HIGHER bomb chops the lower one
                // (4444 chops 3333; a higher 3-pair run chops a lower one).
                if (next.BombPower != current.BombPower) return next.BombPower > current.BombPower;
                return next.HighCard.Strength > current.HighCard.Strength;
            }
            if (next.IsBomb)
            {
                if (current.Type == ComboType.Single && current.HighCard.Rank == 15) return true;
                if (current.Type == ComboType.Pair && current.HighCard.Rank == 15) return next.BombPower >= 2;
                return false;
            }
            if (current.IsBomb) return false;
            if (next.Type != current.Type || next.Length != current.Length) return false;
            return next.HighCard.Strength > current.HighCard.Strength;
        }

        // ---------- Instant win ----------
        // Documented instant wins checked right after the deal:
        //  * Four 2s, OR a Dragon Straight (3,4,5,6,7,8,9,10,J,Q,K,A in hand).
        public static bool HasInstantWin(List<Card> hand)
        {
            if (hand.Count(c => c.Rank == 15) == 4) return true;
            var ranks = hand.Select(c => c.Rank).Distinct().ToList();
            bool dragon = true;
            for (int r = 3; r <= 14; r++) if (!ranks.Contains(r)) dragon = false;
            return dragon;
        }

        // ---------- Search helpers (used by AI and by human hints) ----------
        // Returns the lowest combo in hand that beats target (or the lowest lead combo if target is null).
        // If mustIncludeThreeOfSpades, the returned combo must contain the 3 of Spades.
        public static Combo FindLowestBeating(List<Card> hand, Combo target, bool mustIncludeThreeOfSpades, bool allowBomb)
        {
            var sorted = hand.OrderBy(c => c.Strength).ToList();
            Combo best = null;
            // Try sizes in order: 1,2,3,4 then longer straights / consecutive pairs, bombs last.
            var sizes = new List<int>();
            if (target == null) sizes.AddRange(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 });
            else { sizes.Add(target.Length); if (allowBomb) sizes.AddRange(new[] { 4, 6, 8, 10, 12 }); }
            foreach (int size in sizes.Distinct())
            {
                if (size > sorted.Count) continue;
                foreach (var subset in Combinations(sorted, size))
                {
                    if (mustIncludeThreeOfSpades && !subset.Any(c => c.IsThreeOfSpades)) continue;
                    var combo = Evaluate(subset);
                    if (!combo.IsValid) continue;
                    if (combo.IsBomb && target != null && !target.IsBomb && !allowBomb) continue;
                    if (CanBeat(combo, target))
                    {
                        if (best == null || combo.HighCard.Strength < best.HighCard.Strength ||
                            (combo.IsBomb && best.IsBomb && combo.BombPower < best.BombPower))
                            best = combo;
                        break; // subsets are generated in strength order per size, first hit is lowest for this size
                    }
                }
                if (best != null && !best.IsBomb) return best;
            }
            return best;
        }

        public static IEnumerable<List<Card>> Combinations(List<Card> list, int size)
        {
            if (size == 0) { yield return new List<Card>(); yield break; }
            for (int i = 0; i <= list.Count - size; i++)
                foreach (var rest in Combinations(list.Skip(i + 1).ToList(), size - 1))
                { var combo = new List<Card> { list[i] }; combo.AddRange(rest); yield return combo; }
        }
    }
}
