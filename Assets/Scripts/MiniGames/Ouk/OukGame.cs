using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TienLen.Core;
using TienLen.Game;
using TienLen.UI;

namespace TienLen.MiniGames.Ouk
{
    // ------------------------------------------------------------------
    // Khmer Chess (Ouk Chatrang) vs a bot — playable mini-game module.
    //
    // Standalone module: builds its whole UI in code (landscape
    // 1920x1080), needs no external assets. Wiring: the parent creates
    // a GameObject, adds this component, sets UI (optional — the game
    // also works standalone with its own results panel), then calls
    // Build(canvas). Open with Show(), close with Hide().
    //
    //   UI != null : Settings/Profile/GetCoins open the shared panels,
    //                EXIT returns to the lobby, results use the shared
    //                mini-game results panel (ShowMiniGameResult).
    //   UI == null : those buttons fall back to local behaviour and
    //                results use the built-in overlay (PLAY AGAIN /
    //                LOBBY) below.
    //
    // Free play: no coin selection, no entry fee. Coins are VIRTUAL
    // only — winning a mini-game pays +0 for now, the balance is only
    // displayed. Do not touch ProjectSettings (activeInputHandler 0).
    // ------------------------------------------------------------------
    public class OukGame : MonoBehaviour
    {
        public UIManager UI;

        // Board geometry is computed from the real canvas size at Build
        // time: on wider-than-16:9 screens the canvas is shorter than
        // 1080, so a fixed 880 px board would run off the bottom. SQ is
        // clamped to 84..108 and the board + side panel are centred.
        private int SQ = 84, BX = 80;
        private const int BY = 170;
        private const int SidePanelW = 840;
        private float roomW = 1920f, roomH = 1080f, ox;
        private int panelX;
        // Refs re-placed by LayoutBoard() when the canvas size changes.
        private Image boardRim;
        private Transform sideFrameRt, sideBgRt, sideTitleRt, capturedRt, movesRt;
        private float lastLayoutW = -1f, lastLayoutH = -1f;

        private readonly OukBoard board = new OukBoard();
        private bool gameOver;
        private float botTimer = -1f, hintTimer;
        private int sel = -1;
        private readonly List<int> selMoves = new List<int>();
        private int hintFrom = -1, hintTo = -1;
        private readonly List<OukMove> history = new List<OukMove>();
        private readonly List<int> capByWhite = new List<int>();
        private readonly List<int> capByBlack = new List<int>();
        private int moveCount;
        private bool infoShown;

        // Match set (1/3/5 games): length picked in the info panel, remembered per game.
        private int matchLen = 1;
        private readonly Button[] matchLenBtns = new Button[3];
        private static readonly int[] matchLenVals = { 1, 3, 5 };

        private GameObject panel;
        private Transform boardLayer, pieceLayer;
        private Image[] squares = new Image[64];
        private Image selFrame, hintFromFrame, hintToFrame;
        private Image[] destDots = new Image[64];
        private Text statusText, turnText, movesText, coinsText, capturedText, tallyText;
        private Button undoBtn, hintBtn, resignBtn, exitBtn, settingsBtn;
        private Button profileBtn, coinsBtn;
        private Image profileAvatarImg, profileFrameImg;
        private GameObject infoPanel, resultPanel;
        private Text resultTitleText, resultSubText;
        private float lastHandledTap = -10f;

        private bool IsKh { get { return Lang.IsKh; } }
        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        private static Font khFont;
        private static Font KhFont
        {
            get
            {
                if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular");
                return khFont;
            }
        }
        private Font UiFont { get { return Lang.CurrentFont; } }

