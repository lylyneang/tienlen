using System.Collections.Generic; using System.Linq; using TienLen.Core;
namespace TienLen.Game
{
    public class Player
    {
        public string Name; public bool IsHuman; public List<Card> Hand = new List<Card>();
        public bool HasFinished { get { return Hand.Count == 0; } }
        public Player(string name, bool isHuman) { Name = name; IsHuman = isHuman; }
    }
    public class HumanPlayer : Player { public HumanPlayer(string name) : base(name, true) { } }

    // Tunable scoring weights for the smart AI (defaults = hand-picked values;
    // the offline tuner may replace them with measured-better ones).
    public static class AiWeights
    {
        public static float ShedPerCard = 9f;
        public static float LeadHighFactor = 0.15f;
        public static float BreakPair = 7f, BreakTriple = 6f, BreakQuad = 9f, BreakScale = 5f;
        public static float BombLeadPenalty = 60f;
        public static float TwoLeadPenalty = 45f, TwoLeadSmallBonus = 6f;
        public static float BossKeepPenalty = 25f;
        public static float FinishBossBonus = 35f, FinishComboBonus = 25f;
        public static float FollowBombBase = 55f, FollowBombDangerCut = 35f, FollowBombChopCut = 20f, FollowBombSmallCut = 15f;
        public static float TwoFollowPenalty = 18f;
    }
    public class AIPlayer : Player
    {
        public AIPlayer(string name) : base(name, false) { }

        // ---- Basic AI (the original one, kept for comparison tests) ----
        // Lowest valid combo that beats the table; bombs only vs a 2 or with <= 4 cards left.
        public Combo ChoosePlayBasic(Combo table, bool mustPlayThreeOfSpades)
        {
            bool facingTwo = table != null && table.IsValid && table.HighCard != null && table.HighCard.Rank == 15 && !table.IsBomb;
            bool allowBomb = facingTwo || Hand.Count <= 4;
            return HandEvaluator.FindLowestBeating(Hand, table, mustPlayThreeOfSpades, allowBomb);
        }

        // ---- Smart AI: plays like an experienced human, using ONLY public information ----
        //  * Remembers every card already played (seen) -> knows which of its cards are
        //    unbeatable "bosses" and which high cards are still out there.
        //  * Leads long combos first, keeps pairs / triples / straights intact,
        //    does not waste 2s or bombs on cheap tables.
        //  * Blocks hard when the player on the table is about to go out.
        //  * Plans the finish: takes any play that empties the hand, and sets up a
        //    boss card or a ready-made combo for the last turn.
        // It never looks at another player's hand - it only remembers what was played,
        // exactly like a good human player.
        public Combo ChoosePlay(Combo table, bool mustPlayThreeOfSpades, HashSet<int> seen, int tableOwnerCardsLeft)
        {
            if (seen == null) seen = new HashSet<int>();
            var candidates = GenerateCombos(Hand);
            if (mustPlayThreeOfSpades)
            {
                var with3 = candidates.Where(c => c.Cards.Any(x => x.IsThreeOfSpades)).ToList();
                if (with3.Count > 0) return with3.OrderBy(c => ScoreLead(c, seen)).First();
                return ChoosePlayBasic(table, true);
            }
            if (table == null)
            {
                var lead = candidates.OrderBy(c => ScoreLead(c, seen)).FirstOrDefault();
                return lead != null ? lead : ChoosePlayBasic(null, false);
            }
            var winners = candidates.Where(c => HandEvaluator.CanBeat(c, table)).ToList();
            if (winners.Count == 0) return null;
            var finish = winners.FirstOrDefault(c => c.Cards.Count == Hand.Count);
            if (finish != null) return finish; // going out always wins: take it
            Combo best = null; float bestScore = float.MaxValue;
            foreach (var c in winners)
            {
                float s = ScoreFollow(c, table, seen, tableOwnerCardsLeft);
                if (s < bestScore) { bestScore = s; best = c; }
            }
            if (best != null && ShouldPass(best, table, tableOwnerCardsLeft)) return null;
            return best;
        }

