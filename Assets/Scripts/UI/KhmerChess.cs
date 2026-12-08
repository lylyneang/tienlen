using System; using System.Collections.Generic;
using UnityEngine; using UnityEngine.UI;
using TienLen.Game;
namespace TienLen.UI
{
    // Khmer Chess (Ouk Chatrang / Makruk) vs a bot. Free play: no entry
    // fee, no coin selection — the shared results panel shows +0 for now.
    // Board: row 0 = rank 8 (black side), row 7 = rank 1 (white side).
    // Pieces: 1 King, 2 Queen (Neang, 1 step diagonally), 3 Rook,
    // 4 Knight, 5 Bishop (Koul: 1 step diagonally OR 1 step forward),
    // 6 Pawn (Trey: 1 forward, captures 1 diagonally forward, promotes to
    // Queen on reaching the 6th rank). No castling, no en passant.
    // Positive = white (human), negative = black (bot). Checkmate wins,
    // stalemate is a draw. UNDO takes back the last human+bot pair.
    public class KhmerChess : MonoBehaviour
    {
        public UIManager UI;
        private const int K = 1, Q = 2, R = 3, N = 4, B = 5, P = 6;
        private const int SQ = 84, BX = 80, BY = 190;
        private readonly int[] board = new int[64];
        private bool whiteToMove = true;
        private bool gameOver;
        private float botTimer = -1f; private float hintTimer;
        private int sel = -1; private readonly List<int> selMoves = new List<int>();
        private int hintFrom = -1, hintTo = -1;
        private struct Move { public int from, to, moved, captured; }
        private readonly List<Move> history = new List<Move>();
        private readonly List<int> capByWhite = new List<int>();
        private readonly List<int> capByBlack = new List<int>();
        private readonly System.Random rnd = new System.Random();
        private int moveCount;