        // ---- Procedural piece glyphs (K Q R N B P), drawn white and
        // tinted by Image.color — same supersampled approach as
        // CardView.SuitSprite. Coordinates are u,v in 0..1, v UP.
        private static readonly Sprite[] pieceSprites = new Sprite[7];
        private static Sprite PieceSprite(int type)
        {
            if (type < 1 || type > 6) return null;
            if (pieceSprites[type] != null) return pieceSprites[type];
            const int S = 144, SS = 3;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < SS; sy++) for (int sx = 0; sx < SS; sx++)
                {
                    float u = (x + (sx + 0.5f) / SS) / S;
                    float v = (y + (sy + 0.5f) / SS) / S; // 0..1 bottom to top
                    if (InsidePiece(type, u, v)) hits++;
                }
                byte a = (byte)(255 * hits / (SS * SS));
                px[y * S + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px); tex.Apply();
            pieceSprites[type] = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            return pieceSprites[type];
        }
        private static bool InPCircle(float u, float v, float cu, float cv, float r) { float du = u - cu, dv = v - cv; return du * du + dv * dv <= r * r; }
        private static bool InPRect(float u, float v, float x0, float y0, float x1, float y1) { return u >= x0 && u <= x1 && v >= y0 && v <= y1; }
        private static bool InPPoly(float u, float v, float[] xs, float[] ys)
        {
            bool inside = false; int n = xs.Length, j = n - 1;
            for (int i = 0; i < n; i++)
            {
                float xi = xs[i], yi = ys[i], xj = xs[j], yj = ys[j];
                if ((yi > v) != (yj > v) && u < (xj - xi) * (v - yi) / (yj - yi) + xi) inside = !inside;
                j = i;
            }
            return inside;
        }
        private static bool InPBase(float u, float v) { return InPRect(u, v, 0.22f, 0.04f, 0.78f, 0.12f); }
        private static bool InsidePiece(int type, float u, float v)
        {
            if (InPBase(u, v)) return true;
            switch (type)
            {
                case OukBoard.P: // pawn: round head + collar + trapezoid body
                    return InPCircle(u, v, 0.50f, 0.74f, 0.13f)
                        || InPRect(u, v, 0.38f, 0.56f, 0.62f, 0.62f)
                        || InPPoly(u, v, new float[] { 0.34f, 0.66f, 0.74f, 0.26f }, new float[] { 0.56f, 0.56f, 0.12f, 0.12f });
                case OukBoard.R: // rook: battlement + body
                    return InPRect(u, v, 0.28f, 0.64f, 0.40f, 0.80f)
                        || InPRect(u, v, 0.44f, 0.64f, 0.56f, 0.80f)
                        || InPRect(u, v, 0.60f, 0.64f, 0.72f, 0.80f)
                        || InPRect(u, v, 0.28f, 0.12f, 0.72f, 0.66f);
                case OukBoard.N: // knight: horse head — slanted neck, round head, muzzle, ears, mane
                    return InPPoly(u, v, new float[] { 0.30f, 0.66f, 0.62f, 0.40f }, new float[] { 0.12f, 0.12f, 0.55f, 0.62f })
                        || InPCircle(u, v, 0.42f, 0.68f, 0.15f)
                        || InPPoly(u, v, new float[] { 0.28f, 0.48f, 0.40f }, new float[] { 0.60f, 0.72f, 0.50f })
                        || InPPoly(u, v, new float[] { 0.44f, 0.50f, 0.56f }, new float[] { 0.76f, 0.94f, 0.76f })
                        || InPPoly(u, v, new float[] { 0.54f, 0.62f, 0.64f }, new float[] { 0.78f, 0.92f, 0.76f })
                        || InPPoly(u, v, new float[] { 0.58f, 0.68f, 0.62f }, new float[] { 0.55f, 0.60f, 0.28f });
                case OukBoard.B: // bishop: mitre + ball + collar + body
                    return InPCircle(u, v, 0.50f, 0.90f, 0.055f)
                        || InPPoly(u, v, new float[] { 0.50f, 0.66f, 0.60f, 0.40f, 0.34f }, new float[] { 0.88f, 0.58f, 0.46f, 0.46f, 0.58f })
                        || InPRect(u, v, 0.36f, 0.38f, 0.64f, 0.46f)
                        || InPPoly(u, v, new float[] { 0.36f, 0.64f, 0.72f, 0.28f }, new float[] { 0.38f, 0.38f, 0.12f, 0.12f });
                case OukBoard.Q: // queen: coronet with 3 balls + body
                    return InPPoly(u, v, new float[] { 0.28f, 0.24f, 0.35f, 0.50f, 0.65f, 0.76f, 0.72f }, new float[] { 0.40f, 0.74f, 0.60f, 0.82f, 0.60f, 0.74f, 0.40f })
                        || InPCircle(u, v, 0.24f, 0.78f, 0.05f) || InPCircle(u, v, 0.50f, 0.86f, 0.05f) || InPCircle(u, v, 0.76f, 0.78f, 0.05f)
                        || InPPoly(u, v, new float[] { 0.32f, 0.68f, 0.74f, 0.26f }, new float[] { 0.40f, 0.40f, 0.12f, 0.12f });
                default: // king: crown + cross + body
                    return InPPoly(u, v, new float[] { 0.30f, 0.28f, 0.50f, 0.72f, 0.70f }, new float[] { 0.42f, 0.68f, 0.56f, 0.68f, 0.42f })
                        || InPRect(u, v, 0.47f, 0.68f, 0.53f, 0.90f) || InPRect(u, v, 0.40f, 0.76f, 0.60f, 0.82f)
                        || InPPoly(u, v, new float[] { 0.32f, 0.68f, 0.74f, 0.26f }, new float[] { 0.42f, 0.42f, 0.12f, 0.12f });
            }
        }

        private static Sprite LabelSprite(string key)
        {
            var tex = Resources.Load<Texture2D>("Labels/kh_" + key);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }

        private Text MakeText(Transform parent, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>(); t.raycastTarget = false; t.font = UiFont;
            t.text = Lang.Tr(text); t.fontSize = size; t.alignment = anchor; t.color = Color.white; go.AddComponent<LabelOverlay>(); return t; // v19 label images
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
            var img = go.AddComponent<Image>(); Color ic; img.sprite = CardView.ButtonSpriteFor(color, out ic); img.color = ic; img.type = Image.Type.Sliced;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            b.onClick.AddListener(() => { if (Time.time - lastHandledTap < 0.5f) return; SoundManager.Click(); });
            var t = MakeText(go.transform, Lang.KeyText(key, text), fontSize, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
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

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            // Room geometry from the real canvas (match 0.5 scaler): on
            // wider screens the canvas is wider AND shorter than 1080, so
            // the board is sized to fit and everything is centred with ox.
            ComputeGeometry();
            // Round 8 safe area: shift the title row below the Android
            // status bar and the right cluster left clear of the nav bar.
            // On desktop/WebGL all insets are 0 and nothing moves.
            float sT, sR, sB, sL; CardView.SafeInsets(out sT, out sR, out sB, out sL);
            float headShift = Mathf.Min(sT, 28f);
            float profX = 1290f, coinsX = 1480f, setX = 1720f, exitX = 1820f;
            if (sR > 0.5f) { exitX = 1920f - sR - 100f; setX = exitX - 100f; coinsX = setX - 230f; profX = coinsX - 80f; }

            panel = new GameObject("OukPanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = Resources.Load<Texture2D>("Art/wood");
            if (wood != null) bg.sprite = Sprite.Create(wood, new Rect(0, 0, wood.width, wood.height), new Vector2(0.5f, 0.5f), 100f);
            bg.color = wood != null ? Color.white : new Color(0.05f, 0.16f, 0.13f);
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;
            // Hide FIRST: if anything below throws, the panel must never be
            // left covering the lobby (that was the FINAL-build boot bug).
            panel.SetActive(false);

            var title = MakeText(panel.transform, "KHMER CHESS", 40, TextAnchor.MiddleLeft); title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30 + sL + ox, 12 + headShift, 500, 70);
            if (IsKh)
            {
                var sp = LabelSprite("ouk");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(panel.transform, Color.white, sp); ti.preserveAspect = true; ti.raycastTarget = false;
                    PlacePx(ti.transform, 30 + sL + ox, 18 + headShift, 300, 60);
                }
            }
            turnText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); turnText.fontStyle = FontStyle.Bold; turnText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(turnText.transform, 700 + ox, 18 + headShift, 520, 60);

