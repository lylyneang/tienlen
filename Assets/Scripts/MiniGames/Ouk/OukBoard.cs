using System;
using System.Collections.Generic;

namespace TienLen.MiniGames.Ouk
{
    // ------------------------------------------------------------------
    // Ouk Chatrang (Cambodian Makruk) — pure rules engine, no Unity
    // dependency so the rules can be tested and reused standalone.
    //
    // Board: int[64], index = row * 8 + col. Row 0 = rank 8 (black/bot
    // side), row 7 = rank 1 (white/human side). Positive = white,
    // negative = black.
    //
    // Pieces (Khmer names as used in the game):
    //   K = Khoun (king)   — 1 square, any direction
    //   Q = Neang (queen)  — 1 square diagonally
    //   R = Rua (rook)     — any distance orthogonally
    //   N = Ma (knight)    — standard L move
    //   B = Trey (bishop)  — 1 square diagonally, or 1 square forward
    //   P = Bia (pawn)     — 1 square forward; captures 1 square
    //                        diagonally forward; promotes to Neang on
    //                        reaching the 6th rank (row 2 for white,
    //                        row 5 for black).
    // No castling, no en passant, no double pawn step (standard Makruk).
    // Checkmate wins; stalemate (no legal move, not in check) is a draw.
    // ------------------------------------------------------------------
    public struct OukMove
    {
        public int from, to, moved, captured;
        public bool promoted;
        public bool IsNull { get { return moved == 0; } }
    }

    public class OukBoard
    {
        public const int K = 1, Q = 2, R = 3, N = 4, B = 5, P = 6;

        private readonly int[] board = new int[64];
        public bool WhiteToMove { get; set; }

        public int this[int sq] { get { return board[sq]; } }

        public static int Row(int sq) { return sq / 8; }
        public static int Col(int sq) { return sq % 8; }
        public static int Sq(int r, int c) { return r * 8 + c; }
        public static bool In(int r, int c) { return r >= 0 && r < 8 && c >= 0 && c < 8; }
        public static string SqName(int sq) { return "" + (char)('a' + Col(sq)) + (8 - Row(sq)); }

        public static string PieceLetter(int p)
        {
            switch (Math.Abs(p))
            {
                case K: return "K";
                case Q: return "Q";
                case R: return "R";
                case N: return "N";
                case B: return "B";
                default: return "P";
            }
        }

        public static string PieceName(int p)
        {
            switch (Math.Abs(p))
            {
                case K: return "Khoun";
                case Q: return "Neang";
                case R: return "Rua";
                case N: return "Ma";
                case B: return "Trey";
                default: return "Bia";
            }
        }

        // Rough centipawn values for the bot. Neang is weak (1 diagonal
        // step only), Trey/Ma are mid pieces, Rua is the strongest minor.
        public static int PieceValue(int p)
        {
            switch (Math.Abs(p))
            {
                case P: return 100;
                case Q: return 200;
                case B: return 300;
                case N: return 300;
                case R: return 500;
                default: return 0; // king: never captured
            }
        }

        // Standard Makruk setup: back ranks on 1 and 8, pawns on the
        // 3rd rank (white, row 5) and the 6th rank (black, row 2).
        public void Setup()
        {
            for (int i = 0; i < 64; i++) board[i] = 0;
            int[] back = { R, N, B, Q, K, B, N, R };
            for (int c = 0; c < 8; c++)
            {
                board[Sq(0, c)] = -back[c];
                board[Sq(7, c)] = back[c];
                board[Sq(2, c)] = -P;
                board[Sq(5, c)] = P;
            }
            WhiteToMove = true;
        }

        public int KingSq(bool white)
        {
            int k = white ? K : -K;
            for (int i = 0; i < 64; i++) if (board[i] == k) return i;
            return -1;
        }

        // Is sq attacked by the given colour?
        public bool IsAttacked(int sq, bool byWhite)
        {
            int r = Row(sq), c = Col(sq);
            // Bia attacks one square diagonally forward; a pawn that
            // attacks sq sits one row behind it.
            int pawn = byWhite ? P : -P;
            int pr = byWhite ? r + 1 : r - 1;
            foreach (int dc in new int[] { -1, 1 })
            {
                int cc = c + dc;
                if (In(pr, cc) && board[Sq(pr, cc)] == pawn) return true;
            }
            int knight = byWhite ? N : -N, king = byWhite ? K : -K;
            int queen = byWhite ? Q : -Q, trey = byWhite ? B : -B, rua = byWhite ? R : -R;
            int[] drN = { -2, -2, -1, -1, 1, 1, 2, 2 };
            int[] dcN = { -1, 1, -2, 2, -2, 2, -1, 1 };
            for (int i = 0; i < 8; i++)
            {
                int rr = r + drN[i], cc = c + dcN[i];
                if (In(rr, cc) && board[Sq(rr, cc)] == knight) return true;
            }
            // One-step pieces: Khoun, Neang, Trey.
            for (int dr = -1; dr <= 1; dr++) for (int dc = -1; dc <= 1; dc++)
            {
                if (dr == 0 && dc == 0) continue;
                int rr = r + dr, cc = c + dc;
                if (!In(rr, cc)) continue;
                int p = board[Sq(rr, cc)];
                if (p == king) return true;
                if (p == queen && dr != 0 && dc != 0) return true;
                if (p == trey)
                {
                    if (dr != 0 && dc != 0) return true;
                    // Trey's forward step: white moves up (row -1), so a
                    // white Trey attacking sq sits one row below it.
                    if (dc == 0 && dr == (byWhite ? 1 : -1)) return true;
                }
            }
            // Rua slides orthogonally.
            int[] drR = { -1, 1, 0, 0 }, dcR = { 0, 0, -1, 1 };
            for (int d = 0; d < 4; d++)
            {
                int rr = r + drR[d], cc = c + dcR[d];
                while (In(rr, cc))
                {
                    int p = board[Sq(rr, cc)];
                    if (p != 0) { if (p == rua) return true; break; }
                    rr += drR[d]; cc += dcR[d];
                }
            }
            return false;
        }

