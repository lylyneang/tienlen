using System; using System.Collections.Generic;
using UnityEngine; using UnityEngine.UI;
using TienLen.Game;
namespace TienLen.UI
{
    // Dominoes (draw dominoes, double-6 set) vs 3 bots. Free play: no entry
    // fee, no coin selection — the win reward is still to be decided by the
    // user, so the shared results panel shows +0 for now.
    // Each player gets 5 tiles, 8 stay in the boneyard. The highest double
    // opens the chain. Match a tile to either end of the chain; if you have
    // no matching tile, DRAW from the boneyard; if it is empty, PASS.
    // First player out of tiles wins; if all 4 pass in a row the game is
    // blocked and the fewest pips in hand wins.
    // Tap a tile to pick it up, then tap the left or right end of the chain
    // to place it there. Tap the same tile again to auto-play it.
    public class Dominoes : MonoBehaviour
    {
        public UIManager UI;

        // ----- layout (pixels, 1920x1080 reference, origin top-left) -----
        private const float ChainY = 400f;
        private const float HandY = 950f;
        private const float HandTileW = 110f, HandTileH = 55f;

        // ----- state -----
        private class Tile { public int A, B; public int Pips { get { return A + B; } } public bool IsDouble { get { return A == B; } } }
        private class ChainTile { public Tile t; public bool flipped; }
        private readonly List<Tile>[] hands = new List<Tile>[4];
        private readonly List<Tile> boneyard = new List<Tile>();
        private readonly List<ChainTile> chain = new List<ChainTile>();
        private int currentPlayer; private int passCount; private int moves; private float elapsed;
        private bool gameOver; private int selIndex = -1; private float botTimer;
        private readonly string[] botNames = { "You", "Bot 1", "Bot 2", "Bot 3" };

        // ----- UI -----
        private GameObject panel;
        private Transform cardLayer;
        private Text statusText, movesText, coinsText;
        private Button passBtn, drawBtn, sortBtn, exitBtn, settingsBtn;
        private Button profileBtn, coinsBtn; private Image profileAvatarImg, profileFrameImg;
        private Button leftEndBtn, rightEndBtn;
        private readonly Text[] botNameTexts = new Text[3];
        private readonly Text[] botCountTexts = new Text[3];
        private Text boneyardText;
        private readonly List<DomView> views = new List<DomView>();
        private float lastHandledTap = -10f;
        private float timeAcc;
        private bool IsKh { get { return PlayerPrefs.GetInt("tienlen_lang", 0) == 1; } }
        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        private class DomView { public GameObject go; public Image bg; public int handIndex; public bool isChain; public int chainIndex; }
        private int LeftEnd { get { var c = chain[0]; return c.flipped ? c.t.B : c.t.A; } }
        private int RightEnd { get { var c = chain[chain.Count - 1]; return c.flipped ? c.t.A : c.t.B; } }