            var profGo = new GameObject("ProfileBtn"); profGo.transform.SetParent(panel.transform, false);
            var profImg = profGo.AddComponent<Image>(); profImg.sprite = CardView.RoundedSprite; profImg.color = new Color(0.32f, 0.07f, 0.08f); profImg.type = Image.Type.Sliced;
            PlacePx(profGo.transform, profX + ox, 12 + headShift, 64, 64);
            profileAvatarImg = MakePanel(profGo.transform, Color.white, null); profileAvatarImg.preserveAspect = true; profileAvatarImg.raycastTarget = false;
            PlacePx(profileAvatarImg.transform, 4, 4, 56, 56);
            profileFrameImg = MakePanel(profGo.transform, Color.white, null); profileFrameImg.preserveAspect = true; profileFrameImg.raycastTarget = false;
            PlacePx(profileFrameImg.transform, 0, 0, 64, 64);
            profileBtn = profGo.AddComponent<Button>(); profileBtn.targetGraphic = profImg;
            profileBtn.onClick.AddListener(() => { if (UI != null) UI.OpenProfile(); });

            coinsText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); coinsText.fontStyle = FontStyle.Bold; coinsText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(coinsText.transform, coinsX + ox, 18 + headShift, 220, 60);
            var coinsGo = new GameObject("CoinsBtn"); coinsGo.transform.SetParent(panel.transform, false);
            var coinsImg = coinsGo.AddComponent<Image>(); coinsImg.color = new Color(0, 0, 0, 0);
            PlacePx(coinsGo.transform, coinsX + ox, 18 + headShift, 220, 60);
            coinsBtn = coinsGo.AddComponent<Button>(); coinsBtn.targetGraphic = coinsImg;
            coinsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenGetCoins(); });

            settingsBtn = MakeButton(panel.transform, "settings", "Settings", setX + ox, 14 + headShift, 100, 64, 15, new Color(0.38f, 0.09f, 0.09f)); // dark red + gold, like the lobby Settings (was slate grey-blue)
            var sst = settingsBtn.GetComponentInChildren<Text>(); if (sst != null) sst.color = new Color(1f, 0.85f, 0.4f);
            settingsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenSettings(); });
            exitBtn = MakeButton(panel.transform, "exit", "EXIT", exitX + ox, 14 + headShift, 100, 64, 18, new Color(0.85f, 0.25f, 0.2f));
            exitBtn.onClick.AddListener(() => { if (UI != null) { UI.EndMatchSet(); UI.ReturnToLobby(); } else Hide(); });

            undoBtn = MakeButton(panel.transform, "undo", "UNDO", 80 + ox, 96, 170, 64, 20, new Color(0.25f, 0.3f, 0.4f));
            undoBtn.onClick.AddListener(OnUndo);
            hintBtn = MakeButton(panel.transform, "hintbtn", "HINT", 265 + ox, 96, 170, 64, 20, new Color(0.1f, 0.5f, 0.22f));
            hintBtn.onClick.AddListener(OnHint);
            resignBtn = MakeButton(panel.transform, "resign", "RESIGN", 450 + ox, 96, 170, 64, 20, new Color(0.85f, 0.25f, 0.2f));
            resignBtn.onClick.AddListener(OnResign);
            statusText = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(statusText.transform, 660 + ox, 100, 800, 56);
            // Live match-set tally (right end of the status row, hidden when no set is active).
            tallyText = MakeText(panel.transform, "", 22, TextAnchor.MiddleRight);
            tallyText.fontStyle = FontStyle.Bold; tallyText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(tallyText.transform, 1480 + ox, 100, 420, 56);
            tallyText.gameObject.SetActive(false);

            // Gold rim behind the board (premium frame) + dark-red side
            // panel with a gold frame for Captured / Moves.
            boardRim = MakePanel(panel.transform, new Color(0.85f, 0.65f, 0.15f), CardView.RoundedSprite);
            PlacePx(boardRim.transform, BX - 16, BY - 16, 8 * SQ + 32, 8 * SQ + 32);
            // Board squares (row 0 = rank 8 at the top).
            var bl = new GameObject("Board"); bl.transform.SetParent(panel.transform, false);
            var blrt = bl.AddComponent<RectTransform>(); blrt.anchorMin = Vector2.zero; blrt.anchorMax = Vector2.one; blrt.offsetMin = Vector2.zero; blrt.offsetMax = Vector2.zero;
            // NOTE: assign boardLayer AFTER AddComponent<RectTransform> — the
            // Transform cached before that call is the pre-conversion one.
            boardLayer = blrt.transform;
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
            var pl = new GameObject("Pieces"); pl.transform.SetParent(panel.transform, false);
            var plrt = pl.AddComponent<RectTransform>(); plrt.anchorMin = Vector2.zero; plrt.anchorMax = Vector2.one; plrt.offsetMin = Vector2.zero; plrt.offsetMax = Vector2.zero;
            // Same NOTE as boardLayer: assign after AddComponent.
            pieceLayer = plrt.transform;

            // Right panel: captured pieces + move log, inside a framed
            // dark-red panel (gold frame, red+gold theme).
            var sideFrame = MakePanel(panel.transform, new Color(0.85f, 0.65f, 0.15f), CardView.RoundedSprite);
            sideFrameRt = sideFrame.transform;
            PlacePx(sideFrame.transform, panelX - 8, BY - 8, 856, 8 * SQ + 32);
            var sideBg = MakePanel(panel.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            sideBgRt = sideBg.transform;
            PlacePx(sideBg.transform, panelX, BY, 840, 8 * SQ + 16);
            var infoTitle = MakeText(panel.transform, Lang.Tr("Captured", "កូនអុកដែលចាប់បាន"), 24, TextAnchor.MiddleLeft); infoTitle.fontStyle = FontStyle.Bold; infoTitle.color = new Color(1f, 0.85f, 0.4f);
            sideTitleRt = infoTitle.transform;
            PlacePx(infoTitle.transform, panelX + 30, BY + 30, 780, 44);
            capturedText = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft);
            capturedRt = capturedText.transform;
            PlacePx(capturedText.transform, panelX + 30, BY + 84, 780, 130);
            movesText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft);
            movesRt = movesText.transform;
            PlacePx(movesText.transform, panelX + 30, BY + 230, 780, 8 * SQ - 260);
            // First layout pass (same values as the placements above) +
            // remember the canvas size so a later change re-fits the board.
            LayoutBoard();
            lastLayoutW = roomW; lastLayoutH = roomH;

            BuildInfoPanel();
            BuildResultPanel();
            NewGame();
            panel.SetActive(false);
        }

        // Board geometry from the CURRENT canvas size (defect #6: the
        // old Build-time-only sizing kept SQ=108 from a 1080-tall canvas
        // and the bottom rank ran off the 943 px viewport). The lower
        // clamp is 48, not 84, so the board still fits on short
        // landscape phones; the width clamp keeps the side panel on
        // screen too.
        private void ComputeGeometry()
        {
            CardView.CanvasSize(out roomW, out roomH);
            ox = Mathf.Max(0f, (roomW - 1920f) / 2f);
            int fitH = (int)(roomH - BY - 40);
            int fitW = (int)(roomW - 80f - SidePanelW);
            SQ = Mathf.Clamp(Mathf.Min(fitH, fitW) / 8, 48, 108);
            BX = Mathf.Max(40, (int)((roomW - (8 * SQ + 40 + SidePanelW)) / 2f));
            panelX = BX + 8 * SQ + 40;
        }

        // Re-place the gold rim, all 64 squares and the side panel from
        // the current SQ / BX / panelX. Pieces, selection frames and
        // dots are placed by Rebuild() from the same fields.
        private void LayoutBoard()
        {
            if (boardRim != null) PlacePx(boardRim.transform, BX - 16, BY - 16, 8 * SQ + 32, 8 * SQ + 32);
            for (int r = 0; r < 8; r++) for (int c = 0; c < 8; c++)
                if (squares[r * 8 + c] != null) PlacePx(squares[r * 8 + c].transform, BX + c * SQ, BY + r * SQ, SQ, SQ);
            if (sideFrameRt != null) PlacePx(sideFrameRt, panelX - 8, BY - 8, 856, 8 * SQ + 32);
            if (sideBgRt != null) PlacePx(sideBgRt, panelX, BY, 840, 8 * SQ + 16);
            if (sideTitleRt != null) PlacePx(sideTitleRt, panelX + 30, BY + 30, 780, 44);
            if (capturedRt != null) PlacePx(capturedRt, panelX + 30, BY + 84, 780, 130);
            if (movesRt != null) PlacePx(movesRt, panelX + 30, BY + 230, 780, Mathf.Max(60, 8 * SQ - 260));
        }

        // Re-fit the board when the canvas size changed since the last
        // layout (e.g. Build ran before the viewport settled). Cheap
        // no-op otherwise; called from Show()/ShowInfo() and Update().
        private void ApplyLayoutIfChanged()
        {
            if (panel == null) return;
            float w, h; CardView.CanvasSize(out w, out h);
            if (Mathf.Approximately(w, lastLayoutW) && Mathf.Approximately(h, lastLayoutH)) return;
            lastLayoutW = w; lastLayoutH = h;
            ComputeGeometry();
            LayoutBoard();
            Rebuild();
        }

        private void BuildInfoPanel()
        {
            infoPanel = new GameObject("OukInfo"); infoPanel.transform.SetParent(panel.transform, false);
            var dim = infoPanel.AddComponent<Image>(); dim.color = new Color(0, 0, 0, 0.7f);
            var drt = dim.GetComponent<RectTransform>(); drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one; drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            var card = MakePanel(infoPanel.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlacePx(card.transform, 510 + ox, 220, 900, 640);
            // Game icon in the header (same art as the enlarged lobby card).
            var iconTex = Resources.Load<Texture2D>("MiniGames/icon_ouk");
            if (iconTex != null)
            {
                var iconSp = Sprite.Create(iconTex, new Rect(0, 0, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 100f);
                var icon = MakePanel(infoPanel.transform, Color.white, iconSp); icon.preserveAspect = true; icon.raycastTarget = false;
                PlacePx(icon.transform, 555 + ox, 238, 96, 96);
            }
            var t = MakeText(infoPanel.transform, Lang.Tr("KHMER CHESS", "អុកចត្រង្គ"), 40, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold; t.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(t.transform, 665 + ox, 250, 745, 70);
            string how = Lang.Tr("You play White and move first. Checkmate the bot's\nKhoun (King) to win.\n\nKhoun: 1 step any way - Neang: 1 step diagonally\nRua: straight, any distance - Ma: L-shape\nTrey: 1 step diagonally or forward - Bia: 1 step\nforward, captures diagonally, becomes Neang\non the 6th rank.\n\nWin +5,000 coins - lose -5,000 coins.", "អ្នកលេងខាងស ដើរមុន — ចាប់ស្តេច (ខុន) របស់បុតដើម្បីឈ្នះ។\n\nខុន៖ 1 ជំហាន គ្រប់ទិស • នាង៖ 1 ជំហាន ទ្រេត\nរទេះ៖ ត្រង់ ឆ្ងាយប៉ុនណាក៏បាន • សេះ៖ រាងអក្សរ L\nត្រី៖ 1 ជំហាន ទ្រេត ឬទៅមុខ • ប៊ីយ៉ា៖ 1 ជំហានទៅមុខ\nចាប់ទ្រេត, ដល់ជួរទី 6 ក្លាយជា នាង។\n\nឈ្នះ +5,000 កាក់ • ចាញ់ −5,000 កាក់");
            var body = MakeText(infoPanel.transform, how, 22, TextAnchor.MiddleCenter);
            PlacePx(body.transform, 560 + ox, 340, 800, 300);
            // Match length selector (1 / 3 / 5 games in the set): row sits
            // between the how-to text and PLAY so PLAY stays on screen.
            matchLen = PlayerPrefs.GetInt("tienlen_matchlen_ouk", 1);
            if (matchLen != 1 && matchLen != 3 && matchLen != 5) matchLen = 1;
            var matchLabel = MakeText(infoPanel.transform, Lang.Tr("Games:", "ចំនួនហ្គេម៖"), 22, TextAnchor.MiddleCenter);
            matchLabel.fontStyle = FontStyle.Bold; matchLabel.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(matchLabel.transform, 660 + ox, 655, 220, 60);
            for (int i = 0; i < 3; i++)
            {
                var b = MakeButton(infoPanel.transform, null, (i == 0 ? "1" : (i == 1 ? "3" : "5")), 900 + i * 120 + ox, 655, 100, 60, 22, new Color(0.25f, 0.3f, 0.4f));
                int v = matchLenVals[i];
                b.onClick.AddListener(() => SetMatchLen(v));
                matchLenBtns[i] = b;
            }
            RefreshMatchLenButtons();
            var play = MakeButton(infoPanel.transform, null, "PLAY", 810 + ox, 730, 300, 80, 30, new Color(0.85f, 0.65f, 0.15f));
            play.onClick.AddListener(() => { SoundManager.Click(); infoPanel.SetActive(false); infoShown = true; if (UI != null) UI.StartMatchSet("ouk", matchLen); NewGame(); RefreshCoins(); RefreshProfileAvatar(); });
            // X (close): go back to the lobby without pressing PLAY.
            var closeBtn = MakeButton(infoPanel.transform, "X", "X", 1330 + ox, 240, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            closeBtn.onClick.AddListener(() => { SoundManager.Click(); infoPanel.SetActive(false); if (UI != null) { UI.EndMatchSet(); UI.ReturnToLobby(); } });
            var xT = closeBtn.GetComponentInChildren<Text>();
            if (xT != null) xT.color = Color.white;
            infoPanel.SetActive(false);
        }

        private void BuildResultPanel()
        {
            resultPanel = new GameObject("OukResult"); resultPanel.transform.SetParent(panel.transform, false);
            var dim = resultPanel.AddComponent<Image>(); dim.color = new Color(0, 0, 0, 0.7f);
            var drt = dim.GetComponent<RectTransform>(); drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one; drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            var card = MakePanel(resultPanel.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlacePx(card.transform, 660 + ox, 340, 600, 400);
            resultTitleText = MakeText(resultPanel.transform, "", 44, TextAnchor.MiddleCenter); resultTitleText.fontStyle = FontStyle.Bold; resultTitleText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(resultTitleText.transform, 660 + ox, 370, 600, 80);
            resultSubText = MakeText(resultPanel.transform, "", 22, TextAnchor.MiddleCenter);
            PlacePx(resultSubText.transform, 660 + ox, 460, 600, 60);
            var again = MakeButton(resultPanel.transform, null, "PLAY AGAIN", 700 + ox, 600, 250, 70, 22, new Color(0.85f, 0.65f, 0.15f));
            again.onClick.AddListener(() => { SoundManager.Click(); resultPanel.SetActive(false); NewGame(); });
            var lobby = MakeButton(resultPanel.transform, null, "LOBBY", 970 + ox, 600, 250, 70, 22, new Color(0.25f, 0.3f, 0.4f));
            lobby.onClick.AddListener(() => { SoundManager.Click(); resultPanel.SetActive(false); if (UI != null) { UI.EndMatchSet(); UI.ReturnToLobby(); } else Hide(); });
            resultPanel.SetActive(false);
        }

        // ---------- open / close ----------
        public void Show()
        {
            if (gameOver) NewGame();
            panel.SetActive(true);
            ApplyLayoutIfChanged();
            RefreshCoins(); RefreshProfileAvatar();
            SetStatus("");
            RefreshTally();
            if (!infoShown && infoPanel != null) infoPanel.SetActive(true);
        }

        public void ShowInfo() { if (panel != null) { panel.SetActive(true); ApplyLayoutIfChanged(); infoPanel.SetActive(true); RefreshCoins(); RefreshProfileAvatar(); RefreshTally(); } }
        public bool IsInfoOpen { get { return infoPanel != null && infoPanel.activeSelf; } }
        public void Hide() { if (panel != null) panel.SetActive(false); if (infoPanel != null) infoPanel.SetActive(false); if (resultPanel != null) resultPanel.SetActive(false); }

        public void RefreshCoins() { if (coinsText != null) coinsText.text = CoinWallet.Balance.ToString("N0"); }

        private void RefreshProfileAvatar()
        {
            if (UI == null) return;
            var av = UI.GetAvatarSprite(); var fr = UI.GetFrameSprite();
            // A null sprite renders as a WHITE box: hide the image instead
            // of leaving a missing-image rectangle on screen.
            if (profileAvatarImg != null) { if (av != null) profileAvatarImg.sprite = av; profileAvatarImg.gameObject.SetActive(av != null); }
            if (profileFrameImg != null) { if (fr != null) profileFrameImg.sprite = fr; profileFrameImg.gameObject.SetActive(fr != null); }
        }

        private void SetStatus(string s) { if (statusText != null) statusText.text = s; }

        // Live set tally in the top bar: shown only while a match set is active.
        private void RefreshTally()
        {
            if (tallyText == null) return;
            if (UI != null && UI.MatchSetActive)
            {
                tallyText.gameObject.SetActive(true);
                tallyText.text = UI.MatchSetTallyText();
            }
            else tallyText.gameObject.SetActive(false);
        }

        // Match-length selector (info panel): selected button gold, others dark.
        private void RefreshMatchLenButtons()
        {
            for (int i = 0; i < matchLenBtns.Length; i++)
            {
                var b = matchLenBtns[i];
                if (b == null) continue;
                var img = b.GetComponent<Image>();
                if (img == null) continue;
                Color c = matchLenVals[i] == matchLen ? new Color(0.95f, 0.65f, 0.05f) : new Color(0.25f, 0.3f, 0.4f);
                Color ic;
                img.sprite = CardView.ButtonSpriteFor(c, out ic);
                img.color = ic;
            }
        }

        private void SetMatchLen(int len)
        {
            matchLen = len;
            PlayerPrefs.SetInt("tienlen_matchlen_ouk", len);
            PlayerPrefs.Save();
            RefreshMatchLenButtons();
        }

        private void SetTurn()
        {
            if (turnText != null) turnText.text = gameOver ? "" : (board.WhiteToMove ? (Lang.Tr("Your turn", "វេនអ្នក")) : (Lang.Tr("Bot's turn", "វេនបុត")));
        }

        // ---------- game flow ----------
        public void NewGame()
        {
            board.Setup();
            gameOver = false; botTimer = -1f;
            sel = -1; selMoves.Clear(); hintFrom = -1; hintTo = -1; hintTimer = 0f;
            history.Clear(); capByWhite.Clear(); capByBlack.Clear(); moveCount = 0;
            if (resultPanel != null) resultPanel.SetActive(false);
            if (UI != null) UI.HideMiniGameResult();
            SetStatus(Lang.Tr("You play White - tap one of your pieces", "អ្នកលេងខាងស ដើរមុន — ចុចកូនអុករបស់អ្នក"));
            SetTurn(); RefreshTally(); Rebuild();
        }

        private bool IsPromotion(OukMove m)
        {
            return Math.Abs(m.moved) == OukBoard.P && ((m.moved > 0 && OukBoard.Row(m.to) == 2) || (m.moved < 0 && OukBoard.Row(m.to) == 5));
        }

        private void DoMove(OukMove m)
        {
            if (m.captured != 0)
            {
                if (m.moved > 0) capByWhite.Add(m.captured); else capByBlack.Add(m.captured);
            }
            bool promoted = IsPromotion(m);
            history.Add(m);
            board.Apply(m);
            moveCount++;
            board.WhiteToMove = !board.WhiteToMove;
            sel = -1; selMoves.Clear(); hintFrom = -1; hintTo = -1;
            SoundManager.Card();
            SetStatus((m.moved > 0 ? (Lang.Tr("You", "អ្នក")) : "Bot") + " " + OukBoard.SqName(m.from) + " → " + OukBoard.SqName(m.to)
                + (m.captured != 0 ? " x" + OukBoard.PieceLetter(m.captured) : "")
                + (promoted ? (Lang.Tr(" =Neang", " =Neang")) : ""));
            SetTurn();
            Rebuild();
            CheckEnd();
            if (!gameOver && !board.WhiteToMove) botTimer = 1.1f;
        }

        private void CheckEnd()
        {
            var legal = board.LegalMoves(board.WhiteToMove);
            if (legal.Count == 0)
            {
                gameOver = true;
                if (board.InCheck(board.WhiteToMove))
                {
                    bool humanWon = !board.WhiteToMove; // the side to move is mated
                    SetStatus(humanWon ? (Lang.Tr("You win! Checkmate!", "អ្នកឈ្នះ! ស្តេចរបស់បុតជាប់អន្ទាក់")) : (Lang.Tr("Bot wins! Checkmate!", "បុតឈ្នះ! ស្តេចរបស់អ្នកជាប់អន្ទាក់")));
                    EndGame(humanWon, false);
                }
                else
                {
                    SetStatus(Lang.Tr("Draw! Stalemate - no legal moves", "ស្មើ! គ្មានការដើរទៀតទេ"));
                    EndGame(false, true);
                }
                SetTurn();
            }
            else if (board.InCheck(board.WhiteToMove))
            {
                SetStatus((board.WhiteToMove ? (Lang.Tr("You", "អ្នក")) : "Bot") + (Lang.Tr(" is in check!", "៖ ស្តេចកំពុងត្រូវគេវាយ!")));
            }
        }

        // Win/lose results hook: shared panel when wired to UIManager,
        // built-in overlay when running standalone.
        private void EndGame(bool humanWon, bool isDraw)
        {
            if (humanWon) SoundManager.Win(); else if (!isDraw) SoundManager.Lose();
            // Record this game in the match set BEFORE the result panel shows the tally.
            // A draw records as a played game with no win/loss.
            if (UI != null) UI.RecordMatchGame(humanWon, isDraw);
            RefreshTally();
            if (UI != null) { UI.ShowMiniGameResult(humanWon, humanWon ? 5000 : (isDraw ? 0 : -5000), isDraw); return; }
            if (resultPanel == null) return;
            resultTitleText.text = isDraw ? (Lang.Tr("DRAW!", "ស្មើ!")) : (humanWon ? (Lang.Tr("YOU WIN!", "អ្នកឈ្នះ!")) : (Lang.Tr("BOT WINS!", "បុតឈ្នះ!")));
            resultTitleText.color = humanWon ? new Color(1f, 0.85f, 0.4f) : (isDraw ? Color.white : new Color(1f, 0.45f, 0.4f));
            resultSubText.text = isDraw ? (Lang.Tr("No legal moves left", "គ្មានការដើរទៀតទេ"))
                : (humanWon ? (Lang.Tr("Checkmate - the bot's Khoun is trapped", "ស្តេចរបស់បុតជាប់អន្ទាក់"))
                : (Lang.Tr("Checkmate - your Khoun is trapped", "ស្តេចរបស់អ្នកជាប់អន្ទាក់")));
            resultPanel.SetActive(true);
        }

        private void BotTurn()
        {
            if (gameOver || board.WhiteToMove) return;
            OukMove m = OukBot.ChooseMove(board, false);
            if (m.IsNull) { CheckEnd(); return; }
            DoMove(m);
        }

        private void OnUndo()
        {
            if (gameOver) return;
            if (history.Count == 0) { SetStatus(Lang.Tr("No moves to undo yet", "មិនទាន់មានការដើរដើម្បីត្រឡប់ទេ")); return; }
            // Take back the last human+bot pair (or just the human move if
            // the bot has not moved yet).
            int pops = board.WhiteToMove ? 2 : 1;
            for (int i = 0; i < pops && history.Count > 0; i++)
            {
                var m = history[history.Count - 1]; history.RemoveAt(history.Count - 1);
                board.Undo(m);
                if (m.captured != 0) { if (m.moved > 0) capByWhite.Remove(m.captured); else capByBlack.Remove(m.captured); }
                moveCount--;
            }
            board.WhiteToMove = true; botTimer = -1f;
            sel = -1; selMoves.Clear(); hintFrom = -1; hintTo = -1;
            SetStatus(Lang.Tr("Undone - your turn", "បានត្រឡប់វិញ — វេនរបស់អ្នក"));
            SetTurn(); Rebuild();
        }

        private void OnHint()
        {
            if (gameOver || !board.WhiteToMove) return;
            OukMove m = OukBot.ChooseMove(board, true);
            if (m.IsNull) return;
            hintFrom = m.from; hintTo = m.to; hintTimer = 2.5f;
            SetStatus((Lang.Tr("Hint: ", "ជំនួយ៖ ")) + OukBoard.SqName(m.from) + " → " + OukBoard.SqName(m.to));
            SoundManager.Click(); Rebuild();
        }

        private void OnResign()
        {
            if (gameOver) return;
            gameOver = true;
            SetStatus(Lang.Tr("You resigned - Bot wins", "អ្នកចុះចាញ់ — បុតឈ្នះ"));
            SetTurn();
            EndGame(false, false);
        }

        // ---------- rendering ----------
        private void Rebuild()
        {
            if (pieceLayer == null) { Debug.LogError("Ouk Rebuild: pieceLayer is null, skipping"); return; }
            foreach (Transform child in pieceLayer) Destroy(child.gameObject);
            for (int i = 0; i < 64; i++) if (destDots[i] != null) destDots[i].gameObject.SetActive(false);
            if (selFrame != null) selFrame.gameObject.SetActive(false);
            if (hintFromFrame != null) hintFromFrame.gameObject.SetActive(false);
            if (hintToFrame != null) hintToFrame.gameObject.SetActive(false);
            // King in check: tint its square red.
            for (int i = 0; i < 64; i++)
            {
                int r = OukBoard.Row(i), c = OukBoard.Col(i);
                bool lightSq = (r + c) % 2 == 0;
                Color col = lightSq ? new Color(0.93f, 0.87f, 0.70f) : new Color(0.16f, 0.45f, 0.30f);
                if (board[i] == (board.WhiteToMove ? OukBoard.K : -OukBoard.K) && board.InCheck(board.WhiteToMove))
                    col = new Color(0.85f, 0.3f, 0.25f);
                if (squares[i] != null) squares[i].color = col;
            }
            if (sel >= 0 && selFrame != null)
            {
                PlacePx(selFrame.transform, BX + OukBoard.Col(sel) * SQ + 3, BY + OukBoard.Row(sel) * SQ + 3, SQ - 6, SQ - 6);
                selFrame.gameObject.SetActive(true);
                int ds = SQ / 4;
                foreach (int d in selMoves)
                {
                    var dot = destDots[d];
                    PlacePx(dot.transform, BX + OukBoard.Col(d) * SQ + SQ / 2 - ds / 2, BY + OukBoard.Row(d) * SQ + SQ / 2 - ds / 2, ds, ds);
                    dot.gameObject.SetActive(true);
                }
            }
            if (hintFrom >= 0 && hintTimer > 0f)
            {
                if (hintFromFrame != null) { PlacePx(hintFromFrame.transform, BX + OukBoard.Col(hintFrom) * SQ + 3, BY + OukBoard.Row(hintFrom) * SQ + 3, SQ - 6, SQ - 6); hintFromFrame.gameObject.SetActive(true); }
                if (hintToFrame != null) { PlacePx(hintToFrame.transform, BX + OukBoard.Col(hintTo) * SQ + 3, BY + OukBoard.Row(hintTo) * SQ + 3, SQ - 6, SQ - 6); hintToFrame.gameObject.SetActive(true); }
            }
            for (int s = 0; s < 64; s++)
            {
                int p = board[s]; if (p == 0) continue;
                bool white = p > 0;
                var go = new GameObject("Piece_" + OukBoard.SqName(s)); go.transform.SetParent(pieceLayer, false);
                var img = go.AddComponent<Image>(); img.sprite = CardView.RoundedSprite; img.type = Image.Type.Sliced;
                img.color = white ? new Color(0.94f, 0.91f, 0.83f) : new Color(0.18f, 0.13f, 0.10f);
                img.raycastTarget = false;
                PlacePx(go.transform, BX + OukBoard.Col(s) * SQ + 6, BY + OukBoard.Row(s) * SQ + 6, SQ - 12, SQ - 12);
                // Piece glyph (procedural chess symbol, drawn white and
                // tinted: dark ink on ivory tiles, gold on dark tiles).
                // Much more beautiful than the old letter tiles (R N B Q K P).
                var glyphSp = PieceSprite(Math.Abs(p));
                if (glyphSp != null)
                {
                    var pg = new GameObject("Glyph"); pg.transform.SetParent(go.transform, false);
                    var pi = pg.AddComponent<Image>(); pi.sprite = glyphSp; pi.preserveAspect = true; pi.raycastTarget = false;
                    pi.color = white ? new Color(0.15f, 0.10f, 0.05f) : new Color(1f, 0.85f, 0.4f);
                    var prt = pi.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
                    prt.offsetMin = new Vector2(8, 8); prt.offsetMax = new Vector2(-8, -8);
                }
            }
            if (capturedText != null)
            {
                string cw = ""; foreach (int p in capByWhite) cw += OukBoard.PieceLetter(p) + " ";
                string cb = ""; foreach (int p in capByBlack) cb += OukBoard.PieceLetter(p) + " ";
                capturedText.text = (Lang.Tr("You captured: ", "អ្នកចាប់បាន៖ ")) + (cw == "" ? "-" : cw) + "\n" + (Lang.Tr("Bot captured: ", "បុតចាប់បាន៖ ")) + (cb == "" ? "-" : cb);
            }
            if (movesText != null)
            {
                string log = (Lang.Tr("Moves: ", "ការដើរ៖ ")) + moveCount + "\n";
                int start = Math.Max(0, history.Count - 8);
                for (int i = start; i < history.Count; i++)
                {
                    var m = history[i];
                    log += ((i / 2) + 1) + ". " + OukBoard.SqName(m.from) + "→" + OukBoard.SqName(m.to) + (m.captured != 0 ? " x" + OukBoard.PieceLetter(m.captured) : "") + "\n";
                }
                movesText.text = log;
            }
        }

        // ---------- input ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            ApplyLayoutIfChanged();
            if (UI != null && UI.IsOverlayOpen) return;
            if (infoPanel != null && infoPanel.activeSelf) return;
            if (resultPanel != null && resultPanel.activeSelf) return;
            if (hintTimer > 0f)
            {
                hintTimer -= Time.deltaTime;
                if (hintTimer <= 0f) { hintFrom = -1; hintTo = -1; Rebuild(); }
            }
            if (!gameOver && !board.WhiteToMove && botTimer > 0f)
            {
                botTimer -= Time.deltaTime;
                if (botTimer <= 0f) { botTimer = -1f; BotTurn(); }
            }
            if (gameOver || !board.WhiteToMove) return;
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
            if (sel >= 0 && selMoves.Contains(sq))
            {
                OukMove mv = new OukMove();
                foreach (var m in board.LegalMoves(true)) if (m.from == sel && m.to == sq) { mv = m; break; }
                if (!mv.IsNull) DoMove(mv);
                return;
            }
            int p = board[sq];
            if (p > 0)
            {
                sel = sq; selMoves.Clear();
                foreach (var m in board.LegalMoves(true)) if (m.from == sq) selMoves.Add(m.to);
                if (selMoves.Count == 0) SetStatus(Lang.Tr("That piece has no legal moves", "កូនអុកនេះដើរមិនបានទេ"));
                Rebuild();
            }
            else { sel = -1; selMoves.Clear(); Rebuild(); }
        }
    }
}
