using System;
using System.Collections.Generic;

namespace TienLen.MiniGames.Ouk
{
    // ------------------------------------------------------------------
    // Ouk bot: minimax with alpha-beta pruning, depth 2 (one full move
    // by each side). Captures are searched first so the bot prefers
    // taking pieces, and a small random jitter breaks ties so it does
    // not play the exact same line every game. Fast: ~30 x ~30 leaf
    // evaluations at most, far below a frame's budget.
    // ------------------------------------------------------------------
    public static class OukBot
    {
        private const int MateScore = 100000;
        private static readonly Random rnd = new Random();

        // Best move for the side to move. Returns a null move when the
        // side has no legal move (checkmate / stalemate).
        public static OukMove ChooseMove(OukBoard board, bool white, int depth)
        {
            var legal = OrderMoves(board.LegalMoves(white));
            OukMove best = new OukMove();
            if (legal.Count == 0) return best;
            int bestScore = int.MinValue;
            foreach (var m in legal)
            {
                board.Apply(m);
                int s = -Search(board, depth - 1, int.MinValue + 1, int.MaxValue - 1, !white);
                board.Undo(m);
                s += rnd.Next(0, 3); // tie-break jitter
                if (s > bestScore) { bestScore = s; best = m; }
            }
            return best;
        }

        public static OukMove ChooseMove(OukBoard board, bool white)
        {
            return ChooseMove(board, white, 2);
        }

        // Negamax search. Score is from the point of view of the side
        // to move: positive is good for that side.
        private static int Search(OukBoard board, int depth, int alpha, int beta, bool white)
        {
            var legal = board.LegalMoves(white);
            if (legal.Count == 0)
            {
                // No moves: checkmate loses, stalemate draws.
                if (board.InCheck(white)) return -MateScore - depth; // sooner mate is worse
                return 0;
            }
            if (depth <= 0)
            {
                int e = board.Evaluate();
                return white ? e : -e;
            }
            OrderMovesInPlace(legal);
            int best = int.MinValue;
            foreach (var m in legal)
            {
                board.Apply(m);
                int s = -Search(board, depth - 1, -beta, -alpha, !white);
                board.Undo(m);
                if (s > best) best = s;
                if (best > alpha) alpha = best;
                if (alpha >= beta) break;
            }
            return best;
        }

        private static List<OukMove> OrderMoves(List<OukMove> moves)
        {
            OrderMovesInPlace(moves);
            return moves;
        }

        // Captures first, biggest victim first — the bot (and the HINT
        // button, which reuses this) prefers taking pieces.
        private static void OrderMovesInPlace(List<OukMove> moves)
        {
            moves.Sort(delegate (OukMove a, OukMove b)
            {
                int va = a.captured != 0 ? OukBoard.PieceValue(a.captured) * 10 - OukBoard.PieceValue(a.moved) : 0;
                int vb = b.captured != 0 ? OukBoard.PieceValue(b.captured) * 10 - OukBoard.PieceValue(b.moved) : 0;
                return vb.CompareTo(va);
            });
        }
    }
}