        private static Font khFont;
        private static Font KhFont { get { if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular"); return khFont; } }
        private Font UiFont { get { return IsKh && KhFont != null ? KhFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } }

        // ---------- small helpers (same patterns as UIManager) ----------
        private static Sprite LoadSprite(string folder, string name)
        {
            var tex = Resources.Load<Texture2D>(folder + "/" + name);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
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

        // ---------- domino tile sprites (drawn in code, cached) ----------
        private static readonly Dictionary<string, Sprite> tileSprites = new Dictionary<string, Sprite>();
        private static Sprite TileSprite(int a, int b)
        {
            string key = a + "-" + b;
            Sprite sp;
            if (tileSprites.TryGetValue(key, out sp)) return sp;
            int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            Color32 ivory = new Color32(240, 235, 220, 255), pip = new Color32(40, 35, 30, 255), line = new Color32(120, 110, 95, 255);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                bool corner = (x < 10 && y < 10 && (x - 10) * (x - 10) + (y - 10) * (y - 10) > 100)
                    || (x >= w - 10 && y < 10 && (x - (w - 11)) * (x - (w - 11)) + (y - 10) * (y - 10) > 100)
                    || (x < 10 && y >= h - 10 && (x - 10) * (x - 10) + (y - (h - 11)) * (y - (h - 11)) > 100)
                    || (x >= w - 10 && y >= h - 10 && (x - (w - 11)) * (x - (w - 11)) + (y - (h - 11)) * (y - (h - 11)) > 100);
                if (corner) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                if (x >= 63 && x <= 64 && y >= 6 && y < h - 6) { px[y * w + x] = line; continue; }
                px[y * w + x] = ivory;
            }
            DrawPips(px, w, h, a, 32, pip);
            DrawPips(px, w, h, b, 96, pip);
            tex.SetPixels32(px); tex.Apply();
            sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            tileSprites[key] = sp;
            return sp;
        }
        private static void DrawPips(Color32[] px, int w, int h, int v, int cx, Color32 pip)
        {
            // Pip positions on a 3x3 grid inside one half (centres 16/32/48).
            int n = 0;
            int[] xs = new int[6]; int[] ys = new int[6];
            switch (v)
            {
                case 1: xs[0] = 1; ys[0] = 1; n = 1; break;
                case 2: xs[0] = 0; ys[0] = 0; xs[1] = 2; ys[1] = 2; n = 2; break;
                case 3: xs[0] = 0; ys[0] = 0; xs[1] = 1; ys[1] = 1; xs[2] = 2; ys[2] = 2; n = 3; break;
                case 4: xs[0] = 0; ys[0] = 0; xs[1] = 2; ys[1] = 0; xs[2] = 0; ys[2] = 2; xs[3] = 2; ys[3] = 2; n = 4; break;
                case 5: xs[0] = 0; ys[0] = 0; xs[1] = 2; ys[1] = 0; xs[2] = 1; ys[2] = 1; xs[3] = 0; ys[3] = 2; xs[4] = 2; ys[4] = 2; n = 5; break;
                case 6: xs[0] = 0; ys[0] = 0; xs[1] = 0; ys[1] = 1; xs[2] = 0; ys[2] = 2; xs[3] = 2; ys[3] = 0; xs[4] = 2; ys[4] = 1; xs[5] = 2; ys[5] = 2; n = 6; break;
            }
            for (int i = 0; i < n; i++)
            {
                int pcx = cx + (xs[i] - 1) * 18, pcy = 32 + (ys[i] - 1) * 16;
                for (int y = pcy - 7; y <= pcy + 7; y++) for (int x = pcx - 7; x <= pcx + 7; x++)
                {
                    if (x < 0 || x >= w || y < 0 || y >= h) continue;
                    if ((x - pcx) * (x - pcx) + (y - pcy) * (y - pcy) <= 49) px[y * w + x] = pip;
                }
            }
        }
        private static Sprite backSprite;
        private static Sprite BackSprite()
        {
            if (backSprite != null) return backSprite;
            int w = 64, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            Color32 navy = new Color32(22, 53, 122, 255), edge = new Color32(240, 244, 255, 255), dia = new Color32(127, 168, 224, 255);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                bool border = x < 3 || x >= w - 3 || y < 3 || y >= h - 3;
                float du = Mathf.Abs(x - w / 2f) / 14f, dv = Mathf.Abs(y - h / 2f) / 9f;
                px[y * w + x] = border ? edge : (du + dv <= 1f ? dia : navy);
            }
            tex.SetPixels32(px); tex.Apply();
            backSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return backSprite;
        }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            panel = new GameObject("DominoesPanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = LoadSprite("Art", "wood"); bg.sprite = wood; bg.color = Color.white;
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;

            // Top bar: title, moves/time, profile avatar, coins, settings, EXIT
            var title = MakeText(panel.transform, "DOMINOES", 40, TextAnchor.MiddleLeft); title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30, 12, 420, 70);
            if (IsKh)
            {
                var sp = LabelSprite("dominoes");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(panel.transform, Color.white, sp); ti.preserveAspect = true; ti.raycastTarget = false;
                    PlacePx(ti.transform, 30, 18, 260, 60);
                }
            }
            movesText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); PlacePx(movesText.transform, 700, 18, 520, 60);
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