        // All structurally valid combos in the hand (singles, pairs, triples, quads,
        // triple+single, straights, consecutive pairs), with suit variants where the
        // high card matters for beating the table.
        static List<Combo> GenerateCombos(List<Card> hand)
        {
            var result = new List<Combo>();
            var sorted = hand.OrderBy(c => c.Strength).ToList();
            void Add(List<Card> cards) { var cb = HandEvaluator.Evaluate(cards); if (cb.IsValid) result.Add(cb); }
            foreach (var c in sorted) Add(new List<Card> { c });
            var byRank = sorted.GroupBy(c => c.Rank).OrderBy(g => g.Key).ToList();
            foreach (var g in byRank)
            {
                var cs = g.OrderBy(c => c.Strength).ToList();
                if (cs.Count >= 2) foreach (var pr in HandEvaluator.Combinations(cs, 2)) Add(pr);
                if (cs.Count >= 3)
                {
                    foreach (var tr in HandEvaluator.Combinations(cs, 3)) Add(tr);
                    // triple + one kicker (kicker strength does not affect comparisons)
                    foreach (var tr in HandEvaluator.Combinations(cs, 3))
                        foreach (var og in byRank) if (og.Key != g.Key) Add(new List<Card>(tr) { og.OrderBy(c => c.Strength).First() });
                }
                if (cs.Count >= 4) Add(new List<Card>(cs));
            }
            // straights: distinct ranks, no 2s
            var ranks = byRank.Where(g => g.Key < 15).Select(g => g.Key).ToList();
            List<Card> LowestOf(int r) { return byRank.First(g => g.Key == r).OrderBy(c => c.Strength).ToList(); }
            for (int i = 0; i < ranks.Count; i++)
                for (int len = 3; i + len <= ranks.Count; len++)
                {
                    bool consec = true;
                    for (int k = 1; k < len; k++) if (ranks[i + k] != ranks[i] + k) { consec = false; break; }
                    if (!consec) break;
                    var run = ranks.Skip(i).Take(len).ToList();
                    Add(run.Select(r => LowestOf(r)[0]).ToList());
                    foreach (var top in LowestOf(run[run.Count - 1]))
                    {
                        var variant = run.Take(len - 1).Select(r => LowestOf(r)[0]).ToList();
                        variant.Add(top); Add(variant);
                    }
                }
            // consecutive pairs (bombs): two lowest per rank, plus a high-suit top-pair variant
            var pairRanks = byRank.Where(g => g.Key < 15 && g.Count() >= 2).Select(g => g.Key).ToList();
            for (int i = 0; i < pairRanks.Count; i++)
                for (int len = 3; i + len <= pairRanks.Count; len++)
                {
                    bool consec = true;
                    for (int k = 1; k < len; k++) if (pairRanks[i + k] != pairRanks[i] + k) { consec = false; break; }
                    if (!consec) break;
                    var run = pairRanks.Skip(i).Take(len).ToList();
                    var cards = new List<Card>();
                    foreach (var r in run) cards.AddRange(LowestOf(r).Take(2));
                    Add(cards);
                    var hi = new List<Card>();
                    foreach (var r in run.Take(len - 1)) hi.AddRange(LowestOf(r).Take(2));
                    hi.AddRange(LowestOf(run[run.Count - 1]).Skip(LowestOf(run[run.Count - 1]).Count - 2));
                    Add(hi);
                }
            return result;
        }

        // Splitting a pair / triple / quad to make a smaller combo is usually a waste.
        float BreakPenalty(Combo combo)
        {
            float pen = 0;
            var usedByRank = combo.Cards.GroupBy(c => c.Rank).ToDictionary(g => g.Key, g => g.Count());
            foreach (var g in Hand.GroupBy(c => c.Rank))
            {
                int inHand = g.Count();
                int used = usedByRank.ContainsKey(g.Key) ? usedByRank[g.Key] : 0;
                if (used > 0 && used < inHand)
                {
                    if (inHand == 2) pen += AiWeights.BreakPair;
                    else if (inHand == 3) pen += AiWeights.BreakTriple;
                    else pen += AiWeights.BreakQuad;
                }
            }
            return pen;
        }

