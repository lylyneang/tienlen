using System; using System.Collections.Generic;
using UnityEngine; using UnityEngine.UI;
using TienLen.Core; using TienLen.Game;
namespace TienLen.UI
{
    // Klondike Solitaire, 1-card draw, tap-to-move. Built in code with uGUI,
    // reusing the game's card-face art. Win pays +100 coins (virtual coins).
    // Tap a card to pick it up, tap a column or foundation to drop it.
    // Tap the same card again to send it to a foundation automatically.
    public class Solitaire : MonoBehaviour
    {
        public UIManager UI;

        // ----- layout (pixels, 1920x1080 reference, origin top-left) -----
        private const float CardW = 118f, CardH = 164f;
        private const float TopRowY = 190f, TabTopY = 385f, TabBottomY = 1040f;
        private static float ColX(int i) { return 151f + i * 250f; }

        // ----- state -----
        private List<Card> stock = new List<Card>();
        private List<Card> waste = new List<Card>();
        private readonly List<Card>[] tableau = new List<Card>[7];
        private readonly List<bool>[] tableauUp = new List<bool>[7];
        private readonly List<Card>[] foundations = new List<Card>[4];
        private readonly List<Snap> undoStack = new List<Snap>();
        private int moves; private float elapsed; private bool won;

        private enum Sel { None, Waste, Tableau, Foundation }
        private Sel selKind = Sel.None; private int selCol; private int selIndex;

        // ----- UI -----
        private GameObject panel; private Transform slotLayer; private Transform cardLayer;
        private Text statusText, movesText, coinsText, stockCountText;
        private Button undoBtn, hintBtn, newGameBtn, exitBtn, settingsBtn;
        private Button stockBtn; private readonly Button[] foundBtns = new Button[4];
        private readonly Button[] colBtns = new Button[7];
        private GameObject winPanel; private Button winAgainBtn, winExitBtn;
        private Image hintA, hintB; private Coroutine hintCo;
        private float lastHandledTap = -10f;
        private float timeAcc;
        private bool IsKh { get { return PlayerPrefs.GetInt("tienlen_lang", 0) == 1; } }
        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        private class Snap
        {
            public List<Card> stock, waste;
            public List<Card>[] tab = new List<Card>[7];
            public List<bool>[] up = new List<bool>[7];
            public List<Card>[] found = new List<Card>[4];
            public int moves;
        }
        private class SolView
        {
            public GameObject go; public Image bg; public Card card; public int col; public int idx; public bool faceUp;
        }
        private readonly List<SolView> views = new List<SolView>();

        // Klondike value: A=1, 2=2, 3..K as numbered (Tien Len stores A=14, 2=15).
        private static int KVal(Card c) { return c.Rank == 14 ? 1 : c.Rank == 15 ? 2 : c.Rank; }
        private static string SuitName(Suit s) { return s == Suit.Spades ? "Spades" : s == Suit.Clubs ? "Clubs" : s == Suit.Diamonds ? "Diamonds" : "Hearts"; }

