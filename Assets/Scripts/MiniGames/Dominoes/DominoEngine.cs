using System;
using System.Collections.Generic;

// Pure game logic for draw Dominoes (double-six set, 28 tiles), human vs 3 bots.
// No UnityEngine dependency here on purpose: the rules can be tested in plain C#.
//
// RULES (as specified for this module):
//  - Each of the 4 players is dealt 7 tiles.
//  - The highest double opens the chain; if nobody holds a double, the
//    highest-pip tile opens.
//  - A tile may be played on either end of the chain when one of its sides
//    matches that end's open pip value.
//  - If a player cannot play, they DRAW from the boneyard; if the boneyard
//    is empty, they PASS.
//  - First player to empty their hand wins. If all 4 players pass in a row
//    the game is blocked and the player with the fewest pips in hand wins
//    (tie-break: fewest tiles, then lowest seat number).
//
// RULE CHOICE — 7 tiles each and the boneyard: 4 players x 7 tiles = 28,
// which is the whole double-six set, so the boneyard starts EMPTY. DRAW
// therefore cannot draw in a 4-player 7-tile game and the DRAW button stays
// disabled; PASS is the action when a player has no matching tile. The draw
// path is fully implemented below and activates automatically if the deal
// size is ever reduced (e.g. 5 tiles each leaves 8 in the boneyard).
namespace TienLen.MiniGames.Dominoes
{
    public class DominoTile
    {
        public int A, B;
        public int Pips { get { return A + B; } }
        public bool IsDouble { get { return A == B; } }
        public bool Matches(int v) { return A == v || B == v; }
        public override string ToString() { return A + "|" + B; }
    }

    public class DominoChainTile
    {
        public DominoTile Tile;
        // flipped == true means the tile is shown B|A instead of A|B.
        // Left end: the tile's LEFT (outer) side is the open value.
        // Right end: the tile's RIGHT (outer) side is the open value.
        // (The inner sides touch the neighbouring tile and are closed.)
        public bool Flipped;
    }

    public enum DominoEnd { Left, Right }

    public class DominoEngine
    {
        public const int Players = 4;
        public const int TilesPerPlayer = 7;
        public const int MaxPip = 6;
        public const int SetSize = 28;

        public readonly List<DominoTile>[] Hands = new List<DominoTile>[Players];
        public readonly List<DominoTile> Boneyard = new List<DominoTile>();
        public readonly List<DominoChainTile> Chain = new List<DominoChainTile>();

        public int CurrentPlayer { get; private set; }
        public int PassCount { get; private set; }
        public int Moves { get; private set; }
        public bool GameOver { get; private set; }
        public int Winner { get; private set; }
        public bool BlockedWin { get; private set; }
        public DominoTile OpeningTile { get; private set; }
        public int OpeningPlayer { get; private set; }

        public DominoEngine()
        {
            for (int i = 0; i < Players; i++) Hands[i] = new List<DominoTile>();
            Winner = -1;
        }

        public int LeftEnd
        {
            get
            {
                var c = Chain[0];
                return c.Flipped ? c.Tile.B : c.Tile.A;
            }
        }

        public int RightEnd
        {
            get
            {
                var c = Chain[Chain.Count - 1];
                return c.Flipped ? c.Tile.A : c.Tile.B;
            }
        }

        public void NewGame()
        {
            NewGame(new Random());
        }

        public void NewGame(Random rnd)
        {
            var all = new List<DominoTile>();
            for (int a = 0; a <= MaxPip; a++)
                for (int b = a; b <= MaxPip; b++)
                    all.Add(new DominoTile { A = a, B = b });
            for (int i = all.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                var tmp = all[i]; all[i] = all[j]; all[j] = tmp;
            }
            for (int p = 0; p < Players; p++)
            {
                Hands[p].Clear();
                for (int k = 0; k < TilesPerPlayer; k++)
                    Hands[p].Add(all[p * TilesPerPlayer + k]);
            }
            Boneyard.Clear();
            for (int k = Players * TilesPerPlayer; k < all.Count; k++)
                Boneyard.Add(all[k]);
            Chain.Clear();
            PassCount = 0; Moves = 0; GameOver = false; Winner = -1; BlockedWin = false;

            // Opening: highest double in any hand; otherwise highest-pip tile.
            int starter = 0;
            DominoTile first = null;
            for (int d = MaxPip; d >= 0 && first == null; d--)
                for (int p = 0; p < Players; p++)
                    foreach (var t in Hands[p])
                        if (t.IsDouble && t.A == d) { starter = p; first = t; break; }
            if (first == null)
            {
                int best = -1, bestMax = -1;
                for (int p = 0; p < Players; p++)
                    foreach (var t in Hands[p])
                        if (t.Pips > best || (t.Pips == best && t.B > bestMax))
                        { best = t.Pips; bestMax = t.B; starter = p; first = t; }
            }
            Hands[starter].Remove(first);
            Chain.Add(new DominoChainTile { Tile = first, Flipped = false });
            OpeningTile = first;
            OpeningPlayer = starter;
            CurrentPlayer = (starter + 1) % Players;
        }