        // A single no opponent can beat: every stronger card is already played or in my own hand.
        bool IsBossSingle(Card card, HashSet<int> seen)
        {
            for (int s = card.Strength + 1; s < 52; s++)
                if (!seen.Contains(s) && !Hand.Any(c => c.Strength == s)) return false;
            return true;
        }

        float FinishBonus(Combo c, HashSet<int> seen)
        {
            var rest = Hand.Except(c.Cards).ToList();
            if (rest.Count == 1 && IsBossSingle(rest[0], seen)) return -AiWeights.FinishBossBonus; // boss card saved for last
            if (rest.Count > 0 && HandEvaluator.Evaluate(rest).IsValid) return -AiWeights.FinishComboBonus; // rest goes out next turn
            return 0;
        }

        float ScoreLead(Combo c, HashSet<int> seen)
        {
            float s = 0;
            s -= c.Cards.Count * AiWeights.ShedPerCard;   // shed as many cards as possible
            s += c.HighCard.Strength * AiWeights.LeadHighFactor; // prefer low combos
            s += BreakPenalty(c) * AiWeights.BreakScale;  // keep structures intact
            if (c.IsBomb) s += (Hand.Count - c.Cards.Count == 0) ? -100 : AiWeights.BombLeadPenalty; // never lead a bomb early
            if (c.Type == ComboType.Single && c.HighCard.Rank == 15) s += (Hand.Count <= 3 ? -AiWeights.TwoLeadSmallBonus : AiWeights.TwoLeadPenalty); // do not waste a 2
            if (c.Type == ComboType.Single && IsBossSingle(c.HighCard, seen) && Hand.Count > 4) s += AiWeights.BossKeepPenalty; // keep a boss for control
            s += FinishBonus(c, seen);
            return s;
        }

        float ScoreFollow(Combo c, Combo table, HashSet<int> seen, int danger)
        {
            float s = c.HighCard.Strength;                       // cheapest winner by default
            if (danger <= 2 && !c.IsBomb) s = -c.HighCard.Strength; // block a player about to finish: play HIGH
            s += BreakPenalty(c) * AiWeights.BreakScale;
            if (c.IsBomb)
            {
                s += AiWeights.FollowBombBase;
                if (danger <= 2) s -= AiWeights.FollowBombDangerCut;
                if (table.HighCard != null && table.HighCard.Rank == 15 && danger <= 4) s -= AiWeights.FollowBombChopCut; // chop a dangerous 2
                if (Hand.Count <= 5) s -= AiWeights.FollowBombSmallCut;
            }
            if (c.Type == ComboType.Single && c.HighCard.Rank == 15 && danger > 2) s += AiWeights.TwoFollowPenalty; // do not spend a 2 cheaply
            s += FinishBonus(c, seen);
            return s;
        }


        // ---- Pro AI: heuristic play + Monte Carlo lookahead at the moments that matter ----
        // When the decision is important (few cards left, an opponent about to go out,
        // or a bomb in question), it imagines the hidden cards dealt many different ways
        // (only cards it cannot account for - never peeking), plays each imagined game
        // to the end with the smart heuristic, and picks the move that wins most often.
        public Combo ChoosePlayPro(Combo table, bool mustPlayThreeOfSpades, HashSet<int> seen, int[] counts, int mySeat, int ownerSeat, System.Random rng)
        {
            if (seen == null) seen = new HashSet<int>();
            int ownerLeft = (table != null && ownerSeat >= 0) ? counts[ownerSeat] : 99;
            var smart = ChoosePlay(table, mustPlayThreeOfSpades, seen, ownerLeft);
            bool trigger = Hand.Count <= 6
                || (table != null && ownerLeft <= 3)
                || (smart != null && smart.IsBomb);
            if (!trigger || mustPlayThreeOfSpades || rng == null) return smart;

            var all = GenerateCombos(Hand);
            var options = new List<Combo>();
            IEnumerable<Combo> pool = table == null
                ? all.OrderBy(c => ScoreLead(c, seen)).Take(3)
                : all.Where(c => HandEvaluator.CanBeat(c, table)).OrderBy(c => ScoreFollow(c, table, seen, ownerLeft)).Take(3);
            foreach (var c in pool) if (!options.Any(x => SamePlay(x, c))) options.Add(c);
            if (smart != null && !options.Any(x => SamePlay(x, smart))) options.Add(smart);
            if (table != null) options.Add(null); // passing is an option too
            if (options.Count <= 1) return smart;

            Combo best = smart; double bestRate = -1;
            foreach (var opt in options)
            {
                double rate = WinRate(opt, table, seen, counts, mySeat, ownerSeat, rng, 14);
                if (rate > bestRate + 0.001) { bestRate = rate; best = opt; }
            }
            return best;
        }

