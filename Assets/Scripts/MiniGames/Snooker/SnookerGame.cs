using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TienLen.Core;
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
    // Aim (Neang 2026-12-10, revised: do NOT set the direction
    // entirely on the cue anymore): the TARGET POINT on the table
    // sets the direction — tap/drag a point inside the felt and the
    // cue points from the cue ball toward it (cue-ball line +
    // target-ball line + ghost ball). Dragging the back of the cue
    // still works as a second way to adjust the aim.
    // Power: drag the VERTICAL power bar on the LEFT (or tap +
    // / -), then SHOOT on the right. Spin: tap SPIN, drag the red dot
    // on the big cue ball in the dialog (top = follow,
    // bottom = draw, sides = english); CENTRE resets it, DONE keeps it.
    // An info panel with a short how-to-play and a PLAY button opens first.
    // NOTE: a separate implementation already exists as TienLen.UI.Snooker
    // (Assets/Scripts/UI/Snooker.cs). This module lives in its own
    // namespace (TienLen.MiniGames) with its own class names, so both can
    // compile side by side; the parent should wire only one into UIManager.
    public class SnookerGame : MonoBehaviour
    {
        public UIManager UI;

        // Table (v16, Neang 2026-12-13: banner stays visible in
        // Snooker, so the table is ~10% smaller and raised up):
        // 309..1551 x 240..798 in the 1920x1080 reference canvas.
        // The lowest pocket ring ends at y=878, clear of the bottom
        // banner band. Pockets stay FULLY OUTSIDE the table with the
        // 4-unit gap. Left margin holds the vertical power column;
        // right margin holds the tray + SHOOT/CUE/SPIN/nudge column.
        private const float TX0 = 309f, TY0 = 240f, TX1 = 1551f, TY1 = 798f;
        // Left vertical power column: label + % on top, "+" button,
        // vertical bar, "-" button. Column centre x = 120 (+ox on wide
        // screens), so it stays glued to the table's left edge.
        private const float PowerColX = 40f;    // label / % text left edge (label 120 wide, % text 160 wide)
        private const float PowerLabelY = 200f; // "POWER" label top
        private const float PowerPctY = 244f;   // "%" text top
        private const float PowerUpY = 290f;    // "+" button top (90x60)
        private const float PowerBarX = 90f;    // vertical bar left edge (60 wide)
        private const float PowerBarY = 360f;   // vertical bar top edge
        private const float PowerBarW = 60f;
        private const float PowerBarH = 330f;   // vertical bar height
        private const float PowerDownY = 700f;  // "-" button top (90x60)
        // Room centring (match 0.5 scaler): on wider screens the canvas
        // is wider than 1920, so the whole table shifts right by ox and
        // the physics bounds shift with it (tX0/tX1).
        private float ox;
        private float tX0 = TX0, tX1 = TX1;
        private const float R = 20f;    // ball radius (Neang 2026-12-10: balls a bit bigger; was 17)
        private const float DT = 1f / 120f;
        private const int BALLS = 7; // 0 = cue, 1..6 = numbered balls

        private readonly Vector2[] home = new Vector2[BALLS];
        private readonly Color[] ballColor = new Color[BALLS];
        private readonly Vector2[] pos = new Vector2[BALLS];
        private readonly Vector2[] vel = new Vector2[BALLS];
        private readonly bool[] active = new bool[BALLS];
        private readonly Vector2[] pockets = new Vector2[6]; // PHYSICS + aim mouth points: ON the table edge (corners + side midpoints). The bot, the guide and Step() all read these.
        private readonly Vector2[] pocketVis = new Vector2[6]; // VISUAL ring/hole centres only: outside the table with the gap Neang asked for. Never used by physics or the bot.
        private readonly int[] score = new int[2];
        private readonly List<int> pottedThisShot = new List<int>();

        private bool humanTurn = true;
        private bool gameOver;
        private bool simulating;
        private bool started; // info panel dismissed via PLAY
        // Practice mode (free table, no bot): started from the PRACTICE
        // button. No bot, no turn passing, no coin reward — clearing
        // the table just shows "Table cleared!". Cleared by NewGame();
        // NewGameDirect() (PLAY AGAIN) preserves it so a rematch
        // replays the same mode.
        private bool practice;
        private float simTime;
        private float acc;
        private float botTimer = -1f;
        // Bot aim display: after ChooseShot the bot's aim (cue + guide
        // lines) is shown for BotAimShow seconds before it shoots, so
        // the player can follow what the bot is doing — like the visible
        // CPU aim in 8 Ball Pool. botAiming is true only during that
        // show phase; botAimPower holds the exact power ChooseShot
        // picked, so the shot fired is identical to the chosen one.
        private bool botAiming;
        private float botAimPower;
        private const float BotAimShow = 1.2f;
        private Vector2 aimDir = Vector2.right;
        private bool aiming;
        // Fine-aim (item 5): slow-drag precision + nudge buttons.
        // Speed is measured in table units / second, so the threshold
        // is the same on every phone regardless of screen pixels.
        // Defect #1/#2 fix: a drag's meaning is decided on the press
        // that starts it (dragMode) by pure geometry — button rects,
        // then the cue-grab test, then the felt (v8: the old UI-raycast
        // version swallowed presses on the cue butt over the felt) —
        // never by "inside tableRect" — the bottom-row buttons overlap
        // the felt on short screens, so a SHOOT tap used to swing the
        // aim toward the button before OnShoot fired. While dragging,
        // the aim turns by the change in the pointer's angle around the
        // cue ball (relative aim), never by snapping to the finger
        // mid-drag: the old snap is what flipped the sign and jumped
        // up to 6.5x per sweep.
        // Aim model (Neang 2026-12-10): the FRONT of the cue (the tip)
        // determines the position — it points at the target — and the
        // BACK of the cue is what you drag to adjust: dragging the
        // back swings the cue around the cue ball so the tip lines up
        // on the target. The grab zone is the whole cue (tip R+2 to
        // butt end R+520, tolerance CueGrabTol) because a press on the
        // cue must never snap the aim backwards — the old tap-to-aim
        // did exactly that when the finger landed on the cue behind
        // the ball. The butt often sticks out past the table edge,
        // where the felt hit-test cannot see it, so the grab is tested
        // in table coords anywhere on screen (ScreenToTableAnywhere).
        private const float FineAimScale = 0.3f;    // slow drag moves the aim at 30% of the finger
        private const float FineAimSpeed = 350f;    // below this drag speed = slow (precision) drag
        private const float FineAimStepDeg = 0.5f;  // nudge button step per tap
        private const float MinAimRadius = 44f;     // finger closer than this to the cue ball holds the aim: the angle there is meaningless (was 40 with R=17; keeps the same ~23 clearance from the bigger ball edge)
        private const float AimFullSpeed = 1000f;   // drag speed at/above which the aim tracks the finger 1:1
        private const float CueGrabStart = R + 2f;  // cue tip (front): the pointer
        private const float CueGrabEnd = R + 520f;  // cue butt end (back): the handle (matches UpdateCueStick p6)
        private const float CueGrabTol = 60f;       // finger tolerance around the cue (design units)
        private enum DragMode { None, CueButt, TableAim, Power }
        private DragMode dragMode = DragMode.None;
        private float lastPointerAngle;             // pointer angle around the cue ball at the last drag frame (deg, table space)
        private float dragSpeedSmooth;              // smoothed pointer speed, table units / s
        private Vector2 lastAimTable;
        private float lastAimTime = -1f;
        private bool fineAimHintShown;
        private int targetBall = -1;
        private Vector2 ghostPos, targetDir;
        private float power = 0.55f;
        private int shotTarget = -1;
        // Spin (lead 3): cue-ball strike point from the spin dialog,
        // -1..1 per axis (y+ = top/follow, y- = bottom/draw, x = side
        // spin). Persists across shots until changed or CENTRE/NewGame.
        // The bot never uses spin: BotTurn calls Shoot(dir, p), which
        // passes Vector2.zero.
        private Vector2 spinOffset = Vector2.zero;
        // Per-shot physics state (owned by the game, passed to
        // SnookerPhysics.Step in the simulating branch).
        private readonly bool[] sliding = new bool[BALLS];
        private readonly float[] slideTime = new float[BALLS];
        private readonly Vector2[] ballSpin = new Vector2[BALLS];
        // Spin dialog: SPIN button in the bottom row + dialog with a big
        // cue ball and a draggable red dot.
        private GameObject spinDialog;
        private Button spinBtn;
        private Image spinBtnImg;
        private RectTransform spinBallRt, spinDotRt;
        private Transform spinBtnRt, spinDialogCardRt, spinDialogTitleRt, spinHintRt, spinCentreRt, spinDoneRt, spinCloseRt;
        private const float SpinDotRadius = 102f; // px the red dot may travel from the ball centre

        private GameObject panel;
        private GameObject infoPanel;
        private RectTransform tableRect;
        private Image[] ballImgs = new Image[BALLS];
        private Image[] trackerImgs = new Image[6];
        // Lead 2: level star badges on the seat chips + potted-ball tray
        // (narrow rail along the right edge of the table).
        private Text youLevelText, botLevelText;
        private Image youLevelStarImg, botLevelStarImg;
        private Transform trayRailRt, trayRailRt2;
        private Transform[] traySlotRts = new Transform[6];
        private Image[] traySlotBalls = new Image[6];
        // Aim guide (8 Ball Pool style): cueLine = white cue path,
        // objLine = yellow object-ball direction (replaces the old
        // pale-gold targetLine), deflectLine = blue cue-ball deflection
        // after contact. ghostImg is the white ghost-ball ring.
        private Image cueLine, objLine, deflectLine, ghostImg, powerFill;
        // Will-hit label: names the first ball the cue will hit, shown
        // just above the ghost ring while aiming (players kept hitting
        // the wrong ball first in clusters because nothing named it).
        private Image willHitBg;
        private Text willHitText;
        private RectTransform powerBarRt;
        private Text statusText, turnText, scoreText, targetText, coinsText, powerText;
        // Shot feedback (spec item 6): small persistent "last shot"
        // line under the status line.
        private Text lastShotText;
        private Button shootBtn, exitBtn, settingsBtn;
        private Button resignBtn; // defect #4: abandon the game, back to the info panel
        private Transform resignRt;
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
        // Item 7: bot difficulty ladder (PlayerPrefs tienlen_bot_diff:
        // 0 Easy, 1 Medium, 2 Pro; default 2 Pro, per Neang's order).
        private int botDiff = 2;
        // Match set (Neang 2026-12-10): number of games in the set,
        // picked in the info panel before PLAY (1 / 3 / 5, PlayerPrefs
        // tienlen_matchlen_snooker, default 1). The shared set lives in
        // UIManager (StartMatchSet / RecordMatchGame / EndMatchSet /
        // MatchSetTallyText); this side only picks the length, records
        // each finished game and shows the live tally. Same pattern as
        // Dominoes (matchLen / matchLenBtns / matchLenVals).
        private int matchLen = 1;
        private readonly Button[] matchLenBtns = new Button[3];
        private static readonly int[] matchLenVals = { 1, 3, 5 };
        private Text matchTallyText;
        private Transform matchTallyRt;
        private Image[] infoDiffFrames = new Image[3];
        private Transform infoDiffLabelRt;
        private Transform[] infoDiffBtnRts = new Transform[3];
        private Transform infoMatchLabelRt;
        private Transform[] infoMatchLenBtnRts = new Transform[3];
        private GameObject cuePopup;
        private Button cueBtn;
        private Button nudgeLeftBtn, nudgeRightBtn; // fine-aim nudge (item 5)
        // Nudge hold-to-repeat (v8 fix for D1): holding < / > keeps
        // rotating, so the buttons are a real fallback when the aim
        // is stuck far off — a plain tap is still exactly one 0.5 deg
        // step from the button's own onClick; the repeat only starts
        // after NudgeRepeatDelay, so a tap never double-steps.
        // 360 deg sweep (Neang 2026-12-10): the repeat step
        // accelerates while held (0.5 deg, then 2 deg, then 5 deg),
        // so holding a button sweeps a full circle in ~10 s instead
        // of ~86 s at a flat 0.5 deg/step.
        private int nudgeHeldDir;              // -1 / 0 / +1 while a nudge button is held
        private float nudgeNextRepeat = -1f;   // next repeat step time while held
        private float nudgeHeldSince = -1f;    // Time.time the current hold started
        private const float NudgeRepeatDelay = 0.35f;    // hold this long before repeating
        private const float NudgeRepeatInterval = 0.12f; // then one step per interval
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
        private Transform infoCardRt, infoIconRt, infoTitleRt, infoHowRt, infoPlayRt, infoPracticeRt, infoCloseRt;
        // Diff-button texts, re-coloured by RefreshBotDiffSelection so
        // the selected (gold-filled) card gets dark readable text.
        private Text[] infoDiffLevel = new Text[3];
        private Text[] infoDiffOpp = new Text[3];
        private Text[] infoDiffHint = new Text[3];
        // Info-panel fit (round 9): vertical scale + top offset so the
        // whole card (PLAY/PRACTICE included) fits the real canvas
        // height on wide phones (~960 units, not 1080).
        private float infoScale = 1f, infoTop = 200f;
        // How-to-play overlay (8 illustrated panels): the overlay root
        // + its card (children are placed in card-local coords, so
        // ApplyOx only re-places the card) + the info-panel button.
        private GameObject howToPanel;
        private Transform howToCardRt, infoHowToBtnRt;
        private Transform infoCueLabelRt;
        private Transform[] infoCueThumbRts = new Transform[4];
        private Transform cueBtnRt, cuePopupCardRt, cuePopupTitleRt, cuePopupCloseRt;
        private Transform nudgeLeftRt, nudgeRightRt; // fine-aim nudge (item 5)
        private Transform powerUpRt, powerDownRt; // vertical power column: "+" / "-" buttons
        private Transform[] popupCueThumbRts = new Transform[4];
        private Transform[] popupCueNameRts = new Transform[4];

        private bool IsKh { get { return Lang.IsKh; } }
        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        private static Font khFont;
        private static Font KhFont { get { if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular"); return khFont; } }
        private Font UiFont { get { return Lang.CurrentFont; } }
        private static Sprite LabelSprite(string key)
        {
            var tex = Resources.Load<Texture2D>("Labels/kh_" + key);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }
        private Text MakeText(Transform parent, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>(); t.raycastTarget = false; t.font = UiFont;
            t.text = Lang.Tr(text); t.fontSize = size; t.alignment = anchor; t.color = Color.white; return t;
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
            // v8 REGRESSION FIX: a bare GameObject (no UI component yet)
            // has no RectTransform — GetComponent returns null and the
            // next line threw, aborting the whole Snooker Build (see
            // BuildSpinDialog). Give it one instead of throwing, so this
            // class of bug can never kill a Build again. No-op for every
            // existing caller, which already has a RectTransform.
            if (rt == null) rt = t.gameObject.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = new Vector2(x, -yTop - h); rt.offsetMax = new Vector2(x + w, -yTop);
        }

        // Info-panel fit (round 9): the panel is designed 820 tall
        // starting at y=200 on a 1080 canvas, but on wide phones the
        // canvas is only ~960 units tall, so the card ran off the
        // bottom and PLAY/PRACTICE were cut off. Centre the panel in
        // the real safe height and shrink it if it still does not fit.
        private void ComputeInfoLayout()
        {
            float cw, ch; CardView.CanvasSize(out cw, out ch);
            float avail = ch - safeTop - safeBottom - 16f;
            infoScale = Mathf.Clamp(avail / 820f, 0.6f, 1f);
            infoTop = safeTop + 8f + Mathf.Max(0f, (avail - 820f * infoScale) / 2f);
        }
        // Place an info-panel element: same design coords as before
        // (yTop measured from the design top 200), mapped through the
        // fit scale/offset. X and width are unchanged (the canvas is
        // always at least 1920 wide in landscape).
        private void PlaceInfo(Transform t, float x, float yTop, float w, float h)
        {
            PlacePx(t, x, infoTop + (yTop - 200f) * infoScale, w, h * infoScale);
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
        // Dotted/dashed aim-guide tiles (8 Ball Pool style): white dots
        // for the cue path, yellow dashes for the object ball, blue
        // short dashes for the deflection. The tiles are 16x4 white-on-
        // transparent PNGs in Resources/Art; Sprite.Create uses
        // pixelsPerUnit 1 so one tile is exactly 16 canvas units long,
        // and Image.Type.Tiled repeats it along the line instead of
        // stretching it. The mark spans the full 4px tile height, so
        // the 2.5-unit line thickness just crops it — it always reads
        // as a full-height dash/dot. The cue stick keeps plain MakeLine
        // images (no sprite), so it stays solid. If a tile fails to
        // load, the line falls back to solid (no sprite) rather than
        // disappearing.
        private static Sprite[] guideTileSprites;
        private static Sprite GuideTileSprite(string name)
        {
            if (guideTileSprites == null) guideTileSprites = new Sprite[3];
            int idx = name == "guide_dash" ? 1 : (name == "guide_short" ? 2 : 0);
            if (guideTileSprites[idx] != null) return guideTileSprites[idx];
            var tex = Resources.Load<Texture2D>("Art/" + name);
            if (tex == null) return null;
            guideTileSprites[idx] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            return guideTileSprites[idx];
        }
        private static Image MakeGuideLine(Transform parent, Color color, string tileName)
        {
            var img = MakeLine(parent, color);
            var sp = GuideTileSprite(tileName);
            if (sp != null) { img.sprite = sp; img.type = Image.Type.Tiled; }
            return img;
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
        private static Sprite starSprite;
        private static Sprite StarSprite()
        {
            if (starSprite != null) return starSprite;
            int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float dx = (x - s / 2f) / (s / 2f), dy = (y - s / 2f) / (s / 2f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                // 5-point star, one tip up: outer radius 1, inner 0.45.
                // Tips sit every 72 deg from straight up (-90 deg).
                float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                float rel = Mathf.Abs(Mathf.DeltaAngle(ang, -90f));
                float nearest = rel % 72f; if (nearest > 36f) nearest = 72f - nearest;
                float rMax = 0.45f + (1f - 0.45f) * (1f - nearest / 36f);
                if (d > rMax) { px[y * s + x] = new Color32(0, 0, 0, 0); continue; }
                byte shade = (byte)(255 - 50 * Mathf.Clamp01(d));
                px[y * s + x] = new Color32(shade, (byte)(shade * 0.8f), (byte)(shade * 0.15f), 255);
            }
            tex.SetPixels32(px); tex.Apply();
            starSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            return starSprite;
        }
        // Small gold star badge with a level number on it, sitting next
        // to a seat name (8 Ball Pool style). Returns the star image;
        // the number text is its child, so ApplyOx only re-places the
        // star and the number follows.
        private Image MakeLevelBadge(float x, float yTop, int level, out Text levelText)
        {
            var go = new GameObject("LevelBadge"); go.transform.SetParent(panel.transform, false);
            var star = go.AddComponent<Image>(); star.sprite = StarSprite(); star.color = Color.white; star.raycastTarget = false;
            PlacePx(go.transform, x, yTop, 36, 36);
            var t = MakeText(go.transform, level.ToString(), 15, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            t.color = new Color(0.25f, 0.15f, 0f);
            var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            levelText = t;
            return star;
        }
        // One seat chip (avatar in a dark-red rounded square with a thin
        // gold frame, 8 Ball Pool style) for the score row. Returns the
        // avatar image; the chip backing is its parent, so ApplyOx can
        // re-place it without another field.
        private Image MakeSeatChip(float x, string avatarName)
        {
            var go = new GameObject("SeatChip"); go.transform.SetParent(panel.transform, false);
            var back = go.AddComponent<Image>(); back.sprite = CardView.RoundedSprite; back.color = new Color(0.85f, 0.65f, 0.15f); back.type = Image.Type.Sliced; back.raycastTarget = false;
            PlacePx(go.transform, x, 98, 56, 56);
            var inner = MakePanel(go.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite); inner.raycastTarget = false;
            PlacePx(inner.transform, 3, 3, 50, 50);
            var av = MakePanel(go.transform, Color.white, null); av.preserveAspect = true; av.raycastTarget = false;
            PlacePx(av.transform, 6, 6, 44, 44);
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
        // ---------- Item 7: bot difficulty ladder ----------
        // Three named opponents, one per difficulty, reusing the
        // existing bot avatars (bot1 = young beginner, bot2 = woman,
        // bot3 = grey-haired master). Names are proper names, so they
        // are the same in Khmer and English. The bot lead reads
        // PlayerPrefs "tienlen_bot_diff" (0 Easy / 1 Medium / 2 Pro)
        // for the aim error; this side only owns the selection UI and
        // the bot's displayed identity.
        private static string BotDiffAvatar(int diff)
        {
            switch (Mathf.Clamp(diff, 0, 2)) { case 0: return "bot1"; case 1: return "bot2"; default: return "bot3"; }
        }
        private static string BotDiffName(int diff)
        {
            switch (Mathf.Clamp(diff, 0, 2)) { case 0: return "Sok"; case 1: return "Srey"; default: return "Ta"; }
        }
        private string BotDiffLevelName(int diff)
        {
            string[] kh = { "ងាយ", "មធ្យម", "Pro" };
            string[] en = { "Easy", "Medium", "Pro" };
            int i = Mathf.Clamp(diff, 0, 2); return Lang.Tr(en[i], kh[i]);
        }
        private string BotDiffHint(int diff)
        {
            string[] kh = { "ចាប់ផ្តើមលេង", "លេងបានល្អ", "ខ្លាំង!" };
            string[] en = { "Just starting", "Plays well", "Very strong!" };
            int i = Mathf.Clamp(diff, 0, 2); return Lang.Tr(en[i], kh[i]);
        }
        // One opponent button: avatar + level name + opponent name +
        // strength hint, with the same gold highlight behind it as the
        // cue thumbs when it is the selected one. Returns the highlight.
        private Image MakeDiffButton(Transform parent, int diff, float x, float yTop, float w, float h, out Transform btnRt)
        {
            var go = new GameObject("DiffBtn_" + diff); go.transform.SetParent(parent, false);
            var frame = go.AddComponent<Image>(); frame.sprite = CardView.RoundedSprite; frame.color = new Color(0.25f, 0.05f, 0.06f); frame.type = Image.Type.Sliced;
            PlacePx(go.transform, x, yTop, w, h); btnRt = go.transform;
            var sp = AvatarSprite(BotDiffAvatar(diff));
            var av = MakePanel(go.transform, Color.white, sp); av.preserveAspect = true; av.raycastTarget = false;
            PlacePx(av.transform, 10, 23, 64, 64);
            var level = MakeText(go.transform, BotDiffLevelName(diff), 20, TextAnchor.MiddleLeft); level.fontStyle = FontStyle.Bold; level.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(level.transform, 82, 10, 118, 30);
            var opp = MakeText(go.transform, BotDiffName(diff), 17, TextAnchor.MiddleLeft); opp.color = Color.white;
            PlacePx(opp.transform, 82, 40, 118, 26);
            var hint = MakeText(go.transform, BotDiffHint(diff), 15, TextAnchor.UpperLeft); hint.color = new Color(0.85f, 0.85f, 0.85f);
            PlacePx(hint.transform, 82, 68, 118, 36);
            // Keep the texts so RefreshBotDiffSelection can recolour
            // them: the selected card is gold-filled, so its texts must
            // go dark (gold/white/light-grey wash out on gold).
            infoDiffLevel[diff] = level; infoDiffOpp[diff] = opp; infoDiffHint[diff] = hint;
            var btn = go.AddComponent<Button>(); btn.targetGraphic = frame;
            int d = diff;
            btn.onClick.AddListener(() => { SoundManager.Click(); SelectBotDiff(d); });
            var hi = MakePanel(go.transform, new Color(1f, 0.85f, 0.25f), CardView.RoundedSprite); hi.raycastTarget = false;
            PlacePx(hi.transform, -3, -3, w + 6, h + 6);
            hi.transform.SetAsFirstSibling();
            hi.gameObject.SetActive(false);
            return hi;
        }
        private void SelectBotDiff(int diff)
        {
            botDiff = Mathf.Clamp(diff, 0, 2);
            PlayerPrefs.SetInt("tienlen_bot_diff", botDiff);
            PlayerPrefs.Save();
            RefreshBotDiffSelection();
            RefreshBotIdentity();
        }
        private void RefreshBotDiffSelection()
        {
            for (int i = 0; i < 3; i++)
            {
                bool sel = i == botDiff;
                if (infoDiffFrames[i] != null) infoDiffFrames[i].gameObject.SetActive(sel);
                // Selected card is gold-filled: dark text. Unselected
                // is dark red: gold/white/light-grey text. Without this
                // the gold level + white name wash out on the gold fill
                // (the "អក្សរមិនស្អាត" Neang reported on his phone).
                if (infoDiffLevel[i] != null) infoDiffLevel[i].color = sel ? new Color(0.35f, 0.2f, 0.02f) : new Color(1f, 0.85f, 0.4f);
                if (infoDiffOpp[i] != null) infoDiffOpp[i].color = sel ? new Color(0.12f, 0.08f, 0f) : Color.white;
                if (infoDiffHint[i] != null) infoDiffHint[i].color = sel ? new Color(0.4f, 0.28f, 0.08f) : new Color(0.85f, 0.85f, 0.85f);
            }
        }
        // Top-bar bot identity follows the selected difficulty: the
        // seat chip shows the opponent's avatar and the name next to it
        // is the opponent's name. The human chip is never touched here.
        private void RefreshBotIdentity()
        {
            var sp = AvatarSprite(BotDiffAvatar(botDiff));
            if (botChipImg != null && sp != null) botChipImg.sprite = sp;
            if (botNameText != null) botNameText.text = BotDiffName(botDiff);
        }
        // Match-length selector (info panel): selected button gold,
        // others dark slate. Re-assigns the sprite via ButtonSpriteFor
        // (gold gets the gloss sprite + white tint, dark gets the flat
        // rounded sprite + colour) — same as Dominoes. Gold fill gets
        // dark text, like the PLAY button (white on gold is unreadable).
        private void RefreshMatchLenButtons()
        {
            for (int i = 0; i < matchLenBtns.Length; i++)
            {
                var b = matchLenBtns[i];
                if (b == null) continue;
                var img = b.GetComponent<Image>();
                if (img == null) continue;
                bool sel = matchLenVals[i] == matchLen;
                Color c = sel ? new Color(0.95f, 0.65f, 0.05f) : new Color(0.25f, 0.3f, 0.4f);
                Color ic;
                img.sprite = CardView.ButtonSpriteFor(c, out ic);
                img.color = ic;
                var t = b.GetComponentInChildren<Text>();
                if (t != null) t.color = sel ? new Color(0.3f, 0.18f, 0f) : new Color(1f, 0.85f, 0.4f);
            }
        }
        private void SetMatchLen(int len)
        {
            matchLen = len;
            PlayerPrefs.SetInt("tienlen_matchlen_snooker", len);
            PlayerPrefs.Save();
            RefreshMatchLenButtons();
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
            if (objLine != null) objLine.gameObject.SetActive(false);
            if (deflectLine != null) deflectLine.gameObject.SetActive(false);
            if (ghostImg != null) ghostImg.gameObject.SetActive(false);
            if (willHitBg != null) willHitBg.gameObject.SetActive(false);
            HideCueStick();
        }
        // Cue stick behind the cue ball, pointing opposite the aim.
        // Segments (from the ball backwards): tip, shaft, ring, butt,
        // second ring, butt end. Colours come from ApplyCueColours().
        // 8 Ball Pool look: one long thin stick lying on the table,
        // gently tapered (4px tip -> 8px butt, vs ball diameter 34px)
        // and extending well behind the cue ball (~520 units).
        private void UpdateCueStick()
        {
            if (cueTipImg == null) return;
            bool show = started && !gameOver && !simulating && (humanTurn || botAiming) && active[0];
            if (!show) { HideCueStick(); return; }
            Vector2 b = -aimDir;
            Vector2 p0 = pos[0] + b * (R + 2f);
            Vector2 p1 = pos[0] + b * (R + 14f);
            Vector2 p2 = pos[0] + b * (R + 300f);
            Vector2 p3 = pos[0] + b * (R + 308f);
            Vector2 p4 = pos[0] + b * (R + 420f);
            Vector2 p5 = pos[0] + b * (R + 428f);
            Vector2 p6 = pos[0] + b * (R + 520f);
            SetLine(cueTipImg, p0, p1, 4f);
            SetLine(cueShaftImg, p1, p2, 5f);
            SetLine(cueRing1Img, p2, p3, 6.5f);
            SetLine(cueButt1Img, p3, p4, 7.5f);
            SetLine(cueRing2Img, p4, p5, 8f);
            SetLine(cueButt2Img, p5, p6, 8f);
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
            var title = MakeText(cuePopup.transform, Lang.Tr("Choose your cue", "ជ្រើសរើសដំបង"), 28, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; title.color = new Color(1f, 0.85f, 0.4f);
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
        // Spin dialog (lead 3, item 3): big cue ball with a draggable
        // red dot, plain labels, CENTRE (reset) and DONE (keep + close).
        // Same full-screen dim + card pattern as the cue popup, so it
        // blocks taps on the table / SHOOT while open, and Update()
        // returns early while it is open (see the cuePopup guard).
        private void BuildSpinDialog()
        {
            spinDialog = new GameObject("SpinDialog"); spinDialog.transform.SetParent(panel.transform, false);
            var bg = spinDialog.AddComponent<Image>(); bg.color = new Color(0.02f, 0.06f, 0.05f, 0.85f);
            var rt = spinDialog.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var card = MakePanel(spinDialog.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlacePx(card.transform, 560 + ox, 300, 800, 460); spinDialogCardRt = card.transform;
            var title = MakeText(spinDialog.transform, Lang.Tr("SPIN", "វិល (SPIN)"), 30, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; title.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(title.transform, 610 + ox, 320, 700, 50); spinDialogTitleRt = title.transform;
            // Big cue ball (white) with the draggable red dot on it.
            // The dot is a child of the ball, so it follows the ball
            // when ApplyOx re-places it; its position is set from
            // spinOffset by RefreshSpinDot().
            var ballGo = new GameObject("SpinBall"); ballGo.transform.SetParent(spinDialog.transform, false);
            var ballImg = ballGo.AddComponent<Image>(); ballImg.sprite = CircleSprite(); ballImg.color = new Color(0.96f, 0.96f, 0.96f);
            PlacePx(ballGo.transform, 620 + ox, 390, 260, 260); spinBallRt = ballGo.GetComponent<RectTransform>();
            var dotGo = new GameObject("SpinDot"); dotGo.transform.SetParent(ballGo.transform, false);
            var dotImg = dotGo.AddComponent<Image>(); dotImg.sprite = CircleSprite(); dotImg.color = new Color(0.85f, 0.1f, 0.1f); dotImg.raycastTarget = false;
            var drt = dotGo.GetComponent<RectTransform>(); drt.anchorMin = new Vector2(0.5f, 0.5f); drt.anchorMax = new Vector2(0.5f, 0.5f); drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(44, 44); drt.anchoredPosition = Vector2.zero; spinDotRt = drt;
            // Drag on the ball (not Update()): pointer down + drag both
            // set the strike point from the pointer position.
            var trigger = ballGo.AddComponent<EventTrigger>();
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener((data) => { OnSpinDotPointer((PointerEventData)data); });
            trigger.triggers.Add(down);
            var drag = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            drag.callback.AddListener((data) => { OnSpinDotPointer((PointerEventData)data); });
            trigger.triggers.Add(drag);
            // Bilingual hint (round 9, v8 fix for D4): the Khmer was
            // dynamic Text and Unity's Khmer shaping broke the
            // subscript clusters. The Khmer parts are now pre-rendered
            // label PNGs (Labels/kh_spin_*, PIL + Noto Sans Khmer —
            // same as every other Khmer label); the English parts stay
            // dynamic text. One row per line — English left, Khmer
            // image right — inside a container, so ApplyOx only
            // re-places the container (spinHintRt).
            var hintGo = new GameObject("SpinHint"); hintGo.transform.SetParent(spinDialog.transform, false);
            // v8 REGRESSION FIX: a bare GameObject has a plain Transform,
            // not a RectTransform — PlacePx does GetComponent<RectTransform>()
            // and threw NullReferenceException here, aborting Build() before
            // the CENTRE / DONE / X buttons were created, before
            // spinDialog.SetActive(false), and before BuildInfoPanel() — so
            // Snooker opened straight onto a stuck, unclosable SPIN dialog
            // with no info panel ("Snooker Build failed" on every boot).
            // Give the container a RectTransform first (same pattern as
            // OukGame / DominoesGame / UIManager in this codebase).
            hintGo.AddComponent<RectTransform>();
            PlacePx(hintGo.transform, 900 + ox, 395, 440, 160); spinHintRt = hintGo.transform;
            string[] spinEn = { "Top: follow -", "Bottom: draw -", "Sides: english -" };
            string[] spinKh = { "spin_top", "spin_bottom", "spin_sides" };
            for (int i = 0; i < 3; i++)
            {
                float rowY = i * 52f;
                var en = MakeText(hintGo.transform, spinEn[i], 20, TextAnchor.MiddleLeft);
                PlacePx(en.transform, 0, rowY, 180, 44);
                var sp = LabelSprite(spinKh[i]);
                if (sp != null)
                {
                    var im = MakePanel(hintGo.transform, Color.white, sp); im.preserveAspect = true; im.raycastTarget = false;
                    float iw = 32f * sp.texture.width / Mathf.Max(1, sp.texture.height);
                    PlacePx(im.transform, 182, rowY + 6, Mathf.Min(iw, 256f), 32);
                }
            }
            var centreBtn = MakeButton(spinDialog.transform, null, "CENTRE\nកណ្តាល", 920 + ox, 560, 170, 60, 18, new Color(0.38f, 0.09f, 0.09f));
            spinCentreRt = centreBtn.transform;
            var centreT = centreBtn.GetComponentInChildren<Text>(); if (centreT != null && KhFont != null) centreT.font = KhFont;
            centreBtn.onClick.AddListener(() => { SoundManager.Click(); spinOffset = Vector2.zero; RefreshSpinDot(); });
            var doneBtn = MakeButton(spinDialog.transform, null, "DONE\nរួចហើយ", 1110 + ox, 560, 170, 60, 18, new Color(0.95f, 0.65f, 0.05f));
            spinDoneRt = doneBtn.transform;
            var doneT = doneBtn.GetComponentInChildren<Text>(); if (doneT != null) { if (KhFont != null) doneT.font = KhFont; doneT.color = new Color(0.3f, 0.18f, 0f); } // DONE is gold: dark text
            doneBtn.onClick.AddListener(() => { SoundManager.Click(); spinDialog.SetActive(false); });
            var closeBtn = MakeButton(spinDialog.transform, "X", "X", 1290 + ox, 310, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            spinCloseRt = closeBtn.transform;
            closeBtn.onClick.AddListener(() => { SoundManager.Click(); spinDialog.SetActive(false); });
            var sxT = closeBtn.GetComponentInChildren<Text>(); if (sxT != null) sxT.color = Color.white;
            spinDialog.SetActive(false);
        }
        // Pointer position on the big cue ball -> strike point. Local
        // coords are y-up, so dot-up is follow (spin.y+) and dot-down
        // is draw, matching the labels. Clamped to the ball.
        private void OnSpinDotPointer(PointerEventData e)
        {
            if (spinBallRt == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(spinBallRt, e.position, null, out local)) return;
            Vector2 off = local;
            if (off.magnitude > SpinDotRadius) off = off.normalized * SpinDotRadius;
            spinOffset = off / SpinDotRadius;
            RefreshSpinDot();
        }
        // Moves the red dot to the current spin and tints the SPIN
        // button gold while a spin is set (grey when centred).
        private void RefreshSpinDot()
        {
            if (spinDotRt != null) spinDotRt.anchoredPosition = spinOffset * SpinDotRadius;
            if (spinBtnImg != null) spinBtnImg.color = spinOffset == Vector2.zero ? new Color(0.45f, 0.45f, 0.5f) : new Color(0.95f, 0.65f, 0.05f);
        }
        private int LowestBall()
        {
            for (int i = 1; i < BALLS; i++) if (active[i]) return i;
            return -1;
        }
        private void SetStatus(string s) { if (statusText != null) statusText.text = s; }
        // Top-bar turn/status (8 Ball Pool style): turnText always
        // names the current state - whose turn it is when the balls
        // are still, "BALLS ROLLING" while they move. The shot summary
        // lives in statusText (FinishShot), never here, so the two
        // labels never fight. The bot's selected name (Sok/Srey/Ta,
        // BotDiffName) is used instead of a generic "Bot". Guarded on
        // the label's current text, so calling it every frame from
        // Update()'s simulating branch costs nothing.
        private void RefreshTurnText()
        {
            if (turnText == null) return;
            string s;
            if (gameOver) s = "";
            else if (simulating) s = Lang.Tr("BALLS ROLLING", "បាល់កំពុងរត់");
            else if (practice) s = Lang.Tr("PRACTICE", "ហាត់"); // practice mode: no bot, so no bot name here
            else if (humanTurn) s = Lang.Tr("YOUR TURN", "វេនអ្នក");
            else s = string.Format(Lang.Tr("{0}'S TURN", "វេន {0}"), BotDiffName(botDiff));
            if (turnText.text != s) turnText.text = s;
        }
        // Shot feedback (spec item 6): the small persistent line under
        // the status line. It keeps the previous shot's result visible
        // until the next shot replaces it.
        private void SetLastShot(string s) { if (lastShotText != null) lastShotText.text = s; }
        // Khmer digits ១-៦ for the new summary strings (the older foul
        // strings are kept verbatim, Arabic digits and all).
        private static string KhDigit(int n) { return n >= 1 && n <= 6 ? "១២៣៤៥៦".Substring(n - 1, 1) : n.ToString(); }
        private void RefreshScore()
        {
            // Score is just the numbers now - the names live on the seat
            // chips ("You" / "Bot") flanking it, so both players are
            // visible like in Dominoes.
            if (scoreText != null) scoreText.text = score[0] + "  -  " + score[1];
            int t = LowestBall();
            if (targetText != null) targetText.text = t < 0 ? "" : (Lang.Tr("Ball to pot: ", "បាល់ត្រូវបាញ់៖ លេខ ")) + t;
            RefreshTurnText(); // turn / rolling state (see RefreshTurnText)
            if (powerText != null) powerText.text = Mathf.RoundToInt(power * 100f) + "%";
            // Turn highlight: the active player's name is gold, the
            // other is grey.
            Color gold = new Color(1f, 0.85f, 0.4f), grey = new Color(0.65f, 0.65f, 0.65f);
            if (youNameText != null) youNameText.color = humanTurn ? gold : grey;
            if (botNameText != null) botNameText.color = humanTurn ? grey : gold;
            // Level badges: the human level is the same one as the lobby
            // badge (1 + wins / 10, UIManager). The bot has no level of
            // its own, so it shows a fixed 12.
            if (youLevelText != null) youLevelText.text = (1 + PlayerPrefs.GetInt("tienlen_wins", 0) / 10).ToString();
            if (botLevelText != null) botLevelText.text = "12";
            for (int i = 0; i < 6; i++)
            {
                if (trackerImgs[i] == null) continue;
                trackerImgs[i].color = active[i + 1] ? ballColor[i + 1] : new Color(0.25f, 0.25f, 0.25f, 0.55f);
            }
            RefreshTally(); // live set tally (every game start + after every shot)
            RefreshTray();
        }
        // Live set tally in the top bar: shown only while a match set
        // is active. Practice never touches the set, so it is always
        // hidden there. Called from RefreshScore (every game start and
        // after every shot) and from EndGame right after recording.
        private void RefreshTally()
        {
            if (matchTallyText == null) return;
            if (!practice && UI != null && UI.MatchSetActive)
            {
                matchTallyText.gameObject.SetActive(true);
                matchTallyText.text = UI.MatchSetTallyText();
            }
            else matchTallyText.gameObject.SetActive(false);
        }

        // Potted-ball tray (Lead 2): a narrow dark-navy rail along the
        // right edge of the table. Each of the 6 slots shows a dim ring
        // while its ball is still on the table; once potted, the ball
        // fills its slot, in order 1-6 top to bottom.
        private void BuildTray()
        {
            var rail = MakePanel(panel.transform, new Color(0.05f, 0.08f, 0.20f), CardView.RoundedSprite);
            rail.raycastTarget = false;
            trayRailRt = rail.transform;
            // Second rail segment (pockets fully outside the table now,
            // so the rail is split in two around the middle-right
            // pocket - see PlaceTray). Same dark-navy look.
            var rail2 = MakePanel(panel.transform, new Color(0.05f, 0.08f, 0.20f), CardView.RoundedSprite);
            rail2.raycastTarget = false;
            trayRailRt2 = rail2.transform;
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("TraySlot_" + (i + 1)); go.transform.SetParent(panel.transform, false);
                var ring = go.AddComponent<Image>(); ring.sprite = RingSprite(); ring.color = new Color(0.55f, 0.60f, 0.75f, 0.75f); ring.raycastTarget = false;
                traySlotRts[i] = go.transform;
                var ball = MakePanel(go.transform, ballColor[i + 1], CircleSprite()); ball.raycastTarget = false;
                var brt = ball.GetComponent<RectTransform>(); brt.anchorMin = new Vector2(0.05f, 0.05f); brt.anchorMax = new Vector2(0.95f, 0.95f); brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                traySlotBalls[i] = ball;
                // Same pool-ball number as the table balls (white circle
                // + dark number). Child of the ball, so it hides/shows
                // with the slot.
                AddBallNumber(ball.transform, i + 1, 22f, 15);
                ball.gameObject.SetActive(false);
            }
            PlaceTray();
        }
        // Hug the table rim (not the safe edge any more): the SHOOT
        // button now owns the far-right edge, so the tray sits just
        // right of the rim (tX1 + 26) at 48 wide, clear of SHOOT.
        // Called from BuildTray and from ApplyOx so the tray follows
        // late canvas-size / safe-area changes.
        // Rail split in two around the middle-right pocket (Neang
        // 2026-12-10: pockets sit fully outside the table now, so the
        // middle-right pocket ring (y midY-38..midY+38) would cross a
        // full-height rail and cover slots 3-4. Top segment ends 6
        // above the ring, bottom segment starts 6 below it; slots
        // split 3+3 into the two segments, same top-to-bottom order
        // 1-6. The rail ends also stop 4-6 short of the table edges
        // so the corner rings clear them.
        private void PlaceTray()
        {
            if (trayRailRt == null) return;
            float trayX = tX1 + 26f;
            float midY = (TY0 + TY1) / 2f;
            float ringTop = midY - 38f, ringBot = midY + 38f;
            PlacePx(trayRailRt, trayX, TY0 + 4f, 48, (ringTop - 6f) - (TY0 + 4f));
            if (trayRailRt2 != null) PlacePx(trayRailRt2, trayX, ringBot + 6f, 48, (TY1 - 6f) - (ringBot + 6f));
            // Top group (slots 1-3) ends 6 above the ring; bottom group
            // (slots 4-6) starts 6 below it. Each group: 3x40 + 2x18.
            float topY0 = (ringTop - 6f) - 156f;
            float botY0 = ringBot + 6f;
            for (int i = 0; i < 6; i++)
            {
                if (traySlotRts[i] == null) continue;
                float y = i < 3 ? topY0 + i * 58f : botY0 + (i - 3) * 58f;
                PlacePx(traySlotRts[i], trayX + 4, y, 40, 40);
            }
        }
        // SHOOT button (Neang 2026-12-10: on the RIGHT, big and gold,
        // vertically centred on the table, right-thumb reach): right of
        // the tray, clamped clear of the safe edge. Called from Build
        // and from ApplyOx so it follows canvas-size / safe-area
        // changes like the tray does. The +96 (was +90) leaves 8 clear
        // of the middle-right pocket ring, which now sits fully
        // outside the table.
        private float RightColX()
        {
            float cw, ch; CardView.CanvasSize(out cw, out ch);
            return Mathf.Min(tX1 + 96f, cw - safeRight - 14f - 160f);
        }
        // Right control column (Neang 2026-12-10: pockets now sit fully
        // outside the table, so the old bottom row would cover the
        // bottom-middle pocket ring on phones - CUE / SPIN / nudge move
        // to a vertical stack under SHOOT on the right, clear of every
        // ring. Right thumb does shoot/cue/spin/nudge, left thumb power.
        private void PlaceRightCol()
        {
            float x = RightColX();
            if (cueBtnRt != null) PlacePx(cueBtnRt, x, 586f, 160, 56);
            if (spinBtnRt != null) PlacePx(spinBtnRt, x, 652f, 160, 56);
            if (nudgeLeftRt != null) PlacePx(nudgeLeftRt, x, 718f, 76, 56);
            if (nudgeRightRt != null) PlacePx(nudgeRightRt, x + 84f, 718f, 76, 56);
        }
        private void PlaceShoot()
        {
            if (shootBtn == null) return;
            float shootW = 160f, shootH = 90f;
            float x = RightColX();
            PlacePx(shootBtn.transform, x, (TY0 + TY1) / 2f - shootH / 2f, shootW, shootH);
        }
        // Reads potted state from active[] only - no game logic changed.
        // A re-spotted foul ball becomes active again, so its slot
        // empties back to a dim ring, exactly like the tracker row.
        private void RefreshTray()
        {
            for (int i = 0; i < 6; i++)
            {
                if (traySlotBalls[i] == null) continue;
                traySlotBalls[i].gameObject.SetActive(!active[i + 1]);
            }
        }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            float cw, ch; CardView.CanvasSize(out cw, out ch);
            ox = Mathf.Max(0f, (cw - 1920f) / 2f);
            tX0 = TX0 + ox; tX1 = TX1 + ox;
            ComputeSafeLayout();
            // Pockets: TWO sets of points. The gold rings stay FULLY
            // OUTSIDE the table (Neang 2026-12-10: pockets must sit
            // outside the table with a visible gap from the edge; then
            // "ចូលក្នុងបន្តិចទៅ" - move them IN a little: gap 12 -> 4,
            // small move in, still clear of the edge, not flush and
            // not overlapping it). Ring radius 38 + 4 gap = 42 out
            // (side pockets, straight out); corners move out
            // diagonally so the ring's closest point to the corner is
            // also 4 clear: 42/sqrt(2) = 29.7 per axis. The table
            // moved down + shortened (TY0 180->248, TY1 900->868) so
            // the rings clear the score row above (bottom 156) and
            // stay on-screen below on phones (canvas ~960 tall).
            // The PHYSICS pockets are separate: the mouth points ON
            // the table edge (corners + side midpoints). The old model
            // caught balls within 82 of the OUTSIDE ring centres, but
            // the cushion clamp keeps ball centres >= 20 inside the
            // edge, so diagonal shots at corners crossed the cushion
            // and bounced away 2-4 units short of the catch circle —
            // the Pro bot measured only 32.5% open pots (was 54.1%).
            // Catching at the mouth (PocketCatchRadius 38, see
            // SnookerPhysics) fixes it: a ball drops when its centre
            // enters the mouth. Bot, guide and Step() read pockets[];
            // the rings/holes read pocketVis[]; nearest home spot is
            // 300+ from any mouth point, so no accidental pots.
            float pockOut = 38f + 4f;
            float pockDiag = pockOut / Mathf.Sqrt(2f);
            pocketVis[0] = new Vector2(tX0 - pockDiag, TY0 - pockDiag); pocketVis[1] = new Vector2((tX0 + tX1) / 2, TY0 - pockOut); pocketVis[2] = new Vector2(tX1 + pockDiag, TY0 - pockDiag);
            pocketVis[3] = new Vector2(tX0 - pockDiag, TY1 + pockDiag); pocketVis[4] = new Vector2((tX0 + tX1) / 2, TY1 + pockOut); pocketVis[5] = new Vector2(tX1 + pockDiag, TY1 + pockDiag);
            pockets[0] = new Vector2(tX0, TY0); pockets[1] = new Vector2((tX0 + tX1) / 2, TY0); pockets[2] = new Vector2(tX1, TY0);
            pockets[3] = new Vector2(tX0, TY1); pockets[4] = new Vector2((tX0 + tX1) / 2, TY1); pockets[5] = new Vector2(tX1, TY1);
            // Home spots scaled with the v16 table (0.9 around the
            // table centre 930,519): same relative rack shape. Physics
            // and bot take the table bounds/pockets as parameters, so
            // they follow the new rect automatically.
            home[0] = new Vector2(516 + ox, 519);
            home[1] = new Vector2(1070 + ox, 519); home[2] = new Vector2(1181 + ox, 453); home[3] = new Vector2(1181 + ox, 585);
            home[4] = new Vector2(1314 + ox, 424); home[5] = new Vector2(1314 + ox, 519); home[6] = new Vector2(1314 + ox, 614);
            ballColor[0] = new Color(0.96f, 0.96f, 0.96f);
            ballColor[1] = new Color(1f, 0.85f, 0.1f); ballColor[2] = new Color(0.15f, 0.65f, 0.25f); ballColor[3] = new Color(0.6f, 0.38f, 0.15f);
            ballColor[4] = new Color(0.15f, 0.35f, 0.9f); ballColor[5] = new Color(0.95f, 0.55f, 0.7f); ballColor[6] = new Color(0.15f, 0.15f, 0.15f);

            panel = new GameObject("SnookerPanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            bg.sprite = null; bg.color = new Color(0.03f, 0.04f, 0.10f); // very dark navy surround (8 Ball Pool style)
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;
            // Hide FIRST: if anything below throws, the panel must never be
            // left covering the lobby (that was the FINAL-build boot bug).
            panel.SetActive(false);
            // Reserved bottom banner band (v16): the native banner
            // anchors BOTTOM_CENTER over this strip; table, pockets
            // and controls all end above it.
            var bannerBand = MakePanel(panel.transform, new Color(0.01f, 0.01f, 0.03f), null);
            bannerBand.raycastTarget = false;
            var bbrt = bannerBand.GetComponent<RectTransform>();
            bbrt.anchorMin = new Vector2(0f, 0f); bbrt.anchorMax = new Vector2(1f, 0.095f);
            bbrt.offsetMin = Vector2.zero; bbrt.offsetMax = Vector2.zero;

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
            exitBtn.onClick.AddListener(() => { if (UI != null) { UI.EndMatchSet(); UI.ReturnToLobby(); } }); // quit to lobby abandons the match set (same as Dominoes)

            // Shot feedback (spec item 6): the status row is split in
            // two lines - the status on top (y90, 32 tall) and a small
            // persistent "last shot" line under it (y120, 20 tall,
            // font 18, dimmer gold). Both sit above the table rim
            // (y144), so neither is ever covered by the table.
            statusText = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f); PlacePx(statusText.transform, 30 + ox, 90, 540, 32);
            lastShotText = MakeText(panel.transform, "", 18, TextAnchor.MiddleLeft); lastShotText.color = new Color(0.75f, 0.62f, 0.35f); PlacePx(lastShotText.transform, 30 + ox, 120, 540, 22);
            // Player seats in the score row: the phone test showed only
            // "You 0 - 0 Bot" text with no bot profile. Now both players
            // get a visible seat (avatar + name) flanking the score,
            // and the active player's name turns gold.
            youChipImg = MakeSeatChip(570 + ox, "you");
            youNameText = MakeText(panel.transform, Lang.Tr("You", "អ្នក"), 20, TextAnchor.MiddleLeft); youNameText.fontStyle = FontStyle.Bold; PlacePx(youNameText.transform, 632 + ox, 100, 76, 56);
            youLevelStarImg = MakeLevelBadge(710 + ox, 110, 1, out youLevelText);
            scoreText = MakeText(panel.transform, "", 28, TextAnchor.MiddleCenter); scoreText.fontStyle = FontStyle.Bold; PlacePx(scoreText.transform, 750 + ox, 98, 104, 56);
            botChipImg = MakeSeatChip(860 + ox, "bot1");
            botNameText = MakeText(panel.transform, Lang.Tr("Bot", "បុត"), 20, TextAnchor.MiddleLeft); botNameText.fontStyle = FontStyle.Bold; PlacePx(botNameText.transform, 922 + ox, 100, 76, 56);
            botLevelStarImg = MakeLevelBadge(1000 + ox, 110, 12, out botLevelText);
            // Live match-set tally under the seats (Neang 2026-12-10):
            // shown only while a set is active (RefreshTally). y 158-190
            // sits between the score row (bottom 156) and the table rim
            // (top 222); x 560-900 stays left of the top-middle pocket
            // ring (centre x 930, y 198, r 38 — at the tally's height
            // its left edge is x ~895+). Font 18 keeps the longest
            // Khmer tally ("ឈ្នះ 1 - 0 ចាញ់ • នៅសល់ 2 ហ្គេម") inside
            // the box. MakeText gives it the Khmer font in Khmer mode,
            // like every other Khmer string here.
            matchTallyText = MakeText(panel.transform, "", 18, TextAnchor.MiddleCenter); matchTallyText.fontStyle = FontStyle.Bold; matchTallyText.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(matchTallyText.transform, 560 + ox, 158, 340, 32); matchTallyRt = matchTallyText.transform;
            matchTallyText.gameObject.SetActive(false);
            targetText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); targetText.fontStyle = FontStyle.Bold; targetText.color = new Color(1f, 0.85f, 0.4f); PlacePx(targetText.transform, 1040 + ox, 100, 356, 56);
            // Ball tracker: 6 small numbered balls, dimmed once potted.
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("Track_" + (i + 1)); go.transform.SetParent(panel.transform, false);
                var img = go.AddComponent<Image>(); img.sprite = CircleSprite(); img.color = ballColor[i + 1]; img.raycastTarget = false;
                trackerImgs[i] = img;
                PlacePx(go.transform, 1400 + ox + i * 48, 102, 44, 44);
                // Same pool-ball number as the table balls (white circle
                // + dark number) so the tracker reads the same way.
                AddBallNumber(go.transform, i + 1, 26f, 18);
            }
            // RESIGN (defect #4): abandon the current game and go back
            // to the info panel (fresh game, opponent choice, Practice).
            // Right end of the score row: clear of the tracker (ends
            // x=1684) and of the top-bar buttons (y<80). The button is
            // inert once the game is over (ResignGame guards it, and the
            // results overlay covers it), so PLAY AGAIN / LOBBY are
            // untouched.
            resignBtn = MakeButton(panel.transform, "resign", Lang.Tr("RESIGN", "ចុះចាញ់"), 1700 + ox, 100, 100, 50, 15, new Color(0.38f, 0.09f, 0.09f));
            resignRt = resignBtn.transform;
            var resT = resignBtn.GetComponentInChildren<Text>(); if (resT != null) resT.color = new Color(1f, 0.85f, 0.4f);
            resignBtn.onClick.AddListener(() => { SoundManager.Click(); ResignGame(); });
            // Potted-ball tray (Lead 2): rail along the right edge of
            // the table; the tracker row above stays as it is.
            BuildTray();

            // Table (8 Ball Pool style rebuild): dark navy rim, deep-red
            // felt with a vignette texture, silver filigree corners,
            // gold trim lines around the felt, gold-rimmed pockets.
            // Size and positions are unchanged - physics is untouched.
            var rim = MakePanel(panel.transform, new Color(0.05f, 0.08f, 0.18f), CardView.RoundedSprite);
            PlacePx(rim.transform, tX0 - 26, TY0 - 26, (tX1 - tX0) + 52, (TY1 - TY0) + 52); rimRt = rim.transform;
            var felt = MakePanel(panel.transform, new Color(0.55f, 0.05f, 0.08f), CardView.RoundedSprite);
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
                PlacePx(ring.transform, pocketVis[i].x - 38, pocketVis[i].y - 38, 76, 76); pocketRingRts[i] = ring.transform;
                var pk = MakePanel(panel.transform, new Color(0.05f, 0.08f, 0.05f), CircleSprite());
                PlacePx(pk.transform, pocketVis[i].x - 30, pocketVis[i].y - 30, 60, 60); pocketRts[i] = pk.transform;
            }
            // Silver filigree corner ornaments: one sprite, mirrored to
            // the other three corners, sitting on top of the navy rim.
            var cornerTex = Resources.Load<Texture2D>("Art/snooker_corner_silver");
            if (cornerTex != null)
            {
                var cornerSp = Sprite.Create(cornerTex, new Rect(0, 0, cornerTex.width, cornerTex.height), new Vector2(0.5f, 0.5f), 100f);
                float cs = 90f;
                var cTL = MakePanel(panel.transform, Color.white, cornerSp); cTL.raycastTarget = false; PlacePx(cTL.transform, tX0 - 26, TY0 - 26, cs, cs);
                var cTR = MakePanel(panel.transform, Color.white, cornerSp); cTR.raycastTarget = false; PlacePx(cTR.transform, tX1 + 26 - cs, TY0 - 26, cs, cs); cTR.transform.localScale = new Vector3(-1f, 1f, 1f);
                var cBL = MakePanel(panel.transform, Color.white, cornerSp); cBL.raycastTarget = false; PlacePx(cBL.transform, tX0 - 26, TY1 + 26 - cs, cs, cs); cBL.transform.localScale = new Vector3(1f, -1f, 1f);
                var cBR = MakePanel(panel.transform, Color.white, cornerSp); cBR.raycastTarget = false; PlacePx(cBR.transform, tX1 + 26 - cs, TY1 + 26 - cs, cs, cs); cBR.transform.localScale = new Vector3(-1f, -1f, 1f);
            }
            // Aim guide (Neang 2026-12-10: "no white line from the white
            // ball to the ball to hit"): the cue line is now a SOLID
            // THICK WHITE line (7 units, fully opaque) — the old 2.5-unit
            // dotted tile was ~1 physical pixel on a phone and invisible
            // on the red felt. Yellow object-ball line + blue deflection
            // line stay dashed, slightly thicker (4) so they read too.
            cueLine = MakeLine(panel.transform, Color.white);
            // Aim guide (8 Ball Pool style): yellow object-ball line
            // (replaces the old pale-gold targetLine — same purpose,
            // better colour and longer) + blue cue-ball deflection line.
            objLine = MakeGuideLine(panel.transform, new Color(1f, 0.85f, 0.2f, 0.95f), "guide_dash");
            deflectLine = MakeGuideLine(panel.transform, new Color(0.3f, 0.6f, 1f, 0.95f), "guide_short");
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
                    // Number INSIDE the ball, pool-ball style (Neang
                    // 2026-12-10): white circle + dark number in the
                    // centre of the coloured ball. Replaces the old
                    // floating badge above the ball. Circle diameter
                    // scales with R (24 at R=20) so it stays readable
                    // at the bigger ball size. Cue ball (0) has none.
                    AddBallNumber(go.transform, i, R * 1.2f, (int)(R * 0.85f));
                }
            }
            // Pulsing gold ring around the ball to pot next (round 8):
            // the phone test showed the player aiming at the wrong ball,
            // so the target is now unmistakable.
            targetRingImg = MakePanel(panel.transform, new Color(1f, 0.85f, 0.25f), RingSprite()); targetRingImg.raycastTarget = false;
            targetRingImg.gameObject.SetActive(false);
            // Will-hit label (above the ghost ring): dark rounded backing
            // + gold text, created after the balls so it draws on top of
            // them. Positioned + shown/hidden by UpdateGuide/HideAim.
            willHitBg = MakePanel(panel.transform, new Color(0f, 0f, 0f, 0.65f), CardView.RoundedSprite);
            willHitBg.raycastTarget = false;
            willHitText = MakeText(willHitBg.transform, "", 18, TextAnchor.MiddleCenter);
            willHitText.fontStyle = FontStyle.Bold;
            willHitText.color = new Color(1f, 0.85f, 0.4f);
            var willHitRt = willHitText.GetComponent<RectTransform>();
            willHitRt.anchorMin = Vector2.zero; willHitRt.anchorMax = Vector2.one;
            willHitRt.offsetMin = Vector2.zero; willHitRt.offsetMax = Vector2.zero;
            willHitBg.gameObject.SetActive(false);
            // Power column (Neang 2026-12-10: power on the LEFT, VERTICAL):
            // "POWER" label + % on top, "+" button, vertical bar (drag
            // it, or tap + / - in 5% steps), "-" button. The bar grows
            // UP from its bottom; the fill is placed by UpdatePowerFill.
            // "+" / "-" are ASCII on purpose: the runtime font renders
            // triangles/arrows blank (same as the old em-dash problem).
            // "POWER" label narrowed to 120 wide (was 160): the
            // top-left pocket ring now starts at x 166, so a 160-wide
            // label box would run under it.
            var powerLabel = MakeText(panel.transform, "POWER", 20, TextAnchor.MiddleCenter); powerLabel.fontStyle = FontStyle.Bold;
            PlacePx(powerLabel.transform, PowerColX + ox, PowerLabelY, 120, 40); powerLabelRt = powerLabel.transform;
            if (IsKh)
            {
                var sp = LabelSprite("power");
                if (sp != null)
                {
                    powerLabel.gameObject.SetActive(false);
                    var pi = MakePanel(panel.transform, Color.white, sp); pi.preserveAspect = true; pi.raycastTarget = false;
                    PlacePx(pi.transform, PowerColX + ox, PowerLabelY, 120, 40); powerLabelKhRt = pi.transform;
                }
            }
            powerText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); powerText.fontStyle = FontStyle.Bold;
            PlacePx(powerText.transform, PowerColX + ox, PowerPctY, 160, 40);
            var powerUpBtn = MakeButton(panel.transform, null, "+", PowerColX + 35f + ox, PowerUpY, 90, 60, 28, new Color(0.38f, 0.09f, 0.09f));
            powerUpRt = powerUpBtn.transform;
            var powerUpT = powerUpBtn.GetComponentInChildren<Text>(); if (powerUpT != null) powerUpT.color = new Color(1f, 0.85f, 0.4f);
            powerUpBtn.onClick.AddListener(() => { if (!started || gameOver || !humanTurn) return; power = Mathf.Min(1f, power + 0.05f); UpdatePowerFill(); RefreshScore(); });
            var barBg = MakePanel(panel.transform, new Color(0.15f, 0.15f, 0.15f), CardView.RoundedSprite);
            PlacePx(barBg.transform, PowerBarX + ox, PowerBarY, PowerBarW, PowerBarH);
            powerBarRt = barBg.GetComponent<RectTransform>();
            powerFill = MakePanel(panel.transform, new Color(0.95f, 0.65f, 0.05f), CardView.RoundedSprite);
            powerFill.raycastTarget = false;
            var powerDownBtn = MakeButton(panel.transform, null, "-", PowerColX + 35f + ox, PowerDownY, 90, 60, 28, new Color(0.38f, 0.09f, 0.09f));
            powerDownRt = powerDownBtn.transform;
            var powerDownT = powerDownBtn.GetComponentInChildren<Text>(); if (powerDownT != null) powerDownT.color = new Color(1f, 0.85f, 0.4f);
            powerDownBtn.onClick.AddListener(() => { if (!started || gameOver || !humanTurn) return; power = Mathf.Max(0f, power - 0.05f); UpdatePowerFill(); RefreshScore(); });
            // SHOOT (Neang 2026-12-10: on the RIGHT, big and gold,
            // vertically centred on the table, right-thumb reach).
            // Placed by PlaceShoot() (right of the tray, clear of the
            // safe edge); the MakeButton coords are just the first pass.
            shootBtn = MakeButton(panel.transform, "shoot", "SHOOT", 1710, 495, 160, 90, 24, new Color(0.95f, 0.65f, 0.05f));
            shootBtn.onClick.AddListener(OnShoot);
            PlaceShoot();
            // CUE button (round 8): opens the cue picker mid-game.
            // Right control column, under SHOOT (see PlaceRightCol).
            cueBtn = MakeButton(panel.transform, "cue", "CUE", 1716, 625, 160, 56, 20, new Color(0.38f, 0.09f, 0.09f));
            cueBtnRt = cueBtn.transform;
            var cueT = cueBtn.GetComponentInChildren<Text>(); if (cueT != null) cueT.color = new Color(1f, 0.85f, 0.4f);
            cueBtn.onClick.AddListener(() => { SoundManager.Click(); if (cuePopup != null) cuePopup.SetActive(!cuePopup.activeSelf); });
            // Fine-aim nudge buttons (item 5): rotate the aim by a small
            // fixed step per tap (exactly FineAimStepDeg, one onClick per
            // tap) and keep stepping while held (AddNudgeHold, v8 D1
            // fallback). They sit in the right control column under
            // SPIN (see PlaceRightCol). What keeps a tap on them from
            // disturbing the aim is the Update() button-rect check
            // (PressOnControl), not their position: the old "outside
            // tableRect" assumption was wrong, and a tap here used to
            // swing the aim toward the button (defect #1/#2: ~144 deg
            // from one tap). Key is null so no Khmer label sprite
            // replaces the "<" / ">" glyph.
            nudgeLeftBtn = MakeButton(panel.transform, null, "<", 1716, 757, 76, 56, 28, new Color(0.38f, 0.09f, 0.09f));
            nudgeLeftRt = nudgeLeftBtn.transform;
            var nudgeLT = nudgeLeftBtn.GetComponentInChildren<Text>(); if (nudgeLT != null) nudgeLT.color = new Color(1f, 0.85f, 0.4f);
            nudgeLeftBtn.onClick.AddListener(() => NudgeAim(-FineAimStepDeg));
            AddNudgeHold(nudgeLeftBtn, -1);
            nudgeRightBtn = MakeButton(panel.transform, null, ">", 1800, 757, 76, 56, 28, new Color(0.38f, 0.09f, 0.09f));
            nudgeRightRt = nudgeRightBtn.transform;
            var nudgeRT = nudgeRightBtn.GetComponentInChildren<Text>(); if (nudgeRT != null) nudgeRT.color = new Color(1f, 0.85f, 0.4f);
            nudgeRightBtn.onClick.AddListener(() => NudgeAim(FineAimStepDeg));
            AddNudgeHold(nudgeRightBtn, 1);
            // SPIN button (lead 3): opens the spin dialog (big cue ball
            // + draggable red dot). Right control column, under CUE.
            // Gold when a spin is set, grey when centred (see
            // RefreshSpinDot).
            spinBtn = MakeButton(panel.transform, null, Lang.Tr("SPIN", "វិល"), 1716, 691, 160, 56, 20, new Color(0.38f, 0.09f, 0.09f));
            spinBtnRt = spinBtn.transform;
            spinBtnImg = spinBtn.GetComponent<Image>();
            spinBtn.onClick.AddListener(() => { SoundManager.Click(); if (spinDialog != null) spinDialog.SetActive(true); });
            PlaceRightCol();
            BuildCuePopup();
            BuildSpinDialog();

            BuildInfoPanel();
            BuildHowToPanel();
            NewGame();
            panel.SetActive(false);
            // ROOT CAUSE (Tien Len dead card taps): NewGame() shows the info
            // panel, so its activeSelf stays true even though the panel is
            // hidden and nothing is visible. UIManager reads IsInfoOpen
            // (activeSelf) to keep the lobby quiet while a mini-game info
            // panel is open, so a hidden-but-active info panel swallowed
            // EVERY tap in UIManager.Update() — including all Tien Len card
            // taps — from boot until Snooker was first played (PLAY / X are
            // the only things that hid it). Hide it here so the flag only
            // ever reads true while the info panel is actually shown.
            // (Show() re-shows it on first open; StartGame hides it again.)
            if (infoPanel != null) infoPanel.SetActive(false);
        }

        private void BuildInfoPanel()
        {
            infoPanel = new GameObject("InfoPanel"); infoPanel.transform.SetParent(panel.transform, false);
            var bg = infoPanel.AddComponent<Image>(); bg.color = new Color(0.02f, 0.06f, 0.05f, 0.92f);
            var rt = infoPanel.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            ComputeInfoLayout(); // fit the real canvas height (round 9)
            var card = MakePanel(infoPanel.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlaceInfo(card.transform, 560 + ox, 200, 800, 820); infoCardRt = card.transform;
            // Game icon in the header (same art as the enlarged lobby card).
            var iconTex = Resources.Load<Texture2D>("MiniGames/icon_snooker");
            if (iconTex != null)
            {
                var iconSp = Sprite.Create(iconTex, new Rect(0, 0, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 100f);
                var icon = MakePanel(infoPanel.transform, Color.white, iconSp); icon.preserveAspect = true; icon.raycastTarget = false;
                PlaceInfo(icon.transform, 600 + ox, 222, 96, 96); infoIconRt = icon.transform;
            }
            var title = MakeText(infoPanel.transform, "SNOOKER", 44, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; title.color = new Color(1f, 0.85f, 0.4f);
            PlaceInfo(title.transform, 706 + ox, 230, 614, 80); infoTitleRt = title.transform;
            // Short summary only now: the full illustrated how-to lives
            // in the HOW TO PLAY overlay below (BuildHowToPanel).
            string how = Lang.Tr("6 balls, numbered 1 to 6\nPot in order, smallest first\nPot = shoot again, miss = bot's turn\nFirst to pot all 6 wins\nWin +5,000 coins - lose -5,000 coins", "បាល់ 6 គ្រាប់ លេខ 1 ដល់ 6\nបាញ់តាមលំដាប់ លេខតូចទៅធំ\nបាញ់ចូល = បាញ់ម្តងទៀត\nអ្នកណាបាញ់ចូលអស់ 6 មុន = ឈ្នះ\nឈ្នះ +5,000 កាក់ • ចាញ់ −5,000 កាក់");
            var howText = MakeText(infoPanel.transform, how, 24, TextAnchor.MiddleCenter);
            howText.color = Color.white;
            PlaceInfo(howText.transform, 620 + ox, 330, 680, 150); infoHowRt = howText.transform;
            // HOW TO PLAY: opens the 8-panel illustrated overlay. The
            // info panel stays open underneath, so PLAY / PRACTICE
            // still work when the overlay closes.
            var howToBtn = MakeButton(infoPanel.transform, null, Lang.Tr("HOW TO PLAY", "របៀបលេង"), 760 + ox, 495, 400, 55, 22, new Color(0.38f, 0.09f, 0.09f));
            PlaceInfo(howToBtn.transform, 760 + ox, 495, 400, 55);
            infoHowToBtnRt = howToBtn.transform;
            var howToT = howToBtn.GetComponentInChildren<Text>(); if (howToT != null) howToT.color = new Color(1f, 0.85f, 0.4f);
            howToBtn.onClick.AddListener(() => { SoundManager.Click(); ShowHowTo(); });
            // Cue picker row (round 8): all 4 approved cue designs, tap
            // one to select it. The choice is saved (tienlen_cue) and the
            // in-game cue stick is drawn in that design's colours.
            var cueLabel = MakeText(infoPanel.transform, Lang.Tr("Cue:", "ដំបង៖"), 22, TextAnchor.MiddleLeft); cueLabel.fontStyle = FontStyle.Bold; cueLabel.color = new Color(1f, 0.85f, 0.4f);
            PlaceInfo(cueLabel.transform, 620 + ox, 565, 120, 30); infoCueLabelRt = cueLabel.transform;
            for (int i = 0; i < 4; i++) { infoCueFrames[i] = MakeCueThumb(infoPanel.transform, i, 620 + ox + i * 180, 600, 160, 100, out infoCueThumbRts[i]); PlaceInfo(infoCueThumbRts[i], 620 + ox + i * 180, 600, 160, 100); }
            // Bot difficulty row (item 7): three selectable opponents.
            // The card was extended to 820 tall so this row + PLAY fit
            // below the cue row with room to spare (card ends at y 1020
            // on a 1080 screen). Tapping one saves it at once.
            botDiff = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_bot_diff", 2), 0, 2);
            var diffLabel = MakeText(infoPanel.transform, Lang.Tr("Choose opponent:", "ជ្រើសរើសគូប្រកួត៖"), 22, TextAnchor.MiddleLeft); diffLabel.fontStyle = FontStyle.Bold; diffLabel.color = new Color(1f, 0.85f, 0.4f);
            PlaceInfo(diffLabel.transform, 620 + ox, 715, 400, 30); infoDiffLabelRt = diffLabel.transform;
            for (int i = 0; i < 3; i++) { infoDiffFrames[i] = MakeDiffButton(infoPanel.transform, i, 625 + ox + i * 230, 750, 210, 110, out infoDiffBtnRts[i]); PlaceInfo(infoDiffBtnRts[i], 625 + ox + i * 230, 750, 210, 110); }
            RefreshBotDiffSelection();
            RefreshBotIdentity();
            // Match length selector (1 / 3 / 5 games in the set): one row
            // in the gap between the opponent cards (end y 860) and PLAY
            // (y 920), so PLAY/PRACTICE stay fully visible inside the
            // refitted card. Selected button gold, others dark slate
            // (same pattern as Dominoes). Saved at once, read back on
            // the next open; PLAY starts the set with this length.
            matchLen = PlayerPrefs.GetInt("tienlen_matchlen_snooker", 1);
            if (matchLen != 1 && matchLen != 3 && matchLen != 5) matchLen = 1;
            var matchLabel = MakeText(infoPanel.transform, Lang.Tr("Games:", "ចំនួនហ្គេម៖"), 22, TextAnchor.MiddleLeft); matchLabel.fontStyle = FontStyle.Bold; matchLabel.color = new Color(1f, 0.85f, 0.4f);
            PlaceInfo(matchLabel.transform, 620 + ox, 868, 200, 44); infoMatchLabelRt = matchLabel.transform;
            for (int i = 0; i < 3; i++)
            {
                var mb = MakeButton(infoPanel.transform, null, matchLenVals[i].ToString(), 830 + ox + i * 132, 864, 120, 50, 24, new Color(0.25f, 0.3f, 0.4f));
                PlaceInfo(mb.transform, 830 + ox + i * 132, 864, 120, 50); infoMatchLenBtnRts[i] = mb.transform;
                int v = matchLenVals[i];
                mb.onClick.AddListener(() => SetMatchLen(v));
                matchLenBtns[i] = mb;
            }
            RefreshMatchLenButtons();
            var playBtn = MakeButton(infoPanel.transform, "play", "PLAY", 600 + ox, 920, 360, 80, 30, new Color(0.95f, 0.65f, 0.05f));
            PlaceInfo(playBtn.transform, 600 + ox, 920, 360, 80);
            infoPlayRt = playBtn.transform;
            // PLAY is gold: dark text (white on gold is unreadable).
            var playT = playBtn.GetComponentInChildren<Text>(); if (playT != null) playT.color = new Color(0.3f, 0.18f, 0f);
            playBtn.onClick.AddListener(() => { SoundManager.Click(); if (UI != null) UI.StartMatchSet("snooker", matchLen); StartGame(false); });
            // PRACTICE: free table, no bot, no turn passing, no coin
            // reward. Key is null so the Khmer caption "ហាត់" is drawn
            // as text (no kh_practice label sprite exists).
            var practiceBtn = MakeButton(infoPanel.transform, null, Lang.Tr("PRACTICE", "ហាត់"), 980 + ox, 920, 320, 80, 28, new Color(0.38f, 0.09f, 0.09f));
            PlaceInfo(practiceBtn.transform, 980 + ox, 920, 320, 80);
            infoPracticeRt = practiceBtn.transform;
            var pracT = practiceBtn.GetComponentInChildren<Text>(); if (pracT != null) pracT.color = new Color(1f, 0.85f, 0.4f);
            practiceBtn.onClick.AddListener(() => { SoundManager.Click(); StartGame(true); if (UI != null) UI.RefreshBannerGate(); });
            // X (close): go back to the lobby without pressing PLAY.
            var closeBtn = MakeButton(infoPanel.transform, "X", "X", 1290 + ox, 220, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            PlaceInfo(closeBtn.transform, 1290 + ox, 220, 54, 54);
            infoCloseRt = closeBtn.transform;
            closeBtn.onClick.AddListener(() => { SoundManager.Click(); infoPanel.SetActive(false); if (UI != null) UI.ReturnToLobby(); });
            var xT = closeBtn.GetComponentInChildren<Text>();
            if (xT != null) xT.color = Color.white;
        }

        // ---------- How to Play overlay (8 illustrated panels) ----------
        // Opened from the HOW TO PLAY button on the info panel. The
        // overlay dims the whole room and covers the info panel; DONE
        // (or X) hides it again and the info panel is still there
        // underneath, so the PLAY / PRACTICE flow is untouched. All art
        // is drawn with the game's own uGUI primitives (circles, lines,
        // ball colours, the star sprite) — no new textures, no AI art.
        // Panels are children of the card in card-local coords, so
        // ApplyOx only re-places the card. Layout: 4 per row x 2 rows
        // in a 1240x880 card — a scroll was not needed, the grid fits
        // the 1920x1080 landscape canvas with room to spare.
        private void BuildHowToPanel()
        {
            howToPanel = new GameObject("HowToPanel"); howToPanel.transform.SetParent(panel.transform, false);
            var bg = howToPanel.AddComponent<Image>(); bg.color = new Color(0.02f, 0.06f, 0.05f, 0.92f);
            var rt = howToPanel.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var card = MakePanel(howToPanel.transform, new Color(0.32f, 0.07f, 0.08f), CardView.RoundedSprite);
            PlacePx(card.transform, 340 + ox, 100, 1240, 880); howToCardRt = card.transform;
            var title = MakeText(card.transform, Lang.Tr("HOW TO PLAY SNOOKER", "របៀបលេង SNOOKER"), 36, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; title.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(title.transform, 0, 20, 1240, 56);
            string[] titlesEn = { "Aim", "Fine Aim", "Spin", "Power", "Pot in Order", "Win", "Fouls", "Bots & Practice" };
            string[] titlesKh = { "តម្រង់ទិស", "កំណត់លម្អិត", "បង្វិលបាល់", "កម្លាំង", "បាញ់តាមលំដាប់", "ឈ្នះ", "ហ្វូល", "បុត និងហ្វឹកហាត់" };
            string[] capsEn = {
                "Tap or drag a point on the table to aim - the cue points at it. Drag the back of the cue to adjust.",
                "Slow drag, or tap the < > buttons to nudge the aim.",
                "Tap SPIN, drag the red dot. Top = follow, bottom = draw.",
                "Drag the vertical power bar on the left (or tap + / -), then press SHOOT on the right.",
                "Balls 1 to 6 - always pot the smallest first.",
                "Pot ball 6 to win. Pot a ball = shoot again!",
                "Wrong ball or cue ball potted: re-spot, turn passes.",
                "Sok (Easy), Srey (Medium), Ta (Pro) - or a free Practice table."
            };
            string[] capsKh = {
                "ចុច ឬអូសចំណុចលើតុដើម្បីតម្រង់ទិស - ដងចង្អុលទៅចំណុចហ្នឹង។ អូសខាងក្រោយដងដើម្បីកែ។",
                "អូសយឺតៗ ឬចុចប៊ូតុង < > ដើម្បីកែទិសបន្តិច។",
                "ចុច SPIN រួចអូសចំណុចក្រហម។ ខាងលើ = តាម, ខាងក្រោម = ទាញថយ។",
                "អូសរបារកម្លាំង រួចចុច SHOOT ដើម្បីបាញ់។",
                "បាល់លេខ ១ ដល់ ៦ - បាញ់លេខតូចបំផុតមុនជានិច្ច។",
                "បាញ់ចូលបាល់លេខ ៦ ដើម្បីឈ្នះ។ បាញ់ចូល = បាញ់ម្តងទៀត!",
                "បាញ់បាល់ខុសលេខ ឬបាល់សចូល៖ ដាក់បាល់វិញ ហើយឆ្លាស់វេន។",
                "សុខ (ងាយ), ស្រី (មធ្យម), តា (Pro) - ឬហ្វឹកហាត់លើតុទំនេរ។"
            };
            for (int i = 0; i < 8; i++)
            {
                float x = 30 + (i % 4) * 300;
                float y = 92 + (i / 4) * 350;
                MakeHowToCard(card.transform, i, x, y, Lang.Tr(titlesEn[i], titlesKh[i]), Lang.Tr(capsEn[i], capsKh[i]));
            }
            var closeBtn = MakeButton(card.transform, "X", "X", 1160, 16, 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            closeBtn.onClick.AddListener(() => { SoundManager.Click(); HideHowTo(); });
            var hxT = closeBtn.GetComponentInChildren<Text>(); if (hxT != null) hxT.color = Color.white;
            var doneBtn = MakeButton(card.transform, null, Lang.Tr("DONE", "រួចរាល់"), 470, 800, 300, 56, 24, new Color(0.95f, 0.65f, 0.05f));
            doneBtn.onClick.AddListener(() => { SoundManager.Click(); HideHowTo(); });
            howToPanel.SetActive(false);
        }
        private void ShowHowTo() { if (howToPanel != null) howToPanel.SetActive(true); }
        private void HideHowTo() { if (howToPanel != null) howToPanel.SetActive(false); }
        // One illustrated panel: art area on top (280x150), gold title,
        // 1-2 line caption. 280x330, 4 per row.
        private void MakeHowToCard(Transform parent, int index, float x, float y, string title, string caption)
        {
            var go = new GameObject("HowTo_" + index); go.transform.SetParent(parent, false);
            var bg = go.AddComponent<Image>(); bg.sprite = CardView.RoundedSprite; bg.color = new Color(0.25f, 0.05f, 0.06f); bg.type = Image.Type.Sliced;
            PlacePx(go.transform, x, y, 280, 330);
            var art = new GameObject("Art"); art.transform.SetParent(go.transform, false);
            var artImg = art.AddComponent<Image>(); artImg.color = new Color(0, 0, 0, 0); artImg.raycastTarget = false;
            PlacePx(art.transform, 0, 0, 280, 150);
            DrawHowToArt(index, art.transform);
            var t = MakeText(go.transform, title, 21, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold; t.color = new Color(1f, 0.85f, 0.4f);
            PlacePx(t.transform, 10, 162, 260, 34);
            var c = MakeText(go.transform, caption, 17, TextAnchor.UpperCenter); c.color = Color.white;
            PlacePx(c.transform, 12, 200, 256, 118);
        }
        // Pool-ball number (Neang 2026-12-10: "colour and pictures
        // in the balls"): a white circle in the centre of the coloured
        // ball with the dark number in it, like a real pool ball.
        // Used by the table balls, the tracker row and the tray slots
        // so every ball in the room reads the same way. The cue ball
        // stays plain white (no number). The white dot is a child of
        // the ball, so it moves / hides with it automatically.
        private void AddBallNumber(Transform ballParent, int n, float circleD, int fontSize)
        {
            var dot = new GameObject("NumDot"); dot.transform.SetParent(ballParent, false);
            var dotImg = dot.AddComponent<Image>(); dotImg.sprite = CircleSprite(); dotImg.color = Color.white; dotImg.raycastTarget = false;
            var dotRt = dot.GetComponent<RectTransform>(); dotRt.anchorMin = new Vector2(0.5f, 0.5f); dotRt.anchorMax = new Vector2(0.5f, 0.5f);
            dotRt.offsetMin = new Vector2(-circleD / 2f, -circleD / 2f); dotRt.offsetMax = new Vector2(circleD / 2f, circleD / 2f);
            var t = MakeText(dot.transform, n.ToString(), fontSize, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            t.color = new Color(0.1f, 0.1f, 0.1f);
            var trt = t.GetComponent<RectTransform>(); trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
        }
        // Art helpers: primitives in the 280x150 art area (coords from
        // its top-left). ArtBall numbers use the same dark-on-light
        // rule as the table balls (1, 2, 5 get dark numbers).
        private Image ArtBall(Transform parent, float x, float y, float d, Color c, string num)
        {
            var b = MakePanel(parent, c, CircleSprite()); b.raycastTarget = false;
            PlacePx(b.transform, x, y, d, d);
            if (num != null)
            {
                var t = MakeText(b.transform, num, 16, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
                t.color = (num == "1" || num == "2" || num == "5") ? new Color(0.1f, 0.1f, 0.1f) : Color.white;
                var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            return b;
        }
        private void ArtLine(Transform parent, Vector2 from, Vector2 to, Color c, float thick)
        {
            var l = MakeLine(parent, c);
            SetLine(l, from, to, thick);
        }
        private Image ArtRing(Transform parent, float x, float y, float d, Color c)
        {
            var r = MakePanel(parent, c, RingSprite()); r.raycastTarget = false;
            PlacePx(r.transform, x, y, d, d);
            return r;
        }
        private void ArtText(Transform parent, string text, int size, Color c, float x, float y, float w, float h)
        {
            var t = MakeText(parent, text, size, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold; t.color = c;
            PlacePx(t.transform, x, y, w, h);
        }
        // One illustration per panel, drawn with the same primitives as
        // the table (felt, CircleSprite balls, SetLine guides, StarSprite).
        private void DrawHowToArt(int index, Transform art)
        {
            Color gold = new Color(1f, 0.85f, 0.25f);
            Color white = new Color(0.96f, 0.96f, 0.96f);
            Color red = new Color(0.9f, 0.15f, 0.15f);
            switch (index)
            {
                case 0: // Aim: mini table, cue ball, target ball, white
                    // cue line, ghost ring, yellow object-ball line.
                    {
                        var felt = MakePanel(art, new Color(0.55f, 0.05f, 0.08f), CardView.RoundedSprite); felt.raycastTarget = false;
                        PlacePx(felt.transform, 10, 10, 260, 130);
                        ArtBall(art, 14, 14, 14, new Color(0.05f, 0.08f, 0.05f), null);
                        ArtBall(art, 252, 14, 14, new Color(0.05f, 0.08f, 0.05f), null);
                        ArtBall(art, 14, 122, 14, new Color(0.05f, 0.08f, 0.05f), null);
                        ArtBall(art, 252, 122, 14, new Color(0.05f, 0.08f, 0.05f), null);
                        ArtLine(art, new Vector2(84, 75), new Vector2(152, 70), white, 3f);
                        ArtRing(art, 136, 53, 34, white);
                        ArtLine(art, new Vector2(187, 67), new Vector2(252, 24), new Color(1f, 0.85f, 0.2f), 3f);
                        ArtBall(art, 48, 58, 34, white, null);
                        ArtBall(art, 170, 50, 34, ballColor[1], "1");
                        break;
                    }
                case 1: // Fine aim: cue ball + aim line + < > nudge buttons.
                    {
                        ArtBall(art, 30, 55, 40, white, null);
                        ArtLine(art, new Vector2(76, 75), new Vector2(205, 70), white, 3f);
                        ArtBall(art, 205, 53, 34, ballColor[2], "2");
                        var nL = MakePanel(art, new Color(0.38f, 0.09f, 0.09f), CardView.RoundedSprite); nL.raycastTarget = false;
                        PlacePx(nL.transform, 90, 100, 54, 44);
                        ArtText(nL.transform, "<", 24, gold, 0, 0, 54, 44);
                        var nR = MakePanel(art, new Color(0.38f, 0.09f, 0.09f), CardView.RoundedSprite); nR.raycastTarget = false;
                        PlacePx(nR.transform, 150, 100, 54, 44);
                        ArtText(nR.transform, ">", 24, gold, 0, 0, 54, 44);
                        break;
                    }
                case 2: // Spin: cue ball, red dot top (follow) and bottom (draw).
                    {
                        ArtBall(art, 45, 33, 84, white, null);
                        ArtBall(art, 78, 39, 18, red, null);
                        ArtBall(art, 151, 33, 84, white, null);
                        ArtBall(art, 184, 102, 18, red, null);
                        ArtText(art, Lang.Tr("Follow", "តាម"), 15, gold, 45, 120, 84, 24);
                        ArtText(art, Lang.Tr("Draw", "ទាញថយ"), 15, gold, 151, 120, 84, 24);
                        break;
                    }
                case 3: // Power: vertical bar on the left + SHOOT on the right.
                    {
                        ArtText(art, Lang.Tr("POWER", "កម្លាំង"), 16, gold, 20, 8, 120, 24);
                        var barBg = MakePanel(art, new Color(0.15f, 0.15f, 0.15f), CardView.RoundedSprite); barBg.raycastTarget = false;
                        PlacePx(barBg.transform, 30, 36, 26, 100);
                        var fill = MakePanel(art, new Color(0.95f, 0.65f, 0.05f), CardView.RoundedSprite); fill.raycastTarget = false;
                        PlacePx(fill.transform, 30, 76, 26, 60);
                        ArtText(art, "60%", 16, white, 62, 70, 60, 28);
                        var sh = MakePanel(art, new Color(0.95f, 0.65f, 0.05f), CardView.RoundedSprite); sh.raycastTarget = false;
                        PlacePx(sh.transform, 180, 60, 90, 44);
                        ArtText(sh.transform, "SHOOT", 16, new Color(0.1f, 0.1f, 0.1f), 0, 0, 90, 44);
                        break;
                    }
                case 4: // Pot in order: balls 1-6, gold ring on ball 1.
                    {
                        for (int i = 0; i < 6; i++)
                            ArtBall(art, 16 + i * 43, 55, 36, ballColor[i + 1], (i + 1).ToString());
                        ArtRing(art, 12, 51, 44, gold);
                        ArtText(art, Lang.Tr("Smallest first", "លេខតូចមុន"), 15, gold, 20, 105, 240, 24);
                        break;
                    }
                case 5: // Win: black 6 rolling into a pocket, gold star.
                    {
                        ArtLine(art, new Vector2(105, 75), new Vector2(195, 75), new Color(1f, 0.85f, 0.2f), 3f);
                        ArtRing(art, 190, 43, 64, gold);
                        ArtBall(art, 196, 49, 52, new Color(0.05f, 0.08f, 0.05f), null);
                        ArtBall(art, 40, 45, 60, ballColor[6], "6");
                        var star = MakePanel(art, Color.white, StarSprite()); star.raycastTarget = false;
                        PlacePx(star.transform, 198, 2, 44, 44);
                        break;
                    }
                case 6: // Fouls: cue ball potted (red X) + wrong ball ringed red.
                    {
                        ArtRing(art, 30, 15, 56, gold);
                        ArtBall(art, 36, 21, 44, new Color(0.05f, 0.08f, 0.05f), null);
                        ArtBall(art, 105, 55, 40, white, null);
                        ArtText(art, "X", 34, red, 100, 50, 50, 50);
                        ArtRing(art, 196, 51, 48, red);
                        ArtBall(art, 200, 55, 40, ballColor[3], "3");
                        break;
                    }
                case 7: // Bots & Practice: Sok / Srey / Ta chips, 1-2-3 stars.
                    {
                        string[] names = { "Sok", "Srey", "Ta" };
                        Color[] chip = { new Color(0.15f, 0.65f, 0.25f), new Color(0.95f, 0.55f, 0.7f), new Color(0.85f, 0.65f, 0.15f) };
                        for (int i = 0; i < 3; i++)
                        {
                            float cx = 30 + i * 94;
                            ArtBall(art, cx, 28, 56, chip[i], null);
                            ArtText(art, names[i].Substring(0, 1), 22, Color.white, cx, 28, 56, 56);
                            ArtText(art, names[i], 15, Color.white, cx - 6, 90, 68, 24);
                            for (int s = 0; s <= i; s++)
                            {
                                var st = MakePanel(art, Color.white, StarSprite()); st.raycastTarget = false;
                                float sw = (i + 1) * 18f;
                                PlacePx(st.transform, cx + 28 - sw / 2f + s * 18, 116, 16, 16);
                            }
                        }
                        break;
                    }
            }
        }

        // PLAY and PRACTICE start the same way; only the practice flag
        // differs. PLAY always clears it (a normal game vs the bot).
        private void StartGame(bool isPractice)
        {
            practice = isPractice;
            started = true;
            if (infoPanel != null) infoPanel.SetActive(false);
            RefreshScore(); // turn text shows PRACTICE / ហាត់ in practice mode
            UpdateGuide();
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
            float prevInfoScale = infoScale, prevInfoTop = infoTop; ComputeInfoLayout();
            bool infoChanged = !Mathf.Approximately(infoScale, prevInfoScale) || !Mathf.Approximately(infoTop, prevInfoTop);
            if (Mathf.Approximately(d, 0f) && !layoutChanged && !infoChanged) return;
            if (!Mathf.Approximately(d, 0f))
            {
                ox = newOx; tX0 = TX0 + ox; tX1 = TX1 + ox;
                for (int i = 0; i < 6; i++) { pockets[i] = new Vector2(pockets[i].x + d, pockets[i].y); pocketVis[i] = new Vector2(pocketVis[i].x + d, pocketVis[i].y); }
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
            if (statusText != null) PlacePx(statusText.transform, 30 + ox, 90, 540, 32);
            if (lastShotText != null) PlacePx(lastShotText.transform, 30 + ox, 120, 540, 22);
            if (youChipImg != null) PlacePx(youChipImg.transform.parent, 570 + ox, 98, 56, 56);
            if (youNameText != null) PlacePx(youNameText.transform, 632 + ox, 100, 76, 56);
            if (youLevelStarImg != null) PlacePx(youLevelStarImg.transform, 710 + ox, 110, 36, 36);
            if (scoreText != null) PlacePx(scoreText.transform, 750 + ox, 98, 104, 56);
            if (botChipImg != null) PlacePx(botChipImg.transform.parent, 860 + ox, 98, 56, 56);
            if (botNameText != null) PlacePx(botNameText.transform, 922 + ox, 100, 76, 56);
            if (botLevelStarImg != null) PlacePx(botLevelStarImg.transform, 1000 + ox, 110, 36, 36);
            if (matchTallyRt != null) PlacePx(matchTallyRt, 560 + ox, 158, 340, 32);
            if (targetText != null) PlacePx(targetText.transform, 1040 + ox, 100, 356, 56);
            for (int i = 0; i < 6; i++) if (trackerImgs[i] != null) PlacePx(trackerImgs[i].transform, 1400 + ox + i * 48, 102, 44, 44);
            if (resignRt != null) PlacePx(resignRt, 1700 + ox, 100, 100, 50);
            PlaceTray();
            if (rimRt != null) PlacePx(rimRt, tX0 - 26, TY0 - 26, (tX1 - tX0) + 52, (TY1 - TY0) + 52);
            if (tableRect != null) PlacePx(tableRect, tX0, TY0, tX1 - tX0, TY1 - TY0);
            if (trimTopRt != null) PlacePx(trimTopRt, tX0, TY0 - 6, tX1 - tX0, 6);
            if (trimBottomRt != null) PlacePx(trimBottomRt, tX0, TY1, tX1 - tX0, 6);
            if (trimLeftRt != null) PlacePx(trimLeftRt, tX0 - 6, TY0, 6, TY1 - TY0);
            if (trimRightRt != null) PlacePx(trimRightRt, tX1, TY0, 6, TY1 - TY0);
            for (int i = 0; i < 6; i++)
            {
                if (pocketRingRts[i] != null) PlacePx(pocketRingRts[i], pocketVis[i].x - 38, pocketVis[i].y - 38, 76, 76);
                if (pocketRts[i] != null) PlacePx(pocketRts[i], pocketVis[i].x - 30, pocketVis[i].y - 30, 60, 60);
            }
            if (powerLabelRt != null) PlacePx(powerLabelRt, PowerColX + ox, PowerLabelY, 120, 40);
            if (powerLabelKhRt != null) PlacePx(powerLabelKhRt, PowerColX + ox, PowerLabelY, 120, 40);
            if (powerBarRt != null) PlacePx(powerBarRt, PowerBarX + ox, PowerBarY, PowerBarW, PowerBarH);
            if (powerText != null) PlacePx(powerText.transform, PowerColX + ox, PowerPctY, 160, 40);
            if (powerUpRt != null) PlacePx(powerUpRt, PowerColX + 35f + ox, PowerUpY, 90, 60);
            if (powerDownRt != null) PlacePx(powerDownRt, PowerColX + 35f + ox, PowerDownY, 90, 60);
            PlaceShoot();
            PlaceRightCol();
            // Spin dialog (lead 3): button in the right column + dialog card.
            // The red dot is a child of the ball, so it follows the ball.
            if (spinDialogCardRt != null) PlacePx(spinDialogCardRt, 560 + ox, 300, 800, 460);
            if (spinDialogTitleRt != null) PlacePx(spinDialogTitleRt, 610 + ox, 320, 700, 50);
            if (spinBallRt != null) PlacePx(spinBallRt, 620 + ox, 390, 260, 260);
            if (spinHintRt != null) PlacePx(spinHintRt, 900 + ox, 395, 440, 160);
            if (spinCentreRt != null) PlacePx(spinCentreRt, 920 + ox, 560, 170, 60);
            if (spinDoneRt != null) PlacePx(spinDoneRt, 1110 + ox, 560, 170, 60);
            if (spinCloseRt != null) PlacePx(spinCloseRt, 1290 + ox, 310, 54, 54);
            if (cuePopupCardRt != null) PlacePx(cuePopupCardRt, 560 + ox, 380, 800, 280);
            if (cuePopupTitleRt != null) PlacePx(cuePopupTitleRt, 610 + ox, 400, 700, 50);
            if (cuePopupCloseRt != null) PlacePx(cuePopupCloseRt, 1290 + ox, 390, 54, 54);
            for (int i = 0; i < 4; i++)
            {
                if (popupCueThumbRts[i] != null) PlacePx(popupCueThumbRts[i], 620 + ox + i * 180, 460, 160, 100);
                if (popupCueNameRts[i] != null) PlacePx(popupCueNameRts[i], 620 + ox + i * 180, 565, 160, 30);
            }
            if (infoCardRt != null) PlaceInfo(infoCardRt, 560 + ox, 200, 800, 820);
            if (infoIconRt != null) PlaceInfo(infoIconRt, 600 + ox, 222, 96, 96);
            if (infoTitleRt != null) PlaceInfo(infoTitleRt, 706 + ox, 230, 614, 80);
            if (infoHowRt != null) PlaceInfo(infoHowRt, 620 + ox, 330, 680, 150);
            if (infoHowToBtnRt != null) PlaceInfo(infoHowToBtnRt, 760 + ox, 495, 400, 55);
            if (infoCueLabelRt != null) PlaceInfo(infoCueLabelRt, 620 + ox, 565, 120, 30);
            for (int i = 0; i < 4; i++) if (infoCueThumbRts[i] != null) PlaceInfo(infoCueThumbRts[i], 620 + ox + i * 180, 600, 160, 100);
            if (infoDiffLabelRt != null) PlaceInfo(infoDiffLabelRt, 620 + ox, 715, 400, 30);
            for (int i = 0; i < 3; i++) if (infoDiffBtnRts[i] != null) PlaceInfo(infoDiffBtnRts[i], 625 + ox + i * 230, 750, 210, 110);
            if (infoMatchLabelRt != null) PlaceInfo(infoMatchLabelRt, 620 + ox, 868, 200, 44);
            for (int i = 0; i < 3; i++) if (infoMatchLenBtnRts[i] != null) PlaceInfo(infoMatchLenBtnRts[i], 830 + ox + i * 132, 864, 120, 50);
            if (infoPlayRt != null) PlaceInfo(infoPlayRt, 600 + ox, 920, 360, 80);
            if (infoPracticeRt != null) PlaceInfo(infoPracticeRt, 980 + ox, 920, 320, 80);
            if (infoCloseRt != null) PlaceInfo(infoCloseRt, 1290 + ox, 220, 54, 54);
            if (howToCardRt != null) PlacePx(howToCardRt, 340 + ox, 100, 1240, 880);
            UpdatePowerFill();
            RebuildBalls();
            UpdateGuide();
        }

        public void Show() { ApplyOx(); if (gameOver || practice) NewGame(); panel.SetActive(true); if (!started && infoPanel != null) infoPanel.SetActive(true); if (howToPanel != null) howToPanel.SetActive(false); RefreshCoins(); RefreshProfileAvatar(); RefreshBotIdentity(); RefreshScore(); UpdateGuide(); SetStatus(""); }
        public bool IsInfoOpen { get { return infoPanel != null && infoPanel.activeSelf; } }
        public bool IsHowToOpen { get { return howToPanel != null && howToPanel.activeSelf; } }
        public void Hide() { if (panel != null) panel.SetActive(false); if (infoPanel != null) infoPanel.SetActive(false); if (howToPanel != null) howToPanel.SetActive(false); }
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
            humanTurn = true; gameOver = false; simulating = false; started = false; botTimer = -1f; botAiming = false;
            practice = false; // a fresh table is always a normal game; practice is only (re)set by StartGame / NewGameDirect
            aiming = false; dragMode = DragMode.None; dragSpeedSmooth = 0f; power = 0.55f; aimDir = Vector2.right; lastAimTime = -1f;
            spinOffset = Vector2.zero; RefreshSpinDot(); // fresh game: spin centred
            cueIndex = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_cue", 0), 0, 3);
            ApplyCueColours(); RefreshCueSelection();
            if (UI != null) UI.HideMiniGameResult();
            if (infoPanel != null) infoPanel.SetActive(true);
            SetStatus(Lang.Tr("Tap PLAY to start", "ចុច PLAY ដើម្បីចាប់ផ្តើម"));
            SetLastShot(""); // fresh game: no previous shot yet
            RefreshScore(); RefreshTray(); RebuildBalls(); UpdatePowerFill(); UpdateGuide();
        }
        // Rematch from the results panel: start straight into the game,
        // without showing the how-to panel again.
        public void NewGameDirect()
        {
            bool keepPractice = practice; // PLAY AGAIN replays the same mode (practice stays practice)
            NewGame();
            practice = keepPractice;
            started = true;
            if (infoPanel != null) infoPanel.SetActive(false);
            SetStatus("");
            RefreshScore(); // turn text: PRACTICE in practice mode
            UpdateGuide();
        }
        // RESIGN (v8 fix for D5): abandoning the current game LOSES it.
        // A real game records the loss in the match set (same API as a
        // played loss) and shows the same results panel as losing a
        // game, with the live tally — resigning deducts -5,000 coins,
        // same as a played loss.
        // EndMatchSet is NOT called: the set stays alive so PLAY AGAIN
        // continues it and the tally survives. The bot / balls are
        // stopped first so nothing fires after the panel opens.
        // Practice has no set and no loss to record, so it keeps the
        // old behaviour: back to the info panel, nothing recorded.
        // Once the game is over this does nothing — the results panel
        // owns PLAY AGAIN / LOBBY then.
        private void ResignGame()
        {
            if (!started || gameOver) return;
            if (practice)
            {
                NewGame();
                return;
            }
            gameOver = true;
            simulating = false; botAiming = false; botTimer = -1f;
            for (int i = 0; i < BALLS; i++) vel[i] = Vector2.zero;
            HideAim();
            SetStatus(Lang.Tr("You resigned - Bot wins", "អ្នកចុះចាញ់ — បុតឈ្នះ"));
            SetLastShot(Lang.Tr("Last: You resigned", "ចុងក្រោយ៖ អ្នកចុះចាញ់"));
            SoundManager.Lose();
            if (UI != null) UI.RecordMatchGame(false, false);
            RefreshTally();
            if (UI != null) UI.ShowMiniGameResult(false, -5000);
        }

        private void UpdatePowerFill()
        {
            if (powerFill == null) return;
            // Vertical bar: the gold fill grows UP from the bottom of
            // the bar (PowerBarY is its top edge, PowerBarH its height).
            float fillH = PowerBarH * power;
            PlacePx(powerFill.transform, PowerBarX + ox, PowerBarY + (PowerBarH - fillH), PowerBarW, fillH);
        }
        private void RebuildBalls()
        {
            for (int i = 0; i < BALLS; i++)
            {
                if (ballImgs[i] == null) continue;
                ballImgs[i].gameObject.SetActive(active[i]);
                if (active[i]) PlacePx(ballImgs[i].transform, pos[i].x - R, pos[i].y - R, R * 2, R * 2);
            }
            PositionTargetRing(58f);
        }
        private Vector2 ScreenToTable(Vector2 screenPos)
        {
            Vector2 local;
            if (tableRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(tableRect, screenPos, null, out local)) return new Vector2(-1, -1);
            return new Vector2(local.x + (tX0 + tX1) / 2f, (TY0 + TY1) / 2f - local.y); // table centre (not hardcoded 960/550): the table shrank and ox shifts it on wide screens
        }
        // Screen -> table coords anywhere on screen, not just on the
        // felt: the panel rect covers the whole canvas, so any
        // on-screen point converts. Same design coords as
        // ScreenToTable / PlacePx. Returns (-9999,-9999) on failure.
        private Vector2 ScreenToTableAnywhere(Vector2 screenPos)
        {
            if (panel == null) return new Vector2(-9999f, -9999f);
            var prt = panel.GetComponent<RectTransform>();
            if (prt == null) return new Vector2(-9999f, -9999f);
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(prt, screenPos, null, out local)) return new Vector2(-9999f, -9999f);
            return new Vector2(local.x + prt.rect.width / 2f, prt.rect.height / 2f - local.y);
        }
        // Distance from a table point to the cue stick (tip to butt,
        // along -aimDir from the cue ball). A press within CueGrabTol
        // of the cue is a grab of the cue, not a tap on the table.
        private float DistToCue(Vector2 tablePos)
        {
            Vector2 b = -aimDir;
            Vector2 s0 = pos[0] + b * CueGrabStart;
            Vector2 s1 = pos[0] + b * CueGrabEnd;
            Vector2 ab = s1 - s0;
            float t = Mathf.Clamp01(Vector2.Dot(tablePos - s0, ab) / ab.sqrMagnitude);
            return Vector2.Distance(tablePos, s0 + ab * t);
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
                // Object-ball line (yellow, 8 Ball Pool style): from the
                // target ball along targetDir — the direction the object
                // ball will travel after contact. It runs to the pocket
                // when the pocket lies on that line, otherwise to the
                // cushion (same clamp pattern as the no-hit cue line).
                int bestPocket = 0; float bestDot = -2f;
                for (int i = 0; i < 6; i++)
                {
                    Vector2 pd = (pockets[i] - pos[targetBall]).normalized;
                    float dot = Vector2.Dot(pd, targetDir);
                    if (dot > bestDot) { bestDot = dot; bestPocket = i; }
                }
                float objT = float.MaxValue;
                if (targetDir.x > 0.01f) objT = Mathf.Min(objT, (tX1 - R - pos[targetBall].x) / targetDir.x);
                if (targetDir.x < -0.01f) objT = Mathf.Min(objT, (tX0 + R - pos[targetBall].x) / targetDir.x);
                if (targetDir.y > 0.01f) objT = Mathf.Min(objT, (TY1 - R - pos[targetBall].y) / targetDir.y);
                if (targetDir.y < -0.01f) objT = Mathf.Min(objT, (TY0 + R - pos[targetBall].y) / targetDir.y);
                float pocketDist = Vector2.Distance(pos[targetBall], pockets[bestPocket]);
                if (bestDot > 0.95f) objT = Mathf.Min(objT, pocketDist);
                if (objT == float.MaxValue) objT = 190f;
                SetLine(objLine, pos[targetBall], pos[targetBall] + targetDir * objT, 4f);
                // Cue-ball deflection line (blue, 8 Ball Pool style):
                // after contact a stun shot deflects the cue ball ~90 deg
                // from the object-ball direction. The deflection side is
                // the cue ball's incoming direction: take aimDir and strip
                // its component along targetDir, leaving the perpendicular
                // part (the side the cue ball came from). Head-on
                // (aimDir ~ targetDir) the cue ball stops dead, so the
                // perpendicular part vanishes and the line hides.
                Vector2 deflectDir = aimDir - targetDir * Vector2.Dot(aimDir, targetDir);
                if (deflectDir.sqrMagnitude > 0.0001f)
                {
                    deflectDir.Normalize();
                    // Target inside the table only (Neang 2026-12-10):
                    // the deflection line is clamped to the table
                    // interior (same 4-way clamp as the cue line) so it
                    // can never point past the cushions, even when the
                    // ghost ball sits near a rail. Was a fixed 120f
                    // with no clamp, so it could hang over the rails.
                    float defT = 120f;
                    if (deflectDir.x > 0.01f) defT = Mathf.Min(defT, (tX1 - R - ghostPos.x) / deflectDir.x);
                    if (deflectDir.x < -0.01f) defT = Mathf.Min(defT, (tX0 + R - ghostPos.x) / deflectDir.x);
                    if (deflectDir.y > 0.01f) defT = Mathf.Min(defT, (TY1 - R - ghostPos.y) / deflectDir.y);
                    if (deflectDir.y < -0.01f) defT = Mathf.Min(defT, (TY0 + R - ghostPos.y) / deflectDir.y);
                    if (defT < 0f) defT = 0f;
                    SetLine(deflectLine, ghostPos, ghostPos + deflectDir * defT, 4f);
                }
                else if (deflectLine != null) deflectLine.gameObject.SetActive(false);
                if (ghostImg != null)
                {
                    PlacePx(ghostImg.transform, ghostPos.x - R, ghostPos.y - R, R * 2, R * 2);
                    ghostImg.gameObject.SetActive(true);
                }
                // Will-hit label: names the first ball, centred just
                // above the ghost ring; moves with the aim every frame.
                if (willHitBg != null)
                {
                    if (willHitText != null) willHitText.text = string.Format(Lang.Tr("will hit ball {0}", "នឹងបុកបាល់ {0}"), IsKh ? KhDigit(targetBall) : targetBall.ToString());
                    // Target inside the table only (Neang 2026-12-10):
                    // the label rect is clamped to the table interior
                    // so it never hangs over the rails/surround when
                    // the ghost ball sits near an edge.
                    float labX = Mathf.Clamp(ghostPos.x - 100f, tX0, tX1 - 200f);
                    float labY = Mathf.Clamp(ghostPos.y - R - 32f, TY0, TY1 - 30f);
                    PlacePx(willHitBg.transform, labX, labY, 200f, 30f);
                    willHitBg.gameObject.SetActive(true);
                }
            }
            else
            {
                if (objLine != null) objLine.gameObject.SetActive(false);
                if (deflectLine != null) deflectLine.gameObject.SetActive(false);
                if (ghostImg != null) ghostImg.gameObject.SetActive(false);
                if (willHitBg != null) willHitBg.gameObject.SetActive(false);
                // No ball hit: line to the cushion.
                float t = float.MaxValue;
                if (aimDir.x > 0.01f) t = Mathf.Min(t, (tX1 - R - pos[0].x) / aimDir.x);
                if (aimDir.x < -0.01f) t = Mathf.Min(t, (tX0 + R - pos[0].x) / aimDir.x);
                if (aimDir.y > 0.01f) t = Mathf.Min(t, (TY1 - R - pos[0].y) / aimDir.y);
                if (aimDir.y < -0.01f) t = Mathf.Min(t, (TY0 + R - pos[0].y) / aimDir.y);
                if (t != float.MaxValue) cueLen = Mathf.Min(320f, t);
            }
            // Thick solid white cue line (Neang: no white line visible):
            // 7 units, fully opaque — unmissable on the red felt.
            SetLine(cueLine, pos[0], pos[0] + aimDir * cueLen, 7f);
            UpdateCueStick();
        }
        private void OnShoot()
        {
            if (!started || gameOver || simulating || !humanTurn || !active[0]) return;
            if (power < 0.05f) { SetStatus(Lang.Tr("Too little power - tap + or drag the left power bar", "កម្លាំងតិចពេក — ចុច + ឬអូសរបារខាងឆ្វេង")); return; }
            Shoot(aimDir, power, spinOffset);
        }
        // Fine-aim nudge (item 5): rotate the aim by a small fixed step.
        // Table space is y-down, so a positive (math) angle turns the aim
        // clockwise on screen: ">" turns right/clockwise, "<" the reverse.
        private void NudgeAim(float deg)
        {
            if (!started || gameOver || !humanTurn) return;
            aimDir = RotateVec(aimDir, deg).normalized;
            UpdateGuide();
        }
        // Hold-to-repeat wiring for a nudge button (v8 D1): PointerDown
        // arms the repeat (first step after NudgeRepeatDelay), PointerUp
        // / PointerExit disarms it. The tap itself still steps exactly
        // once via the button's onClick — the repeat never fires for a
        // quick tap, so a tap can never double-step. Same EventTrigger
        // pattern as the spin-dialog ball drag.
        private void AddNudgeHold(Button b, int dir)
        {
            if (b == null) return;
            var trigger = b.gameObject.AddComponent<EventTrigger>();
            var downEv = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            downEv.callback.AddListener((data) => { nudgeHeldDir = dir; nudgeNextRepeat = Time.time + NudgeRepeatDelay; nudgeHeldSince = Time.time; });
            trigger.triggers.Add(downEv);
            var upEv = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            upEv.callback.AddListener((data) => { nudgeHeldDir = 0; nudgeNextRepeat = -1f; nudgeHeldSince = -1f; });
            trigger.triggers.Add(upEv);
            var exitEv = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exitEv.callback.AddListener((data) => { nudgeHeldDir = 0; nudgeNextRepeat = -1f; nudgeHeldSince = -1f; });
            trigger.triggers.Add(exitEv);
        }
        private static Vector2 RotateVec(Vector2 v, float deg)
        {
            float r = deg * Mathf.Deg2Rad; float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }
        // One-time hint, shown on the first slow (precision) drag.
        private void ShowFineAimHint()
        {
            if (fineAimHintShown) return;
            fineAimHintShown = true;
            SetStatus(Lang.Tr("Slow drag = fine aim", "អូសយឺតៗ = កំណត់លម្អិត"));
        }
        // Did the press land on one of this room's own live control
        // buttons? Explicit rect test, NOT a canvas-wide UI raycast.
        // v8 fix for D1: the old PressHitsButton raycast ran BEFORE the
        // cue-grab test and could be tripped by any Button overlapping
        // the press anywhere in the canvas hierarchy, so a press on the
        // visible cue butt over the felt was swallowed as "a button
        // tap" and the aim froze exactly as observed in v7 (all four
        // failed press points sit 1-10 units from the cue centre-line,
        // far inside the 60-unit grab tolerance — the grab test itself
        // was never the problem). Only this room's own buttons block a
        // grab now, so a press on the visible cue grabs it anywhere —
        // over the felt, over the rim, or off the table. Buttons still
        // win when the butt lies underneath one of them (a SHOOT tap
        // must never start an aim drag). Pocket rings, trim, the tray
        // and the will-hit label are decoration with no Button, so they
        // never block. Dialogs / the info panel need no check here:
        // Update() already returns early while cuePopup / spinDialog
        // are open, and started is false while the info panel is up.
        private bool PressOnControl(Vector2 screenPos)
        {
            return PressOnButton(shootBtn, screenPos) || PressOnButton(cueBtn, screenPos)
                || PressOnButton(spinBtn, screenPos) || PressOnButton(nudgeLeftBtn, screenPos)
                || PressOnButton(nudgeRightBtn, screenPos) || PressOnButton(resignBtn, screenPos)
                || PressOnButton(exitBtn, screenPos) || PressOnButton(settingsBtn, screenPos)
                || PressOnButton(profileBtn, screenPos) || PressOnButton(coinsBtn, screenPos)
                || PressOnRect(powerUpRt as RectTransform, screenPos) || PressOnRect(powerDownRt as RectTransform, screenPos);
        }
        private bool PressOnButton(Button b, Vector2 screenPos)
        {
            if (b == null || !b.gameObject.activeInHierarchy || !b.interactable) return false;
            return PressOnRect(b.transform as RectTransform, screenPos);
        }
        private bool PressOnRect(RectTransform rt, Vector2 screenPos)
        {
            return rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, null);
        }
        private void SetPowerFromScreen(Vector2 screenPos)
        {
            if (powerBarRt == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(powerBarRt, screenPos, null, out local)) return;
            // Vertical bar: local y is centred, +up — top of the bar is
            // full power, bottom is zero (was a horizontal left-to-right
            // mapping on the old bottom bar).
            float h = powerBarRt.rect.height;
            power = Mathf.Clamp01((local.y + h / 2f) / h);
            UpdatePowerFill();
            RefreshScore();
        }
        // Fine-aim gain (defect #2): 0.3x at or below the fine-aim speed
        // threshold, ramping smoothly to 1x at AimFullSpeed. A step change
        // mid-drag felt like a jump; the ramp keeps one drag predictable.
        private static float AimScaleForSpeed(float speed)
        {
            if (speed <= FineAimSpeed) return FineAimScale;
            if (speed >= AimFullSpeed) return 1f;
            return Mathf.Lerp(FineAimScale, 1f, (speed - FineAimSpeed) / (AimFullSpeed - FineAimSpeed));
        }
        // Bot shots (BotTurn) call this overload: spin is always zero.
        private void Shoot(Vector2 dir, float p) { Shoot(dir, p, Vector2.zero); }
        // Human shots pass the spin-dialog strike point. Sets the cue
        // ball sliding (two-phase friction) and hands the spin to the
        // physics; the physics consumes it on contact / cushions.
        private void Shoot(Vector2 dir, float p, Vector2 spin)
        {
            shotTarget = LowestBall();
            pottedThisShot.Clear();
            SnookerPhysics.ResetSimState();
            for (int i = 0; i < BALLS; i++) { sliding[i] = false; slideTime[i] = 0f; ballSpin[i] = Vector2.zero; }
            sliding[0] = true; slideTime[0] = SnookerPhysics.SlideDuration; ballSpin[0] = spin;
            // Shot power (Neang 2026-12-10: 100% must hit noticeably
            // harder — second raise): speed = 300 + p * 2200, so 100%
            // fires at 2500 px/s (was 2100, +19%; was 1600, +56%) —
            // max travel ~2087 units vs the 1380-unit table, so a
            // full-power shot crosses the whole table with energy to
            // spare, while soft shots stay gentle (p = 0 is still 300,
            // p = 0.2 is 740 vs 660). Same linear shape, only the
            // ceiling rose; the physics model itself is untouched.
            // The bot uses the identical mapping
            // (SnookerBot.SpeedBase/SpeedPerPower), so its shot
            // simulations still predict the real shot exactly.
            float speed = 300f + p * 2200f;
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
            // Wrong-ball foul (defect #8): the first ball the cue ball
            // strikes decides it, not only the balls potted. The old code
            // only knew about potted balls, so hitting the wrong ball
            // first and potting nothing fell through to the generic
            // "missed" text and the foul was never named. FirstHitBall is
            // recorded by the physics on the first cue-ball contact of
            // the shot (see SnookerPhysics).
            int firstHit = SnookerPhysics.FirstHitBall;
            bool wrongFirst = firstHit > 0 && firstHit != shotTarget;
            // A pot only counts when the right ball was struck first:
            // potting the target after hitting the wrong ball first is
            // still a foul, so the target is re-spotted like any other
            // foul ball and the turn passes.
            bool targetCounts = targetPotted && !wrongFirst;
            // Score the target ball if potted. Ball 6 is the last ball in
            // order, so potting it wins the game.
            if (targetCounts)
            {
                score[shooter]++;
                if (shotTarget == 6)
                {
                    EndGame(shooter);
                    return;
                }
            }
            // Non-target balls are re-spotted (foul) — including the
            // target itself when it was potted off a wrong first hit.
            foreach (int b in pottedThisShot)
            {
                if (b == 0) continue;
                if (b == shotTarget && targetCounts) continue;
                Respot(b);
            }
            if (cuePotted) Respot(0);
            RebuildBalls();
            RefreshScore();
            bool keepTurn = targetCounts && !cuePotted;
            // Shot feedback (spec item 6): ONE summary path for every
            // shot, so the status line always says what happened
            // (potted / missed / foul) and the small "last shot" line
            // under it keeps the result visible until the next shot.
            // The status only says WHAT happened (the turn text above
            // already says whose turn it is), and a wrong-ball foul
            // names the ball and the real target, so a potted ball
            // with no score change is never a mystery. Rules, scoring
            // and turn passing are untouched - only the text changes.
            // humanTurn is still the shooter here: the turn flips
            // below, after the summary is built. (A wrong first hit also
            // voids a pot made in the same shot — see targetCounts above
            // — so a foul is never just text when the target went in.)
            string who = humanTurn ? (Lang.Tr("You", "អ្នក")) : (Lang.Tr("Bot", "បុត"));
            int next = LowestBall();
            string summary, shortText;
            if (keepTurn)
            {
                summary = string.Format(Lang.Tr("{0} potted {1}", "{0}បាញ់ចូលបាល់ {1}"), who, IsKh ? KhDigit(shotTarget) : shotTarget.ToString()) + (IsKh ? " — បាញ់ម្តងទៀត" : Lang.Tr(humanTurn ? " — shoot again" : " — shoots again"));
                shortText = string.Format(Lang.Tr("Last: {0} potted {1}", "ចុងក្រោយ៖ {0}បាញ់ចូលបាល់ {1}"), who, IsKh ? KhDigit(shotTarget) : shotTarget.ToString());
            }
            else if (cuePotted)
            {
                summary = Lang.Tr("Foul! Cue ball potted - cue ball re-spotted", "ហ្វូល! បាល់សត្រូវបាញ់ចូល - បាល់សដាក់វិញ");
                shortText = Lang.Tr("Last: Foul — cue ball potted", "ចុងក្រោយ៖ ហ្វូល — បាល់សចូល");
            }
            else if (wrongFirst)
            {
                // The foul message names the ball actually hit first and
                // the real target — this is the branch defect #8 was
                // missing: it used to read as a plain miss.
                summary = string.Format(Lang.Tr("Foul! Ball {0} is not the target - aim at ball {1}", "ហ្វូល! បាល់លេខ {0} មិនមែនគោលដៅ - ត្រូវបាញ់លេខ {1}"),
                    IsKh ? KhDigit(firstHit) : firstHit.ToString(), IsKh ? KhDigit(next) : next.ToString());
                shortText = string.Format(Lang.Tr("Last: Foul — wrong ball {0}", "ចុងក្រោយ៖ ហ្វូល — បាល់ខុសលេខ {0}"), IsKh ? KhDigit(firstHit) : firstHit.ToString());
            }
            else if (!targetPotted && pottedThisShot.Count > 0)
            {
                summary = (Lang.Tr("Foul! Ball ", "ហ្វូល! បាល់លេខ ")) + pottedThisShot[0] + (Lang.Tr(" is not the target - aim at ball ", " មិនមែនគោលដៅ - ត្រូវបាញ់លេខ ")) + next;
                shortText = string.Format(Lang.Tr("Last: Foul — wrong ball {0}", "ចុងក្រោយ៖ ហ្វូល — បាល់ខុសលេខ {0}"), IsKh ? KhDigit(pottedThisShot[0]) : pottedThisShot[0].ToString());
            }
            else
            {
                // Practice: no bot to pass the turn to — a miss just
                // means shoot again (the turn never flips, see below).
                summary = practice
                    ? string.Format(Lang.Tr("{0} missed — shoot again", "{0}បាញ់ខក — បាញ់ម្តងទៀត"), who)
                    : string.Format(Lang.Tr("{0} missed — {1}", "{0}បាញ់ខក — {1}"), who,
                        humanTurn ? Lang.Tr("turn passes to Bot", "វេនបុត") : Lang.Tr("your turn", "វេនអ្នក"));
                shortText = string.Format(Lang.Tr("Last: {0} missed", "ចុងក្រោយ៖ {0}បាញ់ខក"), who);
            }
            SetStatus(summary);
            SetLastShot(shortText);
            if (!keepTurn && !practice) humanTurn = !humanTurn; // practice: the human always shoots again
            RefreshScore();
            if (!gameOver && !humanTurn) { botTimer = 1.2f; HideAim(); }
            else if (!gameOver) UpdateGuide();
        }
        private void EndGame(int winner)
        {
            gameOver = true;
            RefreshScore();
            // The winning pot is also the last shot: record it here,
            // because FinishShot returns early via EndGame and never
            // reaches the summary path below.
            SetLastShot(winner == 0 ? (Lang.Tr("Last: You potted 6", "ចុងក្រោយ៖ អ្នកបាញ់ចូលបាល់ ៦")) : (Lang.Tr("Last: Bot potted 6", "ចុងក្រោយ៖ បុតបាញ់ចូលបាល់ ៦")));
            if (practice)
            {
                // Practice table cleared: no bot was beaten, so NO coin
                // reward (coins are for beating the bot). The shared
                // results panel still gives PLAY AGAIN / LOBBY; with
                // coinsDelta 0 it credits nothing and shows +0.
                SetStatus(Lang.Tr("Table cleared!", "សម្អាតតុរួច!"));
                SoundManager.Win();
                if (UI != null) UI.ShowMiniGameResult(true, 0);
                return;
            }
            SetStatus(winner == 0 ? (Lang.Tr("You win! You potted all 6 balls", "អ្នកឈ្នះ! បាញ់ចូលបាល់ទាំង 6")) : (Lang.Tr("Bot wins! Bot potted all 6 balls", "បុតឈ្នះ! បុតបាញ់ចូលបាល់ទាំង 6")));
            if (winner == 0) SoundManager.Win(); else SoundManager.Lose();
            // Record this game in the match set BEFORE the result panel
            // shows the tally (same as Dominoes). Practice never reaches
            // here (early return above), so practice records nothing.
            // Snooker has no draws: someone always pots ball 6.
            if (UI != null) UI.RecordMatchGame(winner == 0, false);
            RefreshTally();
            if (UI != null) UI.ShowMiniGameResult(winner == 0, winner == 0 ? 5000 : -5000);
        }
        // Bot turn, two phases. CHOOSE: pick the shot exactly as before
        // (ChooseShot + difficulty errors untouched), set aimDir, then
        // SHOW the aim — UpdateGuide() draws the guide lines and, via
        // UpdateCueStick(), the cue stick along the chosen direction —
        // and wait BotAimShow seconds before the SHOOT phase fires.
        // The chosen dir + power are stored, never re-picked.
        private void BotTurn()
        {
            if (practice || gameOver || humanTurn || simulating) return; // practice: no bot at all
            int target = LowestBall();
            if (target < 0) return;
            Vector2 dir; float p;
            // Difficulty ladder (spec item 7): PlayerPrefs int
            // "tienlen_bot_diff" - 0 = Easy, 1 = Medium, 2 = Pro.
            // Default 2 (Pro). A separate lead builds the pre-game
            // selection UI that writes this key.
            int diff = PlayerPrefs.GetInt("tienlen_bot_diff", SnookerBot.DiffPro);
            SnookerBot.ChooseShot(pos, active, target, pockets, R, tX0, TY0, tX1, TY1, diff, out dir, out p);
            aimDir = dir;
            botAimPower = p;
            botAiming = true;
            UpdateGuide(); // shows guide lines + cue stick along aimDir
            botTimer = BotAimShow;
        }
        // SHOOT phase: fires the exact shot chosen in BotTurn().
        // Guards: if the game ended or the panel closed mid-think, the
        // pending shot is cancelled instead of firing.
        private void BotShoot()
        {
            if (panel == null || !panel.activeSelf) { botAiming = false; HideAim(); return; }
            if (gameOver || humanTurn || simulating) { botAiming = false; HideAim(); return; }
            botAiming = false;
            Shoot(aimDir, botAimPower);
        }

        // ---------- input ----------
        void Update()
        {
            // Panel closed mid bot-think: cancel the pending bot shot
            // outright instead of letting it fire when the panel reopens.
            if (panel == null || !panel.activeSelf) { if (botAiming) { botAiming = false; botTimer = -1f; HideAim(); } return; }
            ApplyOx(); // re-centre if the canvas size settled late (or resized)
            if (simulating)
            {
                RefreshTurnText(); // balls still moving: "BALLS ROLLING"
                acc += Time.deltaTime; simTime += Time.deltaTime;
                int steps = 0;
                while (acc >= DT && steps < 10)
                {
                    SnookerPhysics.Step(pos, vel, active, pockets, tX0, TY0, tX1, TY1, DT, pottedThisShot, sliding, slideTime, ballSpin);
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
            if (spinDialog != null && spinDialog.activeSelf) return; // spin dialog open: no table input
            // botTimer drives both bot phases: while !botAiming it is the
            // 1.2s "thinking" delay set by FinishShot, expiring into the
            // CHOOSE phase (BotTurn); once botAiming it is the 1.2s aim
            // display, expiring into the SHOOT phase (BotShoot).
            if (!gameOver && !humanTurn && botTimer > 0f)
            {
                botTimer -= Time.deltaTime;
                if (botTimer <= 0f) { botTimer = -1f; if (botAiming) BotShoot(); else BotTurn(); }
            }
            if (!humanTurn && !botAiming) HideAim();
            if (!started || gameOver || !humanTurn) return;
            PositionTargetRing(58f + 4f * Mathf.Sin(Time.time * 4f));
            if (shootBtn != null) shootBtn.interactable = true;
            // Nudge hold-to-repeat (v8 D1 fallback): while < / > is
            // held, keep stepping 0.5 deg. Only while no drag is active
            // (so it can never fight a cue-butt drag) and while a
            // pointer is actually still down (guards a stale held state
            // if the panel closed mid-hold).
            if (nudgeHeldDir != 0 && dragMode == DragMode.None && Time.time >= nudgeNextRepeat
                && (Input.GetMouseButton(0) || Input.touchCount > 0))
            {
                // 360 deg sweep (Neang 2026-12-10): the repeat step
                // accelerates while held — 0.5 deg for the first 0.8 s
                // (precision), 2 deg after that, 5 deg after 2 s — so
                // holding a button sweeps a full circle in ~10 s
                // instead of ~86 s at a flat 0.5 deg/step. A tap still
                // steps exactly 0.5 deg once via onClick.
                float holdTime = nudgeHeldSince >= 0f ? Time.time - nudgeHeldSince : 0f;
                float step = holdTime < 0.8f ? FineAimStepDeg : holdTime < 2f ? 2f : 5f;
                NudgeAim(nudgeHeldDir * step);
                nudgeNextRepeat = Time.time + NudgeRepeatInterval;
            }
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
            if (!down && !held) { aiming = false; dragMode = DragMode.None; lastAimTime = -1f; return; }
            // A new press decides what the drag does (defect #1, v8
            // fix for D1): the order is power bar -> room buttons ->
            // CUE grab -> felt TABLE-AIM drag, and every test is pure
            // geometry (bar/button rects, DistToCue, ScreenToTable) —
            // no UI raycast anywhere on this path. The old path ran a
            // canvas-wide raycast (PressHitsButton) before the cue
            // test, and a press on the visible butt over the felt was
            // swallowed by it, so the aim froze; the grab test itself
            // was never wrong (the four failed v7 press points sit
            // 1-10 units from the cue centre-line, far inside the
            // 60-unit tolerance). A press on the CUE grabs the cue
            // (the back of the cue swings the aim, Neang 2026-12-10),
            // a press anywhere else on the felt starts a table-aim
            // drag (the target point on the table sets the direction,
            // Neang 2026-12-10 revised: not entirely on the cue
            // anymore). A press on any room button starts neither, so
            // the button's own click runs with the aim exactly as
            // displayed — even when the cue butt lies underneath the
            // button. The drag keeps its mode until release, so
            // sliding off the table mid-drag (or onto a button)
            // cannot change what the drag does either.
            if (down)
            {
                if (powerBarRt != null && RectTransformUtility.RectangleContainsScreenPoint(powerBarRt, mpos, null))
                {
                    dragMode = DragMode.Power;
                    SetPowerFromScreen(mpos);
                    return;
                }
                // Room buttons first (explicit rects — see
                // PressOnControl): a SHOOT / CUE / SPIN tap must never
                // start an aim drag, even when the cue butt happens to
                // lie underneath the button.
                if (PressOnControl(mpos)) { aiming = false; dragMode = DragMode.None; lastAimTime = -1f; return; }
                // Grab the cue (Neang 2026-12-10: the FRONT of the cue
                // determines the position, the BACK is what you drag to
                // adjust). The butt often sticks out past the table
                // edge, so the test runs in table coords anywhere on
                // screen. The aim does NOT snap on a grab: the finger
                // is behind the ball (angle ~ aim + 180 deg), so
                // snapping would flip the aim backwards. The cue stays
                // put until the finger moves; the rotation then follows
                // the change in the pointer's angle around the cue
                // ball (below).
                Vector2 tpB = ScreenToTableAnywhere(mpos);
                if (tpB.x > -1000f && active[0] && DistToCue(tpB) <= CueGrabTol)
                {
                    dragMode = DragMode.CueButt;
                    aiming = true;
                    lastAimTable = tpB;
                    lastPointerAngle = Mathf.Atan2(tpB.y - pos[0].y, tpB.x - pos[0].x) * Mathf.Rad2Deg;
                    dragSpeedSmooth = 0f;
                    lastAimTime = Time.time;
                    return;
                }
                // Table-aim drag (Neang 2026-12-10, revised: do NOT
                // set the direction entirely on the cue anymore): the
                // TARGET POINT on the table sets the direction — a tap
                // on the felt points the cue from the cue ball toward
                // the tap, and keeping the finger down and dragging
                // moves the target point live (see the held branch
                // below). ScreenToTable returns (-1,-1) off the felt,
                // so a press outside the table does nothing — the
                // target can only ever be inside the table. The cue
                // grab above still wins when the press lands within
                // CueGrabTol of the cue stick, so dragging the back of
                // the cue still works as a second way to aim; the
                // drag's mode is fixed at the press and cannot change
                // mid-drag.
                Vector2 tp0 = ScreenToTable(mpos);
                if (tp0.x < 0) { aiming = false; dragMode = DragMode.None; lastAimTime = -1f; return; }
                Vector2 d0 = tp0 - pos[0];
                if (d0.magnitude > 5f) { aimDir = d0.normalized; UpdateGuide(); }
                dragMode = DragMode.TableAim;
                aiming = true;
                lastAimTable = tp0;
                lastAimTime = Time.time;
                return;
            }
            if (dragMode == DragMode.Power) { SetPowerFromScreen(mpos); return; }
            if (dragMode == DragMode.TableAim && aiming)
            {
                // Table-aim drag, continued: the finger's point on the
                // felt IS the target — the cue points from the cue ball
                // toward it, live, and stays where the finger leaves
                // it on release. The target is clamped inside the
                // table (Neang: inside only), so sliding off the felt
                // mid-drag keeps the aim on the nearest inside point
                // instead of freezing or pointing outside. The aim
                // follows the target point 1:1 (no slow-drag scale —
                // the point itself IS the aim, so scaling would make
                // the cue lag behind the finger); precision comes from
                // pointing at a distant spot, and the < > nudge
                // buttons still fine-tune. The per-frame turn is
                // capped at 45 deg (same teleport guard as the
                // butt-drag) and the dead zone around the cue ball is
                // MinAimRadius, so a touch jump can never whip the aim
                // around. DeltaAngle wraps the -180/+180 boundary
                // smoothly, so a full 360 deg sweep has no snap.
                Vector2 tpA = ScreenToTableAnywhere(mpos);
                if (tpA.x < -1000f) return; // conversion failed: hold the aim, keep the drag alive
                Vector2 target = new Vector2(Mathf.Clamp(tpA.x, tX0 + R, tX1 - R), Mathf.Clamp(tpA.y, TY0 + R, TY1 - R));
                Vector2 dT = target - pos[0];
                if (dT.magnitude > MinAimRadius)
                {
                    float targetAng = Mathf.Atan2(dT.y, dT.x) * Mathf.Rad2Deg;
                    float curAng = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
                    float deltaAng = Mathf.Clamp(Mathf.DeltaAngle(curAng, targetAng), -45f, 45f);
                    if (Mathf.Abs(deltaAng) > 0.001f) { aimDir = RotateVec(aimDir, deltaAng).normalized; UpdateGuide(); }
                }
                lastAimTable = tpA; lastAimTime = Time.time;
                return;
            }
            if (dragMode != DragMode.CueButt || !aiming) return;
            // Butt drag, continued from the cue grab that started it.
            // The finger may be off the felt (the butt sticks out past
            // the table edge), so this converts anywhere on screen.
            Vector2 tp = ScreenToTableAnywhere(mpos);
            if (tp.x < -1000f) return; // conversion failed: hold the aim, keep the drag alive
            Vector2 d = tp - pos[0];
            float now = Time.time;
            float dt = lastAimTime >= 0f ? now - lastAimTime : 0f;
            if (d.magnitude > MinAimRadius)
            {
                // Relative aim (defect #2): rotate the aim by the change
                // in the pointer's angle around the cue ball — never by
                // snapping the aim straight to the finger mid-drag. This
                // is what dragging the back of the cue does physically:
                // the butt swings around the cue ball like a lever, so
                // the front tip follows and lines up on the target. The
                // delta is the finger's own motion, so the aim can only
                // ever turn the way the finger turns: no sign flips, no
                // jumps. The old code snapped 1:1 to the finger on any
                // fast frame (and re-snapped after any >0.5 s hitch), so
                // the aim jumped against the drag direction and up to
                // 6.5x per sweep; near the cue ball a few pixels of
                // finger travel also meant tens of degrees, which is why
                // short drags jumped most.
                float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                if (lastAimTime >= 0f)
                {
                    float deltaAng = Mathf.DeltaAngle(lastPointerAngle, ang);
                    // One frame may turn at most 45 deg: a teleported
                    // pointer (touch jump, frame hitch) must not whip
                    // the aim around.
                    deltaAng = Mathf.Clamp(deltaAng, -45f, 45f);
                    float instSpeed = dt > 0.0001f ? (tp - lastAimTable).magnitude / dt : 0f;
                    dragSpeedSmooth = dragSpeedSmooth <= 0f ? instSpeed : Mathf.Lerp(dragSpeedSmooth, instSpeed, 0.5f);
                    // Fine aim: a slow drag scales the angle delta down
                    // (0.3x), a fast drag tracks 1:1. The scale ramps
                    // smoothly with speed, so there is no gain jump
                    // mid-drag when the finger speeds up or slows down.
                    float scale = AimScaleForSpeed(dragSpeedSmooth);
                    if (Mathf.Abs(deltaAng) > 0.001f)
                    {
                        aimDir = RotateVec(aimDir, deltaAng * scale).normalized;
                        UpdateGuide();
                        if (scale < 0.99f) ShowFineAimHint();
                    }
                }
                else
                {
                    aimDir = d.normalized;
                    UpdateGuide();
                }
                lastPointerAngle = ang;
            }
            else if (d.magnitude > 5f)
            {
                // Finger inside the dead zone around the cue ball: the
                // angle there is meaningless (a few pixels = tens of
                // degrees), so hold the aim — but keep the reference
                // angle current, so re-emerging on the other side of the
                // ball does not whip the aim around.
                lastPointerAngle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            }
            lastAimTable = tp; lastAimTime = now;
        }
    }
}
