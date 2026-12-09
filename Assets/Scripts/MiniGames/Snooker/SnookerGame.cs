using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TienLen.Game;
using TienLen.UI;

namespace TienLen.MiniGames
{
    // Snooker (Neang's variant) vs a bot. Free play: no entry fee, no coin
    // selection — the shared results panel shows +0 (win reward undecided).
    // Only 6 balls on the table (yellow 1, green 2, brown 3, blue 4, pink 5,
    // black 6) + the cue ball. Balls must be potted IN ORDER, smallest
    // number first. Pot the target ball = shoot again; miss = turn passes
    // to the bot. Potting a non-target ball is a foul: it is re-spotted and
    // the turn passes. Potting the cue ball is a foul too. The player who
    // pots ball 6 (the last ball in order) wins, which is the same as
    // "first to pot all 6 balls" because the order rule forces 1..5 to be
    // gone before 6 can be the target.
    // Aim: drag on the table (cue-ball line + target-ball line + ghost
    // ball). Power: drag the POWER bar, then SHOOT. An info panel with a
    // short how-to-play and a PLAY button opens first.
    // NOTE: a separate implementation already exists as TienLen.UI.Snooker
    // (Assets/Scripts/UI/Snooker.cs). This module lives in its own
    // namespace (TienLen.MiniGames) with its own class names, so both can
    // compile side by side; the parent should wire only one into UIManager.
    public class SnookerGame : MonoBehaviour
    {
        public UIManager UI;

        private const float TX0 = 120f, TY0 = 170f, TX1 = 1800f, TY1 = 930f;
        // Room centring (match 0.5 scaler): on wider screens the canvas
        // is wider than 1920, so the whole table shifts right by ox and
        // the physics bounds shift with it (tX0/tX1).
        private float ox;
        private float tX0 = TX0, tX1 = TX1;
        private const float R = 17f;
        private const float DT = 1f / 120f;
        private const int BALLS = 7; // 0 = cue, 1..6 = numbered balls

        private readonly Vector2[] home = new Vector2[BALLS];
        private readonly Color[] ballColor = new Color[BALLS];
        private readonly Vector2[] pos = new Vector2[BALLS];
        private readonly Vector2[] vel = new Vector2[BALLS];
        private readonly bool[] active = new bool[BALLS];
        private readonly Vector2[] pockets = new Vector2[6];
        private readonly int[] score = new int[2];
        private readonly List<int> pottedThisShot = new List<int>();

        private bool humanTurn = true;
        private bool gameOver;
        private bool simulating;
        private bool started; // info panel dismissed via PLAY
        private float simTime;
        private float acc;
        private float botTimer = -1f;
        private Vector2 aimDir = Vector2.right;
        private bool aiming;
        private int targetBall = -1;
        private Vector2 ghostPos, targetDir;
        private float power = 0.55f;
        private int shotTarget = -1;

        private GameObject panel;
        private GameObject infoPanel;
        private RectTransform tableRect;
        private Image[] ballImgs = new Image[BALLS];
        private Image[] trackerImgs = new Image[6];
        private Image cueLine, targetLine, ghostImg, powerFill;
        private RectTransform powerBarRt;
        private Text statusText, turnText, scoreText, targetText, coinsText, powerText;
        private Button shootBtn, exitBtn, settingsBtn;
        private Button profileBtn, coinsBtn;
        private Image profileAvatarImg, profileFrameImg;
        // Round 8: bot + human seat chips in the score row (the phone
        // test showed only "You 0 - 0 Bot" text, no bot profile).
        private Image youChipImg, botChipImg;
        private Text youNameText, botNameText;
        // Round 8: pulsing gold ring around the ball to pot next, and
        // the cue stick drawn in the selected cue's colours.
        private Image targetRingImg;
        private Image cueTipImg, cueShaftImg, cueRing1Img, cueButt1Img, cueRing2Img, cueButt2Img;
        // Round 8: cue picker (4 designs, PlayerPrefs tienlen_cue).
        private int cueIndex;
        private GameObject cuePopup;
        private Button cueBtn;
        private Image[] infoCueFrames = new Image[4];
        private Image[] popupCueFrames = new Image[4];
        // Round 8: safe-area layout (ComputeSafeLayout, used by both
        // Build and ApplyOx so they can never drift apart).
        private float safeTop, safeRight, safeBottom, safeLeft;
        private float headShift, titleY, topH;
        private float profX, coinsX, setX, exitX, turnW;
        private float lastSafeTop = -1f, lastSafeRight = -1f, lastSafeBottom = -1f, lastSafeLeft = -1f;
        private float lastHandledTap = -10f;
        // Rects re-placed by ApplyOx() when the canvas size settles (the
        // ox computed in Build() can be stale — see ApplyOx).
        private Transform titleRt, titleKhRt, profGoRt, coinsGoRt, rimRt, powerLabelRt, powerLabelKhRt;
        private Transform[] pocketRts = new Transform[6];
        private Transform[] pocketRingRts = new Transform[6];
        private Transform trimTopRt, trimBottomRt, trimLeftRt, trimRightRt;
        private Transform infoCardRt, infoIconRt, infoTitleRt, infoHowRt, infoPlayRt, infoCloseRt;
        private Transform infoCueLabelRt;
        private Transform[] infoCueThumbRts = new Transform[4];
        private Transform cueBtnRt, cuePopupCardRt, cuePopupTitleRt, cuePopupCloseRt;
        private Transform[] popupCueThumbRts = new Transform[4];
        private Transform[] popupCueNameRts = new Transform[4];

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