        static bool SamePlay(Combo a, Combo b)
        {
            return a.Cards.Count == b.Cards.Count && a.Cards.All(c => b.Cards.Any(x => x.Strength == c.Strength));
        }

        double WinRate(Combo candidate, Combo table, HashSet<int> seen, int[] counts, int mySeat, int ownerSeat, System.Random rng, int samples)
        {
            var unseen = Deck.Create().Where(c => !seen.Contains(c.Strength) && !Hand.Any(h => h.Strength == c.Strength)).ToList();
            int wins = 0;
            for (int s = 0; s < samples; s++)
            {
                var pool = unseen.ToList(); Deck.Shuffle(pool, rng);
                var hands = new List<Card>[4];
                hands[mySeat] = Hand.ToList();
                int idx = 0;
                for (int seat = 0; seat < 4; seat++)
                {
                    if (seat == mySeat) continue;
                    hands[seat] = pool.Skip(idx).Take(counts[seat]).OrderBy(c => c.Strength).ToList();
                    idx += counts[seat];
                }
                if (SimulateGame(hands, mySeat, candidate, table, seen, ownerSeat) == mySeat) wins++;
            }
            return (double)wins / samples;
        }

        // Plays one imagined game to the end. firstSeat makes firstPlay (null = pass)
        // against table0, then everyone follows the smart heuristic.
        static int SimulateGame(List<Card>[] startHands, int firstSeat, Combo firstPlay, Combo table0, HashSet<int> seen0, int ownerSeat0)
        {
            var players = new AIPlayer[4];
            for (int i = 0; i < 4; i++) { players[i] = new AIPlayer("S" + i); players[i].Hand = startHands[i].ToList(); }
            var seen = new HashSet<int>(seen0);
            Combo table = table0; int lastPlayed = ownerSeat0; int passes = 0; int cur = firstSeat;
            Combo play = firstPlay; bool forced = true;
            for (int turn = 0; turn < 400; turn++)
            {
                if (!forced)
                    play = players[cur].ChoosePlay(table, false, seen, table == null ? 99 : players[lastPlayed].Hand.Count);
                forced = false;
                if (play == null)
                {
                    passes++;
                    if (passes >= 3) { table = null; passes = 0; cur = lastPlayed; }
                    else cur = (cur + 1) % 4;
                }
                else
                {
                    foreach (var c in play.Cards) { players[cur].Hand.Remove(c); seen.Add(c.Strength); }
                    table = play; lastPlayed = cur; passes = 0;
                    if (players[cur].Hand.Count == 0) return cur;
                    cur = (cur + 1) % 4;
                }
            }
            return -1;
        }

        bool ShouldPass(Combo best, Combo table, int danger)
        {
            if (danger <= 1) return false;                 // someone is about to go out: must try
            if (best.IsBomb)
            {
                bool chopWorthIt = table.HighCard != null && table.HighCard.Rank == 15 && (danger <= 4 || Hand.Count <= 5);
                return !chopWorthIt;                       // otherwise keep the bomb
            }
            if (danger >= 4 && Hand.Count >= 8)
            {
                if (BreakPenalty(best) > 0 && best.HighCard.Strength - table.HighCard.Strength >= 8) return true;
                if (best.Type == ComboType.Single && best.HighCard.Rank == 15 &&
                    table.Type == ComboType.Single && table.HighCard.Rank <= 11) return true;
            }
            return false;
        }
    }
}