        // ---------- small helpers (same patterns as UIManager) ----------
        private static Font khFont;
        private static Font KhFont { get { if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular"); return khFont; } }
        private Font UiFont { get { return IsKh && KhFont != null ? KhFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } }
        private static readonly Dictionary<string, Sprite> artCache = new Dictionary<string, Sprite>();
        private static Sprite LoadSprite(string folder, string name)
        {
            string key = folder + "/" + name; Sprite sp;
            if (artCache.TryGetValue(key, out sp)) return sp;
            var tex = Resources.Load<Texture2D>(key);
            sp = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            artCache[key] = sp; return sp;
        }
        private static Sprite LabelSprite(string key) { return LoadSprite("Labels", "kh_" + key); }
        private Text MakeText(Transform parent, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>(); t.raycastTarget = false; t.font = UiFont;
            t.text = text; t.fontSize = size; t.alignment = anchor; t.color = Color.white; return t;
        }
        private Image MakePanel(Transform parent, Color color, Sprite sprite)
        {
            var go = new GameObject("Panel"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = color; if (sprite != null) img.sprite = sprite; return img;
        }
        private void PlacePx(Transform t, float x, float yTop, float w, float h)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -yTop); rt.sizeDelta = new Vector2(w, h);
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

        private static Sprite backSprite;
        private static Sprite BackSprite()
        {
            if (backSprite != null) return backSprite;
            int w = 96, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            Color32 navy = new Color32(22, 53, 122, 255), edge = new Color32(240, 244, 255, 255), dia = new Color32(127, 168, 224, 255);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                bool border = x < 5 || x >= w - 5 || y < 5 || y >= h - 5;
                bool inner = x >= 9 && x < w - 9 && y >= 9 && y < h - 9;
                float du = Mathf.Abs(x - w / 2f) / 26f, dv = Mathf.Abs(y - h / 2f) / 38f;
                bool diamond = du + dv <= 1f;
                px[y * w + x] = border ? edge : (diamond ? dia : (inner ? new Color32(38, 78, 160, 255) : navy));
            }
            tex.SetPixels32(px); tex.Apply();
            backSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return backSprite;
        }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            panel = new GameObject("SolitairePanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = LoadSprite("Art", "wood"); bg.sprite = wood; bg.color = Color.white;
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;

            // Top bar: title, moves/time, coins, settings, EXIT
            var title = MakeText(panel.transform, "SOLITAIRE", 40, TextAnchor.MiddleLeft); title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30, 12, 420, 70);
            if (IsKh)
            {
                var sp = LabelSprite("solitaire");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(panel.transform, Color.white, sp); ti.preserveAspect = true; ti.raycastTarget = false;
                    PlacePx(ti.transform, 30, 18, 260, 60);
                }
            }
            movesText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); PlacePx(movesText.transform, 700, 18, 520, 60);
            coinsText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); coinsText.fontStyle = FontStyle.Bold; coinsText.color = new Color(1f, 0.85f, 0.4f); PlacePx(coinsText.transform, 1480, 18, 220, 60);
            settingsBtn = MakeButton(panel.transform, "settings", "Settings", 1720, 18, 90, 56, 15, new Color(0.30f, 0.32f, 0.38f));
            settingsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenSettings(); });
            exitBtn = MakeButton(panel.transform, "exit", "EXIT", 1820, 18, 90, 56, 18, new Color(0.85f, 0.25f, 0.2f));
            exitBtn.onClick.AddListener(() => { if (UI != null) UI.ReturnToLobby(); });

            // Action row: UNDO / HINT / NEW GAME + status message
            undoBtn = MakeButton(panel.transform, "undo", "UNDO", 30, 100, 170, 56, 20, new Color(0.25f, 0.3f, 0.4f));
            undoBtn.onClick.AddListener(Undo);
            hintBtn = MakeButton(panel.transform, "hintbtn", "HINT", 215, 100, 170, 56, 20, new Color(0.1f, 0.5f, 0.22f));
            hintBtn.onClick.AddListener(ShowHint);
            newGameBtn = MakeButton(panel.transform, "newgame", "NEW GAME", 400, 100, 220, 56, 20, new Color(0.85f, 0.6f, 0.05f));
            newGameBtn.onClick.AddListener(() => { NewGame(); });
            statusText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f); PlacePx(statusText.transform, 660, 105, 1240, 50);

            // Slots layer (empty outlines + invisible tap zones, under the cards)
            var sl = new GameObject("Slots"); sl.transform.SetParent(panel.transform, false); slotLayer = sl.transform;
            var slrt = sl.GetComponent<RectTransform>(); if (slrt == null) slrt = sl.AddComponent<RectTransform>();
            slrt.anchorMin = Vector2.zero; slrt.anchorMax = Vector2.one; slrt.offsetMin = Vector2.zero; slrt.offsetMax = Vector2.zero;
            // stock + waste slots
            MakeSlot(ColX(0), TopRowY); MakeSlot(ColX(1), TopRowY);
            stockCountText = MakeText(slotLayer, "", 22, TextAnchor.MiddleCenter); stockCountText.fontStyle = FontStyle.Bold; PlacePx(stockCountText.transform, ColX(0), TopRowY + 58, CardW, 48);
            // foundation slots
            for (int f = 0; f < 4; f++)
            {
                MakeSlot(ColX(3 + f), TopRowY);
                int fi = f;
                var fb = MakeSlotButton(ColX(3 + f), TopRowY);
                fb.onClick.AddListener(() => OnFoundationSlot(fi));
                foundBtns[f] = fb;
            }
            // stock tap zone (draw / recycle)
            stockBtn = MakeSlotButton(ColX(0), TopRowY);
            stockBtn.onClick.AddListener(DrawOrRecycle);
            // tableau column tap zones (catch taps on empty space / lower cards)
            for (int c = 0; c < 7; c++)
            {
                int ci = c;
                var cb = MakeSlotButton(ColX(c), TabTopY, CardW, TabBottomY - TabTopY);
                cb.onClick.AddListener(() => OnColumnTap(ci));
                colBtns[c] = cb;
            }

            // Cards layer
            var cl = new GameObject("Cards"); cl.transform.SetParent(panel.transform, false); cardLayer = cl.transform;
            var clrt = cl.AddComponent<RectTransform>(); clrt.anchorMin = Vector2.zero; clrt.anchorMax = Vector2.one; clrt.offsetMin = Vector2.zero; clrt.offsetMax = Vector2.zero;

            // Hint glows (gold outlines, hidden until a hint is shown)
            hintA = MakePanel(cardLayer, new Color(1f, 0.8f, 0.1f), CardView.RoundedSprite); hintA.type = Image.Type.Sliced; hintA.raycastTarget = false; hintA.gameObject.SetActive(false);
            hintB = MakePanel(cardLayer, new Color(1f, 0.8f, 0.1f), CardView.RoundedSprite); hintB.type = Image.Type.Sliced; hintB.raycastTarget = false; hintB.gameObject.SetActive(false);

            // Win panel (hidden until all foundations are full)
            winPanel = new GameObject("WinPanel"); winPanel.transform.SetParent(panel.transform, false);
            var wbg = winPanel.AddComponent<Image>(); wbg.sprite = CardView.RoundedSprite; wbg.color = new Color(0.94f, 0.91f, 0.85f); wbg.type = Image.Type.Sliced;
            PlacePx(winPanel.transform, 580, 330, 760, 420);
            var wt = MakeText(winPanel.transform, IsKh ? "អ្នកឈ្នះ!" : "YOU WIN!", 52, TextAnchor.MiddleCenter); wt.fontStyle = FontStyle.Bold; wt.color = new Color(0.3f, 0.13f, 0.08f);
            var wrt = wt.GetComponent<RectTransform>(); wrt.anchorMin = new Vector2(0.05f, 0.55f); wrt.anchorMax = new Vector2(0.95f, 0.95f); wrt.offsetMin = Vector2.zero; wrt.offsetMax = Vector2.zero;
            var ws = MakeText(winPanel.transform, IsKh ? "+100 កាក់ បានបន្ថែមហើយ" : "+100 coins added to your wallet", 24, TextAnchor.MiddleCenter); ws.color = new Color(0.3f, 0.13f, 0.08f);
            var wsrt = ws.GetComponent<RectTransform>(); wsrt.anchorMin = new Vector2(0.05f, 0.38f); wsrt.anchorMax = new Vector2(0.95f, 0.55f); wsrt.offsetMin = Vector2.zero; wsrt.offsetMax = Vector2.zero;
            winAgainBtn = MakeButton(winPanel.transform, "newgame", "PLAY AGAIN", 80, 260, 280, 64, 22, new Color(0.95f, 0.65f, 0.05f));
            winAgainBtn.onClick.AddListener(() => { winPanel.SetActive(false); NewGame(); });
            winExitBtn = MakeButton(winPanel.transform, "exit", "EXIT", 400, 260, 280, 64, 22, new Color(0.55f, 0.22f, 0.16f));
            winExitBtn.onClick.AddListener(() => { if (UI != null) UI.ReturnToLobby(); });
            winPanel.SetActive(false);

            for (int i = 0; i < 7; i++) { tableau[i] = new List<Card>(); tableauUp[i] = new List<bool>(); }
            for (int i = 0; i < 4; i++) foundations[i] = new List<Card>();
            NewGame();
            panel.SetActive(false);
        }

        private Image MakeSlot(float x, float yTop)
        {
            var img = MakePanel(slotLayer, new Color(1f, 1f, 1f, 0.16f), CardView.RoundedSprite);
            img.type = Image.Type.Sliced; img.raycastTarget = false;
            PlacePx(img.transform, x, yTop, CardW, CardH);
            return img;
        }
        private Button MakeSlotButton(float x, float yTop) { return MakeSlotButton(x, yTop, CardW, CardH); }
        private Button MakeSlotButton(float x, float yTop, float w, float h)
        {
            var go = new GameObject("SlotBtn"); go.transform.SetParent(slotLayer, false);
            var img = go.AddComponent<Image>(); img.color = new Color(0, 0, 0, 0);
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            PlacePx(go.transform, x, yTop, w, h);
            return b;
        }

        public void Show() { panel.SetActive(true); RefreshCoins(); SetStatus(""); }
        public void Hide() { panel.SetActive(false); }
        private void RefreshCoins() { if (coinsText != null) coinsText.text = CoinWallet.Balance.ToString("N0"); }
        private void SetStatus(string s) { if (statusText != null) statusText.text = s; }

        // ---------- game flow ----------
        public void NewGame()
        {
            var deck = Deck.Create(); Deck.Shuffle(deck, new System.Random());
            stock.Clear(); waste.Clear(); undoStack.Clear(); moves = 0; elapsed = 0; won = false;
            selKind = Sel.None;
            for (int c = 0; c < 7; c++)
            {
                tableau[c].Clear(); tableauUp[c].Clear();
                for (int r = 0; r <= c; r++)
                {
                    tableau[c].Add(deck[deck.Count - 1]); deck.RemoveAt(deck.Count - 1);
                    tableauUp[c].Add(r == c);
                }
            }
            for (int f = 0; f < 4; f++) foundations[f].Clear();
            stock.AddRange(deck);
            if (winPanel != null) winPanel.SetActive(false);
            HideHint();
            Rebuild();
        }

        private Snap TakeSnap()
        {
            var s = new Snap { stock = new List<Card>(stock), waste = new List<Card>(waste), moves = moves };
            for (int i = 0; i < 7; i++) { s.tab[i] = new List<Card>(tableau[i]); s.up[i] = new List<bool>(tableauUp[i]); }
            for (int i = 0; i < 4; i++) s.found[i] = new List<Card>(foundations[i]);
            return s;
        }
        private void RestoreSnap(Snap s)
        {
            stock = new List<Card>(s.stock); waste = new List<Card>(s.waste); moves = s.moves;
            for (int i = 0; i < 7; i++) { tableau[i] = new List<Card>(s.tab[i]); tableauUp[i] = new List<bool>(s.up[i]); }
            for (int i = 0; i < 4; i++) foundations[i] = new List<Card>(s.found[i]);
            selKind = Sel.None; won = false;
            if (winPanel != null) winPanel.SetActive(false);
        }
        public void Undo()
        {
            if (undoStack.Count == 0) { SetStatus(IsKh ? "គ្មានអ្វីត្រូវត្រឡប់ទេ" : "Nothing to undo"); return; }
            var s = undoStack[undoStack.Count - 1]; undoStack.RemoveAt(undoStack.Count - 1);
            RestoreSnap(s); SoundManager.Card(); Rebuild();
        }
        private void PushUndo() { undoStack.Add(TakeSnap()); if (undoStack.Count > 200) undoStack.RemoveAt(0); }

        private void DrawOrRecycle()
        {
            if (won) return;
            if (stock.Count > 0)
            {
                PushUndo();
                waste.Add(stock[stock.Count - 1]); stock.RemoveAt(stock.Count - 1);
                moves++; selKind = Sel.None; SoundManager.Card(); Rebuild();
            }
            else if (waste.Count > 0)
            {
                PushUndo();
                for (int i = waste.Count - 1; i >= 0; i--) stock.Add(waste[i]);
                waste.Clear(); moves++; selKind = Sel.None; SoundManager.Card(); Rebuild();
            }
        }

        private bool CanDropOnTableau(Card c, int col)
        {
            if (tableau[col].Count == 0) return KVal(c) == 13;
            var top = tableau[col][tableau[col].Count - 1];
            return top.IsRed != c.IsRed && KVal(top) == KVal(c) + 1;
        }
        private bool CanDropOnFoundation(Card c, int f)
        {
            if (foundations[f].Count == 0) return KVal(c) == 1;
            var top = foundations[f][foundations[f].Count - 1];
            return top.Suit == c.Suit && KVal(top) + 1 == KVal(c);
        }
        private List<Card> SelectedCards()
        {
            var list = new List<Card>();
            if (selKind == Sel.Waste && waste.Count > 0) list.Add(waste[waste.Count - 1]);
            else if (selKind == Sel.Foundation && foundations[selCol].Count > 0) list.Add(foundations[selCol][foundations[selCol].Count - 1]);
            else if (selKind == Sel.Tableau) for (int i = selIndex; i < tableau[selCol].Count; i++) list.Add(tableau[selCol][i]);
            return list;
        }
        private void RemoveSelection()
        {
            if (selKind == Sel.Waste) waste.RemoveAt(waste.Count - 1);
            else if (selKind == Sel.Foundation) foundations[selCol].RemoveAt(foundations[selCol].Count - 1);
            else if (selKind == Sel.Tableau)
            {
                tableau[selCol].RemoveRange(selIndex, tableau[selCol].Count - selIndex);
                tableauUp[selCol].RemoveRange(selIndex, tableauUp[selCol].Count - selIndex);
                if (tableau[selCol].Count > 0 && !tableauUp[selCol][tableauUp[selCol].Count - 1])
                    tableauUp[selCol][tableauUp[selCol].Count - 1] = true; // flip the exposed card
            }
        }
        private bool TryMoveSelectionToTableau(int col)
        {
            var cards = SelectedCards();
            if (cards.Count == 0 || selKind == Sel.Tableau && selCol == col) return false;
            if (!CanDropOnTableau(cards[0], col)) return false;
            PushUndo();
            var moving = new List<Card>(cards);
            RemoveSelection();
            foreach (var c in moving) { tableau[col].Add(c); tableauUp[col].Add(true); }
            moves++; selKind = Sel.None; SoundManager.Card(); Rebuild(); CheckWin();
            return true;
        }
        private bool TryMoveSelectionToFoundation(int f)
        {
            var cards = SelectedCards();
            if (cards.Count != 1 || selKind == Sel.Foundation && selCol == f) return false;
            if (!CanDropOnFoundation(cards[0], f)) return false;
            PushUndo();
            RemoveSelection();
            foundations[f].Add(cards[0]);
            moves++; selKind = Sel.None; SoundManager.Card(); Rebuild(); CheckWin();
            return true;
        }
        private bool TryAutoFoundation(Card c)
        {
            for (int f = 0; f < 4; f++) if (CanDropOnFoundation(c, f)) return TryMoveSelectionToFoundation(f);
            return false;
        }
        private void CheckWin()
        {
            if (won) return;
            for (int f = 0; f < 4; f++) if (foundations[f].Count != 13) return;
            won = true;
            CoinWallet.Add(100);
            RefreshCoins();
            if (winPanel != null) winPanel.SetActive(true);
        }

        // ---------- taps ----------
        private void OnCardTapped(SolView v)
        {
            if (won) return;
            if (!v.faceUp) { selKind = Sel.None; Rebuild(); return; }
            if (selKind != Sel.None)
            {
                // Tap the same card again -> try to send it to a foundation.
                if (v.col == selCol && v.idx == selIndex && (selKind == Sel.Tableau || selKind == Sel.Waste || selKind == Sel.Foundation))
                {
                    if (SelectedCards().Count == 1 && TryAutoFoundation(SelectedCards()[0])) return;
                    selKind = Sel.None; Rebuild(); return;
                }
                // Tap another tableau card -> try to drop the selection there.
                if (v.col >= 0 && selKind != Sel.Foundation)
                {
                    if (TryMoveSelectionToTableau(v.col)) return;
                }
                selKind = Sel.None;
            }
            // Select this card (tableau stack from idx, or the single waste/foundation card).
            if (v.col >= 100) { selKind = Sel.Waste; }
            else if (v.col >= 50) { selKind = Sel.Foundation; selCol = v.col - 50; }
            else { selKind = Sel.Tableau; selCol = v.col; selIndex = v.idx; }
            SoundManager.Card(); Rebuild();
        }
        private void OnFoundationSlot(int f)
        {
            if (won) return;
            if (selKind != Sel.None)
            {
                if (TryMoveSelectionToFoundation(f)) return;
                selKind = Sel.None; Rebuild();
            }
        }
        private void OnColumnTap(int col)
        {
            if (won) return;
            if (selKind != Sel.None) { if (TryMoveSelectionToTableau(col)) return; selKind = Sel.None; Rebuild(); }
        }

        // ---------- hint ----------
        private struct Move { public Sel src; public int col; public int idx; public bool toFound; public int dst; }
        private bool FindMove(out Move m)
        {
            m = new Move();
            // waste -> foundation
            if (waste.Count > 0)
            {
                var c = waste[waste.Count - 1];
                for (int f = 0; f < 4; f++) if (CanDropOnFoundation(c, f)) { m = new Move { src = Sel.Waste, toFound = true, dst = f }; return true; }
            }
            // tableau top -> foundation
            for (int c = 0; c < 7; c++)
            {
                if (tableau[c].Count == 0) continue;
                var card = tableau[c][tableau[c].Count - 1];
                if (!tableauUp[c][tableauUp[c].Count - 1]) continue;
                for (int f = 0; f < 4; f++) if (CanDropOnFoundation(card, f)) { m = new Move { src = Sel.Tableau, col = c, idx = tableau[c].Count - 1, toFound = true, dst = f }; return true; }
            }
            // waste -> tableau
            if (waste.Count > 0)
            {
                var c = waste[waste.Count - 1];
                for (int col = 0; col < 7; col++) if (CanDropOnTableau(c, col)) { m = new Move { src = Sel.Waste, toFound = false, dst = col }; return true; }
            }
            // tableau -> tableau (only if it flips a face-down card, or moves a King to an empty column)
            for (int c = 0; c < 7; c++)
            {
                for (int i = 0; i < tableau[c].Count; i++)
                {
                    if (!tableauUp[c][i]) continue;
                    var card = tableau[c][i];
                    bool reveals = i > 0 && !tableauUp[c][i - 1];
                    for (int col = 0; col < 7; col++)
                    {
                        if (col == c) continue;
                        if (!CanDropOnTableau(card, col)) continue;
                        if (reveals || (tableau[col].Count == 0 && KVal(card) == 13)) { m = new Move { src = Sel.Tableau, col = c, idx = i, toFound = false, dst = col }; return true; }
                    }
                }
            }
            return false;
        }
        public void ShowHint()
        {
            Move m;
            if (!FindMove(out m))
            {
                if (stock.Count > 0) { SetStatus(IsKh ? "ចុចលើបៀរ ដើម្បីចាប់បៀរថ្មី" : "Tap the stock to draw a card"); return; }
                SetStatus(IsKh ? "គ្មានចលនាទៀតទេ — ចាប់ផ្តើមហ្គេមថ្មី" : "No moves left - start a new game");
                return;
            }
            string name = CardName(m.src == Sel.Waste ? waste[waste.Count - 1] : tableau[m.col][m.idx]);
            string dst = m.toFound ? (IsKh ? "ទៅកន្លែងប្រមូល" : "to a foundation") : (IsKh ? "ទៅជួរទី " + (m.dst + 1) : "to column " + (m.dst + 1));
            SetStatus((IsKh ? "សាកល្បង៖ " : "Try: ") + name + " " + dst);
            Vector2 a, b;
            if (m.src == Sel.Waste) a = new Vector2(ColX(1), TopRowY);
            else a = new Vector2(ColX(m.col), TabTopY + TabOverlap(m.col) * m.idx);
            b = m.toFound ? new Vector2(ColX(3 + m.dst), TopRowY) : new Vector2(ColX(m.dst), TabTopY + TabOverlap(m.dst) * Math.Max(0, tableau[m.dst].Count - 1));
            ShowHintAt(a, b);
        }
        private string CardName(Card c) { return c.RankText + " of " + SuitName(c.Suit); }
        private void ShowHintAt(Vector2 a, Vector2 b)
        {
            HideHint();
            PlacePx(hintA.transform, a.x - 6, a.y - 6, CardW + 12, CardH + 12); hintA.gameObject.SetActive(true);
            PlacePx(hintB.transform, b.x - 6, b.y - 6, CardW + 12, CardH + 12); hintB.gameObject.SetActive(true);
            if (hintCo != null) StopCoroutine(hintCo);
            hintCo = StartCoroutine(HideHintCo());
        }
        private System.Collections.IEnumerator HideHintCo() { yield return new WaitForSeconds(2.5f); HideHint(); }
        private void HideHint() { if (hintCo != null) { StopCoroutine(hintCo); hintCo = null; } if (hintA != null) hintA.gameObject.SetActive(false); if (hintB != null) hintB.gameObject.SetActive(false); }

        // ---------- rendering ----------
        private float TabOverlap(int col)
        {
            int n = tableau[col].Count;
            if (n <= 1) return 30f;
            return Math.Min(30f, (TabBottomY - TabTopY - CardH) / (n - 1));
        }
        private void Rebuild()
        {
            foreach (Transform child in cardLayer) Destroy(child.gameObject);
            views.Clear();
            if (hintA != null) hintA.gameObject.SetActive(false);
            if (hintB != null) hintB.gameObject.SetActive(false);
            // stock pile (face-down) + count
            if (stock.Count > 0)
            {
                var back = MakePanel(cardLayer, Color.white, BackSprite());
                PlacePx(back.transform, ColX(0), TopRowY, CardW, CardH);
            }
            if (stockCountText != null) stockCountText.text = stock.Count > 0 ? stock.Count.ToString() : "";
            // waste top card
            if (waste.Count > 0) AddCardView(waste[waste.Count - 1], 100, -1, true, ColX(1), TopRowY);
            // foundations
            for (int f = 0; f < 4; f++)
                if (foundations[f].Count > 0) AddCardView(foundations[f][foundations[f].Count - 1], 50 + f, -1, true, ColX(3 + f), TopRowY);
            // tableau
            for (int c = 0; c < 7; c++)
            {
                float ov = TabOverlap(c);
                for (int i = 0; i < tableau[c].Count; i++)
                    AddCardView(tableau[c][i], c, i, tableauUp[c][i], ColX(c), TabTopY + ov * i);
            }
            if (movesText != null) movesText.text = (IsKh ? "ចលនា៖ " : "Moves: ") + moves + "    " + FormatTime(elapsed);
            if (undoBtn != null) undoBtn.interactable = undoStack.Count > 0;
        }
        private string FormatTime(float t) { int s = (int)t; return string.Format("{0}:{1:00}", s / 60, s % 60); }
        private void AddCardView(Card card, int col, int idx, bool faceUp, float x, float yTop)
        {
            var go = new GameObject("Card_" + card.ToString());
            go.transform.SetParent(cardLayer, false);
            var bg = go.AddComponent<Image>();
            bool selected = false;
            if (faceUp)
            {
                var face = CardView.FaceSprite(card);
                bg.sprite = face != null ? face : CardView.RoundedSprite;
                if (selKind == Sel.Tableau && col == selCol && idx >= selIndex) selected = true;
                if (selKind == Sel.Waste && col == 100) selected = true;
                if (selKind == Sel.Foundation && col == 50 + selCol) selected = true;
                bg.color = selected ? new Color(1f, 0.93f, 0.55f) : Color.white;
            }
            else bg.sprite = BackSprite();
            float lift = selected ? 14f : 0f;
            PlacePx(go.transform, x, yTop - lift, CardW, CardH);
            var v = new SolView { go = go, bg = bg, card = card, col = col, idx = idx, faceUp = faceUp };
            views.Add(v);
            var b = go.AddComponent<Button>(); b.targetGraphic = bg;
            b.onClick.AddListener(() => { if (Time.time - lastHandledTap < 0.5f) return; lastHandledTap = Time.time; OnCardTapped(v); });
        }

        // ---------- per-frame: timer + tap fallback (same safety net as UIManager) ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            if (!won)
            {
                elapsed += Time.deltaTime;
                timeAcc += Time.deltaTime;
                if (timeAcc > 0.5f) { timeAcc = 0; if (movesText != null) movesText.text = (IsKh ? "ចលនា៖ " : "Moves: ") + moves + "    " + FormatTime(elapsed); }
            }
            // The shared Settings panel sits above this panel: while it is
            // open, UIManager handles the taps (its Close button overlaps
            // this panel's EXIT button).
            if (UI != null && UI.IsSettingsOpen) return;
            Vector2 pos = Vector2.zero; bool pressed = false;
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) { pos = Input.GetTouch(0).position; pressed = true; }
            else if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; pressed = true; }
            if (!pressed) return;

            if (winPanel != null && winPanel.activeSelf)
            {
                if (Hit(winAgainBtn, pos)) { lastHandledTap = Time.time; winPanel.SetActive(false); NewGame(); }
                else if (Hit(winExitBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.ReturnToLobby(); }
                return;
            }
            if (Hit(exitBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.ReturnToLobby(); return; }
            if (Hit(settingsBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenSettings(); return; }
            if (Hit(undoBtn, pos)) { lastHandledTap = Time.time; Undo(); return; }
            if (Hit(hintBtn, pos)) { lastHandledTap = Time.time; ShowHint(); return; }
            if (Hit(newGameBtn, pos)) { lastHandledTap = Time.time; NewGame(); return; }
            if (Hit(stockBtn, pos)) { lastHandledTap = Time.time; DrawOrRecycle(); return; }
            // cards first (topmost wins), then foundation slots, then columns
            for (int i = views.Count - 1; i >= 0; i--)
            {
                var rt = views[i].go.GetComponent<RectTransform>();
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, pos, null)) { lastHandledTap = Time.time; OnCardTapped(views[i]); return; }
            }
            for (int f = 0; f < 4; f++) if (Hit(foundBtns[f], pos)) { lastHandledTap = Time.time; OnFoundationSlot(f); return; }
            for (int c = 0; c < 7; c++) if (Hit(colBtns[c], pos)) { lastHandledTap = Time.time; OnColumnTap(c); return; }
        }
        private bool Hit(Button b, Vector2 pos)
        {
            return b != null && b.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(b.GetComponent<RectTransform>(), pos, null);
        }
    }
}