        // Bottom-anchored placement: yBottom is the distance from the
        // bottom edge of the screen, so the element stays visible on any
        // aspect ratio. Top-anchored y=968-1028 put the power bar and
        // SHOOT below the visible area on every display shorter than
        // 1028 game units (all wide landscape phones + the 1920x943
        // headless viewport).
        private void PlaceBottom(Transform t, float x, float yBottom, float w, float h)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 0);
            rt.offsetMin = new Vector2(x, yBottom); rt.offsetMax = new Vector2(x + w, yBottom + h);
        }
        private Button MakeButton(Transform parent, string key, string text, float x, float yTop, float w, float h, int fontSize, Color color)
        {
            var go = new GameObject("Btn_" + text); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); Color ic; img.sprite = CardView.ButtonSpriteFor(color, out ic); img.color = ic; img.type = Image.Type.Sliced;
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
        private static Sprite circleSprite;
        private static Sprite CircleSprite()
        {
            if (circleSprite != null) return circleSprite;
            int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float dx = (x - s / 2f) / (s / 2f), dy = (y - s / 2f) / (s / 2f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 1f) { px[y * s + x] = new Color32(0, 0, 0, 0); continue; }
                byte shade = (byte)(255 - 60 * Mathf.Clamp01(d));
                px[y * s + x] = new Color32(shade, shade, shade, 255);
            }
            tex.SetPixels32(px); tex.Apply();
            circleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            return circleSprite;
        }
        private static Sprite ringSprite;
        private static Sprite RingSprite()
        {
            if (ringSprite != null) return ringSprite;
            int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float dx = (x - s / 2f) / (s / 2f), dy = (y - s / 2f) / (s / 2f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * s + x] = (d > 0.78f && d <= 1f) ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px); tex.Apply();
            ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            return ringSprite;
        }
        private static Image MakeLine(Transform parent, Color color)
        {
            var go = new GameObject("Line"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = color; img.raycastTarget = false;
            var rt = img.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 0.5f);
            return img;
        }
        private static void SetLine(Image line, Vector2 from, Vector2 to, float thickness)
        {
            if (line == null) return;
            Vector2 d = to - from;
            float len = d.magnitude;
            var rt = line.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(from.x, -from.y);
            rt.sizeDelta = new Vector2(len, thickness);
            rt.rotation = Quaternion.Euler(0, 0, -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            line.gameObject.SetActive(len > 4f);
        }

        // ---- Round 8: safe-area layout ----
        // The title row shifts down below the Android status bar
        // (headShift, capped at 28 units so the row still clears the
        // second row); the right cluster (profile / coins / Settings /
        // EXIT) shifts left clear of the nav bar. On desktop/WebGL all
        // insets are 0 and every coordinate is exactly the old one.
        private void ComputeSafeLayout()
        {
            CardView.SafeInsets(out safeTop, out safeRight, out safeBottom, out safeLeft);
            headShift = Mathf.Min(safeTop, 28f);
            titleY = 12f + headShift;
            topH = headShift > 0f ? 56f : 64f;
            profX = 1290f; coinsX = 1480f; setX = 1720f; exitX = 1820f; turnW = 520f;
            if (safeRight > 0.5f)
            {
                exitX = 1920f - safeRight - 100f;
                setX = exitX - 100f;
                coinsX = setX - 230f;
                profX = coinsX - 80f;
                turnW = Mathf.Max(300f, profX - 710f);
            }
        }
        private bool SafeLayoutChanged()
        {
            bool changed = !Mathf.Approximately(safeTop, lastSafeTop) || !Mathf.Approximately(safeRight, lastSafeRight) || !Mathf.Approximately(safeBottom, lastSafeBottom) || !Mathf.Approximately(safeLeft, lastSafeLeft);
            lastSafeTop = safeTop; lastSafeRight = safeRight; lastSafeBottom = safeBottom; lastSafeLeft = safeLeft;
            return changed;
        }

        private static Sprite AvatarSprite(string name)
        {
            var tex = Resources.Load<Texture2D>("Avatars/" + name);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }
        private static Sprite[] cueSprites;
        private static Sprite CueSprite(int index)
        {
            if (cueSprites == null) cueSprites = new Sprite[4];
            if (cueSprites[index] != null) return cueSprites[index];
            var tex = Resources.Load<Texture2D>("Cues/cue" + (index + 1));
            if (tex == null) return null;
            cueSprites[index] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            return cueSprites[index];
        }
        private string CueName(int index)
        {
            if (IsKh)
            {
                string[] kh = { "នាគមាស", "ត្បូងមរកត", "ក្រហម-ខ្មៅ", "ឈើបុរាណ" };
                return kh[Mathf.Clamp(index, 0, 3)];
            }
            string[] en = { "Gold Dragon", "Emerald", "Red-Black", "Classic Wood" };
            return en[Mathf.Clamp(index, 0, 3)];
        }
        // One seat chip (avatar in a dark-red rounded square) for the
        // score row. Returns the avatar image; the chip backing is its
        // parent, so ApplyOx can re-place it without another field.
        private Image MakeSeatChip(float x, string avatarName)
        {
            var go = new GameObject("SeatChip"); go.transform.SetParent(panel.transform, false);
            var back = go.AddComponent<Image>(); back.sprite = CardView.RoundedSprite; back.color = new Color(0.32f, 0.07f, 0.08f); back.type = Image.Type.Sliced; back.raycastTarget = false;
            PlacePx(go.transform, x, 102, 46, 46);
            var av = MakePanel(go.transform, Color.white, null); av.preserveAspect = true; av.raycastTarget = false;
            PlacePx(av.transform, 3, 3, 40, 40);
            Sprite sp = avatarName == "you" ? (UI != null ? UI.GetAvatarSprite() : AvatarSprite("you")) : AvatarSprite(avatarName);
            if (sp != null) av.sprite = sp;
            else av.color = new Color(0.2f, 0.2f, 0.2f); // never a white square if the art is missing
            return av;
        }
        // One cue thumbnail: the design photo inside a dark frame, with
        // a gold highlight behind it that shows when this cue is the
        // selected one. Returns the highlight image.
        private Image MakeCueThumb(Transform parent, int index, float x, float yTop, float w, float h, out Transform thumbRt)
        {
            var go = new GameObject("CueThumb_" + index); go.transform.SetParent(parent, false);
            var frame = go.AddComponent<Image>(); frame.sprite = CardView.RoundedSprite; frame.color = new Color(0.25f, 0.05f, 0.06f); frame.type = Image.Type.Sliced;
            PlacePx(go.transform, x, yTop, w, h); thumbRt = go.transform;
            var sp = CueSprite(index);
            var im = MakePanel(go.transform, Color.white, sp); im.preserveAspect = true; im.raycastTarget = false;
            PlacePx(im.transform, 4, 4, w - 8, h - 8);
            var btn = go.AddComponent<Button>(); btn.targetGraphic = frame;
            int idx = index;
            btn.onClick.AddListener(() => { SoundManager.Click(); SelectCue(idx); });
            var hi = MakePanel(go.transform, new Color(1f, 0.85f, 0.25f), CardView.RoundedSprite); hi.raycastTarget = false;
            PlacePx(hi.transform, -3, -3, w + 6, h + 6);
            hi.transform.SetAsFirstSibling();
            hi.gameObject.SetActive(false);
            return hi;
        }
        private void SelectCue(int index)
        {
            cueIndex = Mathf.Clamp(index, 0, 3);
            PlayerPrefs.SetInt("tienlen_cue", cueIndex);
            PlayerPrefs.Save();
            ApplyCueColours();
            RefreshCueSelection();
            UpdateCueStick();
        }
        private void RefreshCueSelection()
        {
            for (int i = 0; i < 4; i++)
            {
                if (infoCueFrames[i] != null) infoCueFrames[i].gameObject.SetActive(i == cueIndex);
                if (popupCueFrames[i] != null) popupCueFrames[i].gameObject.SetActive(i == cueIndex);
            }
        }
        // Cue designs (from Neang's 4 approved cue photos): shaft, butt
        // and ring colours so the in-game cue visibly matches the picked
        // design. 0 gold dragon, 1 emerald+gold, 2 red+black, 3 classic.
        private void ApplyCueColours()
        {
            Color shaft, butt, ring, tip;
            switch (cueIndex)
            {
                case 1: shaft = new Color(0.05f, 0.45f, 0.25f); butt = new Color(0.85f, 0.65f, 0.15f); ring = new Color(1f, 0.85f, 0.3f); tip = new Color(0.95f, 0.95f, 0.95f); break; // emerald + gold
                case 2: shaft = new Color(0.08f, 0.08f, 0.10f); butt = new Color(0.72f, 0.05f, 0.10f); ring = new Color(0.8f, 0.8f, 0.85f); tip = new Color(0.2f, 0.5f, 0.85f); break; // red + black
                case 3: shaft = new Color(0.82f, 0.70f, 0.50f); butt = new Color(0.28f, 0.14f, 0.07f); ring = new Color(1f, 0.8f, 0.25f); tip = new Color(0.2f, 0.5f, 0.85f); break; // classic wood
                default: shaft = new Color(0.85f, 0.74f, 0.55f); butt = new Color(0.10f, 0.08f, 0.06f); ring = new Color(1f, 0.8f, 0.25f); tip = new Color(0.2f, 0.5f, 0.85f); break; // gold dragon
            }
            if (cueShaftImg != null) cueShaftImg.color = shaft;
            if (cueTipImg != null) cueTipImg.color = tip;
            if (cueRing1Img != null) cueRing1Img.color = ring;
            if (cueRing2Img != null) cueRing2Img.color = ring;
            if (cueButt1Img != null) cueButt1Img.color = butt;
            if (cueButt2Img != null) cueButt2Img.color = butt;
        }
        private void HideCueStick()
        {
            if (cueTipImg != null) cueTipImg.gameObject.SetActive(false);
            if (cueShaftImg != null) cueShaftImg.gameObject.SetActive(false);
            if (cueRing1Img != null) cueRing1Img.gameObject.SetActive(false);
            if (cueButt1Img != null) cueButt1Img.gameObject.SetActive(false);
            if (cueRing2Img != null) cueRing2Img.gameObject.SetActive(false);
            if (cueButt2Img != null) cueButt2Img.gameObject.SetActive(false);
        }
        private void HideAim()
        {
            if (cueLine != null) cueLine.gameObject.SetActive(false);
            if (targetLine != null) targetLine.gameObject.SetActive(false);
            if (ghostImg != null) ghostImg.gameObject.SetActive(false);
            HideCueStick();
        }
        // Cue stick behind the cue ball, pointing opposite the aim.
        // Segments (from the ball backwards): tip, shaft, ring, butt,
        // second ring, butt end. Colours come from ApplyCueColours().
        private void UpdateCueStick()
        {
            if (cueTipImg == null) return;
            bool show = started && !gameOver && !simulating && humanTurn && active[0];
            if (!show) { HideCueStick(); return; }
            Vector2 b = -aimDir;
            Vector2 p0 = pos[0] + b * (R + 2f);
            Vector2 p1 = pos[0] + b * (R + 16f);
            Vector2 p2 = pos[0] + b * (R + 230f);
            Vector2 p3 = pos[0] + b * (R + 238f);
            Vector2 p4 = pos[0] + b * (R + 300f);
            Vector2 p5 = pos[0] + b * (R + 308f);
            Vector2 p6 = pos[0] + b * (R + 360f);
            SetLine(cueTipImg, p0, p1, 10f);
            SetLine(cueShaftImg, p1, p2, 12f);
            SetLine(cueRing1Img, p2, p3, 14f);
            SetLine(cueButt1Img, p3, p4, 16f);
            SetLine(cueRing2Img, p4, p5, 16f);
            SetLine(cueButt2Img, p5, p6, 16f);
        }
        // Gold ring around the ball to pot next. Called from
        // RebuildBalls (after every shot) and pulsed from Update().
        private void PositionTargetRing(float size)
        {
            if (targetRingImg == null) return;
            int t = LowestBall();
            bool show = started && !gameOver && !simulating && t >= 1;
            targetRingImg.gameObject.SetActive(show);
            if (!show) return;
            float s = size;
            var rt = targetRingImg.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = new Vector2(pos[t].x - s / 2f, -pos[t].y - s / 2f);
            rt.offsetMax = new Vector2(pos[t].x + s / 2f, -pos[t].y + s / 2f);
        }
        private void BuildCuePopup()
        {
            cuePopup = new GameObject("CuePopup"); cuePopup.transform.SetParent(panel.transform, false);
            var bg = cuePopup.AddComponent<Image>(); bg.color = new Color(0.02f, 0.06f, 0.05f, 0.85f);
            var rt = cuePopup.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var card = MakePanel(cuePopup.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlacePx(card.transform, 560 + ox, 380, 800, 280); cuePopupCardRt = card.transform;
            var title = MakeText(cuePopup.transform, IsKh ? "ជ្រើសរើសដំបង" : "Choose your cue", 28, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; title.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(title.transform, 610 + ox, 400, 700, 50); cuePopupTitleRt = title.transform;
            for (int i = 0; i < 4; i++)
            {
                popupCueFrames[i] = MakeCueThumb(cuePopup.transform, i, 620 + ox + i * 180, 460, 160, 100, out popupCueThumbRts[i]);
                var nm = MakeText(cuePopup.transform, CueName(i), 16, TextAnchor.MiddleCenter); nm.fontStyle = FontStyle.Bold;
                PlacePx(nm.transform, 620 + ox + i * 180, 565, 160, 30); popupCueNameRts[i] = nm.transform;
            }
            var closeBtn = MakeButton(cuePopup.transform, "X", "X", 1290 + ox, 390, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            cuePopupCloseRt = closeBtn.transform;
            closeBtn.onClick.AddListener(() => { SoundManager.Click(); cuePopup.SetActive(false); });
            var xT = closeBtn.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            cuePopup.SetActive(false);
        }
        private int LowestBall()
        {
            for (int i = 1; i < BALLS; i++) if (active[i]) return i;
            return -1;
        }
        private void SetStatus(string s) { if (statusText != null) statusText.text = s; }
        private void RefreshScore()
        {
            // Score is just the numbers now - the names live on the seat
            // chips ("You" / "Bot") flanking it, so both players are
            // visible like in Dominoes.
            if (scoreText != null) scoreText.text = score[0] + "  -  " + score[1];
            int t = LowestBall();
            if (targetText != null) targetText.text = t < 0 ? "" : (IsKh ? "បាល់ត្រូវបាញ់៖ លេខ " : "Ball to pot: ") + t;
            if (turnText != null) turnText.text = gameOver ? "" : (humanTurn ? (IsKh ? "វេនអ្នក" : "Your turn") : (IsKh ? "វេនបុត" : "Bot's turn"));
            if (powerText != null) powerText.text = Mathf.RoundToInt(power * 100f) + "%";
            // Turn highlight: the active player's name is gold, the
            // other is grey.
            Color gold = new Color(1f, 0.85f, 0.4f), grey = new Color(0.65f, 0.65f, 0.65f);
            if (youNameText != null) youNameText.color = humanTurn ? gold : grey;
            if (botNameText != null) botNameText.color = humanTurn ? grey : gold;
            for (int i = 0; i < 6; i++)
            {
                if (trackerImgs[i] == null) continue;
                trackerImgs[i].color = active[i + 1] ? ballColor[i + 1] : new Color(0.25f, 0.25f, 0.25f, 0.55f);
            }
        }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            float cw, ch; CardView.CanvasSize(out cw, out ch);
            ox = Mathf.Max(0f, (cw - 1920f) / 2f);
            tX0 = TX0 + ox; tX1 = TX1 + ox;
            ComputeSafeLayout();
            pockets[0] = new Vector2(tX0 + 20, TY0 + 20); pockets[1] = new Vector2((tX0 + tX1) / 2, TY0 + 20); pockets[2] = new Vector2(tX1 - 20, TY0 + 20);
            pockets[3] = new Vector2(tX0 + 20, TY1 - 20); pockets[4] = new Vector2((tX0 + tX1) / 2, TY1 - 20); pockets[5] = new Vector2(tX1 - 20, TY1 - 20);
            home[0] = new Vector2(400 + ox, 550);
            home[1] = new Vector2(1150 + ox, 550); home[2] = new Vector2(1300 + ox, 460); home[3] = new Vector2(1300 + ox, 640);
            home[4] = new Vector2(1480 + ox, 420); home[5] = new Vector2(1480 + ox, 550); home[6] = new Vector2(1480 + ox, 680);
            ballColor[0] = new Color(0.96f, 0.96f, 0.96f);
            ballColor[1] = new Color(1f, 0.85f, 0.1f); ballColor[2] = new Color(0.15f, 0.65f, 0.25f); ballColor[3] = new Color(0.6f, 0.38f, 0.15f);
            ballColor[4] = new Color(0.15f, 0.35f, 0.9f); ballColor[5] = new Color(0.95f, 0.55f, 0.7f); ballColor[6] = new Color(0.15f, 0.15f, 0.15f);

            panel = new GameObject("SnookerPanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = Resources.Load<Texture2D>("Art/wood"); bg.sprite = wood != null ? Sprite.Create(wood, new Rect(0, 0, wood.width, wood.height), new Vector2(0.5f, 0.5f), 100f) : null; bg.color = Color.white;
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;
            // Hide FIRST: if anything below throws, the panel must never be
            // left covering the lobby (that was the FINAL-build boot bug).
            panel.SetActive(false);

            // Title row: shifted down below the Android status bar and
            // left clear of the nav bar (ComputeSafeLayout). On desktop
            // the insets are 0 and every coordinate is the old one.
            float boxH = headShift > 0f ? 54f : 60f;
            var title = MakeText(panel.transform, "SNOOKER", 40, TextAnchor.MiddleLeft); title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30 + safeLeft + ox, titleY, 420, headShift > 0f ? 62f : 70f); titleRt = title.transform;
            if (IsKh)
            {
                var sp = LabelSprite("snooker");
                if (sp != null)
                {
                    title.gameObject.SetActive(false);
                    var ti = MakePanel(panel.transform, Color.white, sp); ti.preserveAspect = true; ti.raycastTarget = false;
                    PlacePx(ti.transform, 30 + safeLeft + ox, titleY + 6, 300, boxH); titleKhRt = ti.transform;
                }
            }
            turnText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); turnText.fontStyle = FontStyle.Bold; turnText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(turnText.transform, 700 + ox, titleY + 6, turnW, boxH);
            var profGo = new GameObject("ProfileBtn"); profGo.transform.SetParent(panel.transform, false);
            var profImg = profGo.AddComponent<Image>(); profImg.sprite = CardView.RoundedSprite; profImg.color = new Color(0.32f, 0.07f, 0.08f); profImg.type = Image.Type.Sliced;
            PlacePx(profGo.transform, profX + ox, titleY, topH, topH); profGoRt = profGo.transform;
            profileAvatarImg = MakePanel(profGo.transform, Color.white, null); profileAvatarImg.preserveAspect = true; profileAvatarImg.raycastTarget = false;
            PlacePx(profileAvatarImg.transform, 4, 4, topH - 8, topH - 8);
            profileFrameImg = MakePanel(profGo.transform, Color.white, null); profileFrameImg.preserveAspect = true; profileFrameImg.raycastTarget = false;
            PlacePx(profileFrameImg.transform, 0, 0, topH, topH);
            profileBtn = profGo.AddComponent<Button>(); profileBtn.targetGraphic = profImg;
            profileBtn.onClick.AddListener(() => { if (UI != null) UI.OpenProfile(); });
            coinsText = MakeText(panel.transform, "", 24, TextAnchor.MiddleCenter); coinsText.fontStyle = FontStyle.Bold; coinsText.color = new Color(1f, 0.85f, 0.4f); PlacePx(coinsText.transform, coinsX + ox, titleY + 6, 220, boxH);
            var coinsGo = new GameObject("CoinsBtn"); coinsGo.transform.SetParent(panel.transform, false);
            var coinsImg = coinsGo.AddComponent<Image>(); coinsImg.color = new Color(0, 0, 0, 0);
            PlacePx(coinsGo.transform, coinsX + ox, titleY + 6, 220, boxH); coinsGoRt = coinsGo.transform;
            coinsBtn = coinsGo.AddComponent<Button>(); coinsBtn.targetGraphic = coinsImg;
            coinsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenGetCoins(); });
            settingsBtn = MakeButton(panel.transform, "settings", "Settings", setX + ox, titleY + 2, 100, topH, 15, new Color(0.38f, 0.09f, 0.09f)); // dark red + gold, like the lobby Settings (was slate grey-blue)
            var sst = settingsBtn.GetComponentInChildren<Text>(); if (sst != null) sst.color = new Color(1f, 0.85f, 0.4f);
            settingsBtn.onClick.AddListener(() => { if (UI != null) UI.OpenSettings(); });
            exitBtn = MakeButton(panel.transform, "exit", "EXIT", exitX + ox, titleY + 2, 100, topH, 18, new Color(0.85f, 0.25f, 0.2f));
            exitBtn.onClick.AddListener(() => { if (UI != null) UI.ReturnToLobby(); });

            statusText = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f); PlacePx(statusText.transform, 30 + ox, 100, 540, 56);
            // Player seats in the score row: the phone test showed only
            // "You 0 - 0 Bot" text with no bot profile. Now both players
            // get a visible seat (avatar + name) flanking the score,
            // and the active player's name turns gold.
            youChipImg = MakeSeatChip(580 + ox, "you");
            youNameText = MakeText(panel.transform, IsKh ? "អ្នក" : "You", 20, TextAnchor.MiddleLeft); youNameText.fontStyle = FontStyle.Bold; PlacePx(youNameText.transform, 632 + ox, 100, 70, 56);
            scoreText = MakeText(panel.transform, "", 28, TextAnchor.MiddleCenter); scoreText.fontStyle = FontStyle.Bold; PlacePx(scoreText.transform, 705 + ox, 98, 170, 56);
            botChipImg = MakeSeatChip(880 + ox, "bot1");
            botNameText = MakeText(panel.transform, IsKh ? "បុត" : "Bot", 20, TextAnchor.MiddleLeft); botNameText.fontStyle = FontStyle.Bold; PlacePx(botNameText.transform, 932 + ox, 100, 70, 56);
            targetText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); targetText.fontStyle = FontStyle.Bold; targetText.color = new Color(1f, 0.85f, 0.4f); PlacePx(targetText.transform, 1005 + ox, 100, 360, 56);
            // Ball tracker: 6 small numbered balls, dimmed once potted.
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("Track_" + (i + 1)); go.transform.SetParent(panel.transform, false);
                var img = go.AddComponent<Image>(); img.sprite = CircleSprite(); img.color = ballColor[i + 1]; img.raycastTarget = false;
                trackerImgs[i] = img;
                PlacePx(go.transform, 1400 + ox + i * 48, 102, 44, 44);
                var t = MakeText(go.transform, (i + 1).ToString(), 18, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
                t.color = (i + 1 == 1 || i + 1 == 2 || i + 1 == 5) ? new Color(0.1f, 0.1f, 0.1f) : Color.white;
                var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }

            // Table (round 8 visual rebuild, red+gold luxury style):
            // rich mahogany rim, deep-green felt with a vignette texture,
            // gold trim lines around the felt, gold-rimmed pockets.
            // Size and positions are unchanged - physics is untouched.
            var rim = MakePanel(panel.transform, new Color(0.30f, 0.16f, 0.07f), CardView.RoundedSprite);
            PlacePx(rim.transform, tX0 - 26, TY0 - 26, (tX1 - tX0) + 52, (TY1 - TY0) + 52); rimRt = rim.transform;
            var felt = MakePanel(panel.transform, new Color(0.05f, 0.42f, 0.22f), CardView.RoundedSprite);
            var feltTex = Resources.Load<Texture2D>("Art/snooker_felt");
            if (feltTex != null) { felt.sprite = Sprite.Create(feltTex, new Rect(0, 0, feltTex.width, feltTex.height), new Vector2(0.5f, 0.5f), 100f); felt.color = Color.white; }
            PlacePx(felt.transform, tX0, TY0, tX1 - tX0, TY1 - TY0);
            tableRect = felt.GetComponent<RectTransform>();
            // Gold trim lines just inside the rim, hugging the felt edge.
            var gold = new Color(0.85f, 0.65f, 0.15f);
            var trimT = MakePanel(panel.transform, gold, null); trimT.raycastTarget = false; PlacePx(trimT.transform, tX0, TY0 - 6, tX1 - tX0, 6); trimTopRt = trimT.transform;
            var trimB = MakePanel(panel.transform, gold, null); trimB.raycastTarget = false; PlacePx(trimB.transform, tX0, TY1, tX1 - tX0, 6); trimBottomRt = trimB.transform;
            var trimL = MakePanel(panel.transform, gold, null); trimL.raycastTarget = false; PlacePx(trimL.transform, tX0 - 6, TY0, 6, TY1 - TY0); trimLeftRt = trimL.transform;
            var trimR = MakePanel(panel.transform, gold, null); trimR.raycastTarget = false; PlacePx(trimR.transform, tX1, TY0, 6, TY1 - TY0); trimRightRt = trimR.transform;
            for (int i = 0; i < 6; i++)
            {
                var ring = MakePanel(panel.transform, gold, CircleSprite()); ring.raycastTarget = false;
                PlacePx(ring.transform, pockets[i].x - 38, pockets[i].y - 38, 76, 76); pocketRingRts[i] = ring.transform;
                var pk = MakePanel(panel.transform, new Color(0.05f, 0.08f, 0.05f), CircleSprite());
                PlacePx(pk.transform, pockets[i].x - 30, pockets[i].y - 30, 60, 60); pocketRts[i] = pk.transform;
            }
            cueLine = MakeLine(panel.transform, new Color(1f, 1f, 1f, 0.75f));
            targetLine = MakeLine(panel.transform, new Color(1f, 0.85f, 0.2f, 0.9f));
            ghostImg = MakePanel(panel.transform, new Color(1f, 1f, 1f, 0.9f), RingSprite()); ghostImg.raycastTarget = false;
            ghostImg.gameObject.SetActive(false);
            // Cue stick (round 8): drawn in the selected cue's colours
            // while aiming. Created before the balls so the balls render
            // on top of the cue tip. Segments are plain "lines" reusing
            // SetLine; colours are applied by ApplyCueColours().
            cueTipImg = MakeLine(panel.transform, Color.white);
            cueShaftImg = MakeLine(panel.transform, Color.white);
            cueRing1Img = MakeLine(panel.transform, Color.white);
            cueButt1Img = MakeLine(panel.transform, Color.white);
            cueRing2Img = MakeLine(panel.transform, Color.white);
            cueButt2Img = MakeLine(panel.transform, Color.white);
            ApplyCueColours();
            HideCueStick();
            for (int i = 0; i < BALLS; i++)
            {
                var go = new GameObject("Ball_" + i); go.transform.SetParent(panel.transform, false);
                var img = go.AddComponent<Image>(); img.sprite = CircleSprite(); img.color = ballColor[i]; img.raycastTarget = false;
                ballImgs[i] = img;
                if (i > 0)
                {
                    var t = MakeText(go.transform, i.ToString(), 20, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
                    t.color = (i == 1 || i == 2 || i == 5) ? new Color(0.1f, 0.1f, 0.1f) : Color.white;
                    var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                }
            }
            // Pulsing gold ring around the ball to pot next (round 8):
            // the phone test showed the player aiming at the wrong ball,
            // so the target is now unmistakable.
            targetRingImg = MakePanel(panel.transform, new Color(1f, 0.85f, 0.25f), RingSprite()); targetRingImg.raycastTarget = false;
            targetRingImg.gameObject.SetActive(false);
            // Power bar + SHOOT (bottom-anchored: same position on a
            // 16:9 screen, always visible on wider displays).
            var powerLabel = MakeText(panel.transform, "POWER", 22, TextAnchor.MiddleLeft); powerLabel.fontStyle = FontStyle.Bold;
            PlaceBottom(powerLabel.transform, 120 + ox, 56 + safeBottom, 150, 56); powerLabelRt = powerLabel.transform;
            if (IsKh)
            {
                var sp = LabelSprite("power");
                if (sp != null)
                {
                    powerLabel.gameObject.SetActive(false);
                    var pi = MakePanel(panel.transform, Color.white, sp); pi.preserveAspect = true; pi.raycastTarget = false;
                    PlaceBottom(pi.transform, 120 + ox, 56 + safeBottom, 150, 56); powerLabelKhRt = pi.transform;
                }
            }
            var barBg = MakePanel(panel.transform, new Color(0.15f, 0.15f, 0.15f), CardView.RoundedSprite);
            PlaceBottom(barBg.transform, 290 + ox, 66 + safeBottom, 580, 34);
            powerBarRt = barBg.GetComponent<RectTransform>();
            powerFill = MakePanel(panel.transform, new Color(0.95f, 0.65f, 0.05f), CardView.RoundedSprite);
            powerFill.raycastTarget = false;
            powerText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); powerText.fontStyle = FontStyle.Bold;
            PlaceBottom(powerText.transform, 880 + ox, 61 + safeBottom, 90, 44);
            shootBtn = MakeButton(panel.transform, "shoot", "SHOOT", 1500, 968, 300, 60, 24, new Color(0.95f, 0.65f, 0.05f));
            PlaceBottom(shootBtn.transform, 1500 + ox, 52 + safeBottom, 300, 60);
            shootBtn.onClick.AddListener(OnShoot);
            // CUE button (round 8): opens the cue picker mid-game.
            cueBtn = MakeButton(panel.transform, "cue", "CUE", 1100 + ox, 968, 180, 60, 20, new Color(0.38f, 0.09f, 0.09f));
            PlaceBottom(cueBtn.transform, 1100 + ox, 52 + safeBottom, 180, 60); cueBtnRt = cueBtn.transform;
            var cueT = cueBtn.GetComponentInChildren<Text>(); if (cueT != null) cueT.color = new Color(1f, 0.85f, 0.4f);
            cueBtn.onClick.AddListener(() => { SoundManager.Click(); if (cuePopup != null) cuePopup.SetActive(!cuePopup.activeSelf); });
            BuildCuePopup();

            BuildInfoPanel();
            NewGame();
            panel.SetActive(false);
        }

        private void BuildInfoPanel()
        {
            infoPanel = new GameObject("InfoPanel"); infoPanel.transform.SetParent(panel.transform, false);
            var bg = infoPanel.AddComponent<Image>(); bg.color = new Color(0.02f, 0.06f, 0.05f, 0.92f);
            var rt = infoPanel.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var card = MakePanel(infoPanel.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlacePx(card.transform, 560 + ox, 200, 800, 720); infoCardRt = card.transform;
            // Game icon in the header (same art as the enlarged lobby card).
            var iconTex = Resources.Load<Texture2D>("MiniGames/icon_snooker");
            if (iconTex != null)
            {
                var iconSp = Sprite.Create(iconTex, new Rect(0, 0, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 100f);
                var icon = MakePanel(infoPanel.transform, Color.white, iconSp); icon.preserveAspect = true; icon.raycastTarget = false;
                PlacePx(icon.transform, 600 + ox, 222, 96, 96); infoIconRt = icon.transform;
            }
            var title = MakeText(infoPanel.transform, "SNOOKER", 44, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; title.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(title.transform, 706 + ox, 230, 614, 80); infoTitleRt = title.transform;
            string how = IsKh
                ? "បាល់ 6 គ្រាប់ លេខ 1 ដល់ 6\nបាញ់តាមលំដាប់ លេខតូចទៅធំ\nបាញ់ចូល = បាញ់ម្តងទៀត\nបាញ់ខុស = ឆ្លាស់វេនឲ្យបុត\nអ្នកណាបាញ់ចូលអស់ 6 មុន = ឈ្នះ\n\nអូសលើតុដើម្បីតម្រង់ទិស\nអូសរបារកម្លាំង រួចចុច SHOOT"
                : "6 balls, numbered 1 to 6\nPot in order, smallest first\nPot = shoot again\nMiss = bot's turn\nFirst to pot all 6 wins\n\nDrag on the table to aim\nDrag the power bar, then tap SHOOT";
            var howText = MakeText(infoPanel.transform, how, 24, TextAnchor.MiddleCenter);
            howText.color = Color.white;
            PlacePx(howText.transform, 620 + ox, 330, 680, 270); infoHowRt = howText.transform;
            // Cue picker row (round 8): all 4 approved cue designs, tap
            // one to select it. The choice is saved (tienlen_cue) and the
            // in-game cue stick is drawn in that design's colours.
            var cueLabel = MakeText(infoPanel.transform, IsKh ? "ដំបង៖" : "Cue:", 22, TextAnchor.MiddleLeft); cueLabel.fontStyle = FontStyle.Bold; cueLabel.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(cueLabel.transform, 620 + ox, 610, 120, 30); infoCueLabelRt = cueLabel.transform;
            for (int i = 0; i < 4; i++) infoCueFrames[i] = MakeCueThumb(infoPanel.transform, i, 620 + ox + i * 180, 645, 160, 100, out infoCueThumbRts[i]);
            var playBtn = MakeButton(infoPanel.transform, "play", "PLAY", 760 + ox, 760, 400, 80, 30, new Color(0.95f, 0.65f, 0.05f));
            infoPlayRt = playBtn.transform;
            playBtn.onClick.AddListener(() => { SoundManager.Click(); started = true; infoPanel.SetActive(false); UpdateGuide(); });
            // X (close): go back to the lobby without pressing PLAY.
            var closeBtn = MakeButton(infoPanel.transform, "X", "X", 1290 + ox, 220, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            infoCloseRt = closeBtn.transform;
            closeBtn.onClick.AddListener(() => { SoundManager.Click(); infoPanel.SetActive(false); if (UI != null) UI.ReturnToLobby(); });
            var xT = closeBtn.GetComponentInChildren<Text>();
            if (xT != null) xT.color = Color.white;
        }

        // Recompute the room offset from the CURRENT canvas size and
        // re-place everything that depends on it. Build() runs in
        // Bootstrap.Awake(), before the WebGL canvas reaches its final
        // size, so the ox computed there is stale (0 on a 1920x943
        // window, leaving the whole room 64 px left of centre). Show()
        // and Update() run long after startup, when the size is final.
        // The delta shift keeps pockets / homes / ball positions aligned
        // with the table, so it is safe mid-game too.
        private void ApplyOx()
        {
            if (panel == null) return;
            float cw, ch; CardView.CanvasSize(out cw, out ch);
            float newOx = Mathf.Max(0f, (cw - 1920f) / 2f);
            float d = newOx - ox;
            ComputeSafeLayout();
            bool layoutChanged = SafeLayoutChanged();
            if (Mathf.Approximately(d, 0f) && !layoutChanged) return;
            if (!Mathf.Approximately(d, 0f))
            {
                ox = newOx; tX0 = TX0 + ox; tX1 = TX1 + ox;
                for (int i = 0; i < 6; i++) pockets[i] = new Vector2(pockets[i].x + d, pockets[i].y);
                for (int i = 0; i < BALLS; i++) { home[i] = new Vector2(home[i].x + d, home[i].y); pos[i] = new Vector2(pos[i].x + d, pos[i].y); }
            }
            float boxH = headShift > 0f ? 54f : 60f;
            if (titleRt != null) PlacePx(titleRt, 30 + safeLeft + ox, titleY, 420, headShift > 0f ? 62f : 70f);
            if (titleKhRt != null) PlacePx(titleKhRt, 30 + safeLeft + ox, titleY + 6, 300, boxH);
            if (turnText != null) PlacePx(turnText.transform, 700 + ox, titleY + 6, turnW, boxH);
            if (profGoRt != null) PlacePx(profGoRt, profX + ox, titleY, topH, topH);
            if (profileAvatarImg != null) PlacePx(profileAvatarImg.transform, 4, 4, topH - 8, topH - 8);
            if (profileFrameImg != null) PlacePx(profileFrameImg.transform, 0, 0, topH, topH);
            if (coinsText != null) PlacePx(coinsText.transform, coinsX + ox, titleY + 6, 220, boxH);
            if (coinsGoRt != null) PlacePx(coinsGoRt, coinsX + ox, titleY + 6, 220, boxH);
            if (settingsBtn != null) PlacePx(settingsBtn.transform, setX + ox, titleY + 2, 100, topH);
            if (exitBtn != null) PlacePx(exitBtn.transform, exitX + ox, titleY + 2, 100, topH);
            if (statusText != null) PlacePx(statusText.transform, 30 + ox, 100, 540, 56);
            if (youChipImg != null) PlacePx(youChipImg.transform.parent, 580 + ox, 102, 46, 46);
            if (youNameText != null) PlacePx(youNameText.transform, 632 + ox, 100, 70, 56);
            if (scoreText != null) PlacePx(scoreText.transform, 705 + ox, 98, 170, 56);
            if (botChipImg != null) PlacePx(botChipImg.transform.parent, 880 + ox, 102, 46, 46);
            if (botNameText != null) PlacePx(botNameText.transform, 932 + ox, 100, 70, 56);
            if (targetText != null) PlacePx(targetText.transform, 1005 + ox, 100, 360, 56);
            for (int i = 0; i < 6; i++) if (trackerImgs[i] != null) PlacePx(trackerImgs[i].transform, 1400 + ox + i * 48, 102, 44, 44);
            if (rimRt != null) PlacePx(rimRt, tX0 - 26, TY0 - 26, (tX1 - tX0) + 52, (TY1 - TY0) + 52);
            if (tableRect != null) PlacePx(tableRect, tX0, TY0, tX1 - tX0, TY1 - TY0);
            if (trimTopRt != null) PlacePx(trimTopRt, tX0, TY0 - 6, tX1 - tX0, 6);
            if (trimBottomRt != null) PlacePx(trimBottomRt, tX0, TY1, tX1 - tX0, 6);
            if (trimLeftRt != null) PlacePx(trimLeftRt, tX0 - 6, TY0, 6, TY1 - TY0);
            if (trimRightRt != null) PlacePx(trimRightRt, tX1, TY0, 6, TY1 - TY0);
            for (int i = 0; i < 6; i++)
            {
                if (pocketRingRts[i] != null) PlacePx(pocketRingRts[i], pockets[i].x - 38, pockets[i].y - 38, 76, 76);
                if (pocketRts[i] != null) PlacePx(pocketRts[i], pockets[i].x - 30, pockets[i].y - 30, 60, 60);
            }
            if (powerLabelRt != null) PlaceBottom(powerLabelRt, 120 + ox, 56 + safeBottom, 150, 56);
            if (powerLabelKhRt != null) PlaceBottom(powerLabelKhRt, 120 + ox, 56 + safeBottom, 150, 56);
            if (powerBarRt != null) PlaceBottom(powerBarRt, 290 + ox, 66 + safeBottom, 580, 34);
            if (powerText != null) PlaceBottom(powerText.transform, 880 + ox, 61 + safeBottom, 90, 44);
            if (shootBtn != null) PlaceBottom(shootBtn.transform, 1500 + ox, 52 + safeBottom, 300, 60);
            if (cueBtnRt != null) PlaceBottom(cueBtnRt, 1100 + ox, 52 + safeBottom, 180, 60);
            if (cuePopupCardRt != null) PlacePx(cuePopupCardRt, 560 + ox, 380, 800, 280);
            if (cuePopupTitleRt != null) PlacePx(cuePopupTitleRt, 610 + ox, 400, 700, 50);
            if (cuePopupCloseRt != null) PlacePx(cuePopupCloseRt, 1290 + ox, 390, 54, 54);
            for (int i = 0; i < 4; i++)
            {
                if (popupCueThumbRts[i] != null) PlacePx(popupCueThumbRts[i], 620 + ox + i * 180, 460, 160, 100);
                if (popupCueNameRts[i] != null) PlacePx(popupCueNameRts[i], 620 + ox + i * 180, 565, 160, 30);
            }
            if (infoCardRt != null) PlacePx(infoCardRt, 560 + ox, 200, 800, 720);
            if (infoIconRt != null) PlacePx(infoIconRt, 600 + ox, 222, 96, 96);
            if (infoTitleRt != null) PlacePx(infoTitleRt, 706 + ox, 230, 614, 80);
            if (infoHowRt != null) PlacePx(infoHowRt, 620 + ox, 330, 680, 270);
            if (infoCueLabelRt != null) PlacePx(infoCueLabelRt, 620 + ox, 610, 120, 30);
            for (int i = 0; i < 4; i++) if (infoCueThumbRts[i] != null) PlacePx(infoCueThumbRts[i], 620 + ox + i * 180, 645, 160, 100);
            if (infoPlayRt != null) PlacePx(infoPlayRt, 760 + ox, 760, 400, 80);
            if (infoCloseRt != null) PlacePx(infoCloseRt, 1290 + ox, 220, 54, 54);
            UpdatePowerFill();
            RebuildBalls();
            UpdateGuide();
        }

        public void Show() { ApplyOx(); if (gameOver) NewGame(); panel.SetActive(true); if (!started && infoPanel != null) infoPanel.SetActive(true); RefreshCoins(); RefreshProfileAvatar(); RefreshScore(); UpdateGuide(); SetStatus(""); }
        public bool IsInfoOpen { get { return infoPanel != null && infoPanel.activeSelf; } }
        public void Hide() { if (panel != null) panel.SetActive(false); }
        public void RefreshCoins() { if (coinsText != null) coinsText.text = CoinWallet.Balance.ToString("N0"); }
        private void RefreshProfileAvatar()
        {
            if (UI == null) return;
            var av = UI.GetAvatarSprite(); var fr = UI.GetFrameSprite();
            // A null sprite renders as a WHITE box: hide the image instead
            // of leaving a missing-image rectangle on screen.
            if (profileAvatarImg != null) { if (av != null) profileAvatarImg.sprite = av; profileAvatarImg.gameObject.SetActive(av != null); }
            if (profileFrameImg != null) { if (fr != null) profileFrameImg.sprite = fr; profileFrameImg.gameObject.SetActive(fr != null); }
            if (youChipImg != null && av != null) youChipImg.sprite = av;
        }

        // ---------- game flow ----------
        public void NewGame()
        {
            for (int i = 0; i < BALLS; i++) { pos[i] = home[i]; vel[i] = Vector2.zero; active[i] = true; }
            score[0] = 0; score[1] = 0;
            humanTurn = true; gameOver = false; simulating = false; started = false; botTimer = -1f;
            aiming = false; power = 0.55f; aimDir = Vector2.right;
            cueIndex = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_cue", 0), 0, 3);
            ApplyCueColours(); RefreshCueSelection();
            if (UI != null) UI.HideMiniGameResult();
            if (infoPanel != null) infoPanel.SetActive(true);
            SetStatus(IsKh ? "ចុច PLAY ដើម្បីចាប់ផ្តើម" : "Tap PLAY to start");
            RefreshScore(); RebuildBalls(); UpdatePowerFill(); UpdateGuide();
        }
        // Rematch from the results panel: start straight into the game,
        // without showing the how-to panel again.
        public void NewGameDirect()
        {
            NewGame();
            started = true;
            if (infoPanel != null) infoPanel.SetActive(false);
            SetStatus("");
            UpdateGuide();
        }

        private void UpdatePowerFill()
        {
            if (powerFill == null) return;
            PlaceBottom(powerFill.transform, 290 + ox, 66 + safeBottom, 580f * power, 34);
        }
        private void RebuildBalls()
        {
            for (int i = 0; i < BALLS; i++)
            {
                if (ballImgs[i] == null) continue;
                ballImgs[i].gameObject.SetActive(active[i]);
                if (active[i]) PlacePx(ballImgs[i].transform, pos[i].x - R, pos[i].y - R, R * 2, R * 2);
            }
            PositionTargetRing(52f);
        }
        private Vector2 ScreenToTable(Vector2 screenPos)
        {
            Vector2 local;
            if (tableRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(tableRect, screenPos, null, out local)) return new Vector2(-1, -1);
            return new Vector2(local.x + 960f + ox, 550f - local.y); // + ox: the table (and balls) are shifted right by ox on wide screens
        }
        private void UpdateGuide()
        {
            if (!started || gameOver || simulating || !active[0]) { HideAim(); return; }
            // Ray from the cue ball along aimDir: first ball hit (smallest
            // contact distance along the ray).
            targetBall = -1;
            float bestHit = float.MaxValue;
            for (int i = 1; i < BALLS; i++)
            {
                if (!active[i]) continue;
                Vector2 rel = pos[i] - pos[0];
                float t = Vector2.Dot(rel, aimDir);
                if (t <= 0) continue;
                Vector2 closest = pos[0] + aimDir * t;
                float d = Vector2.Distance(closest, pos[i]);
                if (d >= 2f * R) continue;
                float hit = t - Mathf.Sqrt((2f * R) * (2f * R) - d * d);
                if (hit < bestHit) { bestHit = hit; targetBall = i; }
            }
            float cueLen = 320f;
            if (targetBall >= 0)
            {
                ghostPos = pos[0] + aimDir * Mathf.Max(0f, bestHit);
                targetDir = (pos[targetBall] - ghostPos).normalized;
                cueLen = Vector2.Distance(pos[0], ghostPos);
                // Target line: from the target ball toward its best pocket.
                int bestPocket = 0; float bestDot = -2f;
                for (int i = 0; i < 6; i++)
                {
                    Vector2 pd = (pockets[i] - pos[targetBall]).normalized;
                    float dot = Vector2.Dot(pd, targetDir);
                    if (dot > bestDot) { bestDot = dot; bestPocket = i; }
                }
                Vector2 tEnd = pos[targetBall] + (pockets[bestPocket] - pos[targetBall]).normalized * 190f;
                SetLine(targetLine, pos[targetBall], tEnd, 5f);
                if (ghostImg != null)
                {
                    PlacePx(ghostImg.transform, ghostPos.x - R, ghostPos.y - R, R * 2, R * 2);
                    ghostImg.gameObject.SetActive(true);
                }
            }
            else
            {
                if (targetLine != null) targetLine.gameObject.SetActive(false);
                if (ghostImg != null) ghostImg.gameObject.SetActive(false);
                // No ball hit: line to the cushion.
                float t = float.MaxValue;
                if (aimDir.x > 0.01f) t = Mathf.Min(t, (tX1 - R - pos[0].x) / aimDir.x);
                if (aimDir.x < -0.01f) t = Mathf.Min(t, (tX0 + R - pos[0].x) / aimDir.x);
                if (aimDir.y > 0.01f) t = Mathf.Min(t, (TY1 - R - pos[0].y) / aimDir.y);
                if (aimDir.y < -0.01f) t = Mathf.Min(t, (TY0 + R - pos[0].y) / aimDir.y);
                if (t != float.MaxValue) cueLen = Mathf.Min(320f, t);
            }
            SetLine(cueLine, pos[0], pos[0] + aimDir * cueLen, 4f);
            UpdateCueStick();
        }
        private void OnShoot()
        {
            if (!started || gameOver || simulating || !humanTurn || !active[0]) return;
            if (power < 0.05f) { SetStatus(IsKh ? "កម្លាំងតិចពេក — អូសរបារកម្លាំង" : "Too little power - drag the power bar"); return; }
            Shoot(aimDir, power);
        }
        private void Shoot(Vector2 dir, float p)
        {
            shotTarget = LowestBall();
            pottedThisShot.Clear();
            float speed = 300f + p * 1300f;
            vel[0] = dir.normalized * speed;
            simulating = true; simTime = 0f; acc = 0f;
            HideAim();
            SoundManager.Card();
            SetStatus("");
        }
        private bool RespotSpotFree(Vector2 t, int ball)
        {
            if (t.x < tX0 + R || t.x > tX1 - R || t.y < TY0 + R || t.y > TY1 - R) return false;
            for (int i = 0; i < BALLS; i++)
            {
                if (i == ball || !active[i]) continue;
                if (Vector2.Distance(t, pos[i]) < 2f * R + 2f) return false;
            }
            return true;
        }
        private void Respot(int ball)
        {
            Vector2 spot = home[ball];
            Vector2[] tries = { spot, spot + new Vector2(40, 0), spot + new Vector2(-40, 0), spot + new Vector2(0, 40), spot + new Vector2(0, -40), spot + new Vector2(80, 0), spot + new Vector2(-80, 0) };
            foreach (var t in tries)
            {
                if (RespotSpotFree(t, ball)) { pos[ball] = t; active[ball] = true; return; }
            }
            // Round 8: the old code fell back to the (occupied) home spot
            // and stacked two balls on top of each other. Search outward
            // in rings until a free spot is found.
            for (int ring = 1; ring <= 8; ring++)
            {
                float rr = ring * 40f;
                for (int a = 0; a < 8; a++)
                {
                    float ang = a * Mathf.PI / 4f;
                    Vector2 t = spot + new Vector2(Mathf.Cos(ang) * rr, Mathf.Sin(ang) * rr);
                    if (RespotSpotFree(t, ball)) { pos[ball] = t; active[ball] = true; return; }
                }
            }
            pos[ball] = spot; active[ball] = true;
        }
        private void FinishShot()
        {
            simulating = false;
            int shooter = humanTurn ? 0 : 1;
            bool targetPotted = shotTarget >= 0 && pottedThisShot.Contains(shotTarget);
            bool cuePotted = pottedThisShot.Contains(0);
            // Score the target ball if potted. Ball 6 is the last ball in
            // order, so potting it wins the game.
            if (targetPotted)
            {
                score[shooter]++;
                if (shotTarget == 6)
                {
                    EndGame(shooter);
                    return;
                }
            }
            // Non-target balls are re-spotted (foul).
            foreach (int b in pottedThisShot)
            {
                if (b == shotTarget || b == 0) continue;
                Respot(b);
            }
            if (cuePotted) Respot(0);
            RebuildBalls();
            RefreshScore();
            bool keepTurn = targetPotted && !cuePotted;
            if (keepTurn)
            {
                SetStatus((humanTurn ? (IsKh ? "អ្នក" : "You") : "Bot") + (IsKh ? " បាញ់ចូលលេខ " : " potted ball ") + shotTarget + (IsKh ? " - បាញ់ម្តងទៀត" : " - shoot again"));
            }
            else
            {
                humanTurn = !humanTurn;
                // Round 8: the status line used to repeat "Your turn" /
                // "Bot's turn", which the turn text above already says.
                // Now it only says WHAT happened, and a wrong-ball foul
                // names the ball and the real target, so a potted ball
                // with no score change is never a mystery.
                int next = LowestBall();
                if (cuePotted) SetStatus(IsKh ? "ហ្វូល! បាល់សត្រូវបាញ់ចូល - បាល់សដាក់វិញ" : "Foul! Cue ball potted - cue ball re-spotted");
                else if (!targetPotted && pottedThisShot.Count > 0) SetStatus((IsKh ? "ហ្វូល! បាល់លេខ " : "Foul! Ball ") + pottedThisShot[0] + (IsKh ? " មិនមែនគោលដៅ - ត្រូវបាញ់លេខ " : " is not the target - aim at ball ") + next);
                else SetStatus("");
            }
            RefreshScore();
            if (!gameOver && !humanTurn) { botTimer = 1.2f; HideAim(); }
            else if (!gameOver) UpdateGuide();
        }
        private void EndGame(int winner)
        {
            gameOver = true;
            RefreshScore();
            SetStatus(winner == 0 ? (IsKh ? "អ្នកឈ្នះ! បាញ់ចូលបាល់ទាំង 6" : "You win! You potted all 6 balls") : (IsKh ? "បុតឈ្នះ! បុតបាញ់ចូលបាល់ទាំង 6" : "Bot wins! Bot potted all 6 balls"));
            if (winner == 0) SoundManager.Win(); else SoundManager.Lose();
            if (UI != null) UI.ShowMiniGameResult(winner == 0, winner == 0 ? 5000 : 0);
        }
        private void BotTurn()
        {
            if (gameOver || humanTurn || simulating) return;
            int target = LowestBall();
            if (target < 0) return;
            Vector2 dir; float p;
            SnookerBot.ChooseShot(pos[0], pos[target], pockets, R, out dir, out p);
            aimDir = dir;
            Shoot(dir, p);
        }

        // ---------- input ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            ApplyOx(); // re-centre if the canvas size settled late (or resized)
            if (simulating)
            {
                acc += Time.deltaTime; simTime += Time.deltaTime;
                int steps = 0;
                while (acc >= DT && steps < 10)
                {
                    SnookerPhysics.Step(pos, vel, active, pockets, tX0, TY0, tX1, TY1, DT, pottedThisShot);
                    acc -= DT; steps++;
                }
                RebuildBalls();
                if (SnookerPhysics.AllStopped(vel, active) || simTime > 8f)
                {
                    for (int i = 0; i < BALLS; i++) vel[i] = Vector2.zero;
                    RebuildBalls();
                    FinishShot();
                }
                return;
            }
            if (UI != null && UI.IsOverlayOpen) return;
            if (cuePopup != null && cuePopup.activeSelf) return;
            if (!gameOver && !humanTurn && botTimer > 0f)
            {
                botTimer -= Time.deltaTime;
                if (botTimer <= 0f) { botTimer = -1f; BotTurn(); }
            }
            if (!humanTurn) HideAim();
            if (!started || gameOver || !humanTurn) return;
            PositionTargetRing(52f + 4f * Mathf.Sin(Time.time * 4f));
            if (shootBtn != null) shootBtn.interactable = true;
            Vector2 mpos = Vector2.zero; bool down = false, held = false;
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                mpos = t.position;
                down = t.phase == TouchPhase.Began; held = t.phase == TouchPhase.Moved || t.phase == TouchPhase.Began || t.phase == TouchPhase.Stationary;
            }
            else
            {
                mpos = Input.mousePosition;
                down = Input.GetMouseButtonDown(0); held = Input.GetMouseButton(0);
            }
            if (!down && !held) { aiming = false; return; }
            // Power bar drag?
            if (powerBarRt != null && RectTransformUtility.RectangleContainsScreenPoint(powerBarRt, mpos, null))
            {
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(powerBarRt, mpos, null, out local))
                {
                    float w = powerBarRt.rect.width;
                    power = Mathf.Clamp01((local.x + w / 2f) / w);
                    UpdatePowerFill(); RefreshScore();
                }
                return;
            }
            // Aim drag on the table only (not on buttons / the power bar).
            if (tableRect == null || !RectTransformUtility.RectangleContainsScreenPoint(tableRect, mpos, null)) { aiming = false; return; }
            Vector2 tp = ScreenToTable(mpos);
            if (tp.x < 0) { aiming = false; return; }
            if (!aiming && !down) return;
            aiming = true;
            Vector2 d = tp - this.pos[0];
            if (d.magnitude > 5f)
            {
                aimDir = d.normalized;
                UpdateGuide();
            }
        }
    }
}