        private GameObject panel; private Transform boardLayer, pieceLayer;
        private Image[] squares = new Image[64];
        private Image selFrame, hintFromFrame, hintToFrame;
        private Image[] destDots = new Image[64];
        private Text statusText, turnText, movesText, coinsText, capturedText;
        private Button undoBtn, hintBtn, resignBtn, exitBtn, settingsBtn;
        private Button profileBtn, coinsBtn; private Image profileAvatarImg, profileFrameImg;
        private float lastHandledTap = -10f;
        private bool IsKh { get { return PlayerPrefs.GetInt("tienlen_lang", 0) == 1; } }
        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        private static Font khFont;
        private static Font KhFont { get { if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular"); return khFont; } }
        private Font UiFont { get { return IsKh && KhFont != null ? KhFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } }
        private static Sprite LabelSprite(string key)
        {
            var tex = Resources.Load<Texture2D>("Labels/kh_" + key);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }
        private Text MakeText(Transform parent, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>(); t.raycastTarget = false; t.font = UiFont;
            t.text = text; t.fontSize = size; t.alignment = anchor; t.color = Color.white; return t;
        }
        private Image MakePanel(Transform parent, Color color, Sprite sprite)
        {
            var go = new GameObject("Panel"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = color; if (sprite != null) img.sprite = sprite;
            if (sprite == CardView.RoundedSprite) img.type = Image.Type.Sliced;
            return img;
        }
        private void PlacePx(Transform t, float x, float yTop, float w, float h)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = new Vector2(x, -yTop - h); rt.offsetMax = new Vector2(x + w, -yTop);
        }
        private Button MakeButton(Transform parent, string key, string text, float x, float yTop, float w, float h, int fontSize, Color color)
        {
            var go = new GameObject("Btn_" + text); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = CardView.RoundedSprite; img.color = color; img.type = Image.Type.Sliced;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            b.onClick.AddListener(() => { if (Time.time - lastHandledTap < 0.5f) return; SoundManager.Click(); });
            var t = MakeText(go.transform, text, fontSize, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            if (IsKh && key != null)
            {
                var sp = LabelSprite(key);
                if (sp != null)
                {
                    t.gameObject.SetActive(false);
                    var li = MakePanel(go.transform, Color.white, sp); li.preserveAspect = true; li.raycastTarget = false;
                    var lrt = li.GetComponent<RectTransform>(); lrt.anchorMin = new Vector2(0.07f, 0.16f); lrt.anchorMax = new Vector2(0.93f, 0.84f); lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
                }
            }
            PlacePx(go.transform, x, yTop, w, h);
            return b;
        }
        private static int Row(int sq) { return sq / 8; }
        private static int Col(int sq) { return sq % 8; }
        private static bool In(int r, int c) { return r >= 0 && r < 8 && c >= 0 && c < 8; }
        private static string PieceLetter(int p)
        {
            switch (Math.Abs(p)) { case K: return "K"; case Q: return "Q"; case R: return "R"; case N: return "N"; case B: return "B"; default: return "P"; }
        }
        private static int PieceValue(int p)
        {
            switch (Math.Abs(p)) { case P: return 1; case Q: return 2; case B: return 3; case N: return 3; case R: return 5; default: return 100; }
        }
        private int KingSq(bool white)
        {
            for (int i = 0; i < 64; i++) if (board[i] == (white ? K : -K)) return i;
            return -1;
        }
        // Is sq attacked by the given colour?
        private bool IsAttacked(int sq, bool byWhite)
        {
            int r = Row(sq), c = Col(sq);
            int pawn = byWhite ? P : -P;
            int pr = byWhite ? r + 1 : r - 1; // a pawn attacks from one row behind
            foreach (int dc in new int[] { -1, 1 }) { int cc = c + dc; if (In(pr, cc) && board[pr * 8 + cc] == pawn) return true; }
            int knight = byWhite ? N : -N, king = byWhite ? K : -K, queen = byWhite ? Q : -Q, bishop = byWhite ? B : -B, rook = byWhite ? R : -R;
            int[] drN = { -2, -2, -1, -1, 1, 1, 2, 2 }, dcN = { -1, 1, -2, 2, -2, 2, -1, 1 };
            for (int i = 0; i < 8; i++) { int rr = r + drN[i], cc = c + dcN[i]; if (In(rr, cc) && board[rr * 8 + cc] == knight) return true; }
            for (int dr = -1; dr <= 1; dr++) for (int dc = -1; dc <= 1; dc++)
            {
                if (dr == 0 && dc == 0) continue;
                int rr = r + dr, cc = c + dc; if (!In(rr, cc)) continue;
                int p = board[rr * 8 + cc];
                if (p == king) return true;
                if (p == queen && dr != 0 && dc != 0) return true;
                if (p == bishop)
                {
                    if (dr != 0 && dc != 0) return true;
                    if (dc == 0 && dr == (byWhite ? 1 : -1)) return true; // bishop's forward step
                }
            }
            int[] drR = { -1, 1, 0, 0 }, dcR = { 0, 0, -1, 1 };
            for (int d = 0; d < 4; d++)
            {
                int rr = r + drR[d], cc = c + dcR[d];
                while (In(rr, cc))
                {
                    int p = board[rr * 8 + cc];
                    if (p != 0) { if (p == rook) return true; break; }
                    rr += drR[d]; cc += dcR[d];
                }
            }
            return false;
        }
        private bool InCheck(bool white) { int k = KingSq(white); return k >= 0 && IsAttacked(k, !white); }
        private void AddMove(List<Move> list, int from, int to)
        {
            if (!In(Row(to), Col(to))) return;
            int t = board[to];
            if (t == 0 || (t > 0) != (board[from] > 0)) list.Add(new Move { from = from, to = to, moved = board[from], captured = t });
        }
        private void AddSlide(List<Move> list, int from, int dr, int dc)
        {
            int r = Row(from), c = Col(from);
            int rr = r + dr, cc = c + dc;
            while (In(rr, cc))
            {
                int t = rr * 8 + cc;
                if (board[t] == 0) { list.Add(new Move { from = from, to = t, moved = board[from], captured = 0 }); }
                else { if ((board[t] > 0) != (board[from] > 0)) list.Add(new Move { from = from, to = t, moved = board[from], captured = board[t] }); break; }
                rr += dr; cc += dc;
            }
        }
        private List<Move> PseudoMoves(bool white)
        {
            var list = new List<Move>();
            for (int s = 0; s < 64; s++)
            {
                int p = board[s]; if (p == 0 || (p > 0) != white) continue;
                int r = Row(s), c = Col(s); int t = Math.Abs(p);
                if (t == K || t == Q)
                {
                    int[] drs = t == K ? new int[] { -1, -1, -1, 0, 0, 1, 1, 1 } : new int[] { -1, -1, 1, 1 };
                    int[] dcs = t == K ? new int[] { -1, 0, 1, -1, 1, -1, 0, 1 } : new int[] { -1, 1, -1, 1 };
                    for (int i = 0; i < drs.Length; i++) { int rr = r + drs[i], cc = c + dcs[i]; if (In(rr, cc)) AddMove(list, s, rr * 8 + cc); }
                }
                else if (t == R) { AddSlide(list, s, -1, 0); AddSlide(list, s, 1, 0); AddSlide(list, s, 0, -1); AddSlide(list, s, 0, 1); }
                else if (t == N)
                {
                    int[] drs = { -2, -2, -1, -1, 1, 1, 2, 2 }, dcs = { -1, 1, -2, 2, -2, 2, -1, 1 };
                    for (int i = 0; i < 8; i++) { int rr = r + drs[i], cc = c + dcs[i]; if (In(rr, cc)) AddMove(list, s, rr * 8 + cc); }
                }
                else if (t == B)
                {
                    int[] drs = { -1, -1, 1, 1 }, dcs = { -1, 1, -1, 1 };
                    for (int i = 0; i < 4; i++) { int rr = r + drs[i], cc = c + dcs[i]; if (In(rr, cc)) AddMove(list, s, rr * 8 + cc); }
                    int fr = white ? r - 1 : r + 1; if (In(fr, c)) AddMove(list, s, fr * 8 + c);
                }
                else if (t == P)
                {
                    int fr = white ? r - 1 : r + 1;
                    if (In(fr, c) && board[fr * 8 + c] == 0) list.Add(new Move { from = s, to = fr * 8 + c, moved = p, captured = 0 });
                    foreach (int dc in new int[] { -1, 1 })
                    {
                        int cc = c + dc;
                        if (In(fr, cc) && board[fr * 8 + cc] != 0 && (board[fr * 8 + cc] > 0) != white)
                            list.Add(new Move { from = s, to = fr * 8 + cc, moved = p, captured = board[fr * 8 + cc] });
                    }
                }
            }
            return list;
        }
        private List<Move> LegalMoves(bool white)
        {
            var legal = new List<Move>();
            foreach (var m in PseudoMoves(white))
            {
                Apply(m);
                if (!InCheck(white)) legal.Add(m);
                UndoApply(m);
            }
            return legal;
        }
        private void Apply(Move m)
        {
            board[m.to] = m.moved;
            board[m.from] = 0;
            // Pawn promotes to Queen on reaching the 6th rank.
            if (Math.Abs(m.moved) == P)
            {
                int r = Row(m.to);
                if ((m.moved > 0 && r == 2) || (m.moved < 0 && r == 5)) board[m.to] = m.moved > 0 ? Q : -Q;
            }
        }
        private void UndoApply(Move m) { board[m.from] = m.moved; board[m.to] = m.captured; }
        private Move BestMove(bool white, out int bestScore)
        {
            var legal = LegalMoves(white);
            Move best = new Move(); bestScore = int.MinValue;
            foreach (var m in legal)
            {
                int s = PieceValue(m.captured) * 10 - PieceValue(m.moved);
                if (Math.Abs(m.moved) == P && ((m.moved > 0 && Row(m.to) == 2) || (m.moved < 0 && Row(m.to) == 5))) s += 8;
                Apply(m);
                if (InCheck(!white)) s += 5;
                UndoApply(m);
                s += rnd.Next(0, 3);
                if (s > bestScore) { bestScore = s; best = m; }
            }
            return best;
        }
        private string SqName(int sq) { return "" + (char)('a' + Col(sq)) + (8 - Row(sq)); }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            panel = new GameObject("KhmerChessPanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = Resources.Load<Texture2D>("Art/wood"); bg.sprite = wood != null ? Sprite.Create(wood, new Rect(0, 0, wood.width, wood.height), new Vector2(0.5f, 0.5f), 100f) : null; bg.color = Color.white;
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;

            var title = MakeText(panel.transform, "KHMER CHESS", 40, TextAnchor.MiddleLeft); title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30, 12, 500, 70);
            if (IsKh)
            {
                var sp = LabelSprite("ouk");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(panel.transform, Color.white, sp); ti.preserveAspect = true; ti.raycastTarget = false;
                    PlacePx(ti.transform, 30, 18, 300, 60);
                }
            }
            turnText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); turnText.fontStyle = FontStyle.Bold; turnText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(turnText.transform, 700, 18, 520, 60);
            var profGo = new GameObject("ProfileBtn"); profGo.transform.SetParent(panel.transform, false);
            var profImg = profGo.AddComponent<Image>(); profImg.sprite = CardView.RoundedSprite; profImg.color = new Color(0.10f, 0.35f, 0.32f); profImg.type = Image.Type.Sliced;
            PlacePx(profGo.transform, 1290, 12, 60, 60);
            profileAvatarImg = MakePanel(profGo.transform, Color.white, null); profileAvatarImg.preserveAspect = true; profileAvatarImg.raycastTarget = false;
            PlacePx(profileAvatarImg.transform, 4, 4, 52, 52);
            profileFrameImg = MakePanel(profGo.transform, Color.white, null); profileFrameImg.preserveAspect = true; profileFrameImg.raycastTarget = false;
            PlacePx(profileFrameImg.transform, 0, 0, 60, 60);
            profileBtn = profGo.AddComponent<Button>(); profileBtn.targetGraphic = profImg;
            profileBtn.onClick.AddListener(() => { if (UI != null) UI.OpenProfile(); });
            coinsText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); coinsText.fontStyle = FontStyle.Bold; coinsText.color = new Color(1f, 0.85f, 0.4f); PlacePx(coinsText.transform, 1480, 18, 220, 60);
            var coinsGo = new GameObject("CoinsBtn"); coinsGo.transform.SetParent(panel.transform, false);
            var coinsImg = coinsGo.AddComponent<Image>(); coinsImg.color = new Color(0, 0, 0, 0);
            PlacePx(coinsGo.transform, 1480, 18, 220, 60);
            coinsBtn = coinsGo.AddComponent<Button>(); coinsBtn.targetGraphic = coinsImg;
            coinsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenGetCoins(); });
            settingsBtn = MakeButton(panel.transform, "settings", "Settings", 1720, 18, 90, 56, 15, new Color(0.30f, 0.32f, 0.38f));
            settingsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenSettings(); });
            exitBtn = MakeButton(panel.transform, "exit", "EXIT", 1820, 18, 90, 56, 18, new Color(0.85f, 0.25f, 0.2f));
            exitBtn.onClick.AddListener(() => { if (UI != null) UI.ReturnToLobby(); });

            undoBtn = MakeButton(panel.transform, "undo", "UNDO", 80, 100, 170, 56, 20, new Color(0.25f, 0.3f, 0.4f));
            undoBtn.onClick.AddListener(OnUndo);
            hintBtn = MakeButton(panel.transform, "hintbtn", "HINT", 265, 100, 170, 56, 20, new Color(0.1f, 0.5f, 0.22f));
            hintBtn.onClick.AddListener(OnHint);
            resignBtn = MakeButton(panel.transform, "resign", "RESIGN", 450, 100, 170, 56, 20, new Color(0.85f, 0.25f, 0.2f));
            resignBtn.onClick.AddListener(OnResign);
            statusText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f); PlacePx(statusText.transform, 660, 105, 1240, 50);

            // Board squares
            var bl = new GameObject("Board"); bl.transform.SetParent(panel.transform, false); boardLayer = bl.transform;
            var blrt = bl.AddComponent<RectTransform>(); blrt.anchorMin = Vector2.zero; blrt.anchorMax = Vector2.one; blrt.offsetMin = Vector2.zero; blrt.offsetMax = Vector2.zero;
            Color light = new Color(0.93f, 0.87f, 0.70f), dark = new Color(0.16f, 0.45f, 0.30f);
            for (int r = 0; r < 8; r++) for (int c = 0; c < 8; c++)
            {
                var im = MakePanel(boardLayer, (r + c) % 2 == 0 ? light : dark, null); im.raycastTarget = false;
                PlacePx(im.transform, BX + c * SQ, BY + r * SQ, SQ, SQ);
                squares[r * 8 + c] = im;
            }
            selFrame = MakePanel(boardLayer, Color.white, CardView.RoundedSprite); selFrame.color = new Color(1f, 0.85f, 0.2f); selFrame.raycastTarget = false; selFrame.gameObject.SetActive(false);
            hintFromFrame = MakePanel(boardLayer, Color.white, CardView.RoundedSprite); hintFromFrame.color = new Color(0.2f, 0.8f, 1f); hintFromFrame.raycastTarget = false; hintFromFrame.gameObject.SetActive(false);
            hintToFrame = MakePanel(boardLayer, Color.white, CardView.RoundedSprite); hintToFrame.color = new Color(0.2f, 0.8f, 1f); hintToFrame.raycastTarget = false; hintToFrame.gameObject.SetActive(false);
            for (int i = 0; i < 64; i++)
            {
                var d = MakePanel(boardLayer, new Color(1f, 0.85f, 0.2f, 0.85f), null); d.raycastTarget = false;
                d.gameObject.SetActive(false);
                destDots[i] = d;
            }
            var pl = new GameObject("Pieces"); pl.transform.SetParent(panel.transform, false); pieceLayer = pl.transform;
            var plrt = pl.AddComponent<RectTransform>(); plrt.anchorMin = Vector2.zero; plrt.anchorMax = Vector2.one; plrt.offsetMin = Vector2.zero; plrt.offsetMax = Vector2.zero;

            // Right panel: captured pieces + move log
            var infoTitle = MakeText(panel.transform, IsKh ? "បៀរដែលចាប់បាន" : "Captured", 22, TextAnchor.MiddleLeft); infoTitle.fontStyle = FontStyle.Bold; infoTitle.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(infoTitle.transform, 820, 200, 400, 40);
            capturedText = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft);
            PlacePx(capturedText.transform, 820, 245, 1060, 120);
            movesText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft);
            PlacePx(movesText.transform, 820, 380, 1060, 400);

            NewGame();
            panel.SetActive(false);
        }

        public void Show() { if (gameOver) NewGame(); panel.SetActive(true); RefreshCoins(); RefreshProfileAvatar(); SetStatus(""); }
        public void Hide() { panel.SetActive(false); }
        public void RefreshCoins() { if (coinsText != null) coinsText.text = CoinWallet.Balance.ToString("N0"); }
        private void RefreshProfileAvatar()
        {
            if (UI == null) return;
            var av = UI.GetAvatarSprite(); var fr = UI.GetFrameSprite();
            if (profileAvatarImg != null && av != null) profileAvatarImg.sprite = av;
            if (profileFrameImg != null && fr != null) profileFrameImg.sprite = fr;
        }
        private void SetStatus(string s) { if (statusText != null) statusText.text = s; }
        private void SetTurn() { if (turnText != null) turnText.text = gameOver ? "" : (whiteToMove ? (IsKh ? "វេនអ្នក" : "Your turn") : (IsKh ? "វេនបុត" : "Bot's turn")); }

        // ---------- game flow ----------
        public void NewGame()
        {
            for (int i = 0; i < 64; i++) board[i] = 0;
            int[] back = { R, N, B, Q, K, B, N, R };
            for (int c = 0; c < 8; c++)
            {
                board[0 * 8 + c] = -back[c]; board[7 * 8 + c] = back[c];
                board[2 * 8 + c] = -P; board[5 * 8 + c] = P;
            }
            whiteToMove = true; gameOver = false; botTimer = -1f;
            sel = -1; selMoves.Clear(); hintFrom = -1; hintTo = -1; hintTimer = 0f;
            history.Clear(); capByWhite.Clear(); capByBlack.Clear(); moveCount = 0;
            if (UI != null) UI.HideMiniGameResult();
            SetStatus(IsKh ? "អ្នកលេងស មុន — ចុចបៀររបស់អ្នក" : "You play White — tap one of your pieces");
            SetTurn(); Rebuild();
        }
        private void DoMove(Move m)
        {
            if (m.captured != 0)
            {
                if (m.moved > 0) capByWhite.Add(m.captured); else capByBlack.Add(m.captured);
            }
            history.Add(m);
            Apply(m);
            moveCount++;
            whiteToMove = !whiteToMove;
            sel = -1; selMoves.Clear(); hintFrom = -1; hintTo = -1;
            SoundManager.Card();
            SetStatus((m.moved > 0 ? (IsKh ? "អ្នក" : "You") : "Bot") + " " + SqName(m.from) + " → " + SqName(m.to) + (m.captured != 0 ? " x" + PieceLetter(m.captured) : ""));
            SetTurn();
            Rebuild();
            CheckEnd();
            if (!gameOver && !whiteToMove) botTimer = 1.1f;
        }
        private void CheckEnd()
        {
            var legal = LegalMoves(whiteToMove);
            if (legal.Count == 0)
            {
                gameOver = true;
                if (InCheck(whiteToMove))
                {
                    bool humanWon = !whiteToMove; // the side to move is mated
                    SetStatus(humanWon ? (IsKh ? "អ្នកឈ្នះ! ស្តេចរបស់បុតត្រូវចាប់" : "You win! Checkmate!") : (IsKh ? "បុតឈ្នះ! ស្តេចរបស់អ្នកត្រូវចាប់" : "Bot wins! Checkmate!"));
                    if (UI != null) UI.ShowMiniGameResult(humanWon, 0);
                }
                else
                {
                    SetStatus(IsKh ? "ស្មើ! គ្មានចលនាទៀតទេ" : "Draw! Stalemate — no legal moves");
                    if (UI != null) UI.ShowMiniGameResult(false, 0, true);
                }
                SetTurn();
            }
            else if (InCheck(whiteToMove))
            {
                SetStatus((whiteToMove ? (IsKh ? "អ្នក" : "You") : "Bot") + (IsKh ? " កំពុងត្រូវគំរាម!" : " is in check!"));
            }
        }
        private void BotTurn()
        {
            if (gameOver || whiteToMove) return;
            int score;
            Move m = BestMove(false, out score);
            if (m.from == 0 && m.to == 0 && m.moved == 0) { CheckEnd(); return; }
            DoMove(m);
        }
        private void OnUndo()
        {
            if (gameOver) return;
            if (history.Count == 0) { SetStatus(IsKh ? "មិនទាន់មានចលនាដើម្បីត្រឡប់ទេ" : "No moves to undo yet"); return; }
            // Take back the last human+bot pair (or just the human move if
            // the bot has not moved yet).
            int pops = whiteToMove ? 2 : 1;
            for (int i = 0; i < pops && history.Count > 0; i++)
            {
                var m = history[history.Count - 1]; history.RemoveAt(history.Count - 1);
                UndoApply(m);
                if (m.captured != 0) { if (m.moved > 0) capByWhite.Remove(m.captured); else capByBlack.Remove(m.captured); }
                moveCount--;
            }
            whiteToMove = true; botTimer = -1f;
            sel = -1; selMoves.Clear(); hintFrom = -1; hintTo = -1;
            SetStatus(IsKh ? "បានត្រឡប់វិញ — វេនរបស់អ្នក" : "Undone — your turn");
            SetTurn(); Rebuild();
        }
        private void OnHint()
        {
            if (gameOver || !whiteToMove) return;
            int score;
            Move m = BestMove(true, out score);
            if (m.from == 0 && m.to == 0 && m.moved == 0) return;
            hintFrom = m.from; hintTo = m.to; hintTimer = 2.5f;
            SetStatus((IsKh ? "ជំនួយ: " : "Hint: ") + SqName(m.from) + " → " + SqName(m.to));
            SoundManager.Click(); Rebuild();
        }
        private void OnResign()
        {
            if (gameOver) return;
            gameOver = true;
            SetStatus(IsKh ? "អ្នកចុះចាញ់ — បុតឈ្នះ" : "You resigned — Bot wins");
            SetTurn();
            if (UI != null) UI.ShowMiniGameResult(false, 0);
        }

        // ---------- rendering ----------
        private void Rebuild()
        {
            foreach (Transform child in pieceLayer) Destroy(child.gameObject);
            for (int i = 0; i < 64; i++) if (destDots[i] != null) destDots[i].gameObject.SetActive(false);
            if (selFrame != null) selFrame.gameObject.SetActive(false);
            if (hintFromFrame != null) hintFromFrame.gameObject.SetActive(false);
            if (hintToFrame != null) hintToFrame.gameObject.SetActive(false);
            // King in check: tint its square red.
            for (int i = 0; i < 64; i++)
            {
                int r = Row(i), c = Col(i);
                bool lightSq = (r + c) % 2 == 0;
                Color col = lightSq ? new Color(0.93f, 0.87f, 0.70f) : new Color(0.16f, 0.45f, 0.30f);
                if (board[i] == (whiteToMove ? K : -K) && InCheck(whiteToMove)) col = new Color(0.85f, 0.3f, 0.25f);
                if (squares[i] != null) squares[i].color = col;
            }
            if (sel >= 0 && selFrame != null)
            {
                PlacePx(selFrame.transform, BX + Col(sel) * SQ + 3, BY + Row(sel) * SQ + 3, SQ - 6, SQ - 6);
                selFrame.gameObject.SetActive(true);
                foreach (int d in selMoves)
                {
                    var dot = destDots[d];
                    PlacePx(dot.transform, BX + Col(d) * SQ + SQ / 2 - 11, BY + Row(d) * SQ + SQ / 2 - 11, 22, 22);
                    dot.gameObject.SetActive(true);
                }
            }
            if (hintFrom >= 0 && hintTimer > 0f)
            {
                if (hintFromFrame != null) { PlacePx(hintFromFrame.transform, BX + Col(hintFrom) * SQ + 3, BY + Row(hintFrom) * SQ + 3, SQ - 6, SQ - 6); hintFromFrame.gameObject.SetActive(true); }
                if (hintToFrame != null) { PlacePx(hintToFrame.transform, BX + Col(hintTo) * SQ + 3, BY + Row(hintTo) * SQ + 3, SQ - 6, SQ - 6); hintToFrame.gameObject.SetActive(true); }
            }
            for (int s = 0; s < 64; s++)
            {
                int p = board[s]; if (p == 0) continue;
                bool white = p > 0;
                var go = new GameObject("Piece_" + SqName(s)); go.transform.SetParent(pieceLayer, false);
                var img = go.AddComponent<Image>(); img.sprite = CardView.RoundedSprite; img.type = Image.Type.Sliced;
                img.color = white ? new Color(0.94f, 0.91f, 0.83f) : new Color(0.18f, 0.13f, 0.10f);
                img.raycastTarget = false;
                PlacePx(go.transform, BX + Col(s) * SQ + 5, BY + Row(s) * SQ + 5, SQ - 10, SQ - 10);
                var t = MakeText(go.transform, PieceLetter(p), 44, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
                t.color = white ? new Color(0.15f, 0.10f, 0.05f) : new Color(1f, 0.85f, 0.4f);
                var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            if (capturedText != null)
            {
                string cw = ""; foreach (int p in capByWhite) cw += PieceLetter(p) + " ";
                string cb = ""; foreach (int p in capByBlack) cb += PieceLetter(p) + " ";
                capturedText.text = (IsKh ? "អ្នកចាប់បាន: " : "You captured: ") + (cw == "" ? "—" : cw) + "\n" + (IsKh ? "បុតចាប់បាន: " : "Bot captured: ") + (cb == "" ? "—" : cb);
            }
            if (movesText != null)
            {
                string log = (IsKh ? "ចលនា: " : "Moves: ") + moveCount + "\n";
                int start = Math.Max(0, history.Count - 8);
                for (int i = start; i < history.Count; i++)
                {
                    var m = history[i];
                    log += ((i / 2) + 1) + ". " + SqName(m.from) + "→" + SqName(m.to) + (m.captured != 0 ? " x" + PieceLetter(m.captured) : "") + "\n";
                }
                movesText.text = log;
            }
        }

        // ---------- input ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            if (UI != null && UI.IsOverlayOpen) return;
            if (hintTimer > 0f)
            {
                hintTimer -= Time.deltaTime;
                if (hintTimer <= 0f) { hintFrom = -1; hintTo = -1; Rebuild(); }
            }
            if (!gameOver && !whiteToMove && botTimer > 0f)
            {
                botTimer -= Time.deltaTime;
                if (botTimer <= 0f) { botTimer = -1f; BotTurn(); }
            }
            if (gameOver || !whiteToMove) return;
            Vector2 pos = Vector2.zero; bool pressed = false;
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) { pos = Input.GetTouch(0).position; pressed = true; }
            else if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; pressed = true; }
            if (!pressed) return;
            if (Time.time - lastHandledTap < 0.25f) return;
            lastHandledTap = Time.time;
            // Resolution-independent: test the tap against the square rects.
            int sq = -1;
            for (int i = 0; i < 64; i++)
            {
                if (squares[i] != null && RectTransformUtility.RectangleContainsScreenPoint(squares[i].GetComponent<RectTransform>(), pos, null)) { sq = i; break; }
            }
            if (sq < 0) return;
            SoundManager.Click();
            {
                if (sel >= 0 && selMoves.Contains(sq))
                {
                    Move mv = new Move();
                    foreach (var m in LegalMoves(true)) if (m.from == sel && m.to == sq) { mv = m; break; }
                    if (mv.moved != 0) DoMove(mv);
                    return;
                }
                int p = board[sq];
                if (p > 0)
                {
                    sel = sq; selMoves.Clear();
                    foreach (var m in LegalMoves(true)) if (m.from == sq) selMoves.Add(m.to);
                    if (selMoves.Count == 0) SetStatus(IsKh ? "បៀរនេះមិនអាចលេងបានទេ" : "That piece has no legal moves");
                    Rebuild();
                }
                else { sel = -1; selMoves.Clear(); Rebuild(); }
            }
        }
    }
}