            // Action row: PASS / DRAW / SORT + status message
            passBtn = MakeButton(panel.transform, "pass", "PASS", 30, 100, 170, 56, 20, new Color(0.25f, 0.3f, 0.4f));
            passBtn.onClick.AddListener(OnPass);
            drawBtn = MakeButton(panel.transform, "drawbtn", "DRAW", 215, 100, 170, 56, 20, new Color(0.1f, 0.5f, 0.22f));
            drawBtn.onClick.AddListener(OnDraw);
            sortBtn = MakeButton(panel.transform, "sortbtn", "SORT", 400, 100, 170, 56, 20, new Color(0.85f, 0.6f, 0.05f));
            sortBtn.onClick.AddListener(OnSort);
            statusText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f); PlacePx(statusText.transform, 660, 105, 1240, 50);

            // Bot areas (name + face-down tile + count)
            string[] botLabels = { "Bot 1", "Bot 2", "Bot 3" };
            float[] bx = { 40f, 800f, 1690f }; float[] by = { 300f, 150f, 300f };
            for (int i = 0; i < 3; i++)
            {
                botNameTexts[i] = MakeText(panel.transform, botLabels[i], 22, TextAnchor.MiddleCenter); botNameTexts[i].fontStyle = FontStyle.Bold;
                PlacePx(botNameTexts[i].transform, bx[i], by[i], 200, 40);
                var back = MakePanel(panel.transform, Color.white, BackSprite()); back.preserveAspect = true; back.raycastTarget = false;
                PlacePx(back.transform, bx[i] + 55, by[i] + 50, 90, 45);
                botCountTexts[i] = MakeText(panel.transform, "", 20, TextAnchor.MiddleCenter);
                PlacePx(botCountTexts[i].transform, bx[i], by[i] + 100, 200, 40);
            }
            // Boneyard pile (face-down tile + count)
            var boneBack = MakePanel(panel.transform, Color.white, BackSprite()); boneBack.preserveAspect = true; boneBack.raycastTarget = false;
            PlacePx(boneBack.transform, 170, 505, 90, 45);
            boneyardText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft);
            PlacePx(boneyardText.transform, 270, 505, 200, 45);

            // Cards layer (chain + hand, rebuilt every move)
            var cl = new GameObject("Cards"); cl.transform.SetParent(panel.transform, false); cardLayer = cl.transform;
            var clrt = cl.AddComponent<RectTransform>(); clrt.anchorMin = Vector2.zero; clrt.anchorMax = Vector2.one; clrt.offsetMin = Vector2.zero; clrt.offsetMax = Vector2.zero;
            // End zones (invisible tap targets over the two ends of the chain)
            leftEndBtn = MakeEndButton(); rightEndBtn = MakeEndButton();

            for (int i = 0; i < 4; i++) hands[i] = new List<Tile>();
            NewGame();
            panel.SetActive(false);
        }
        private Button MakeEndButton()
        {
            // Parented to the panel (NOT the card layer — Rebuild destroys
            // everything in the card layer every move).
            var go = new GameObject("EndBtn"); go.transform.SetParent(panel.transform, false);
            var img = go.AddComponent<Image>(); img.color = new Color(0, 0, 0, 0);
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            go.SetActive(false);
            return b;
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
        private string FormatTime(float t) { int s = (int)t; return string.Format("{0}:{1:00}", s / 60, s % 60); }

        // ---------- game flow ----------
        public void NewGame()
        {
            var all = new List<Tile>();
            for (int a = 0; a <= 6; a++) for (int b = a; b <= 6; b++) all.Add(new Tile { A = a, B = b });
            var rnd = new System.Random();
            for (int i = all.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); var tmp = all[i]; all[i] = all[j]; all[j] = tmp; }
            for (int p = 0; p < 4; p++) { hands[p].Clear(); for (int k = 0; k < 5; k++) hands[p].Add(all[p * 5 + k]); }
            boneyard.Clear(); for (int k = 20; k < 28; k++) boneyard.Add(all[k]);
            chain.Clear(); passCount = 0; moves = 0; elapsed = 0; gameOver = false; selIndex = -1;
            // Highest double opens; if nobody has one, the highest-pip tile.
            int starter = 0; Tile first = null;
            for (int d = 6; d >= 0 && first == null; d--)
                for (int p = 0; p < 4; p++)
                    foreach (var t in hands[p]) if (t.IsDouble && t.A == d) { starter = p; first = t; break; }
            if (first == null)
            {
                int best = -1, bestMax = -1;
                for (int p = 0; p < 4; p++) foreach (var t in hands[p])
                    if (t.Pips > best || (t.Pips == best && t.B > bestMax)) { best = t.Pips; bestMax = t.B; starter = p; first = t; }
            }
            hands[starter].Remove(first);
            chain.Add(new ChainTile { t = first, flipped = false });
            SetStatus(starter == 0 ? (IsKh ? "អ្នកចាប់ផ្តើមជាមួយ " : "You start with ") + first.A + "|" + first.B : botNames[starter] + (IsKh ? " ចាប់ផ្តើមជាមួយ " : " starts with ") + first.A + "|" + first.B);
            currentPlayer = (starter + 1) % 4;
            if (currentPlayer != 0) botTimer = 1.0f;
            else SetStatus((IsKh ? "វេនរបស់អ្នក — " : "Your turn — ") + botNames[starter] + (IsKh ? " ចាប់ផ្តើមជាមួយ " : " started with ") + first.A + "|" + first.B);
            if (UI != null) UI.HideMiniGameResult();
            Rebuild();
        }
        private bool CanPlayOn(Tile t, bool onRight)
        {
            if (chain.Count == 0) return true;
            int end = onRight ? RightEnd : LeftEnd;
            return t.A == end || t.B == end;
        }
        private bool HasPlayable(int p)
        {
            foreach (var t in hands[p]) if (CanPlayOn(t, false) || CanPlayOn(t, true)) return true;
            return false;
        }
        private int BestPlayableIndex(int p)
        {
            int best = -1, bestPips = -1, bestMax = -1;
            for (int i = 0; i < hands[p].Count; i++)
            {
                var t = hands[p][i];
                if (!CanPlayOn(t, false) && !CanPlayOn(t, true)) continue;
                if (t.Pips > bestPips || (t.Pips == bestPips && t.B > bestMax)) { best = i; bestPips = t.Pips; bestMax = t.B; }
            }
            return best;
        }
        // Plays a tile from a hand onto the chain. Returns true if the game ended.
        private bool PlayTile(int p, int handIndex, bool onRight)
        {
            var t = hands[p][handIndex];
            hands[p].RemoveAt(handIndex);
            // Left end: the matching pip must be on the tile's right side.
            // Right end: the matching pip must be on the tile's left side.
            bool flipped = onRight ? (t.B == RightEnd) : (t.A == LeftEnd);
            var ct = new ChainTile { t = t, flipped = flipped };
            if (onRight) chain.Add(ct); else chain.Insert(0, ct);
            moves++; passCount = 0; selIndex = -1;
            SoundManager.Card();
            Rebuild();
            if (hands[p].Count == 0) { EndGame(p); return true; }
            return false;
        }
        private void AdvanceTurn()
        {
            currentPlayer = (currentPlayer + 1) % 4;
            if (currentPlayer == 0) SetStatus(IsKh ? "វេនរបស់អ្នក" : "Your turn");
            else { botTimer = 0.9f; SetStatus(botNames[currentPlayer] + (IsKh ? " កំពុងលេង..." : " is thinking...")); }
            Rebuild();
        }
        private void EndGame(int winner)
        {
            gameOver = true;
            SetStatus(winner == 0 ? (IsKh ? "អ្នកឈ្នះ!" : "You win!") : botNames[winner] + (IsKh ? " ឈ្នះ" : " wins"));
            if (UI != null) UI.ShowMiniGameResult(winner == 0, 0);
        }
        private void EndBlocked()
        {
            int winner = 0, fewestPips = int.MaxValue, fewestTiles = int.MaxValue;
            for (int p = 0; p < 4; p++)
            {
                int pips = 0; foreach (var t in hands[p]) pips += t.Pips;
                if (pips < fewestPips || (pips == fewestPips && hands[p].Count < fewestTiles)) { winner = p; fewestPips = pips; fewestTiles = hands[p].Count; }
            }
            SetStatus(winner == 0
                ? (IsKh ? "គ្មានអ្នកណាលេងបាន — អ្នកឈ្នះដោយបៀរតិចបំផុត" : "Blocked — you win with the fewest pips")
                : (IsKh ? "គ្មានអ្នកណាលេងបាន — " + botNames[winner] + " ឈ្នះដោយបៀរតិចបំផុត" : "Blocked — " + botNames[winner] + " wins with the fewest pips"));
            EndGame(winner);
        }
        private void BotTurn()
        {
            if (gameOver || currentPlayer == 0) return;
            int p = currentPlayer;
            while (!HasPlayable(p) && boneyard.Count > 0)
            {
                hands[p].Add(boneyard[boneyard.Count - 1]); boneyard.RemoveAt(boneyard.Count - 1);
            }
            int idx = BestPlayableIndex(p);
            if (idx >= 0)
            {
                var t = hands[p][idx];
                bool onRight = CanPlayOn(t, true) && !CanPlayOn(t, false);
                if (PlayTile(p, idx, onRight)) return;
                AdvanceTurn();
            }
            else
            {
                passCount++;
                SetStatus(botNames[p] + (IsKh ? " រំលង" : " passes"));
                SoundManager.Card();
                Rebuild();
                if (passCount >= 4) { EndBlocked(); return; }
                AdvanceTurn();
            }
        }

        // ---------- human actions ----------
        private void OnHandTileTapped(int i)
        {
            if (gameOver || currentPlayer != 0) return;
            if (selIndex == i)
            {
                // Tap again: auto-play if it matches an end.
                var t = hands[0][i];
                if (CanPlayOn(t, false)) { if (PlayTile(0, i, false)) return; AdvanceTurn(); }
                else if (CanPlayOn(t, true)) { if (PlayTile(0, i, true)) return; AdvanceTurn(); }
                else SetStatus(IsKh ? "បៀរនេះមិនត្រូវនឹងចុងណាមួយទេ" : "That tile doesn't match either end");
                return;
            }
            selIndex = i;
            SoundManager.Card(); Rebuild();
            SetStatus(IsKh ? "ចុចលើចុងខាងឆ្វេង ឬខាងស្តាំនៃខ្សែបៀរ" : "Tap the left or right end of the chain to place it");
        }
        private void TryPlaySelected(bool onRight)
        {
            if (gameOver || currentPlayer != 0 || selIndex < 0 || selIndex >= hands[0].Count) return;
            var t = hands[0][selIndex];
            if (!CanPlayOn(t, onRight)) { SetStatus(IsKh ? "មិនត្រូវនឹងចុងនេះទេ" : "Doesn't match that end"); return; }
            if (PlayTile(0, selIndex, onRight)) return;
            AdvanceTurn();
        }
        private void OnPass()
        {
            if (gameOver || currentPlayer != 0) return;
            if (HasPlayable(0)) { SetStatus(IsKh ? "អ្នកមានបៀរដែលលេងបាន — មិនបាច់រំលងទេ" : "You have a tile you can play — no need to pass"); return; }
            if (boneyard.Count > 0) { SetStatus(IsKh ? "ចាប់បៀរពីគំនរបៀរសិន" : "Draw a tile from the boneyard first"); return; }
            passCount++;
            SetStatus(IsKh ? "អ្នករំលង" : "You pass");
            SoundManager.Card(); Rebuild();
            if (passCount >= 4) { EndBlocked(); return; }
            AdvanceTurn();
        }
        private void OnDraw()
        {
            if (gameOver || currentPlayer != 0) return;
            if (HasPlayable(0)) { SetStatus(IsKh ? "អ្នកមានបៀរដែលលេងបាន — មិនបាច់ចាប់ទេ" : "You have a tile you can play — no need to draw"); return; }
            if (boneyard.Count == 0) { SetStatus(IsKh ? "គំនរបៀរអស់ហើយ" : "The boneyard is empty"); return; }
            hands[0].Add(boneyard[boneyard.Count - 1]); boneyard.RemoveAt(boneyard.Count - 1);
            moves++; SoundManager.Card(); Rebuild();
            if (HasPlayable(0)) SetStatus(IsKh ? "អ្នកចាប់បានបៀរដែលលេងបាន!" : "You drew a tile you can play!");
            else if (boneyard.Count == 0) SetStatus(IsKh ? "គ្មានចលនា — ចុច PASS" : "No moves — tap PASS");
            else SetStatus(IsKh ? "ចាប់បានមួយ — ចាប់ទៀត ឬរំលង" : "Drew one — draw again or pass");
        }
        private void OnSort()
        {
            if (gameOver) return;
            hands[0].Sort((x, y) => { int c = y.Pips.CompareTo(x.Pips); return c != 0 ? c : y.B.CompareTo(x.B); });
            selIndex = -1; SoundManager.Click(); Rebuild();
        }

        // ---------- rendering ----------
        private void Rebuild()
        {
            foreach (Transform child in cardLayer) Destroy(child.gameObject);
            views.Clear();
            if (leftEndBtn != null) leftEndBtn.gameObject.SetActive(false);
            if (rightEndBtn != null) rightEndBtn.gameObject.SetActive(false);
            // Chain: one centred row, tiles shrink as the chain grows.
            if (chain.Count > 0)
            {
                float tw = Mathf.Min(120f, 1780f / chain.Count);
                float th = tw * 0.5f;
                float totalW = chain.Count * tw + (chain.Count - 1) * 6f;
                float x = (1920f - totalW) / 2f;
                for (int i = 0; i < chain.Count; i++)
                {
                    var ct = chain[i];
                    var go = new GameObject("Chain_" + i);
                    go.transform.SetParent(cardLayer, false);
                    var bg = go.AddComponent<Image>();
                    bg.sprite = TileSprite(ct.flipped ? ct.t.B : ct.t.A, ct.flipped ? ct.t.A : ct.t.B);
                    PlacePx(go.transform, x, ChainY, tw, th);
                    views.Add(new DomView { go = go, bg = bg, isChain = true, chainIndex = i });
                    x += tw + 6f;
                }
                // End zones: invisible tap targets over the two ends.
                if (leftEndBtn != null)
                {
                    leftEndBtn.gameObject.SetActive(true);
                    PlacePx(leftEndBtn.transform, (1920f - totalW) / 2f - 8f, ChainY - 8f, tw + 16f, th + 16f);
                    leftEndBtn.transform.SetAsLastSibling();
                }
                if (rightEndBtn != null)
                {
                    rightEndBtn.gameObject.SetActive(true);
                    PlacePx(rightEndBtn.transform, (1920f + totalW) / 2f - tw - 8f, ChainY - 8f, tw + 16f, th + 16f);
                    rightEndBtn.transform.SetAsLastSibling();
                }
            }
            // Human hand (bottom, centred).
            int n = hands[0].Count;
            float hw = n * HandTileW + (n - 1) * 8f;
            float hx = (1920f - hw) / 2f;
            for (int i = 0; i < n; i++)
            {
                var t = hands[0][i];
                var go = new GameObject("Hand_" + i);
                go.transform.SetParent(cardLayer, false);
                var bg = go.AddComponent<Image>();
                bg.sprite = TileSprite(t.A, t.B);
                bool selected = i == selIndex;
                bg.color = selected ? new Color(1f, 0.93f, 0.55f) : Color.white;
                float lift = selected ? 12f : 0f;
                PlacePx(go.transform, hx, HandY - lift, HandTileW, HandTileH);
                var b = go.AddComponent<Button>(); b.targetGraphic = bg;
                int idx = i;
                b.onClick.AddListener(() => { if (Time.time - lastHandledTap < 0.5f) return; lastHandledTap = Time.time; OnHandTileTapped(idx); });
                views.Add(new DomView { go = go, bg = bg, handIndex = i });
                hx += HandTileW + 8f;
            }
            // Bot names / counts / turn highlight.
            for (int b = 0; b < 3; b++)
            {
                if (botNameTexts[b] != null) botNameTexts[b].color = (currentPlayer == b + 1 && !gameOver) ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (botCountTexts[b] != null) botCountTexts[b].text = hands[b + 1].Count + (IsKh ? " បៀរ" : " tiles");
            }
            if (boneyardText != null) boneyardText.text = (IsKh ? "គំនរបៀរ ×" : "Boneyard ×") + boneyard.Count;
            if (movesText != null) movesText.text = (IsKh ? "ចលនា៖ " : "Moves: ") + moves + "    " + FormatTime(elapsed);
            if (passBtn != null) passBtn.interactable = !gameOver && currentPlayer == 0 && !HasPlayable(0) && boneyard.Count == 0;
            if (drawBtn != null) drawBtn.interactable = !gameOver && currentPlayer == 0 && !HasPlayable(0) && boneyard.Count > 0;
        }

        // ---------- per-frame: timer, bot turns + tap fallback ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            if (!gameOver)
            {
                elapsed += Time.deltaTime;
                timeAcc += Time.deltaTime;
                if (timeAcc > 0.5f) { timeAcc = 0; if (movesText != null) movesText.text = (IsKh ? "ចលនា៖ " : "Moves: ") + moves + "    " + FormatTime(elapsed); }
                if (currentPlayer != 0)
                {
                    botTimer -= Time.deltaTime;
                    if (botTimer <= 0f) BotTurn();
                }
            }
            // A shared panel above this one handles its own taps.
            if (UI != null && UI.IsOverlayOpen) return;
            Vector2 pos = Vector2.zero; bool pressed = false;
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) { pos = Input.GetTouch(0).position; pressed = true; }
            else if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; pressed = true; }
            if (!pressed) return;

            if (Hit(profileBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenProfile(); return; }
            if (Hit(coinsBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenGetCoins(); return; }
            if (Hit(exitBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.ReturnToLobby(); return; }
            if (Hit(settingsBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenSettings(); return; }
            if (Hit(passBtn, pos)) { lastHandledTap = Time.time; OnPass(); return; }
            if (Hit(drawBtn, pos)) { lastHandledTap = Time.time; OnDraw(); return; }
            if (Hit(sortBtn, pos)) { lastHandledTap = Time.time; OnSort(); return; }
            if (selIndex >= 0)
            {
                if (Hit(leftEndBtn, pos)) { lastHandledTap = Time.time; TryPlaySelected(false); return; }
                if (Hit(rightEndBtn, pos)) { lastHandledTap = Time.time; TryPlaySelected(true); return; }
            }
            // Hand tiles first (topmost wins).
            for (int i = views.Count - 1; i >= 0; i--)
            {
                if (views[i].isChain) continue;
                var rt = views[i].go.GetComponent<RectTransform>();
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, pos, null)) { lastHandledTap = Time.time; OnHandTileTapped(views[i].handIndex); return; }
            }
        }
        private bool Hit(Button b, Vector2 pos)
        {
            return b != null && b.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(b.GetComponent<RectTransform>(), pos, null);
        }
    }
}