        public bool CanPlayOn(DominoTile t, DominoEnd end)
        {
            if (Chain.Count == 0) return true;
            int v = end == DominoEnd.Right ? RightEnd : LeftEnd;
            return t.Matches(v);
        }

        public bool HasPlayable(int p)
        {
            foreach (var t in Hands[p])
                if (CanPlayOn(t, DominoEnd.Left) || CanPlayOn(t, DominoEnd.Right)) return true;
            return false;
        }

        // Plays a tile from a hand onto the chain. Returns false if illegal.
        // Sets GameOver when the player empties their hand.
        public bool PlayTile(int p, int handIndex, DominoEnd end)
        {
            if (GameOver || p != CurrentPlayer) return false;
            if (handIndex < 0 || handIndex >= Hands[p].Count) return false;
            var t = Hands[p][handIndex];
            if (!CanPlayOn(t, end)) return false;
            Hands[p].RemoveAt(handIndex);
            // Left end: the matching pip must sit on the tile's right side.
            // Right end: the matching pip must sit on the tile's left side.
            bool flipped = end == DominoEnd.Right ? (t.B == RightEnd) : (t.A == LeftEnd);
            var ct = new DominoChainTile { Tile = t, Flipped = flipped };
            if (end == DominoEnd.Right) Chain.Add(ct); else Chain.Insert(0, ct);
            Moves++;
            PassCount = 0;
            if (Hands[p].Count == 0)
            {
                GameOver = true;
                Winner = p;
                BlockedWin = false;
            }
            return true;
        }

        // Draws one tile from the boneyard into a hand. False when empty.
        public bool DrawTile(int p)
        {
            if (Boneyard.Count == 0) return false;
            Hands[p].Add(Boneyard[Boneyard.Count - 1]);
            Boneyard.RemoveAt(Boneyard.Count - 1);
            Moves++;
            return true;
        }

        // Passes. Returns true when the pass ends the game as blocked
        // (all 4 players passed in a row) — Winner is then the fewest pips.
        public bool Pass(int p)
        {
            if (GameOver || p != CurrentPlayer) return false;
            PassCount++;
            if (PassCount >= Players)
            {
                GameOver = true;
                BlockedWin = true;
                Winner = WinnerByFewestPips();
                return true;
            }
            return false;
        }

        public void AdvanceTurn()
        {
            if (GameOver) return;
            CurrentPlayer = (CurrentPlayer + 1) % Players;
        }

        public int WinnerByFewestPips()
        {
            int winner = 0, fewestPips = int.MaxValue, fewestTiles = int.MaxValue;
            for (int p = 0; p < Players; p++)
            {
                int pips = 0;
                foreach (var t in Hands[p]) pips += t.Pips;
                if (pips < fewestPips || (pips == fewestPips && Hands[p].Count < fewestTiles))
                { winner = p; fewestPips = pips; fewestTiles = Hands[p].Count; }
            }
            return winner;
        }

        public int PipsInHand(int p)
        {
            int pips = 0;
            foreach (var t in Hands[p]) pips += t.Pips;
            return pips;
        }

        // ---------- bot ----------
        // Picks the highest-pip playable tile; prefers the end that matches
        // when only one end matches, otherwise the right end.
        public bool BotChooseMove(int p, out int handIndex, out DominoEnd end)
        {
            handIndex = -1;
            end = DominoEnd.Right;
            int bestPips = -1, bestMax = -1;
            for (int i = 0; i < Hands[p].Count; i++)
            {
                var t = Hands[p][i];
                if (!CanPlayOn(t, DominoEnd.Left) && !CanPlayOn(t, DominoEnd.Right)) continue;
                if (t.Pips > bestPips || (t.Pips == bestPips && t.B > bestMax))
                { handIndex = i; bestPips = t.Pips; bestMax = t.B; }
            }
            if (handIndex < 0) return false;
            var chosen = Hands[p][handIndex];
            bool canRight = CanPlayOn(chosen, DominoEnd.Right);
            bool canLeft = CanPlayOn(chosen, DominoEnd.Left);
            end = canRight && !canLeft ? DominoEnd.Right : (canLeft && !canRight ? DominoEnd.Left : DominoEnd.Right);
            return true;
        }
    }
}
