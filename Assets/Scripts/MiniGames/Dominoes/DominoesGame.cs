using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TienLen.Game;
using TienLen.UI;

// Playable Dominoes (draw dominoes, double-six set) vs 3 bots — FINAL version module.
// Self-contained: builds its own panel in code, plus its own info panel
// (short how-to-play + PLAY button). The shared UIManager results panel is
// used for win/lose (PLAY AGAIN / LOBBY live there).
//
// FLOW (integrator): lobby card tap -> ShowInfo(); PLAY button -> the game
// starts. Show() opens the game panel directly (new game if the last one ended).
//
// RULES: 7 tiles each (see DominoEngine). Free play: no entry fee, no coin
// selection, win reward +0 for now (the user has not decided a reward yet).
// Virtual coins only — no real money anywhere in this module.
namespace TienLen.MiniGames.Dominoes
{
    public class DominoesGame : MonoBehaviour
    {
        public UIManager UI;

        // ----- layout (pixels, 1920x1080 reference, origin top-left) -----
        private const float ChainY = 400f;
        private const float HandTileW = 110f, HandTileH = 55f;
        // Room centring (match 0.5 scaler): on wider screens the canvas
        // is wider than 1920, so the room shifts right by ox.
        private float ox;
        // Round 8: bottom safe-area inset (Android gesture bar), applied
        // to the bottom-anchored hand tiles.
        private float safeBottom;

        // ----- state -----
        private readonly DominoEngine engine = new DominoEngine();
        private int selIndex = -1;
        private float botTimer;
        private float elapsed;
        private float timeAcc;
        private float lastHandledTap = -10f;
        private readonly string[] botNames = { "You", "Bot 1", "Bot 2", "Bot 3" };

        // Match set (1/3/5 games): length picked in the info panel, remembered per game.
        private int matchLen = 1;
        private readonly Button[] matchLenBtns = new Button[3];
        private static readonly int[] matchLenVals = { 1, 3, 5 };

        // ----- UI -----
        private GameObject panel;
        private GameObject infoPanel;
        private Transform cardLayer;
        private Text statusText, movesText, coinsText, tallyText;
        private Button passBtn, drawBtn, sortBtn, exitBtn, settingsBtn;
        private Button profileBtn, coinsBtn;
        private Image profileAvatarImg, profileFrameImg;
        private Button leftEndBtn, rightEndBtn;
        // Chain-end markers (defect #5): gold frames behind the two open
        // ends + gold badges showing the open pip value on each end.
        private Image endFrameL, endFrameR;
        private GameObject endBadgeL, endBadgeR;
        private Text endBadgeLText, endBadgeRText;
        private readonly Text[] botNameTexts = new Text[3];
        private readonly Text[] botCountTexts = new Text[3];
        private Text boneyardText;
        private readonly List<DomView> views = new List<DomView>();

        private bool IsKh { get { return PlayerPrefs.GetInt("tienlen_lang", 0) == 1; } }
        public bool IsOpen { get { return panel != null && panel.activeSelf; } }
        public bool IsInfoOpen { get { return infoPanel != null && infoPanel.activeSelf; } }

        private class DomView
        {
            public GameObject go;
            public Image bg;
            public int handIndex;
            public bool isChain;
            public int chainIndex;
        }

        private static Font khFont;
        private static Font KhFont
        {
            get
            {
                if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular");
                return khFont;
            }
        }
        private Font UiFont { get { return IsKh && KhFont != null ? KhFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } }

        // ---------- small helpers (same patterns as UIManager / old Dominoes) ----------
        private static Sprite LoadSprite(string folder, string name)
        {
            var tex = Resources.Load<Texture2D>(folder + "/" + name);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }
        private static Sprite LabelSprite(string key) { return LoadSprite("Labels", "kh_" + key); }

        private Text MakeText(Transform parent, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.raycastTarget = false; t.font = UiFont;
            t.text = text; t.fontSize = size; t.alignment = anchor; t.color = Color.white;
            return t;
        }

        private Image MakePanel(Transform parent, Color color, Sprite sprite)
        {
            var go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            if (sprite != null) img.sprite = sprite;
            if (sprite == CardView.RoundedSprite) img.type = Image.Type.Sliced;
            return img;
        }

        private void PlacePx(Transform t, float x, float yTop, float w, float h)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = new Vector2(x, -yTop - h); rt.offsetMax = new Vector2(x + w, -yTop);
        }