        public bool InCheck(bool white)
        {
            int k = KingSq(white);
            return k >= 0 && IsAttacked(k, !white);
        }

        private void AddMove(List<OukMove> list, int from, int to)
        {
            if (!In(Row(to), Col(to))) return;
            int t = board[to];
            if (t == 0 || (t > 0) != (board[from] > 0))
                list.Add(new OukMove { from = from, to = to, moved = board[from], captured = t });
        }

        private void AddSlide(List<OukMove> list, int from, int dr, int dc)
        {
            int r = Row(from), c = Col(from);
            int rr = r + dr, cc = c + dc;
            while (In(rr, cc))
            {
                int t = Sq(rr, cc);
                if (board[t] == 0)
                {
                    list.Add(new OukMove { from = from, to = t, moved = board[from], captured = 0 });
                }
                else
                {
                    if ((board[t] > 0) != (board[from] > 0))
                        list.Add(new OukMove { from = from, to = t, moved = board[from], captured = board[t] });
                    break;
                }
                rr += dr; cc += dc;
            }
        }

        public List<OukMove> PseudoMoves(bool white)
        {
            var list = new List<OukMove>();
            for (int s = 0; s < 64; s++)
            {
                int p = board[s];
                if (p == 0 || (p > 0) != white) continue;
                int r = Row(s), c = Col(s), t = Math.Abs(p);
                if (t == K || t == Q)
                {
                    int[] drs = t == K ? new int[] { -1, -1, -1, 0, 0, 1, 1, 1 } : new int[] { -1, -1, 1, 1 };
                    int[] dcs = t == K ? new int[] { -1, 0, 1, -1, 1, -1, 0, 1 } : new int[] { -1, 1, -1, 1 };
                    for (int i = 0; i < drs.Length; i++)
                    {
                        int rr = r + drs[i], cc = c + dcs[i];
                        if (In(rr, cc)) AddMove(list, s, Sq(rr, cc));
                    }
                }
                else if (t == R)
                {
                    AddSlide(list, s, -1, 0); AddSlide(list, s, 1, 0);
                    AddSlide(list, s, 0, -1); AddSlide(list, s, 0, 1);
                }
                else if (t == N)
                {
                    int[] drs = { -2, -2, -1, -1, 1, 1, 2, 2 };
                    int[] dcs = { -1, 1, -2, 2, -2, 2, -1, 1 };
                    for (int i = 0; i < 8; i++)
                    {
                        int rr = r + drs[i], cc = c + dcs[i];
                        if (In(rr, cc)) AddMove(list, s, Sq(rr, cc));
                    }
                }
                else if (t == B)
                {
                    int[] drs = { -1, -1, 1, 1 }, dcs = { -1, 1, -1, 1 };
                    for (int i = 0; i < 4; i++)
                    {
                        int rr = r + drs[i], cc = c + dcs[i];
                        if (In(rr, cc)) AddMove(list, s, Sq(rr, cc));
                    }
                    int fr = white ? r - 1 : r + 1;
                    if (In(fr, c)) AddMove(list, s, Sq(fr, c));
                }
                else if (t == P)
                {
                    int fr = white ? r - 1 : r + 1;
                    if (In(fr, c) && board[Sq(fr, c)] == 0)
                        list.Add(new OukMove { from = s, to = Sq(fr, c), moved = p, captured = 0 });
                    foreach (int dc in new int[] { -1, 1 })
                    {
                        int cc = c + dc;
                        if (In(fr, cc) && board[Sq(fr, cc)] != 0 && (board[Sq(fr, cc)] > 0) != white)
                            list.Add(new OukMove { from = s, to = Sq(fr, cc), moved = p, captured = board[Sq(fr, cc)] });
                    }
                }
            }
            return list;
        }

        public List<OukMove> LegalMoves(bool white)
        {
            var legal = new List<OukMove>();
            foreach (var m in PseudoMoves(white))
            {
                Apply(m);
                if (!InCheck(white)) legal.Add(m);
                Undo(m);
            }
            return legal;
        }

        public void Apply(OukMove m)
        {
            board[m.to] = m.moved;
            board[m.from] = 0;
            // Bia promotes to Neang on reaching the 6th rank.
            if (Math.Abs(m.moved) == P)
            {
                int r = Row(m.to);
                if ((m.moved > 0 && r == 2) || (m.moved < 0 && r == 5))
                    board[m.to] = m.moved > 0 ? Q : -Q;
            }
        }

        public void Undo(OukMove m)
        {
            board[m.from] = m.moved;
            board[m.to] = m.captured;
        }

        public bool HasLegalMove(bool white) { return LegalMoves(white).Count > 0; }
        public bool IsCheckmate(bool white) { return InCheck(white) && !HasLegalMove(white); }
        public bool IsStalemate(bool white) { return !InCheck(white) && !HasLegalMove(white); }

        // Material balance from White's point of view, plus a small
        // bonus for Bia advancement (they are close to promotion).
        public int Evaluate()
        {
            int score = 0;
            for (int s = 0; s < 64; s++)
            {
                int p = board[s];
                if (p == 0) continue;
                int v = PieceValue(p);
                if (Math.Abs(p) == P)
                {
                    int adv = p > 0 ? (5 - Row(s)) : (Row(s) - 2);
                    v += adv * 12;
                }
                score += p > 0 ? v : -v;
            }
            return score;
        }
    }
}