        // Bottom-anchored placement: yBottom is the distance from the
        // bottom edge of the screen, so the element stays visible on any
        // aspect ratio. Top-anchored y=950 put the human hand below the
        // visible area on every display shorter than 1005 game units
        // (all wide landscape phones + the 1920x943 headless viewport).
        private void PlaceBottom(Transform t, float x, float yBottom, float w, float h)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 0);
            rt.offsetMin = new Vector2(x, yBottom); rt.offsetMax = new Vector2(x + w, yBottom + h);
        }

        private Button MakeButton(Transform parent, string key, string text, float x, float yTop, float w, float h, int fontSize, Color color)
        {
            var go = new GameObject("Btn_" + text);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            Color ic; img.sprite = CardView.ButtonSpriteFor(color, out ic); img.color = ic; img.type = Image.Type.Sliced;
            var b = go.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { if (Time.time - lastHandledTap < 0.5f) return; SoundManager.Click(); });
            var t = MakeText(go.transform, text, fontSize, TextAnchor.MiddleCenter);
            t.fontStyle = FontStyle.Bold;
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            if (IsKh && key != null)
            {
                var sp = LabelSprite(key);
                if (sp != null)
                {
                    t.gameObject.SetActive(false);
                    var li = MakePanel(go.transform, Color.white, sp);
                    li.preserveAspect = true; li.raycastTarget = false;
                    var lrt = li.GetComponent<RectTransform>();
                    lrt.anchorMin = new Vector2(0.07f, 0.16f); lrt.anchorMax = new Vector2(0.93f, 0.84f);
                    lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
                }
            }
            PlacePx(go.transform, x, yTop, w, h);
            return b;
        }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            panel = new GameObject("DominoesGamePanel");
            panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = LoadSprite("Art", "wood");
            if (wood != null) { bg.sprite = wood; bg.color = Color.white; }
            else bg.color = new Color(0.05f, 0.30f, 0.27f);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
            prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;
            // Hide FIRST: if anything below throws, the panel must never be
            // left covering the lobby (that was the FINAL-build boot bug).
            panel.SetActive(false);

            // Room centring (match 0.5 scaler).
            float cw, ch; CardView.CanvasSize(out cw, out ch);
            ox = Mathf.Max(0f, (cw - 1920f) / 2f);
            // Round 8 safe area: shift the title row below the Android
            // status bar and the right cluster left clear of the nav bar.
            // On desktop/WebGL all insets are 0 and nothing moves.
            float sT, sR, sB, sL; CardView.SafeInsets(out sT, out sR, out sB, out sL);
            safeBottom = sB;
            float headShift = Mathf.Min(sT, 28f);
            float profX = 1290f, coinsX = 1480f, setX = 1720f, exitX = 1820f;
            if (sR > 0.5f) { exitX = 1920f - sR - 100f; setX = exitX - 100f; coinsX = setX - 230f; profX = coinsX - 80f; }

            // Top bar: title, moves/time, profile avatar, coins, settings, EXIT
            var title = MakeText(panel.transform, "DOMINOES", 40, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30 + sL + ox, 12 + headShift, 420, 70);
            if (IsKh)
            {
                var sp = LabelSprite("dominoes");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(panel.transform, Color.white, sp);
                    ti.preserveAspect = true; ti.raycastTarget = false;
                    PlacePx(ti.transform, 30 + sL + ox, 18 + headShift, 260, 60);
                }
            }
            movesText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter);
            PlacePx(movesText.transform, 700 + ox, 18 + headShift, 520, 60);
            var profGo = new GameObject("ProfileBtn");
            profGo.transform.SetParent(panel.transform, false);
            var profImg = profGo.AddComponent<Image>();
            profImg.sprite = CardView.RoundedSprite; profImg.color = new Color(0.32f, 0.07f, 0.08f); profImg.type = Image.Type.Sliced;
            PlacePx(profGo.transform, profX + ox, 12 + headShift, 64, 64);
            profileAvatarImg = MakePanel(profGo.transform, Color.white, null);
            profileAvatarImg.preserveAspect = true; profileAvatarImg.raycastTarget = false;
            PlacePx(profileAvatarImg.transform, 4, 4, 56, 56);
            profileFrameImg = MakePanel(profGo.transform, Color.white, null);
            profileFrameImg.preserveAspect = true; profileFrameImg.raycastTarget = false;
            PlacePx(profileFrameImg.transform, 0, 0, 64, 64);
            profileBtn = profGo.AddComponent<Button>();
            profileBtn.targetGraphic = profImg;
            profileBtn.onClick.AddListener(() => { if (UI != null) UI.OpenProfile(); });
            coinsText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter);
            coinsText.fontStyle = FontStyle.Bold; coinsText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(coinsText.transform, coinsX + ox, 18 + headShift, 220, 60);
            var coinsGo = new GameObject("CoinsBtn");
            coinsGo.transform.SetParent(panel.transform, false);
            var coinsImg = coinsGo.AddComponent<Image>();
            coinsImg.color = new Color(0, 0, 0, 0);
            PlacePx(coinsGo.transform, coinsX + ox, 18 + headShift, 220, 60);
            coinsBtn = coinsGo.AddComponent<Button>();
            coinsBtn.targetGraphic = coinsImg;
            coinsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenGetCoins(); });
            settingsBtn = MakeButton(panel.transform, "settings", "Settings", setX + ox, 14 + headShift, 100, 64, 15, new Color(0.38f, 0.09f, 0.09f)); // dark red + gold, like the lobby Settings (was slate grey-blue)
            var sst = settingsBtn.GetComponentInChildren<Text>(); if (sst != null) sst.color = new Color(1f, 0.85f, 0.4f);
            settingsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenSettings(); });
            exitBtn = MakeButton(panel.transform, "exit", "EXIT", exitX + ox, 14 + headShift, 100, 64, 18, new Color(0.85f, 0.25f, 0.2f));
            exitBtn.onClick.AddListener(() => { if (UI != null) { UI.EndMatchSet(); UI.ReturnToLobby(); } });

            // Action row: PASS / DRAW / SORT + status message
            passBtn = MakeButton(panel.transform, "pass", "PASS", 30 + ox, 96, 170, 64, 20, new Color(0.25f, 0.3f, 0.4f));
            passBtn.onClick.AddListener(OnPass);
            drawBtn = MakeButton(panel.transform, "drawbtn", "DRAW", 215 + ox, 96, 170, 64, 20, new Color(0.1f, 0.5f, 0.22f));
            drawBtn.onClick.AddListener(OnDraw);
            sortBtn = MakeButton(panel.transform, "sortbtn", "SORT", 400 + ox, 96, 170, 64, 20, new Color(0.85f, 0.6f, 0.05f));
            sortBtn.onClick.AddListener(OnSort);
            statusText = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft);
            statusText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(statusText.transform, 660 + ox, 100, 800, 56);
            // Live match-set tally (right end of the status row, hidden when no set is active).
            tallyText = MakeText(panel.transform, "", 22, TextAnchor.MiddleRight);
            tallyText.fontStyle = FontStyle.Bold; tallyText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(tallyText.transform, 1480 + ox, 100, 420, 56);
            tallyText.gameObject.SetActive(false);

            // Bot areas (name + face-down tile + count)
            string[] botLabels = { "Bot 1", "Bot 2", "Bot 3" };
            float[] bx = { 40f + ox, 800f + ox, 1690f + ox };
            float[] by = { 300f, 150f + headShift, 300f };
            for (int i = 0; i < 3; i++)
            {
                botNameTexts[i] = MakeText(panel.transform, botLabels[i], 22, TextAnchor.MiddleCenter);
                botNameTexts[i].fontStyle = FontStyle.Bold;
                PlacePx(botNameTexts[i].transform, bx[i], by[i], 200, 40);
                var back = MakePanel(panel.transform, Color.white, DominoTileSprites.BackSprite());
                back.preserveAspect = true; back.raycastTarget = false;
                PlacePx(back.transform, bx[i] + 55, by[i] + 50, 90, 45);
                botCountTexts[i] = MakeText(panel.transform, "", 20, TextAnchor.MiddleCenter);
                PlacePx(botCountTexts[i].transform, bx[i], by[i] + 100, 200, 40);
            }
            // Boneyard pile (face-down tile + count). With 7 tiles each the
            // boneyard starts empty — the pile still shows so the count is honest.
            // Kept at yTop 560: the chain's second row ends at y 536, so the
            // pile and its label never overlap the chain, even at 23+ tiles.
            var boneBack = MakePanel(panel.transform, Color.white, DominoTileSprites.BackSprite());
            boneBack.preserveAspect = true; boneBack.raycastTarget = false;
            PlacePx(boneBack.transform, 170 + ox, 560, 90, 45);
            boneyardText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft);
            PlacePx(boneyardText.transform, 270 + ox, 560, 200, 45);

            // Cards layer (chain + hand, rebuilt every move)
            var cl = new GameObject("Cards");
            cl.transform.SetParent(panel.transform, false);
            var clrt = cl.AddComponent<RectTransform>();
            clrt.anchorMin = Vector2.zero; clrt.anchorMax = Vector2.one;
            clrt.offsetMin = Vector2.zero; clrt.offsetMax = Vector2.zero;
            // NOTE: assign cardLayer AFTER AddComponent<RectTransform> — the
            // Transform cached before that call is the pre-conversion one and
            // is invalid afterwards (Rebuild threw NRE on it every call).
            cardLayer = clrt.transform;
            // End zones (invisible tap targets over the two ends of the chain)
            leftEndBtn = MakeEndButton();
            rightEndBtn = MakeEndButton();

            // Chain-end markers (defect #5): gold frames behind the two
            // open ends + gold badges with the open pip value, so both
            // ends are obvious at a glance. Created once, re-placed
            // every Rebuild. Frames sit just below the tile layer,
            // badges just above it.
            endFrameL = MakePanel(panel.transform, new Color(0.95f, 0.73f, 0.22f), CardView.RoundedSprite);
            endFrameL.raycastTarget = false; endFrameL.gameObject.SetActive(false);
            endFrameR = MakePanel(panel.transform, new Color(0.95f, 0.73f, 0.22f), CardView.RoundedSprite);
            endFrameR.raycastTarget = false; endFrameR.gameObject.SetActive(false);
            endFrameL.transform.SetSiblingIndex(cardLayer.GetSiblingIndex());
            endFrameR.transform.SetSiblingIndex(cardLayer.GetSiblingIndex());
            endBadgeL = MakeEndBadge(out endBadgeLText);
            endBadgeR = MakeEndBadge(out endBadgeRText);

            BuildInfoPanel(canvas);
            NewGame();
            panel.SetActive(false);
        }

        private Button MakeEndButton()
        {
            // Parented to the panel (NOT the card layer — Rebuild destroys
            // everything in the card layer every move).
            var go = new GameObject("EndBtn");
            go.transform.SetParent(panel.transform, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0, 0, 0, 0);
            var b = go.AddComponent<Button>();
            b.targetGraphic = img;
            go.SetActive(false);
            return b;
        }

        private GameObject MakeEndBadge(out Text label)
        {
            var go = new GameObject("EndBadge");
            go.transform.SetParent(panel.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = CardView.RoundedSprite; img.color = new Color(0.95f, 0.73f, 0.22f); img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            label = MakeText(go.transform, "", 22, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold; label.color = new Color(0.25f, 0.12f, 0.02f);
            var lrt = label.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
            go.SetActive(false);
            return go;
        }

        // ---------- info panel: short how-to-play + PLAY ----------
        private void BuildInfoPanel(Transform canvas)
        {
            infoPanel = new GameObject("DominoesInfoPanel");
            infoPanel.transform.SetParent(canvas, false);
            var bg = infoPanel.AddComponent<Image>();
            bg.sprite = CardView.RoundedSprite;
            bg.color = new Color(0.94f, 0.91f, 0.85f);
            bg.type = Image.Type.Sliced;
            var rt = infoPanel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.20f, 0.10f); rt.anchorMax = new Vector2(0.80f, 0.90f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            Color brown = new Color(0.35f, 0.22f, 0.12f);

            // Game icon in the header (same art as the enlarged lobby card).
            var iconSp = LoadSprite("MiniGames", "icon_dominoes");
            if (iconSp != null)
            {
                var ic = MakePanel(infoPanel.transform, Color.white, iconSp);
                ic.preserveAspect = true; ic.raycastTarget = false;
                var ict = ic.GetComponent<RectTransform>();
                ict.anchorMin = new Vector2(0.04f, 0.83f); ict.anchorMax = new Vector2(0.17f, 0.97f);
                ict.offsetMin = Vector2.zero; ict.offsetMax = Vector2.zero;
            }

            var title = MakeText(infoPanel.transform, "DOMINOES", 38, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold; title.color = brown;
            var trt = title.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.19f, 0.84f); trt.anchorMax = new Vector2(0.96f, 0.96f);
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            if (IsKh)
            {
                var sp = LabelSprite("dominoes");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(infoPanel.transform, Color.white, sp);
                    ti.preserveAspect = true; ti.raycastTarget = false;
                    var irt = ti.GetComponent<RectTransform>();
                    irt.anchorMin = new Vector2(0.30f, 0.84f); irt.anchorMax = new Vector2(0.80f, 0.96f);
                    irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
                }
            }

            // How-to image in Khmer mode, plain text otherwise (never both:
            // the image is the Khmer wording, the text is the English one).
            var howtoSp = IsKh ? LabelSprite("howto_dominoes") : null;
            if (howtoSp != null)
            {
                var hi = MakePanel(infoPanel.transform, Color.white, howtoSp);
                hi.preserveAspect = true; hi.raycastTarget = false;
                var hrt = hi.GetComponent<RectTransform>();
                hrt.anchorMin = new Vector2(0.05f, 0.52f); hrt.anchorMax = new Vector2(0.95f, 0.82f);
                hrt.offsetMin = Vector2.zero; hrt.offsetMax = Vector2.zero;
            }
            var howto = MakeText(infoPanel.transform, HowToText(), 19, TextAnchor.MiddleCenter);
            howto.color = brown;
            howto.gameObject.SetActive(howtoSp == null);
            var wrt = howto.GetComponent<RectTransform>();
            wrt.anchorMin = new Vector2(0.05f, 0.30f); wrt.anchorMax = new Vector2(0.95f, 0.50f);
            wrt.offsetMin = Vector2.zero; wrt.offsetMax = Vector2.zero;

            var free = MakeText(infoPanel.transform, IsKh ? "លេងឥតគិតថ្លៃ — គ្មានតម្លៃចូល" : "FREE PLAY - no entry fee", 20, TextAnchor.MiddleCenter);
            free.fontStyle = FontStyle.Bold; free.color = new Color(0.05f, 0.45f, 0.25f);
            var frt = free.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0.05f, 0.20f); frt.anchorMax = new Vector2(0.95f, 0.28f);
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;

            // Match length selector (1 / 3 / 5 games in the set): sits
            // between the FREE line and PLAY so PLAY stays on screen.
            matchLen = PlayerPrefs.GetInt("tienlen_matchlen_dominoes", 1);
            if (matchLen != 1 && matchLen != 3 && matchLen != 5) matchLen = 1;
            var matchLabel = MakeText(infoPanel.transform, IsKh ? "ចំនួនហ្គេម៖" : "Games:", 20, TextAnchor.MiddleCenter);
            matchLabel.fontStyle = FontStyle.Bold; matchLabel.color = brown;
            var mlt = matchLabel.GetComponent<RectTransform>();
            mlt.anchorMin = new Vector2(0.05f, 0.135f); mlt.anchorMax = new Vector2(0.33f, 0.195f);
            mlt.offsetMin = Vector2.zero; mlt.offsetMax = Vector2.zero;
            float[] mlx0 = { 0.36f, 0.48f, 0.60f };
            for (int i = 0; i < 3; i++)
            {
                var b = MakeButton(infoPanel.transform, null, (i == 0 ? "1" : (i == 1 ? "3" : "5")), 0, 0, 100, 52, 22, new Color(0.25f, 0.3f, 0.4f));
                var brt = b.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(mlx0[i], 0.135f); brt.anchorMax = new Vector2(mlx0[i] + 0.10f, 0.195f);
                brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                int v = matchLenVals[i];
                b.onClick.AddListener(() => SetMatchLen(v));
                matchLenBtns[i] = b;
            }
            RefreshMatchLenButtons();

            var playBtn = MakeButton(infoPanel.transform, "play", "PLAY", 0, 0, 300, 64, 22, new Color(0.95f, 0.65f, 0.05f));
            var prt2 = playBtn.GetComponent<RectTransform>();
            prt2.anchorMin = new Vector2(0.25f, 0.02f); prt2.anchorMax = new Vector2(0.75f, 0.12f);
            prt2.offsetMin = Vector2.zero; prt2.offsetMax = Vector2.zero;
            playBtn.onClick.AddListener(() => { if (UI != null) UI.StartMatchSet("dominoes", matchLen); HideInfo(); Show(); });
            var closeBtn = MakeButton(infoPanel.transform, "X", "X", 0, 0, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.90f, 0.88f); crt.anchorMax = new Vector2(0.97f, 0.96f);
            crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
            closeBtn.onClick.AddListener(() => { HideInfo(); });
            var xT = closeBtn.GetComponentInChildren<Text>();
            if (xT != null) xT.color = Color.white;

            infoPanel.SetActive(false);
        }

        private string HowToText()
        {
            if (IsKh)
                return "អ្នកបានបៀរ 7។ ដាក់បៀរដែលត្រូវនឹងចុងខាងឆ្វេង ឬខាងស្តាំនៃខ្សែបៀរ។\n"
                    + "បើគ្មានបៀរដែលលេងបាន ចុច PASS។ អ្នកណាលេងបៀរអស់មុនឈ្នះ;\n"
                    + "បើគ្មានអ្នកណាលេងបាន អ្នកដែលមានពិន្ទុតិចបំផុតឈ្នះ។";
            return "You get 7 tiles. Play a tile that matches the left or right\n"
                + "end of the chain. If you have no matching tile, tap PASS.\n"
                + "First to play all tiles wins; if everyone is stuck,\n"
                + "the fewest pips in hand wins.";
        }

        public void ShowInfo() { if (infoPanel != null) infoPanel.SetActive(true); }
        public void HideInfo() { if (infoPanel != null) infoPanel.SetActive(false); }

        public void Show()
        {
            if (engine.GameOver) NewGame();
            panel.SetActive(true);
            RefreshCoins();
            RefreshProfileAvatar();
            SetStatus("");
            RefreshTally();
        }
        public void Hide() { if (panel != null) panel.SetActive(false); }
        public void RefreshCoins() { if (coinsText != null) coinsText.text = CoinWallet.Balance.ToString("N0"); }

        private void RefreshProfileAvatar()
        {
            if (UI == null) return;
            var av = UI.GetAvatarSprite();
            var fr = UI.GetFrameSprite();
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
            PlayerPrefs.SetInt("tienlen_matchlen_dominoes", len);
            PlayerPrefs.Save();
            RefreshMatchLenButtons();
        }

        private string FormatTime(float t) { int s = (int)t; return string.Format("{0}:{1:00}", s / 60, s % 60); }

        // ---------- game flow ----------
        public void NewGame()
        {
            engine.NewGame();
            elapsed = 0;
            selIndex = -1;
            botTimer = engine.CurrentPlayer != 0 ? 1.0f : 0f;
            SetStatus(engine.OpeningPlayer == 0
                ? (IsKh ? "អ្នកចាប់ផ្តើមជាមួយ " : "You start with ") + engine.OpeningTile
                : botNames[engine.OpeningPlayer] + (IsKh ? " ចាប់ផ្តើមជាមួយ " : " starts with ") + engine.OpeningTile);
            if (engine.CurrentPlayer == 0)
                SetStatus((IsKh ? "វេនរបស់អ្នក — " : "Your turn - ") + botNames[engine.OpeningPlayer] + (IsKh ? " ចាប់ផ្តើមជាមួយ " : " started with ") + engine.OpeningTile
                    + (engine.HasPlayable(0)
                        ? (IsKh ? " — ចុចបៀរដែលភ្លឺ" : " - tap the glowing tile")
                        : (IsKh ? " — គ្មានបៀរត្រូវគ្នា ចុច PASS" : " - no matching tile, tap PASS")));
            if (UI != null) UI.HideMiniGameResult();
            RefreshTally();
            Rebuild();
        }

        private void EndGame(int winner)
        {
            SetStatus(winner == 0
                ? (IsKh ? "អ្នកឈ្នះ!" : "You win!")
                : botNames[winner] + (IsKh ? " ឈ្នះ" : " wins"));
            // Record this game in the match set BEFORE the result panel shows the tally.
            if (UI != null) UI.RecordMatchGame(winner == 0, false);
            RefreshTally();
            // Free play: no coins change hands yet (win reward still undecided).
            if (UI != null) UI.ShowMiniGameResult(winner == 0, winner == 0 ? 5000 : 0);
        }

        private void EndBlocked()
        {
            int winner = engine.Winner;
            SetStatus(winner == 0
                ? (IsKh ? "គ្មានអ្នកណាលេងបាន — អ្នកឈ្នះដោយបៀរតិចបំផុត" : "Blocked - you win with the fewest pips")
                : (IsKh ? "គ្មានអ្នកណាលេងបាន — " + botNames[winner] + " ឈ្នះដោយបៀរតិចបំផុត" : "Blocked - " + botNames[winner] + " wins with the fewest pips"));
            EndGame(winner);
        }

        private void AdvanceTurn()
        {
            engine.AdvanceTurn();
            if (engine.CurrentPlayer == 0) SetStatus(YourTurnStatus());
            else
            {
                botTimer = 0.9f;
                SetStatus(botNames[engine.CurrentPlayer] + (IsKh ? " កំពុងលេង..." : " is thinking..."));
            }
            Rebuild();
        }

        // D2: the human's turn status always says what to do next. In v7 it
        // just said "Your turn" while PASS and DRAW were both greyed out,
        // so a player who had misread their hand sat stuck for 16+ s with
        // no move in sight and only EXIT as an escape. Now the line names
        // the action: play the glowing tile, DRAW, or PASS.
        private string YourTurnStatus()
        {
            string base_ = IsKh ? "វេនរបស់អ្នក" : "Your turn";
            if (engine.HasPlayable(0))
                return base_ + (IsKh ? " — ចុចបៀរដែលភ្លឺ" : " - tap the glowing tile");
            if (engine.Boneyard.Count > 0)
                return base_ + (IsKh ? " — គ្មានបៀរត្រូវគ្នា ចុច DRAW" : " - no matching tile, tap DRAW");
            return base_ + (IsKh ? " — គ្មានបៀរត្រូវគ្នា ចុច PASS" : " - no matching tile, tap PASS");
        }

        private void BotTurn()
        {
            if (engine.GameOver || engine.CurrentPlayer == 0) return;
            int p = engine.CurrentPlayer;
            // Draw while stuck and the boneyard still has tiles (with 7 tiles
            // each it starts empty, so bots pass straight away when stuck).
            while (!engine.HasPlayable(p) && engine.Boneyard.Count > 0)
                engine.DrawTile(p);
            int idx;
            DominoEnd end;
            if (engine.BotChooseMove(p, out idx, out end))
            {
                // NOTE: DominoEngine.PlayTile returns true for ANY legal
                // play, NOT for game end. The old code read it as
                // "ended", so EVERY bot move popped the YOU LOSE panel
                // and skipped AdvanceTurn (botTimer never reset, so the
                // bot then played every frame: whole games "finished"
                // in ~5 s and PLAY AGAIN looked stuck because the panel
                // re-appeared at once). Game end is engine.GameOver.
                engine.PlayTile(p, idx, end);
                SoundManager.Card();
                Rebuild();
                if (engine.GameOver) { EndGame(p); return; }
                AdvanceTurn();
            }
            else
            {
                bool blocked = engine.Pass(p);
                SetStatus(botNames[p] + (IsKh ? " រំលង" : " passes"));
                SoundManager.Card();
                Rebuild();
                if (blocked) { EndBlocked(); return; }
                AdvanceTurn();
            }
        }

        // ---------- human actions ----------
        private void OnHandTileTapped(int i)
        {
            if (engine.GameOver || engine.CurrentPlayer != 0) return;
            if (selIndex == i)
            {
                // Tap again: auto-play if it matches an end.
                var t = engine.Hands[0][i];
                if (engine.CanPlayOn(t, DominoEnd.Left))
                {
                    engine.PlayTile(0, i, DominoEnd.Left);
                    selIndex = -1; // the played tile is gone: clear the selection so a later tap cannot play whatever drifted into the old index
                    SetStatus(""); // clear any stale "doesn't match" hint
                    SoundManager.Card(); Rebuild();
                    if (engine.GameOver) { EndGame(0); return; }
                    AdvanceTurn();
                }
                else if (engine.CanPlayOn(t, DominoEnd.Right))
                {
                    engine.PlayTile(0, i, DominoEnd.Right);
                    selIndex = -1;
                    SetStatus(""); // clear any stale "doesn't match" hint
                    SoundManager.Card(); Rebuild();
                    if (engine.GameOver) { EndGame(0); return; }
                    AdvanceTurn();
                }
                else SetStatus(IsKh ? "បៀរនេះមិនត្រូវនឹងចុងណាមួយទេ" : "That tile doesn't match either end");
                return;
            }
            selIndex = i;
            SoundManager.Card();
            Rebuild();
            SetStatus(IsKh ? "ចុចលើចុងខាងឆ្វេង ឬខាងស្តាំនៃខ្សែបៀរ" : "Tap the left or right end of the chain to place it");
        }

        private void ShowEndHint(DominoEnd end)
        {
            int v = end == DominoEnd.Left ? engine.LeftEnd : engine.RightEnd;
            SetStatus(end == DominoEnd.Left
                ? (IsKh ? "ចុងខាងឆ្វេងគឺ " + v + " — ចុចបៀររបស់អ្នកដែលមានលេខ " + v : "Left end is " + v + " - tap one of your tiles with a " + v)
                : (IsKh ? "ចុងខាងស្តាំគឺ " + v + " — ចុចបៀររបស់អ្នកដែលមានលេខ " + v : "Right end is " + v + " - tap one of your tiles with a " + v));
        }

        private void TryPlaySelected(DominoEnd end)
        {
            if (engine.GameOver || engine.CurrentPlayer != 0) return;
            if (selIndex < 0 || selIndex >= engine.Hands[0].Count) return;
            var t = engine.Hands[0][selIndex];
            if (!engine.CanPlayOn(t, end))
            {
                SetStatus(IsKh ? "មិនត្រូវនឹងចុងនេះទេ" : "Doesn't match that end");
                return;
            }
            // (Same PlayTile note as BotTurn: the return value means
            // "legal play", not "game ended" — game end is GameOver.)
            engine.PlayTile(0, selIndex, end);
            selIndex = -1; // the played tile is gone: clear the selection so a later tap cannot play whatever drifted into the old index
            SetStatus(""); // clear any stale "doesn't match" hint
            SoundManager.Card();
            Rebuild();
            if (engine.GameOver) { EndGame(0); return; }
            AdvanceTurn();
        }

        private void OnPass()
        {
            if (engine.GameOver || engine.CurrentPlayer != 0) return;
            if (engine.HasPlayable(0))
            {
                SetStatus(IsKh ? "អ្នកមានបៀរដែលលេងបាន — មិនបាច់រំលងទេ" : "You have a tile you can play - no need to pass");
                return;
            }
            if (engine.Boneyard.Count > 0)
            {
                SetStatus(IsKh ? "ចាប់បៀរពីគំនរបៀរសិន" : "Draw a tile from the boneyard first");
                return;
            }
            bool blocked = engine.Pass(0);
            SetStatus(IsKh ? "អ្នករំលង" : "You pass");
            SoundManager.Card();
            Rebuild();
            if (blocked) { EndBlocked(); return; }
            AdvanceTurn();
        }

        private void OnDraw()
        {
            if (engine.GameOver || engine.CurrentPlayer != 0) return;
            if (engine.HasPlayable(0))
            {
                SetStatus(IsKh ? "អ្នកមានបៀរដែលលេងបាន — មិនបាច់ចាប់ទេ" : "You have a tile you can play - no need to draw");
                return;
            }
            if (engine.Boneyard.Count == 0)
            {
                SetStatus(IsKh ? "គំនរបៀរអស់ហើយ — ចុច PASS" : "The boneyard is empty - tap PASS");
                return;
            }
            engine.DrawTile(0);
            SoundManager.Card();
            Rebuild();
            if (engine.HasPlayable(0)) SetStatus(IsKh ? "អ្នកចាប់បានបៀរដែលលេងបាន!" : "You drew a tile you can play!");
            else if (engine.Boneyard.Count == 0) SetStatus(IsKh ? "គ្មានចលនា — ចុច PASS" : "No moves - tap PASS");
            else SetStatus(IsKh ? "ចាប់បានមួយ — ចាប់ទៀត ឬរំលង" : "Drew one - draw again or pass");
        }

        private void OnSort()
        {
            if (engine.GameOver) return;
            engine.Hands[0].Sort((x, y) =>
            {
                int c = y.Pips.CompareTo(x.Pips);
                return c != 0 ? c : y.B.CompareTo(x.B);
            });
            selIndex = -1;
            SoundManager.Click();
            Rebuild();
        }

        // ---------- rendering ----------
        private void Rebuild()
        {
            if (cardLayer == null) { Debug.LogError("Dominoes Rebuild: cardLayer is null, skipping"); return; }
            foreach (Transform child in cardLayer) Destroy(child.gameObject);
            views.Clear();
            if (leftEndBtn != null) leftEndBtn.gameObject.SetActive(false);
            if (rightEndBtn != null) rightEndBtn.gameObject.SetActive(false);
            if (endFrameL != null) endFrameL.gameObject.SetActive(false);
            if (endFrameR != null) endFrameR.gameObject.SetActive(false);
            if (endBadgeL != null) endBadgeL.SetActive(false);
            if (endBadgeR != null) endBadgeR.SetActive(false);
            // Chain: one centred row, tiles shrink as the chain grows.
            try
            {
            if (engine.Chain.Count > 0)
            {
                // Long chains wrap to TWO rows so the ends never run off
                // the screen or overlap the Bot 1 / Bot 3 panels (17-18
                // tiles in one row was 1940 px wide — wider than the table).
                int n = engine.Chain.Count;
                int rows = n > 10 ? 2 : 1;
                int perRow = (n + rows - 1) / rows;
                float tw = Mathf.Min(120f, (1780f - (perRow - 1) * 6f) / perRow);
                float th = tw * 0.5f;
                float rowH = th + 16f;
                float firstX = 0f, firstY = ChainY, lastX = 0f, lastY = ChainY;
                for (int i = 0; i < n; i++)
                {
                    int row = i / perRow;
                    int j = i % perRow;
                    int rowCount = Mathf.Min(perRow, n - row * perRow);
                    float rowW = rowCount * tw + (rowCount - 1) * 6f;
                    // SNAKE (defect #5): even rows run left->right, odd
                    // rows run right->left, so the chain reads
                    // continuously instead of jumping back at the row
                    // wrap (the old two-rows-left->right grid hid the
                    // ends mid-row). Odd-row tiles are drawn mirrored
                    // so the touching values still match.
                    int col = (row % 2 == 0) ? j : (rowCount - 1 - j);
                    float x = ox + (1920f - rowW) / 2f + col * (tw + 6f);
                    float y = ChainY + row * rowH;
                    var ct = engine.Chain[i];
                    int dispL = ct.Flipped ? ct.Tile.B : ct.Tile.A;
                    int dispR = ct.Flipped ? ct.Tile.A : ct.Tile.B;
                    var go = new GameObject("Chain_" + i);
                    go.transform.SetParent(cardLayer, false);
                    var bg = go.AddComponent<Image>();
                    bg.sprite = row % 2 == 0
                        ? DominoTileSprites.TileSprite(dispL, dispR)
                        : DominoTileSprites.TileSprite(dispR, dispL);
                    PlacePx(go.transform, x, y, tw, th);
                    views.Add(new DomView { go = go, bg = bg, isChain = true, chainIndex = i });
                    if (i == 0) { firstX = x; firstY = y; }
                    lastX = x; lastY = y;
                }
                // End zones: invisible tap targets over the two ends.
                if (leftEndBtn != null)
                {
                    leftEndBtn.gameObject.SetActive(true);
                    PlacePx(leftEndBtn.transform, firstX - 8f, firstY - 8f, tw + 16f, th + 16f);
                    leftEndBtn.transform.SetAsLastSibling();
                }
                if (rightEndBtn != null)
                {
                    rightEndBtn.gameObject.SetActive(true);
                    PlacePx(rightEndBtn.transform, lastX - 8f, lastY - 8f, tw + 16f, th + 16f);
                    rightEndBtn.transform.SetAsLastSibling();
                }
                // Gold frames behind the two open ends + badges with the
                // open pip values, centred on each end tile's OPEN edge:
                // the left end always faces left; the right end faces
                // right on an even row, left on a snake return row.
                bool lastOdd = ((n - 1) / perRow) % 2 == 1;
                if (endFrameL != null) { PlacePx(endFrameL.transform, firstX - 6f, firstY - 6f, tw + 12f, th + 12f); endFrameL.gameObject.SetActive(true); }
                if (endFrameR != null) { PlacePx(endFrameR.transform, lastX - 6f, lastY - 6f, tw + 12f, th + 12f); endFrameR.gameObject.SetActive(true); }
                if (endBadgeL != null) { PlacePx(endBadgeL.transform, firstX - 22f, firstY + th * 0.5f - 22f, 44f, 44f); if (endBadgeLText != null) endBadgeLText.text = engine.LeftEnd.ToString(); endBadgeL.SetActive(true); }
                if (endBadgeR != null) { PlacePx(endBadgeR.transform, (lastOdd ? lastX - 22f : lastX + tw - 22f), lastY + th * 0.5f - 22f, 44f, 44f); if (endBadgeRText != null) endBadgeRText.text = engine.RightEnd.ToString(); endBadgeR.SetActive(true); }
            }
            }
            catch (System.Exception e) { Debug.LogError("Dominoes Rebuild chain failed: " + e.Message + "\n" + e.StackTrace); }
            // Human hand (bottom, centred).
            try
            {
            int n = engine.Hands[0].Count;
            float hw = n * HandTileW + (n - 1) * 8f;
            float hx = ox + (1920f - hw) / 2f;
            for (int i = 0; i < n; i++)
            {
                var t = engine.Hands[0][i];
                var go = new GameObject("Hand_" + i);
                go.transform.SetParent(cardLayer, false);
                var bg = go.AddComponent<Image>();
                bg.sprite = DominoTileSprites.TileSprite(t.A, t.B);
                bool selected = i == selIndex;
                // D2: playable tiles glow green on the human's turn, so a
                // playable tile can never be missed (v7: a playable 4|6
                // was misread as 6|6 and the player sat stuck with PASS
                // greyed out, believing no move existed).
                bool playable = !engine.GameOver && engine.CurrentPlayer == 0
                    && (engine.CanPlayOn(t, DominoEnd.Left) || engine.CanPlayOn(t, DominoEnd.Right));
                bg.color = selected ? new Color(1f, 0.93f, 0.55f)
                    : playable ? new Color(0.62f, 1f, 0.62f) : Color.white;
                float lift = selected ? 12f : 0f;
                // Bottom-anchored: the hand is always on screen (was
                // PlacePx y=HandY 950 — below the visible area on any
                // display shorter than 1005 game units, so the hand
                // tiles never rendered). Selected tile sits 12 higher.
                PlaceBottom(go.transform, hx, 20f + lift + safeBottom, HandTileW, HandTileH);
                var b = go.AddComponent<Button>();
                b.targetGraphic = bg;
                int idx = i;
                b.onClick.AddListener(() =>
                {
                    if (Time.time - lastHandledTap < 0.5f) return;
                    lastHandledTap = Time.time;
                    OnHandTileTapped(idx);
                });
                views.Add(new DomView { go = go, bg = bg, handIndex = i });
                hx += HandTileW + 8f;
            }
            }
            catch (System.Exception e) { Debug.LogError("Dominoes Rebuild hand failed: " + e.Message + "\n" + e.StackTrace); }
            // Bot names / counts / turn highlight.
            for (int b = 0; b < 3; b++)
            {
                if (botNameTexts[b] != null)
                    botNameTexts[b].color = (engine.CurrentPlayer == b + 1 && !engine.GameOver)
                        ? new Color(1f, 0.85f, 0.4f) : Color.white;
                if (botCountTexts[b] != null)
                    botCountTexts[b].text = engine.Hands[b + 1].Count + (IsKh ? " បៀរ" : " tiles");
            }
            if (boneyardText != null)
                boneyardText.text = (IsKh ? "គំនរបៀរ ×" : "Boneyard ×") + engine.Boneyard.Count;
            if (movesText != null)
                movesText.text = (IsKh ? "ចលនា៖ " : "Moves: ") + engine.Moves + "    " + FormatTime(elapsed);
            // PASS is only legal with no playable tile and an empty boneyard;
            // DRAW is only legal with no playable tile and tiles left to draw.
            SetActionEnabled(passBtn, !engine.GameOver && engine.CurrentPlayer == 0
                    && !engine.HasPlayable(0) && engine.Boneyard.Count == 0,
                new Color(0.25f, 0.3f, 0.4f));
            SetActionEnabled(drawBtn, !engine.GameOver && engine.CurrentPlayer == 0
                    && !engine.HasPlayable(0) && engine.Boneyard.Count > 0,
                new Color(0.1f, 0.5f, 0.22f));
        }

        // A disabled button must LOOK disabled: Unity's default 0.78 grey
        // tint is too subtle on these coloured buttons (DRAW looked
        // enabled with an empty boneyard), and the Update() tap fallback
        // ignores interactable, so tint explicitly here and guard the
        // taps in Update() with interactable as well.
        private void SetActionEnabled(Button b, bool enabled, Color normal)
        {
            if (b == null) return;
            b.interactable = enabled;
            var img = b.GetComponent<Image>();
            if (img != null) img.color = enabled ? normal : new Color(0.32f, 0.32f, 0.32f);
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = enabled ? Color.white : new Color(0.65f, 0.65f, 0.65f);
        }

        // ---------- per-frame: timer, bot turns + tap fallback ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            if (!engine.GameOver)
            {
                elapsed += Time.deltaTime;
                timeAcc += Time.deltaTime;
                if (timeAcc > 0.5f)
                {
                    timeAcc = 0;
                    if (movesText != null)
                        movesText.text = (IsKh ? "ចលនា៖ " : "Moves: ") + engine.Moves + "    " + FormatTime(elapsed);
                }
                if (engine.CurrentPlayer != 0)
                {
                    botTimer -= Time.deltaTime;
                    if (botTimer <= 0f) { try { BotTurn(); } catch (System.Exception e) { Debug.LogError("Dominoes BotTurn failed: " + e.Message + "\n" + e.StackTrace); botTimer = 0.9f; } }
                }
            }
            // A shared panel above this one handles its own taps.
            if (UI != null && UI.IsOverlayOpen) return;
            Vector2 pos = Vector2.zero;
            bool pressed = false;
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                pos = Input.GetTouch(0).position;
                pressed = true;
            }
            else if (Input.GetMouseButtonDown(0))
            {
                pos = Input.mousePosition;
                pressed = true;
            }
            if (!pressed) return;

            if (Hit(profileBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenProfile(); return; }
            if (Hit(coinsBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenGetCoins(); return; }
            if (Hit(exitBtn, pos)) { lastHandledTap = Time.time; if (UI != null) { UI.EndMatchSet(); UI.ReturnToLobby(); } return; }
            if (Hit(settingsBtn, pos)) { lastHandledTap = Time.time; if (UI != null) UI.OpenSettings(); return; }
            if (passBtn != null && passBtn.interactable && Hit(passBtn, pos)) { lastHandledTap = Time.time; OnPass(); return; }
            if (drawBtn != null && drawBtn.interactable && Hit(drawBtn, pos)) { lastHandledTap = Time.time; OnDraw(); return; }
            if (Hit(sortBtn, pos)) { lastHandledTap = Time.time; OnSort(); return; }
            if (selIndex >= 0)
            {
                if (Hit(leftEndBtn, pos)) { lastHandledTap = Time.time; TryPlaySelected(DominoEnd.Left); return; }
                if (Hit(rightEndBtn, pos)) { lastHandledTap = Time.time; TryPlaySelected(DominoEnd.Right); return; }
            }
            // Chain taps (defect #5): an end tile plays the selected
            // tile on that end; a middle tile — or an end with no tile
            // selected — shows a hint instead of being silently ignored.
            for (int i = views.Count - 1; i >= 0; i--)
            {
                if (!views[i].isChain) continue;
                var crt = views[i].go.GetComponent<RectTransform>();
                if (!RectTransformUtility.RectangleContainsScreenPoint(crt, pos, null)) continue;
                lastHandledTap = Time.time;
                int ci = views[i].chainIndex;
                if (ci == 0)
                {
                    if (selIndex >= 0) TryPlaySelected(DominoEnd.Left);
                    else ShowEndHint(DominoEnd.Left);
                    return;
                }
                if (ci == engine.Chain.Count - 1)
                {
                    if (selIndex >= 0) TryPlaySelected(DominoEnd.Right);
                    else ShowEndHint(DominoEnd.Right);
                    return;
                }
                SetStatus(IsKh ? "កណ្តាលខ្សែបៀរ — ចុចចុងពណ៌មាស" : "That's the middle of the chain - tap one of the gold ends");
                return;
            }
            // Hand tiles first (topmost wins).
            for (int i = views.Count - 1; i >= 0; i--)
            {
                if (views[i].isChain) continue;
                var rt = views[i].go.GetComponent<RectTransform>();
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, pos, null))
                {
                    lastHandledTap = Time.time;
                    OnHandTileTapped(views[i].handIndex);
                    return;
                }
            }
        }

        private bool Hit(Button b, Vector2 pos)
        {
            return b != null && b.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(b.GetComponent<RectTransform>(), pos, null);
        }
    }
}
