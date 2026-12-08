using System; using System.Collections.Generic; using System.Globalization;
using UnityEngine; using UnityEngine.UI;
using TienLen.Core; using TienLen.Game; using TienLen.Monetization;
namespace TienLen.UI
{
    // Builds ALL UI in code with uGUI, so the scene needs no manual setup.
    // V16 look (Neang's design, from his 3 reference screens, drawn our way):
    // LOBBY - wood background, big teal diamond, top bar (player avatar +
    // level, Store / Check-in / No Ads, coins + "+"), a row of room CARDS
    // (FUN / PRO / VIP with entry, card faces and a chip, PLAY on the
    // selected card), Friend / Inbox bottom-left, Free Coins + Settings
    // bottom-right.
    // JOIN TABLE panel - cream card: Variant arrows, "4 players", one
    // TIEN LEN mode card, big QUICK PLAY button, red X.
    // TABLE - wood background, diamond felt table (Khmer-pattern felt art),
    // seats with avatar + name + coin balance + card count, the human's own
    // seat bottom-left, Settings + Exit buttons top-right.
    public class UIManager : MonoBehaviour
    {
        public GameManager Game;
        private Text messageText, coinText, menuCoinText, opponentsText, turnText, levelText;
        private Transform tableArea, handArea;
        private Vector2 tableHomePos; private bool tableHomeSet;
        private Coroutine tableSlideCo;
        private GameObject bombBanner; private Coroutine bombCo;
        private GameObject winnerBanner; private Image winBannerImg; private Text winBannerText; private Coroutine winCo;
        private Text lobbyNameText, seatNameText, profileNameText; private InputField profileNameInput;
        private Button playButton, passButton;
        private Button menuPlayButton, playAgainButton, mainMenuButton;
        private Button menuSettingsButton, musicToggleButton, soundToggleButton, settingsCloseButton;
        private Button storeButton, checkinButton, noAdsButton, friendButton, inboxButton;
        private Button lobbyExitButton, lobbyPlayButton, coinBarButton;
        private GameObject getCoinsPanel, coinShopPanel;
        private Button getCoinsCloseButton, panelWatchAdButton, panelInviteButton, panelBuyButton;
        private Button shopBackButton; private Button[] packageButtons;
        private Text getCoinsBalanceText, getCoinsStatusText, shopStatusText;
        private Button[] miniButtons;
        private GameObject comingSoonPanel; private Button comingSoonCloseButton;
        private Image comingSoonNameImg; private Text comingSoonNameText;
        private Solitaire solitaire;
        private Button tableSettingsButton, tableExitButton;
        private Button energyToggleButton, cardTypeButton, languageButton;
        private Text musicStateText, soundStateText, energyStateText, cardTypeValueText, langValueText;
        private Image musicStateImg, soundStateImg, energyStateImg, cardTypeValueImg, langValueImg;
        private Image roomLabelImg, turnImg, gameOverImg, menuCoinChip;
        private Button[] roomButtons; private Button[] roomPlayButtons; private Image[] roomCardImages;
        private Text roomLabel, menuMessageText; private int selectedRoom;
        private GameObject settingsPanel;
        private GameObject profilePanel, checkinPanel;
        private Button profileButton, profileCloseButton, checkinCloseButton, claimButton, checkinAdButton;
        private Image lobbyAvatarImg, lobbyFrameImg, humanAvatarImg, humanFrameImg, profileAvatarImg, profileFrameImg;
        private Text profileCoinText, profileWinsText, profileLevelText;
        private readonly Button[] avatarPickButtons = new Button[9];
        private readonly Button[] framePickButtons = new Button[9];
        private readonly Image[] avatarSelRings = new Image[9];
        private readonly Image[] frameSelRings = new Image[9];
        private readonly Image[] framePickAvatars = new Image[9];
        private readonly GameObject[] avatarChecks = new GameObject[9];
        private readonly GameObject[] frameChecks = new GameObject[9];
        private readonly Image[] dayCardImgs = new Image[7];
        private readonly GameObject[] dayStamps = new GameObject[7];
        private GameObject todayTag;
        private static readonly string[] AvatarNames = { "you", "av1", "av2", "av3", "av4", "av5", "av6", "av7", "av8" };
        private static readonly int[] CheckinRewards = { 1000, 2500, 5000, 10000, 25000, 50000, 100000 };
        // V21 new economy: 5 room tiers, entry fee, win = 3x entry.
        private static readonly string[] RoomNames = { "Fun", "Pro", "VIP", "ELITE", "LEGEND" };
        private static readonly int[] RoomEntries = { 1000, 10000, 50000, 200000, 1000000 };
        private static readonly int[] RoomWins = { 3000, 30000, 150000, 600000, 3000000 };
        private static readonly int[] RoomFaceStrengths = { 3, 7, 13, 14, 15 }; // 3, 7, K, A, 2
        private static readonly Suit[] RoomFaceSuitA = { Suit.Spades, Suit.Diamonds, Suit.Spades, Suit.Spades, Suit.Spades };
        private static readonly Suit[] RoomFaceSuitB = { Suit.Clubs, Suit.Hearts, Suit.Hearts, Suit.Hearts, Suit.Hearts };
        private static Sprite FrameSprite(string name) { return LoadSprite("Frames", name); }
        private float lastManualTap = -10f;
        private int tapCount; // tap test: counts touches seen by Update()
        private GameObject menuPanel, gameOverPanel, joinPanel;
        private Text gameOverText, joinVariantText;
        private Button joinQuickButton, joinCloseButton, joinLeftButton, joinRightButton;
        private readonly Text[] seatCountTexts = new Text[3];
        private readonly Text[] seatCoinTexts = new Text[3];
        private readonly int[] botCoins = { 84000, 253000, 1030000 }; // display balances (flavour, new economy)
        private readonly List<Card> lastPlayed = new List<Card>();

        // ---------- small texture/sprite helpers (all drawn in code) ----------
        private static Sprite GradientSprite(Color top, Color bottom)
        {
            int h = 128; var tex = new Texture2D(1, h, TextureFormat.RGBA32, false);
            var px = new Color[h];
            for (int y = 0; y < h; y++) px[y] = Color.Lerp(bottom, top, (float)y / (h - 1));
            tex.SetPixels(px); tex.Apply(); tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f));
        }
        // Soft radial glow (white centre fading to transparent); tinted gold
        // behind the PLAY fan so it looks lit.
        private static Sprite GlowSprite()
        {
            int s = 256; var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float dx = (x - s / 2f) / (s / 2f); float dy = (y - s / 2f) / (s / 2f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d); a *= a;
                px[y * s + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px); tex.Apply(); tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        }
        // Dark drop shadow under gold text so it stays readable on the cards.
        void AddTextShadow(GameObject go)
        {
            if (go == null) return;
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0.25f, 0.15f, 0.0f, 0.9f);
            sh.effectDistance = new Vector2(3, -3);
        }
        private static Sprite CircleSprite()
        {
            int s = 256; var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s]; float c = (s - 1) / 2f;
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = Mathf.Clamp(c - d + 1f, 0f, 2f) / 2f; // smooth 2px edge, no stair-steps
                px[y * s + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        }
        private static Sprite RoundedSprite()
        {
            // 9-sliced rounded rect: the corner is always a clean 24-unit quarter
            // circle, identical on every panel/button/card whatever its size,
            // with a smooth anti-aliased edge (never stretched, never jagged).
            int w = 256, h = 256, r = 112; var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int cx = Mathf.Clamp(x, r, w - 1 - r), cy = Mathf.Clamp(y, r, h - 1 - r);
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                float edge = (x >= r && x <= w - 1 - r) || (y >= r && y <= h - 1 - r) ? 2f : Mathf.Clamp(r - d + 1f, 0f, 2f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(edge / 2f * 255f));
            }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 500f, 0, SpriteMeshType.FullRect, new Vector4(120, 120, 120, 120));
        }
        private static Sprite circleSprite, roundedSprite;
        private static Sprite Circle { get { if (circleSprite == null) circleSprite = CircleSprite(); return circleSprite; } }
        private static Sprite Rounded { get { if (roundedSprite == null) roundedSprite = RoundedSprite(); return roundedSprite; } }
        private static Sprite BlueGradient { get { return GradientSprite(new Color(0.35f, 0.65f, 0.98f), new Color(0.04f, 0.16f, 0.48f)); } }

        // ---------- V15/V16 artwork from Resources (CC0 deck + generated art) ----------
        private static readonly Dictionary<string, Sprite> artCache = new Dictionary<string, Sprite>();
        private static Sprite LoadSprite(string folder, string name)
        {
            string key = folder + "/" + name;
            Sprite sp;
            if (artCache.TryGetValue(key, out sp)) return sp;
            var tex = Resources.Load<Texture2D>(key);
            sp = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            if (sp != null) sp.name = name;
            artCache[key] = sp;
            return sp;
        }
        private static Sprite ArtSprite(string name) { return LoadSprite("Art", name); }
        private static Sprite AvatarSprite(string name) { return LoadSprite("Avatars", name); }
        private static string FmtCoins(int v) { return string.Format(CultureInfo.InvariantCulture, "{0:N0}", v); }

        // ---------- Khmer language ----------
        // Unity's text cannot shape Khmer (the subscript letters break), so at
        // Neang's choice every FIXED Khmer label is a correctly-shaped picture
        // (Resources/Labels/kh_*.png, Noto Sans Khmer). Dynamic text (numbers,
        // names, short messages) uses the bundled Khmer font instead.
        private static bool Kh { get { return PlayerPrefs.GetInt("tienlen_lang", 0) == 1; } }
        private static Font khFont;
        private static Font KhFont { get { if (khFont == null) khFont = Resources.Load<Font>("Fonts/NotoSansKhmer-Regular"); return khFont; } }
        private static Sprite LabelSprite(string key) { return LoadSprite("Labels", "kh_" + key); }
        private Font UiFont { get { return Kh && KhFont != null ? KhFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } }

        // A fixed UI label: English -> normal bold Text; Khmer -> label picture.
        private GameObject MakeLabel(Transform parent, string key, string en, int size, TextAnchor anchor)
        {
            if (Kh && key != null)
            {
                var sp = LabelSprite(key);
                if (sp != null)
                {
                    var img = MakePanel(parent, Color.white, sp);
                    img.preserveAspect = true; img.raycastTarget = false;
                    return img.gameObject;
                }
            }
            var t = MakeText(parent, en, size, anchor); t.fontStyle = FontStyle.Bold;
            return t.gameObject;
        }
        private void SetLabelColor(GameObject go, Color c)
        {
            if (go == null) return;
            var t = go.GetComponent<Text>(); if (t != null) { t.color = c; return; }
            var im = go.GetComponent<Image>(); if (im != null) im.color = c;
        }

        // ---------- widget helpers ----------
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
            if (sprite == Rounded) img.type = Image.Type.Sliced; // even corners at any size
            return img;
        }
        private Button MakeButton(Transform parent, string text) { return MakeButton(parent, text, 170, 54, 22, new Color(0.1f, 0.5f, 0.22f)); }
        private Button MakeButton(Transform parent, string text, float width, float height, int fontSize, Color color)
        {
            var go = new GameObject("Btn_" + text); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = Rounded; img.color = color; img.type = Image.Type.Sliced;
            var b = go.AddComponent<Button>(); b.targetGraphic = img; b.onClick.AddListener(() => SoundManager.Click());
            var t = MakeText(go.transform, text, fontSize, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var le = go.AddComponent<LayoutElement>(); le.preferredWidth = width; le.preferredHeight = height;
            return b;
        }
        // Button whose caption becomes a Khmer label picture in Khmer mode.
        private Button MakeButton(Transform parent, string key, string text, float width, float height, int fontSize, Color color)
        {
            var b = MakeButton(parent, text, width, height, fontSize, color);
            if (Kh && key != null)
            {
                var sp = LabelSprite(key);
                if (sp != null)
                {
                    var t = b.GetComponentInChildren<Text>(); if (t != null) t.gameObject.SetActive(false);
                    var img = MakePanel(b.transform, Color.white, sp); img.preserveAspect = true; img.raycastTarget = false;
                    Place(img.transform, new Vector2(0.07f, 0.16f), new Vector2(0.93f, 0.84f));
                }
            }
            return b;
        }
        private void Stretch(RectTransform rt, Vector2 min, Vector2 max) { rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero; }
        private void Place(Transform t, Vector2 min, Vector2 max) { Stretch(t.GetComponent<RectTransform>(), min, max); }

        // One AI seat: dark pill + avatar picture + name / coin balance / card count.
        private Text MakeSeat(Transform parent, string name, string initials, Color avatarColor, Vector2 min, Vector2 max, int botIndex)
        {
            var panel = MakePanel(parent, new Color(0, 0, 0, 0.35f), Rounded); Place(panel.transform, min, max);
            var avatar = MakePanel(panel.transform, avatarColor, Circle);
            Place(avatar.transform, new Vector2(0.28f, 0.48f), new Vector2(0.72f, 0.97f));
            var ini = MakeText(avatar.transform, initials, 20, TextAnchor.MiddleCenter); ini.fontStyle = FontStyle.Bold; Place(ini.transform, Vector2.zero, Vector2.one);
            var avSp = AvatarSprite("bot" + botIndex);
            if (avSp != null)
            {
                var avImg = avatar.GetComponent<Image>();
                avImg.sprite = avSp; avImg.color = Color.white; avImg.preserveAspect = true;
                ini.gameObject.SetActive(false);
            }
            var nm = MakeText(panel.transform, name, 16, TextAnchor.MiddleCenter); nm.fontStyle = FontStyle.Bold; Place(nm.transform, new Vector2(0, 0.33f), new Vector2(1, 0.50f));
            var bal = MakeText(panel.transform, "", 15, TextAnchor.MiddleCenter); bal.color = new Color(1f, 0.85f, 0.4f); Place(bal.transform, new Vector2(0, 0.185f), new Vector2(1, 0.335f));
            seatCoinTexts[botIndex - 1] = bal;
            var count = MakeText(panel.transform, "", 15, TextAnchor.MiddleCenter); Place(count.transform, new Vector2(0, 0.0f), new Vector2(1, 0.19f));
            return count;
        }

        // The human's own seat on the table screen (bottom-left in the design).
        private void MakeHumanSeat(Transform parent)
        {
            var panel = MakePanel(parent, new Color(0, 0, 0, 0.35f), Rounded); Place(panel.transform, new Vector2(0.005f, 0.03f), new Vector2(0.098f, 0.30f));
            var avatar = MakePanel(panel.transform, new Color(0.15f, 0.6f, 0.3f), Circle);
            Place(avatar.transform, new Vector2(0.20f, 0.50f), new Vector2(0.80f, 0.97f));
            var ini = MakeText(avatar.transform, "Y", 20, TextAnchor.MiddleCenter); ini.fontStyle = FontStyle.Bold; Place(ini.transform, Vector2.zero, Vector2.one);
            var youSp = AvatarSprite("you");
            if (youSp != null)
            {
                var avImg = avatar.GetComponent<Image>();
                avImg.sprite = youSp; avImg.color = Color.white; avImg.preserveAspect = true;
                ini.gameObject.SetActive(false);
            }
            humanAvatarImg = avatar.GetComponent<Image>();
            var hFrame = MakePanel(panel.transform, Color.white, FrameSprite("frame1")); hFrame.preserveAspect = true; hFrame.raycastTarget = false;
            Place(hFrame.transform, new Vector2(0.17f, 0.48f), new Vector2(0.83f, 0.99f)); humanFrameImg = hFrame;
            seatNameText = MakeText(panel.transform, DisplayName(), 16, TextAnchor.MiddleCenter); seatNameText.fontStyle = FontStyle.Bold; seatNameText.color = Color.white; seatNameText.raycastTarget = false; Place(seatNameText.transform, new Vector2(0.04f, 0.31f), new Vector2(0.96f, 0.50f));
            coinText = MakeText(panel.transform, "", 15, TextAnchor.MiddleCenter); coinText.color = new Color(1f, 0.85f, 0.4f); Place(coinText.transform, new Vector2(0, 0.02f), new Vector2(1, 0.30f));
        }

        public void BuildUI()
        {
            // LANDSCAPE, as Neang asked (like the reference game).
            // Lock landscape at runtime too, not only in PlayerSettings.
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            ApplyEnergy();
            if (SoundManager.Instance == null) { var smGo = new GameObject("SoundManager"); smGo.AddComponent<SoundManager>(); }
            var canvasGo = new GameObject("Canvas"); canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            { var es = new GameObject("EventSystem"); es.AddComponent<UnityEngine.EventSystems.EventSystem>(); es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>(); }

            // Background: wood art (fallback: blue gradient)
            var wood = ArtSprite("wood");
            var bg = MakePanel(canvasGo.transform, Color.white, wood != null ? wood : BlueGradient); Place(bg.transform, Vector2.zero, Vector2.one);

            // Table: diamond felt (a square panel rotated 45 degrees, Khmer-
            // pattern felt art). Fallback: the old green ovals.
            var feltSp = ArtSprite("felt");
            if (feltSp != null)
            {
                var diamond = MakePanel(canvasGo.transform, Color.white, feltSp);
                Place(diamond.transform, new Vector2(0.33125f, 0.20f), new Vector2(0.66875f, 0.80f)); // centred square, fully on screen
                diamond.transform.localRotation = Quaternion.Euler(0, 0, 45);
            }
            else
            {
                var felt = MakePanel(canvasGo.transform, new Color(0.03f, 0.36f, 0.15f), Circle); Place(felt.transform, new Vector2(0.17f, 0.15f), new Vector2(0.83f, 0.87f));
                var feltInner = MakePanel(canvasGo.transform, new Color(0.05f, 0.46f, 0.2f), Circle); Place(feltInner.transform, new Vector2(0.20f, 0.19f), new Vector2(0.80f, 0.83f));
            }

            opponentsText = MakeText(canvasGo.transform, "", 16, TextAnchor.UpperRight); Place(opponentsText.transform, new Vector2(0.68f, 0.915f), new Vector2(0.99f, 0.985f));
            opponentsText.gameObject.SetActive(false); // seat badges carry this info now

            // AI seats around the table: left, top, right (human is at the bottom)
            seatCountTexts[0] = MakeSeat(canvasGo.transform, "Bot 1", "B1", new Color(0.95f, 0.55f, 0.15f), new Vector2(0.005f, 0.36f), new Vector2(0.115f, 0.68f), 1);
            seatCountTexts[1] = MakeSeat(canvasGo.transform, "Bot 2", "B2", new Color(0.55f, 0.35f, 0.9f), new Vector2(0.435f, 0.86f), new Vector2(0.565f, 0.995f), 2);
            seatCountTexts[2] = MakeSeat(canvasGo.transform, "Bot 3", "B3", new Color(0.1f, 0.65f, 0.7f), new Vector2(0.885f, 0.36f), new Vector2(0.995f, 0.68f), 3);
            MakeHumanSeat(canvasGo.transform);

            // Table-screen corner buttons (design: gear + door, top-right)
            tableSettingsButton = MakeButton(canvasGo.transform, "settings", "Settings", 120, 48, 15, new Color(0.30f, 0.32f, 0.38f));
            Place(tableSettingsButton.transform, new Vector2(0.862f, 0.905f), new Vector2(0.938f, 0.98f));
            tableSettingsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; settingsPanel.SetActive(true); RefreshSettingsTexts(); });
            tableExitButton = MakeButton(canvasGo.transform, "exit", "Exit", 90, 48, 15, new Color(0.55f, 0.22f, 0.16f));
            Place(tableExitButton.transform, new Vector2(0.943f, 0.905f), new Vector2(0.995f, 0.98f));
            tableExitButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; menuPanel.SetActive(true); RefreshAll(); });

            messageText = MakeText(canvasGo.transform, "", 22, TextAnchor.MiddleCenter); Place(messageText.transform, new Vector2(0.30f, 0.74f), new Vector2(0.70f, 0.84f));
            turnText = MakeText(canvasGo.transform, "", 20, TextAnchor.MiddleCenter); Place(turnText.transform, new Vector2(0.30f, 0.265f), new Vector2(0.70f, 0.325f));
            turnImg = MakePanel(canvasGo.transform, Color.white, null); turnImg.preserveAspect = true; turnImg.raycastTarget = false; Place(turnImg.transform, new Vector2(0.22f, 0.26f), new Vector2(0.78f, 0.33f)); turnImg.gameObject.SetActive(false);

            var tableGo = new GameObject("Table"); tableGo.transform.SetParent(canvasGo.transform, false);
            var tl = tableGo.AddComponent<HorizontalLayoutGroup>(); tl.spacing = 4; tl.childAlignment = TextAnchor.MiddleCenter;
            tl.childForceExpandWidth = false; tl.childForceExpandHeight = false; // played cards keep their own size (a single card must not stretch across the table)
            Place(tableGo.transform, new Vector2(0.32f, 0.32f), new Vector2(0.68f, 0.70f)); tableArea = tableGo.transform;
            tableHomePos = tableGo.GetComponent<RectTransform>().anchoredPosition; tableHomeSet = true;

            // Bomb banner: pops up big in the middle of the table (with the
            // coin chip) when a bomb is played - four of a kind or a run of
            // pairs (3/4 consecutive pairs). Hidden until ShowPlayed fires it.
            var bb = MakePanel(canvasGo.transform, new Color(0.98f, 0.75f, 0.10f), Rounded); bb.raycastTarget = false;
            Place(bb.transform, new Vector2(0.375f, 0.615f), new Vector2(0.625f, 0.715f));
            var bbChip = ArtSprite("chip");
            if (bbChip != null) { var ci = MakePanel(bb.transform, Color.white, bbChip); ci.preserveAspect = true; ci.raycastTarget = false; Place(ci.transform, new Vector2(0.04f, 0.15f), new Vector2(0.24f, 0.85f)); }
            var bbL = MakeLabel(bb.transform, "bomb", "BOMB!", 34, TextAnchor.MiddleCenter); SetLabelColor(bbL, new Color(0.55f, 0.08f, 0.02f)); Place(bbL.transform, new Vector2(0.26f, 0.10f), new Vector2(0.97f, 0.90f));
            bombBanner = bb.gameObject; bombBanner.SetActive(false);

            // Winner banner: when a player goes out, the winner is announced
            // big on the table itself for 2 seconds before the results panel.
            var wb = MakePanel(canvasGo.transform, new Color(0.10f, 0.55f, 0.38f), Rounded); wb.raycastTarget = false;
            Place(wb.transform, new Vector2(0.335f, 0.425f), new Vector2(0.665f, 0.575f));
            winBannerImg = MakePanel(wb.transform, Color.white, null); winBannerImg.preserveAspect = true; winBannerImg.raycastTarget = false; Place(winBannerImg.transform, new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.88f));
            winBannerText = MakeText(wb.transform, "", 40, TextAnchor.MiddleCenter); winBannerText.fontStyle = FontStyle.Bold; winBannerText.color = Color.white; winBannerText.raycastTarget = false; Place(winBannerText.transform, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f));
            winnerBanner = wb.gameObject; winnerBanner.SetActive(false);

            var handGo = new GameObject("Hand"); handGo.transform.SetParent(canvasGo.transform, false);
            var hl = handGo.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 4; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false; // hand cards keep ONE fixed size, however many are left
            Place(handGo.transform, new Vector2(0.16f, 0.02f), new Vector2(0.76f, 0.25f)); handArea = handGo.transform; // centred between the player seat and the buttons: the hand stays in the middle at any count

            var btnRow = new GameObject("Buttons"); btnRow.transform.SetParent(canvasGo.transform, false);
            btnRow.AddComponent<VerticalLayoutGroup>().spacing = 8;
            Place(btnRow.transform, new Vector2(0.75f, 0.02f), new Vector2(0.90f, 0.25f));
            playButton = MakeButton(btnRow.transform, "play", "Play", 150, 56, 22, new Color(0.85f, 0.6f, 0.05f));
            passButton = MakeButton(btnRow.transform, "pass", "Pass", 150, 56, 22, new Color(0.25f, 0.3f, 0.4f));
            playButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Game.HumanPlay(SelectedCards()); });
            passButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Game.HumanPass(); });

            BuildMenu(canvasGo.transform); BuildJoinTable(canvasGo.transform);
            // V21: Solitaire panel (built before Settings/Profile/Check-in so
            // those panels render above it when opened from inside Solitaire).
            var solGo = new GameObject("Solitaire"); solGo.transform.SetParent(canvasGo.transform, false);
            solitaire = solGo.AddComponent<Solitaire>(); solitaire.UI = this; solitaire.Build(canvasGo.transform);
            BuildGameOver(canvasGo.transform); BuildSettings(canvasGo.transform); BuildProfile(canvasGo.transform); BuildCheckin(canvasGo.transform); BuildComingSoon(canvasGo.transform); BuildGetCoins(canvasGo.transform); BuildCoinShop(canvasGo.transform); ApplyProfileVisuals(); RefreshPlayerName();
            RefreshAll();
        }

        // ---------- LOBBY (Neang's opening-screen design) ----------
        void BuildMenu(Transform parent)
        {
            menuPanel = new GameObject("MainMenu"); menuPanel.transform.SetParent(parent, false);
            var wood = ArtSprite("wood");
            var menuBg = menuPanel.AddComponent<Image>(); menuBg.sprite = wood != null ? wood : BlueGradient; menuBg.color = Color.white; Place(menuPanel.transform, Vector2.zero, Vector2.one);

            // Dark top bar strip (the approved gold/green lobby look): the
            // avatar, coins and top buttons sit on this dark band.
            var topBar = MakePanel(menuPanel.transform, new Color(0.02f, 0.03f, 0.02f, 0.55f), null); topBar.raycastTarget = false;
            Place(topBar.transform, new Vector2(0f, 0.885f), new Vector2(1f, 1f));

            // Dark name plate behind the avatar + name + level (mockup style).
            var namePlate = MakePanel(menuPanel.transform, new Color(0, 0, 0, 0.45f), Rounded); namePlate.raycastTarget = false;
            Place(namePlate.transform, new Vector2(0.005f, 0.785f), new Vector2(0.118f, 0.868f));

            // Big teal diamond behind the room cards (like the design)
            var feltSp = ArtSprite("felt");
            var decor = MakePanel(menuPanel.transform, new Color(0.05f, 0.45f, 0.42f), feltSp != null ? feltSp : Rounded);
            if (feltSp != null) decor.color = Color.white;
            Place(decor.transform, new Vector2(0.13f, -0.16f), new Vector2(0.87f, 1.16f));
            decor.transform.localRotation = Quaternion.Euler(0, 0, 45);

            // Top-left: player avatar + name + level badge
            var avFrame = MakePanel(menuPanel.transform, new Color(1f, 0.8f, 0.25f), Circle); Place(avFrame.transform, new Vector2(0.018f, 0.865f), new Vector2(0.082f, 0.995f));
            var avImg = MakePanel(avFrame.transform, new Color(0.15f, 0.6f, 0.3f), Circle); Place(avImg.transform, new Vector2(0.07f, 0.07f), new Vector2(0.93f, 0.93f));
            var youSp = AvatarSprite("you");
            if (youSp != null) { var im = avImg.GetComponent<Image>(); im.sprite = youSp; im.color = Color.white; im.preserveAspect = true; }
            lobbyAvatarImg = avImg.GetComponent<Image>();
            var lobbyFrame = MakePanel(menuPanel.transform, Color.white, FrameSprite("frame1")); lobbyFrame.preserveAspect = true; lobbyFrame.raycastTarget = false;
            Place(lobbyFrame.transform, new Vector2(0.012f, 0.858f), new Vector2(0.088f, 1.002f)); lobbyFrameImg = lobbyFrame;
            var profGo = new GameObject("ProfileBtn"); profGo.transform.SetParent(menuPanel.transform, false);
            var profImg = profGo.AddComponent<Image>(); profImg.color = new Color(0, 0, 0, 0);
            profileButton = profGo.AddComponent<Button>(); profileButton.targetGraphic = profImg;
            Place(profGo.transform, new Vector2(0.002f, 0.79f), new Vector2(0.115f, 1.0f));
            profileButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenProfile(); });
            lobbyNameText = MakeText(menuPanel.transform, DisplayName(), 17, TextAnchor.MiddleCenter); lobbyNameText.fontStyle = FontStyle.Bold; lobbyNameText.color = Color.white; lobbyNameText.raycastTarget = false; Place(lobbyNameText.transform, new Vector2(0.005f, 0.795f), new Vector2(0.10f, 0.86f));
            var lvPill = MakePanel(menuPanel.transform, new Color(1f, 0.8f, 0.25f), Rounded); Place(lvPill.transform, new Vector2(0.058f, 0.845f), new Vector2(0.112f, 0.895f));
            levelText = MakeText(lvPill.transform, "Lv 1", 14, TextAnchor.MiddleCenter); levelText.fontStyle = FontStyle.Bold; levelText.color = new Color(0.25f, 0.15f, 0f); Place(levelText.transform, Vector2.zero, Vector2.one);

            // Top-centre buttons: Store / No Ads (Check-in moved next to the
            // coins counter, gold with a calendar icon — final lobby look).
            storeButton = MakeButton(menuPanel.transform, "store", "Store", 150, 52, 19, new Color(0.2f, 0.4f, 0.85f)); Place(storeButton.transform, new Vector2(0.20f, 0.905f), new Vector2(0.295f, 0.98f));
            storeButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoStore(); });
            noAdsButton = MakeButton(menuPanel.transform, "noads", "No Ads", 150, 52, 19, new Color(0.45f, 0.3f, 0.8f)); Place(noAdsButton.transform, new Vector2(0.305f, 0.905f), new Vector2(0.42f, 0.98f));
            noAdsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoNoAds(); });

            // Gold coins pill (mockup style): gold pill, dark number.
            // Tappable: opens the Get Coins panel (watch ad / invite / buy).
            var coinPill = MakePanel(menuPanel.transform, new Color(0.95f, 0.76f, 0.22f), Rounded); Place(coinPill.transform, new Vector2(0.545f, 0.905f), new Vector2(0.68f, 0.98f));
            menuCoinText = MakeText(coinPill.transform, "", 22, TextAnchor.MiddleCenter); menuCoinText.fontStyle = FontStyle.Bold; menuCoinText.color = new Color(0.25f, 0.15f, 0f); Place(menuCoinText.transform, Vector2.zero, Vector2.one);
            if (Kh)
            {
                var chipSp2 = ArtSprite("chip");
                if (chipSp2 != null) { menuCoinChip = MakePanel(coinPill.transform, Color.white, chipSp2); menuCoinChip.preserveAspect = true; menuCoinChip.raycastTarget = false; Place(menuCoinChip.transform, new Vector2(0.05f, 0.14f), new Vector2(0.25f, 0.86f)); Place(menuCoinText.transform, new Vector2(0.26f, 0f), Vector2.one); }
            }
            coinBarButton = coinPill.gameObject.AddComponent<Button>(); coinBarButton.targetGraphic = coinPill;
            coinBarButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenGetCoins(); });
            // Gold CHECK-IN button right of the coins counter (final lobby
            // look): calendar icon + dark label, opens the daily check-in.
            // (The old "+" button is gone — the coins pill itself opens Get Coins.)
            checkinButton = MakeButton(menuPanel.transform, "checkin", "Check-in", 170, 52, 19, new Color(0.93f, 0.73f, 0.22f)); Place(checkinButton.transform, new Vector2(0.685f, 0.905f), new Vector2(0.80f, 0.98f));
            ShrinkButtonLabel(checkinButton, new Vector2(0.22f, 0.16f), new Vector2(0.97f, 0.84f));
            TintButtonLabel(checkinButton, new Color(0.35f, 0.22f, 0.0f));
            var calSp = ArtSprite("calendar");
            if (calSp != null) { var cal = MakePanel(checkinButton.transform, Color.white, calSp); cal.preserveAspect = true; cal.raycastTarget = false; Place(cal.transform, new Vector2(0.03f, 0.15f), new Vector2(0.20f, 0.85f)); }
            checkinButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoCheckin(); });

            // Top-right: SETTINGS gear + red EXIT (the approved lobby look).
            // Settings moved here from the bottom-right corner.
            menuSettingsButton = MakeButton(menuPanel.transform, "settings", "Settings", 170, 52, 17, new Color(0.08f, 0.25f, 0.20f)); Place(menuSettingsButton.transform, new Vector2(0.805f, 0.905f), new Vector2(0.885f, 0.98f));
            menuSettingsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; settingsPanel.SetActive(true); RefreshSettingsTexts(); });
            TintButtonLabel(menuSettingsButton, new Color(1f, 0.85f, 0.4f));
            lobbyExitButton = MakeButton(menuPanel.transform, "exit", "Exit", 170, 52, 17, new Color(0.85f, 0.25f, 0.2f)); Place(lobbyExitButton.transform, new Vector2(0.89f, 0.905f), new Vector2(0.985f, 0.98f));
            lobbyExitButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Application.Quit(); });

            // Big PLAY button (final lobby look): a glowing fan of cards
            // (A, K, Q, J) with PLAY in gold over it and TIEN LEN + subtitle
            // below — no gold plaque, the fan IS the button. Opens the join
            // table for the selected room, same as PLAY on the room card.
            var playArea = new GameObject("PlayButton"); playArea.transform.SetParent(menuPanel.transform, false);
            var glow = playArea.AddComponent<Image>(); glow.sprite = GlowSprite(); glow.color = new Color(1f, 0.8f, 0.3f, 0.55f);
            Place(playArea.transform, new Vector2(0.33f, 0.70f), new Vector2(0.67f, 0.895f));
            Color goldInk = new Color(1f, 0.85f, 0.4f);
            Card[] fanCards = { new Card(Suit.Spades, 14), new Card(Suit.Spades, 13), new Card(Suit.Spades, 12), new Card(Suit.Spades, 11) };
            float[] fanX0 = { 0.24f, 0.365f, 0.49f, 0.615f };
            float[] fanRot = { -22f, -8f, 8f, 22f };
            for (int f = 0; f < 4; f++)
            {
                var fsp = CardView.FaceSprite(fanCards[f]);
                if (fsp == null) continue;
                var fim = MakePanel(playArea.transform, Color.white, fsp); fim.preserveAspect = true;
                Place(fim.transform, new Vector2(fanX0[f], 0.21f), new Vector2(fanX0[f] + 0.145f, 0.83f));
                fim.GetComponent<RectTransform>().localRotation = Quaternion.Euler(0, 0, fanRot[f]);
            }
            var plaquePlay = MakeLabel(playArea.transform, "play", "PLAY", 46, TextAnchor.MiddleCenter); SetLabelColor(plaquePlay, goldInk); Place(plaquePlay.transform, new Vector2(0.05f, 0.60f), new Vector2(0.95f, 0.98f));
            AddTextShadow(plaquePlay);
            var plaqueName = MakeText(playArea.transform, "TIEN LEN", 22, TextAnchor.MiddleCenter); plaqueName.fontStyle = FontStyle.Bold; plaqueName.color = goldInk; Place(plaqueName.transform, new Vector2(0.05f, 0.32f), new Vector2(0.95f, 0.58f));
            AddTextShadow(plaqueName.gameObject);
            var plaqueSub = MakeText(playArea.transform, "Classic Vietnamese Card Game  •  2-4 Players", 13, TextAnchor.MiddleCenter); plaqueSub.color = new Color(1f, 0.95f, 0.8f); Place(plaqueSub.transform, new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.30f));
            AddTextShadow(plaqueSub.gameObject);
            lobbyPlayButton = playArea.AddComponent<Button>(); lobbyPlayButton.targetGraphic = glow;
            lobbyPlayButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenJoinTable(); });
            menuMessageText = MakeText(menuPanel.transform, "", 20, TextAnchor.MiddleCenter); menuMessageText.color = new Color(1f, 0.85f, 0.4f); Place(menuMessageText.transform, new Vector2(0.28f, 0.655f), new Vector2(0.72f, 0.695f));

            BuildRoomCards(menuPanel.transform);
            BuildMiniGames(menuPanel.transform);
            roomLabel = MakeText(menuPanel.transform, "", 18, TextAnchor.MiddleCenter); Place(roomLabel.transform, new Vector2(0.28f, 0.255f), new Vector2(0.72f, 0.295f));
            if (Kh) { roomLabelImg = MakePanel(menuPanel.transform, Color.white, null); roomLabelImg.preserveAspect = true; roomLabelImg.raycastTarget = false; Place(roomLabelImg.transform, new Vector2(0.24f, 0.25f), new Vector2(0.76f, 0.30f)); roomLabel.gameObject.SetActive(false); }

            // Bottom-left: Friend / Inbox (placeholders with an honest message)
            friendButton = MakeButton(menuPanel.transform, "friend", "Friend", 150, 52, 17, new Color(0.30f, 0.36f, 0.48f)); Place(friendButton.transform, new Vector2(0.02f, 0.01f), new Vector2(0.115f, 0.075f));
            friendButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoFriend(); });
            inboxButton = MakeButton(menuPanel.transform, "inbox", "Inbox", 150, 52, 17, new Color(0.30f, 0.36f, 0.48f)); Place(inboxButton.transform, new Vector2(0.125f, 0.01f), new Vector2(0.22f, 0.075f));
            inboxButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoInbox(); });

            // Bottom-right: Free Coins (ad, +5,000 coins per completed view).
            var freeCoinsButton = MakeButton(menuPanel.transform, "freecoins", "Free Coins", 200, 52, 17, new Color(0.1f, 0.55f, 0.3f)); Place(freeCoinsButton.transform, new Vector2(0.68f, 0.01f), new Vector2(0.98f, 0.075f));
            var freeAmt = MakeText(freeCoinsButton.transform, "+5,000", 18, TextAnchor.MiddleCenter); freeAmt.fontStyle = FontStyle.Bold; freeAmt.color = new Color(1f, 0.85f, 0.4f); freeAmt.raycastTarget = false; Place(freeAmt.transform, new Vector2(0.74f, 0.05f), new Vector2(0.98f, 0.95f));
            freeCoinsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; WatchAdForCoins(); });

            var hint = MakeLabel(menuPanel.transform, "hint", "How to play: pick a room, tap PLAY, then Quick play", 14, TextAnchor.MiddleCenter);
            if (hint.GetComponent<Text>() != null) hint.GetComponent<Text>().fontStyle = FontStyle.Normal;
            Place(hint.transform, new Vector2(0.24f, 0.005f), new Vector2(0.65f, 0.05f));

            selectedRoom = 0; GameManager.SetRoom(RoomNames[0], RoomEntries[0], RoomWins[0]); RefreshRoomUI();
        }

        // Room CARDS (the design's centre row): name, entry, win/lose, two
        // card faces and a chip; the selected card lights up and shows PLAY.
        // V21 new economy: 5 tiers, win = 3x entry.
        void BuildRoomCards(Transform parent)
        {
            int n = RoomNames.Length;
            roomButtons = new Button[n]; roomPlayButtons = new Button[n]; roomCardImages = new Image[n];
            string[] names = { "FUN", "PRO", "VIP", "ELITE", "LEGEND" };
            var chipSp = ArtSprite("chip");
            for (int i = 0; i < n; i++)
            {
                float x0 = 0.06f + i * 0.18f;
                var cardImg = MakePanel(parent, new Color(0.06f, 0.38f, 0.36f), Rounded);
                Place(cardImg.transform, new Vector2(x0, 0.30f), new Vector2(x0 + 0.16f, 0.665f)); // vertical rectangle, card-like proportions (shortened in V21 to make room for the mini-games row below)
                roomCardImages[i] = cardImg;
                var btn = cardImg.gameObject.AddComponent<Button>(); btn.targetGraphic = cardImg;
                int idx = i;
                btn.onClick.AddListener(() => { SoundManager.Click(); if (Time.time - lastManualTap < 0.5f) return; SelectRoom(idx); });
                roomButtons[i] = btn;

                var nm = MakeText(cardImg.transform, names[i], 26, TextAnchor.MiddleCenter); nm.fontStyle = FontStyle.Bold; Place(nm.transform, new Vector2(0.05f, 0.86f), new Vector2(0.95f, 0.97f));
                if (Kh)
                {
                    var el = MakeLabel(cardImg.transform, "entry", "Entry", 17, TextAnchor.MiddleCenter); Place(el.transform, new Vector2(0.10f, 0.765f), new Vector2(0.48f, 0.86f));
                    var num = MakeText(cardImg.transform, FmtCoins(RoomEntries[i]), 17, TextAnchor.MiddleLeft); num.fontStyle = FontStyle.Bold; Place(num.transform, new Vector2(0.50f, 0.765f), new Vector2(0.94f, 0.86f));
                }
                else { var en = MakeText(cardImg.transform, "Entry " + FmtCoins(RoomEntries[i]), 17, TextAnchor.MiddleCenter); Place(en.transform, new Vector2(0.05f, 0.765f), new Vector2(0.95f, 0.86f)); }
                var wl = MakeText(cardImg.transform, "+" + FmtCoins(RoomWins[i]) + " / -" + FmtCoins(RoomEntries[i]), 14, TextAnchor.MiddleCenter); Place(wl.transform, new Vector2(0.05f, 0.685f), new Vector2(0.95f, 0.765f));
                Card[] faces = { new Card(RoomFaceSuitA[i], RoomFaceStrengths[i]), new Card(RoomFaceSuitB[i], RoomFaceStrengths[i]) };
                for (int f = 0; f < 2; f++)
                {
                    var fsp = CardView.FaceSprite(faces[f]);
                    if (fsp != null)
                    {
                        var fim = MakePanel(cardImg.transform, Color.white, fsp); fim.preserveAspect = true;
                        Place(fim.transform, f == 0 ? new Vector2(0.13f, 0.33f) : new Vector2(0.50f, 0.33f), f == 0 ? new Vector2(0.50f, 0.67f) : new Vector2(0.87f, 0.67f));
                    }
                }
                if (chipSp != null)
                {
                    var cim = MakePanel(cardImg.transform, Color.white, chipSp); cim.preserveAspect = true;
                    Place(cim.transform, new Vector2(0.35f, 0.155f), new Vector2(0.65f, 0.33f));
                }
                var play = MakeButton(cardImg.transform, "play", "PLAY", 170, 52, 22, new Color(0.95f, 0.65f, 0.05f));
                Place(play.transform, new Vector2(0.16f, 0.02f), new Vector2(0.84f, 0.15f));
                play.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenJoinTable(); });
                roomPlayButtons[i] = play;
            }
        }

        // ---------- V21: MINI-GAMES row (approved gold/green lobby look) ----------
        // Four dark-green cards with a gold rim under the room cards:
        // Solitaire (playable), Dominoes / Khmer Chess / Mahjong (coming soon).
        void BuildMiniGames(Transform parent)
        {
            var title = MakeLabel(parent, "minigames", "Mini Games", 20, TextAnchor.MiddleLeft);
            SetLabelColor(title, new Color(1f, 0.85f, 0.4f));
            Place(title.transform, new Vector2(0.175f, 0.222f), new Vector2(0.45f, 0.252f));
            miniButtons = new Button[4];
            string[] en = { "Solitaire", "Dominoes", "Khmer Chess", "Mahjong" };
            string[] keys = { "solitaire", "dominoes", "ouk", "mahjong" };
            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.175f + i * 0.1875f;
                var rim = MakePanel(parent, new Color(0.95f, 0.75f, 0.2f), Rounded);
                Place(rim.transform, new Vector2(x0 - 0.004f, 0.081f), new Vector2(x0 + 0.159f, 0.224f));
                var card = MakePanel(parent, new Color(0.04f, 0.20f, 0.17f), Rounded);
                Place(card.transform, new Vector2(x0, 0.085f), new Vector2(x0 + 0.155f, 0.22f));
                if (i == 0)
                {
                    // Solitaire: two real card faces (A spades + K hearts).
                    var f1 = CardView.FaceSprite(new Card(Suit.Spades, 14));
                    var f2 = CardView.FaceSprite(new Card(Suit.Hearts, 13));
                    if (f1 != null) { var im1 = MakePanel(card.transform, Color.white, f1); im1.preserveAspect = true; im1.raycastTarget = false; Place(im1.transform, new Vector2(0.10f, 0.34f), new Vector2(0.46f, 0.94f)); }
                    if (f2 != null) { var im2 = MakePanel(card.transform, Color.white, f2); im2.preserveAspect = true; im2.raycastTarget = false; Place(im2.transform, new Vector2(0.54f, 0.34f), new Vector2(0.90f, 0.94f)); }
                }
                else
                {
                    string icon = i == 1 ? "icon_dominoes" : i == 2 ? "icon_ouk" : "icon_mahjong";
                    var sp = LoadSprite("MiniGames", icon);
                    if (sp != null) { var im = MakePanel(card.transform, Color.white, sp); im.preserveAspect = true; im.raycastTarget = false; Place(im.transform, new Vector2(0.28f, 0.32f), new Vector2(0.72f, 0.96f)); }
                }
                var nm = MakeLabel(card.transform, keys[i], en[i], 17, TextAnchor.MiddleCenter);
                SetLabelColor(nm, new Color(1f, 0.85f, 0.4f));
                Place(nm.transform, new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.32f));
                var btn = card.gameObject.AddComponent<Button>(); btn.targetGraphic = card;
                int idx = i;
                btn.onClick.AddListener(() => { SoundManager.Click(); if (Time.time - lastManualTap < 0.5f) return; OpenMiniGame(idx); });
                miniButtons[i] = btn;
            }
        }
        void OpenMiniGame(int i)
        {
            if (i == 0) { OpenSolitaire(); return; }
            OpenComingSoon(i);
        }
        void OpenSolitaire()
        {
            if (solitaire == null) return;
            menuPanel.SetActive(false);
            solitaire.Show();
        }
        // Called by Solitaire's EXIT button and by the mini-game Settings gear.
        public void ReturnToLobby()
        {
            if (solitaire != null) solitaire.Hide();
            if (menuPanel != null) menuPanel.SetActive(true);
            RefreshAll();
        }
        public void OpenSettings()
        {
            if (settingsPanel != null) { settingsPanel.SetActive(true); RefreshSettingsTexts(); }
        }
        // Tint a button's caption gold (label picture in Khmer mode, text in English).
        void TintButtonLabel(Button b, Color c)
        {
            if (b == null) return;
            foreach (var im in b.GetComponentsInChildren<Image>())
            {
                if (im.sprite != null && im.sprite != Rounded && im.sprite != Circle) im.color = c;
            }
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = c;
        }

        // ---------- V21: "coming soon" panel for Dominoes / Chess / Mahjong ----------
        void BuildComingSoon(Transform parent)
        {
            comingSoonPanel = new GameObject("ComingSoon"); comingSoonPanel.transform.SetParent(parent, false);
            var bg = comingSoonPanel.AddComponent<Image>(); bg.sprite = Rounded; bg.color = new Color(0.94f, 0.91f, 0.85f); bg.type = Image.Type.Sliced;
            Place(comingSoonPanel.transform, new Vector2(0.32f, 0.30f), new Vector2(0.68f, 0.70f));
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            comingSoonNameImg = MakePanel(comingSoonPanel.transform, Color.white, null); comingSoonNameImg.preserveAspect = true; comingSoonNameImg.raycastTarget = false;
            Place(comingSoonNameImg.transform, new Vector2(0.10f, 0.60f), new Vector2(0.90f, 0.88f)); comingSoonNameImg.gameObject.SetActive(false);
            comingSoonNameText = MakeText(comingSoonPanel.transform, "", 34, TextAnchor.MiddleCenter); comingSoonNameText.fontStyle = FontStyle.Bold; comingSoonNameText.color = brown;
            Place(comingSoonNameText.transform, new Vector2(0.05f, 0.58f), new Vector2(0.95f, 0.90f));
            var soon = MakeLabel(comingSoonPanel.transform, "comingsoon", "Coming soon", 30, TextAnchor.MiddleCenter); SetLabelColor(soon, brown);
            Place(soon.transform, new Vector2(0.10f, 0.38f), new Vector2(0.90f, 0.56f));
            comingSoonCloseButton = MakeButton(comingSoonPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(comingSoonCloseButton.transform, new Vector2(0.40f, 0.08f), new Vector2(0.60f, 0.30f));
            comingSoonCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; comingSoonPanel.SetActive(false); });
            var xT = comingSoonCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            comingSoonPanel.SetActive(false);
        }
        // Moves a button's caption/label into the top half of the button so
        // an amount line can sit underneath it (Get Coins panel buttons).
        void ShrinkButtonLabel(Button b, Vector2 min, Vector2 max)
        {
            if (b == null) return;
            foreach (Transform ch in b.transform)
            {
                var im = ch.GetComponent<Image>();
                if (im != null) Place(im.transform, min, max);
                var tx = ch.GetComponent<Text>();
                if (tx != null) Place(tx.transform, min, max);
            }
        }

        // ---------- V21: GET COINS panel (from the tappable coins bar) ----------
        // Dark teal + gold, like the approved mockup: balance pill on top,
        // three buttons in a row — Watch Ad (+5,000), Invite Friends
        // (+10,000 per friend), Buy (coin packages, no real payment yet).
        void BuildGetCoins(Transform parent)
        {
            getCoinsPanel = new GameObject("GetCoins"); getCoinsPanel.transform.SetParent(parent, false);
            var rim = getCoinsPanel.AddComponent<Image>(); rim.sprite = Rounded; rim.color = new Color(0.85f, 0.68f, 0.25f); rim.type = Image.Type.Sliced;
            Place(getCoinsPanel.transform, new Vector2(0.19f, 0.10f), new Vector2(0.81f, 0.90f));
            var bg = MakePanel(getCoinsPanel.transform, new Color(0.05f, 0.35f, 0.32f), Rounded); Place(bg.transform, new Vector2(0.015f, 0.02f), new Vector2(0.985f, 0.98f));
            Color gold = new Color(1f, 0.85f, 0.4f);
            var title = MakeLabel(getCoinsPanel.transform, "getcoins", "GET FREE COINS", 34, TextAnchor.MiddleCenter); SetLabelColor(title, gold);
            Place(title.transform, new Vector2(0.10f, 0.82f), new Vector2(0.90f, 0.94f));
            var pill = MakePanel(getCoinsPanel.transform, new Color(0.95f, 0.76f, 0.22f), Rounded); Place(pill.transform, new Vector2(0.30f, 0.70f), new Vector2(0.70f, 0.79f));
            getCoinsBalanceText = MakeText(pill.transform, "", 20, TextAnchor.MiddleCenter); getCoinsBalanceText.fontStyle = FontStyle.Bold; getCoinsBalanceText.color = new Color(0.25f, 0.15f, 0f); Place(getCoinsBalanceText.transform, Vector2.zero, Vector2.one);
            getCoinsStatusText = MakeText(getCoinsPanel.transform, "", 16, TextAnchor.MiddleCenter); getCoinsStatusText.color = gold; Place(getCoinsStatusText.transform, new Vector2(0.05f, 0.16f), new Vector2(0.95f, 0.24f));

            panelWatchAdButton = MakeButton(getCoinsPanel.transform, "watchad", "Watch Ad", 300, 64, 20, new Color(0.45f, 0.25f, 0.75f));
            Place(panelWatchAdButton.transform, new Vector2(0.05f, 0.28f), new Vector2(0.34f, 0.62f));
            ShrinkButtonLabel(panelWatchAdButton, new Vector2(0.08f, 0.52f), new Vector2(0.92f, 0.92f));
            var waAmt = MakeText(panelWatchAdButton.transform, "+5,000 coins", 18, TextAnchor.MiddleCenter); waAmt.fontStyle = FontStyle.Bold; waAmt.color = Color.white; Place(waAmt.transform, new Vector2(0.05f, 0.10f), new Vector2(0.95f, 0.48f));
            panelWatchAdButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; WatchAdForCoins(); });

            panelInviteButton = MakeButton(getCoinsPanel.transform, "invite", "Invite Friends", 300, 64, 20, new Color(0.10f, 0.55f, 0.30f));
            Place(panelInviteButton.transform, new Vector2(0.355f, 0.28f), new Vector2(0.645f, 0.62f));
            ShrinkButtonLabel(panelInviteButton, new Vector2(0.08f, 0.52f), new Vector2(0.92f, 0.92f));
            var inAmt = MakeText(panelInviteButton.transform, "+10,000 / friend", 18, TextAnchor.MiddleCenter); inAmt.fontStyle = FontStyle.Bold; inAmt.color = Color.white; Place(inAmt.transform, new Vector2(0.05f, 0.10f), new Vector2(0.95f, 0.48f));
            panelInviteButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; ShareInviteLink(); });

            panelBuyButton = MakeButton(getCoinsPanel.transform, "buy", "Buy", 300, 64, 20, new Color(0.93f, 0.73f, 0.22f));
            Place(panelBuyButton.transform, new Vector2(0.66f, 0.28f), new Vector2(0.95f, 0.62f));
            ShrinkButtonLabel(panelBuyButton, new Vector2(0.08f, 0.52f), new Vector2(0.92f, 0.92f));
            var buAmt = MakeText(panelBuyButton.transform, "COIN PACKAGES", 17, TextAnchor.MiddleCenter); buAmt.fontStyle = FontStyle.Bold; buAmt.color = new Color(0.35f, 0.22f, 0f); Place(buAmt.transform, new Vector2(0.05f, 0.10f), new Vector2(0.95f, 0.48f));
            panelBuyButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; if (coinShopPanel != null) coinShopPanel.SetActive(true); getCoinsPanel.SetActive(false); });

            var foot = MakeText(getCoinsPanel.transform, "Rewards stack  •  No purchase required for ad & invite", 14, TextAnchor.MiddleCenter); foot.color = new Color(0.75f, 0.85f, 0.75f); Place(foot.transform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.13f));
            getCoinsCloseButton = MakeButton(getCoinsPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(getCoinsCloseButton.transform, new Vector2(0.90f, 0.86f), new Vector2(0.97f, 0.96f));
            getCoinsCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CloseGetCoins(); });
            var xT = getCoinsCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            getCoinsPanel.SetActive(false);
        }

        // ---------- V21: COIN SHOP panel (packages only, no real payment) ----------
        void BuildCoinShop(Transform parent)
        {
            coinShopPanel = new GameObject("CoinShop"); coinShopPanel.transform.SetParent(parent, false);
            var bg = coinShopPanel.AddComponent<Image>(); bg.sprite = Rounded; bg.color = new Color(0.94f, 0.91f, 0.85f); bg.type = Image.Type.Sliced;
            Place(coinShopPanel.transform, new Vector2(0.20f, 0.15f), new Vector2(0.80f, 0.85f));
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            var title = MakeLabel(coinShopPanel.transform, "coinpackages", "COIN PACKAGES", 30, TextAnchor.MiddleCenter); SetLabelColor(title, brown);
            Place(title.transform, new Vector2(0.10f, 0.80f), new Vector2(0.90f, 0.92f));
            string[] amounts = { "100K", "500K", "1M", "5M" };
            packageButtons = new Button[4];
            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.06f + i * 0.235f;
                var pk = MakeButton(coinShopPanel.transform, amounts[i] + " coins", 150, 64, 22, new Color(0.93f, 0.73f, 0.22f));
                Place(pk.transform, new Vector2(x0, 0.35f), new Vector2(x0 + 0.20f, 0.65f));
                var amt = pk.GetComponentInChildren<Text>();
                if (amt != null) { amt.text = amounts[i] + "\ncoins"; amt.color = new Color(0.35f, 0.22f, 0f); }
                packageButtons[i] = pk;
                pk.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; if (shopStatusText != null) shopStatusText.text = Kh ? "ការទិញកាក់៖ នឹងមាននៅពេលក្រោយ" : "Coin purchases come in a later version"; });
            }
            shopStatusText = MakeText(coinShopPanel.transform, "", 16, TextAnchor.MiddleCenter); shopStatusText.color = brown; Place(shopStatusText.transform, new Vector2(0.30f, 0.06f), new Vector2(0.94f, 0.18f));
            shopBackButton = MakeButton(coinShopPanel.transform, "BACK", 150, 52, 18, new Color(0.05f, 0.55f, 0.5f));
            Place(shopBackButton.transform, new Vector2(0.06f, 0.06f), new Vector2(0.26f, 0.18f));
            shopBackButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; coinShopPanel.SetActive(false); if (getCoinsPanel != null) getCoinsPanel.SetActive(true); });
            coinShopPanel.SetActive(false);
        }

        void OpenComingSoon(int i)
        {
            string[] en = { "Solitaire", "Dominoes", "Khmer Chess", "Mahjong" };
            string[] keys = { "solitaire", "dominoes", "ouk", "mahjong" };
            if (Kh)
            {
                var sp = LabelSprite(keys[i]);
                comingSoonNameImg.sprite = sp; comingSoonNameImg.gameObject.SetActive(sp != null);
                comingSoonNameText.gameObject.SetActive(sp == null);
                if (sp == null) comingSoonNameText.text = en[i];
            }
            else
            {
                comingSoonNameImg.gameObject.SetActive(false);
                comingSoonNameText.gameObject.SetActive(true);
                comingSoonNameText.text = en[i];
            }
            comingSoonPanel.SetActive(true);
        }

        void SelectRoom(int i)
        {
            selectedRoom = i;
            GameManager.SetRoom(RoomNames[i], RoomEntries[i], RoomWins[i]);
            if (menuMessageText != null) menuMessageText.text = "";
            RefreshRoomUI();
        }
        void RefreshRoomUI()
        {
            int n = RoomNames.Length;
            for (int i = 0; i < n; i++)
            {
                if (roomCardImages != null && roomCardImages[i] != null)
                    roomCardImages[i].color = i == selectedRoom ? new Color(0.10f, 0.55f, 0.50f) : new Color(0.06f, 0.38f, 0.36f);
                if (roomPlayButtons != null && roomPlayButtons[i] != null)
                    roomPlayButtons[i].gameObject.SetActive(i == selectedRoom);
            }
            menuPlayButton = roomPlayButtons != null ? roomPlayButtons[selectedRoom] : null;
            if (roomLabel != null) roomLabel.text = "Room: " + GameManager.RoomName + "   -   Win +" + FmtCoins(GameManager.WinReward) + " / Lose -" + FmtCoins(GameManager.EntryFee);
            if (roomLabelImg != null) roomLabelImg.sprite = LabelSprite("roomline" + selectedRoom);
            if (joinVariantText != null) joinVariantText.text = GameManager.RoomName;
        }

        // ---------- lobby button actions (shared by clicks + fallback taps) ----------
        // The shop is not live yet (Unity Purchasing is not configured), so
        // say so honestly instead of leaving a silent button.
        void DoStore() { if (menuMessageText != null) menuMessageText.text = Kh ? "ហាង៖ នឹងមាននៅពេលក្រោយ" : "Store: coming in a later version"; IAPManager.Instance.BuyProduct(IAPManager.CoinsSmall); }
        void DoNoAds() { if (menuMessageText != null) menuMessageText.text = Kh ? "ហាង៖ នឹងមាននៅពេលក្រោយ" : "Store: coming in a later version"; IAPManager.Instance.BuyProduct(IAPManager.RemoveAds); }
        void DoFriend() { if (menuMessageText != null) menuMessageText.text = Kh ? "មិត្តភក្តិ៖ នឹងមាននៅពេលក្រោយ" : "Friend list: coming in a later version"; }
        void DoInbox() { if (menuMessageText != null) menuMessageText.text = Kh ? "ប្រអប់សារទទេ" : "Inbox is empty"; }
        void DoCheckin() { RefreshCheckinPanel(); checkinPanel.SetActive(true); }

        // ---------- GET COINS panel (tappable coins bar in the lobby) ----------
        // Watch Ad: +5,000 coins per completed rewarded view. Invite: the
        // phone share sheet opens with the invite link (any app: Facebook,
        // Messenger, WhatsApp, Telegram...). The sheet does not report back
        // whether the player picked an app, so +10,000 is granted when the
        // sheet opens. Buy: coin packages are shown; real-money payment
        // (IAP) is a later step, so tapping a package says so honestly
        // instead of taking money.
        void WatchAdForCoins()
        {
            AdManager.Instance.ShowRewarded(ok =>
            {
                if (!ok) return;
                CoinWallet.Add(5000); RefreshAll();
                if (checkinPanel != null && checkinPanel.activeSelf) RefreshCheckinPanel();
                if (menuMessageText != null) menuMessageText.text = Kh ? "+5,000 កាក់!" : "+5,000 coins!";
                if (getCoinsStatusText != null) getCoinsStatusText.text = Kh ? "+5,000 កាក់!" : "+5,000 coins!";
            });
        }
        void OpenGetCoins()
        {
            if (getCoinsPanel == null) return;
            if (getCoinsBalanceText != null) getCoinsBalanceText.text = "COIN BALANCE: " + FmtCoins(CoinWallet.Balance);
            if (getCoinsStatusText != null) getCoinsStatusText.text = "";
            if (coinShopPanel != null) coinShopPanel.SetActive(false);
            getCoinsPanel.SetActive(true);
        }
        void CloseGetCoins() { if (getCoinsPanel != null) getCoinsPanel.SetActive(false); if (coinShopPanel != null) coinShopPanel.SetActive(false); }
        void ShareInviteLink()
        {
            // The game is not on Google Play yet, so the invite link is the
            // live WebGL page (swap to the Play Store URL after publishing:
            // https://play.google.com/store/apps/details?id=com.samneang.tienlen).
            string link = "https://lylyneang.github.io/tienlen/";
            string text = "Play Tien Len with me! " + link;
            GUIUtility.systemCopyBuffer = text;
            bool shared = false;
            if (Application.platform == RuntimePlatform.Android)
            {
                try
                {
                    using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                    using (var intent = new AndroidJavaObject("android.content.Intent"))
                    {
                        intent.Call<AndroidJavaObject>("setAction", "android.intent.action.SEND");
                        intent.Call<AndroidJavaObject>("setType", "text/plain");
                        intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", text);
                        using (var intentClass = new AndroidJavaClass("android.content.Intent"))
                        using (var chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intent, "Invite a friend"))
                            activity.Call("startActivity", chooser);
                    }
                    shared = true;
                }
                catch (System.Exception ex) { Debug.LogWarning("Share failed: " + ex.Message); }
            }
            else shared = true; // Editor / other platforms: link is on the clipboard.
            if (shared)
            {
                // Android's share sheet never reports back, so the +10,000
                // invite reward is granted when the sheet opens.
                CoinWallet.Add(10000); RefreshAll();
                if (getCoinsStatusText != null) getCoinsStatusText.text = Kh ? "បានចែករំលែក! +10,000 កាក់" : "Shared! +10,000 coins";
            }
        }

        // ---------- PROFILE panel: pick an avatar picture + a frame ----------
        // ---------- PLAYER NAME (editable in the Profile panel) ----------
        string PlayerNamePref() { return PlayerPrefs.GetString("tienlen_name", ""); }
        string DisplayName() { string n = PlayerNamePref().Trim(); return n == "" ? (Kh ? "អ្នក" : "You") : n; }
        void RefreshPlayerName()
        {
            string d = DisplayName();
            if (lobbyNameText != null) lobbyNameText.text = d;
            if (seatNameText != null) seatNameText.text = d;
            if (profileNameText != null) profileNameText.text = d;
            if (Game != null && Game.Human != null) { string n = PlayerNamePref().Trim(); Game.Human.Name = n == "" ? "You" : n; }
        }
        void SavePlayerName(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length > 14) s = s.Substring(0, 14);
            if (s == "") PlayerPrefs.DeleteKey("tienlen_name"); else PlayerPrefs.SetString("tienlen_name", s);
            PlayerPrefs.Save();
            if (profileNameInput != null && profileNameInput.text != s) profileNameInput.text = s;
            RefreshPlayerName();
        }
        void OpenProfile() { RefreshPlayerName(); RefreshProfilePanel(); profilePanel.SetActive(true); }
        void RefreshProfilePanel()
        {
            ApplyProfileVisuals();
            if (profileCoinText != null) profileCoinText.text = FmtCoins(CoinWallet.Balance);
            if (profileWinsText != null) profileWinsText.text = PlayerPrefs.GetInt("tienlen_wins", 0).ToString();
            if (profileLevelText != null) profileLevelText.text = "Lv " + (1 + PlayerPrefs.GetInt("tienlen_wins", 0) / 10);
        }
        void ApplyProfileVisuals()
        {
            int av = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_avatar", 0), 0, 8);
            int fr = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_frame", 0), 0, 8);
            var avSp = AvatarSprite(AvatarNames[av]); var frSp = FrameSprite("frame" + (fr + 1));
            if (avSp != null)
            {
                if (lobbyAvatarImg != null) lobbyAvatarImg.sprite = avSp;
                if (humanAvatarImg != null) humanAvatarImg.sprite = avSp;
                if (profileAvatarImg != null) profileAvatarImg.sprite = avSp;
                for (int i = 0; i < 9; i++) if (framePickAvatars[i] != null) framePickAvatars[i].sprite = avSp;
            }
            if (frSp != null)
            {
                if (lobbyFrameImg != null) lobbyFrameImg.sprite = frSp;
                if (humanFrameImg != null) humanFrameImg.sprite = frSp;
                if (profileFrameImg != null) profileFrameImg.sprite = frSp;
            }
            for (int i = 0; i < 9; i++)
            {
                if (avatarSelRings[i] != null) avatarSelRings[i].enabled = i == av;
                if (avatarChecks[i] != null) avatarChecks[i].SetActive(i == av);
                if (frameSelRings[i] != null) frameSelRings[i].enabled = i == fr;
                if (frameChecks[i] != null) frameChecks[i].SetActive(i == fr);
            }
        }
        void SelectAvatar(int i) { PlayerPrefs.SetInt("tienlen_avatar", i); PlayerPrefs.Save(); ApplyProfileVisuals(); }
        void SelectFrame(int i) { PlayerPrefs.SetInt("tienlen_frame", i); PlayerPrefs.Save(); ApplyProfileVisuals(); }

        void BuildProfile(Transform parent)
        {
            profilePanel = new GameObject("ProfilePanel"); profilePanel.transform.SetParent(parent, false);
            var bg = profilePanel.AddComponent<Image>(); bg.sprite = Rounded; bg.color = new Color(0.94f, 0.91f, 0.85f); bg.type = Image.Type.Sliced;
            Place(profilePanel.transform, new Vector2(0.035f, 0.045f), new Vector2(0.965f, 0.955f));
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            var title = MakeLabel(profilePanel.transform, "profile", "PROFILE", 40, TextAnchor.MiddleLeft); SetLabelColor(title, brown); Place(title.transform, new Vector2(0.03f, 0.865f), new Vector2(0.30f, 0.955f));
            var div = MakePanel(profilePanel.transform, brown, Rounded); Place(div.transform, new Vector2(0.03f, 0.845f), new Vector2(0.24f, 0.858f));
            profileCloseButton = MakeButton(profilePanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(profileCloseButton.transform, new Vector2(0.935f, 0.875f), new Vector2(0.982f, 0.945f));
            profileCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; profilePanel.SetActive(false); });
            var xT = profileCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            // left: big avatar + frame + name + level + coins + wins
            var bigAv = MakePanel(profilePanel.transform, Color.white, AvatarSprite("you")); bigAv.preserveAspect = true; bigAv.raycastTarget = false;
            Place(bigAv.transform, new Vector2(0.05f, 0.47f), new Vector2(0.225f, 0.815f)); profileAvatarImg = bigAv;
            var bigFr = MakePanel(profilePanel.transform, Color.white, FrameSprite("frame1")); bigFr.preserveAspect = true; bigFr.raycastTarget = false;
            Place(bigFr.transform, new Vector2(0.043f, 0.455f), new Vector2(0.232f, 0.83f)); profileFrameImg = bigFr;
            profileNameText = MakeText(profilePanel.transform, DisplayName(), 20, TextAnchor.MiddleCenter); profileNameText.fontStyle = FontStyle.Bold; profileNameText.color = brown; profileNameText.raycastTarget = false; Place(profileNameText.transform, new Vector2(0.04f, 0.385f), new Vector2(0.235f, 0.455f));
            var lvPill = MakePanel(profilePanel.transform, new Color(1f, 0.8f, 0.25f), Rounded); Place(lvPill.transform, new Vector2(0.085f, 0.305f), new Vector2(0.19f, 0.365f));
            var lvT = MakeText(lvPill.transform, "Lv 1", 15, TextAnchor.MiddleCenter); lvT.fontStyle = FontStyle.Bold; lvT.color = new Color(0.25f, 0.15f, 0f); Place(lvT.transform, Vector2.zero, Vector2.one); profileLevelText = lvT;
            var chipSp = ArtSprite("chip");
            if (chipSp != null) { var ch = MakePanel(profilePanel.transform, Color.white, chipSp); ch.preserveAspect = true; ch.raycastTarget = false; Place(ch.transform, new Vector2(0.055f, 0.205f), new Vector2(0.105f, 0.275f)); }
            profileCoinText = MakeText(profilePanel.transform, "", 20, TextAnchor.MiddleLeft); profileCoinText.fontStyle = FontStyle.Bold; profileCoinText.color = brown; Place(profileCoinText.transform, new Vector2(0.115f, 0.205f), new Vector2(0.25f, 0.275f));
            var winsL = MakeLabel(profilePanel.transform, "wins", "Wins:", 18, TextAnchor.MiddleLeft); SetLabelColor(winsL, brown); Place(winsL.transform, new Vector2(0.055f, 0.115f), new Vector2(0.155f, 0.185f));
            profileWinsText = MakeText(profilePanel.transform, "0", 20, TextAnchor.MiddleLeft); profileWinsText.fontStyle = FontStyle.Bold; profileWinsText.color = brown; Place(profileWinsText.transform, new Vector2(0.16f, 0.115f), new Vector2(0.25f, 0.185f));
            // Editable player name (Neang's request): type your own name and
            // it is saved, then shown in the lobby, at the table and here.
            var nameGo = new GameObject("NameInput"); nameGo.transform.SetParent(profilePanel.transform, false);
            var nameImg = nameGo.AddComponent<Image>(); nameImg.sprite = Rounded; nameImg.type = Image.Type.Sliced; nameImg.color = Color.white;
            Place(nameGo.transform, new Vector2(0.04f, 0.025f), new Vector2(0.25f, 0.095f));
            var nameText = MakeText(nameGo.transform, "", 17, TextAnchor.MiddleCenter); nameText.color = brown; nameText.raycastTarget = false; Place(nameText.transform, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));
            var namePh = MakeText(nameGo.transform, Kh ? "ដាក់ឈ្មោះ..." : "Your name...", 17, TextAnchor.MiddleCenter); namePh.color = new Color(0.55f, 0.5f, 0.45f); namePh.raycastTarget = false; Place(namePh.transform, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));
            profileNameInput = nameGo.AddComponent<InputField>();
            profileNameInput.targetGraphic = nameImg; profileNameInput.textComponent = nameText; profileNameInput.placeholder = namePh;
            profileNameInput.characterLimit = 14; profileNameInput.text = PlayerNamePref();
            profileNameInput.onEndEdit.AddListener(SavePlayerName);
            var vdiv = MakePanel(profilePanel.transform, new Color(0.75f, 0.67f, 0.55f), Rounded); Place(vdiv.transform, new Vector2(0.268f, 0.06f), new Vector2(0.272f, 0.82f));
            // right: avatar picker grid (9 pictures)
            var avTitle = MakeLabel(profilePanel.transform, "avatar", "Avatar", 24, TextAnchor.MiddleLeft); SetLabelColor(avTitle, brown); Place(avTitle.transform, new Vector2(0.295f, 0.85f), new Vector2(0.50f, 0.905f));
            for (int i = 0; i < 9; i++)
            {
                int idx = i; int c = i % 5, r = i / 5;
                float x0 = 0.295f + c * 0.122f, y1 = 0.845f - r * 0.195f, y0 = y1 - 0.168f;
                var item = new GameObject("AvatarPick" + i); item.transform.SetParent(profilePanel.transform, false);
                var ring = item.AddComponent<Image>(); ring.sprite = Circle; ring.color = new Color(0.95f, 0.65f, 0.05f); ring.raycastTarget = false;
                Place(item.transform, new Vector2(x0, y0), new Vector2(x0 + 0.092f, y1));
                avatarSelRings[i] = ring;
                var av = MakePanel(item.transform, Color.white, AvatarSprite(AvatarNames[i])); av.preserveAspect = true; Place(av.transform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
                var btn = item.AddComponent<Button>(); btn.targetGraphic = av; avatarPickButtons[i] = btn;
                btn.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SelectAvatar(idx); });
                var chk = MakePanel(item.transform, new Color(0.08f, 0.7f, 0.5f), Circle); chk.raycastTarget = false; Place(chk.transform, new Vector2(0.68f, 0.02f), new Vector2(0.98f, 0.32f));
                var chkT = MakeText(chk.transform, "\u2713", 14, TextAnchor.MiddleCenter); chkT.color = Color.white; Place(chkT.transform, Vector2.zero, Vector2.one);
                avatarChecks[i] = chk.gameObject;
            }
            // right: frame picker grid (9 frames, shown on the current avatar)
            var frTitle = MakeLabel(profilePanel.transform, "frame", "Frame", 24, TextAnchor.MiddleLeft); SetLabelColor(frTitle, brown); Place(frTitle.transform, new Vector2(0.295f, 0.40f), new Vector2(0.50f, 0.46f));
            for (int i = 0; i < 9; i++)
            {
                int idx = i; int c = i % 5, r = i / 5;
                float x0 = 0.295f + c * 0.122f, y1 = 0.385f - r * 0.185f, y0 = y1 - 0.168f;
                var item = new GameObject("FramePick" + i); item.transform.SetParent(profilePanel.transform, false);
                var ring = item.AddComponent<Image>(); ring.sprite = Rounded; ring.type = Image.Type.Sliced; ring.color = new Color(0.95f, 0.65f, 0.05f); ring.raycastTarget = false;
                Place(item.transform, new Vector2(x0, y0), new Vector2(x0 + 0.092f, y1));
                frameSelRings[i] = ring;
                var av = MakePanel(item.transform, Color.white, AvatarSprite("you")); av.preserveAspect = true; Place(av.transform, new Vector2(0.09f, 0.09f), new Vector2(0.91f, 0.91f)); framePickAvatars[i] = av;
                var fr = MakePanel(item.transform, Color.white, FrameSprite("frame" + (i + 1))); fr.preserveAspect = true; fr.raycastTarget = false; Place(fr.transform, Vector2.zero, Vector2.one);
                var btn = item.AddComponent<Button>(); btn.targetGraphic = av; framePickButtons[i] = btn;
                btn.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SelectFrame(idx); });
                var chk = MakePanel(item.transform, new Color(0.08f, 0.7f, 0.5f), Circle); chk.raycastTarget = false; Place(chk.transform, new Vector2(0.68f, 0.02f), new Vector2(0.98f, 0.32f));
                var chkT = MakeText(chk.transform, "\u2713", 14, TextAnchor.MiddleCenter); chkT.color = Color.white; Place(chkT.transform, Vector2.zero, Vector2.one);
                frameChecks[i] = chk.gameObject;
            }
            profilePanel.SetActive(false);
        }

        // ---------- DAILY CHECK-IN panel: 7-day streak rewards ----------
        // Day 1..7 = 1,000/2,500/5,000/10,000/25,000/50,000/100,000 coins. Claiming every day in
        // a row advances the streak; missing a day restarts it at day 1, and
        // after day 7 the next cycle starts again at day 1.
        void CheckinState(out int pendingDay, out bool claimedToday)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            string last = PlayerPrefs.GetString("tienlen_checkin_last", "");
            if (last == "" && PlayerPrefs.GetString("tienlen_checkin", "") == today)
            { last = today; PlayerPrefs.SetString("tienlen_checkin_last", today); PlayerPrefs.SetInt("tienlen_checkin_streak", 1); PlayerPrefs.Save(); }
            int streak = PlayerPrefs.GetInt("tienlen_checkin_streak", 0);
            claimedToday = last == today;
            if (claimedToday) { pendingDay = Mathf.Clamp(streak, 1, 7); return; }
            string yesterday = DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd");
            pendingDay = (last == yesterday && streak >= 1 && streak < 7) ? streak + 1 : 1;
        }
        void RefreshCheckinPanel()
        {
            int pending; bool claimed; CheckinState(out pending, out claimed);
            // After today's reward is claimed, move the highlight/tag to the
            // NEXT day so the player can see the streak advance (the claim
            // itself still unlocks tomorrow). Before claiming, the focus is
            // the pending day itself.
            int focusDay = (claimed && pending < 7) ? pending + 1 : pending;
            for (int i = 0; i < 7; i++)
            {
                int day = i + 1;
                bool isClaimed = day < pending || (claimed && day == pending);
                bool isFocus = day == focusDay;
                if (dayCardImgs[i] != null)
                    dayCardImgs[i].color = isClaimed ? new Color(0.62f, 0.52f, 0.52f) : (isFocus ? new Color(0.93f, 0.68f, 0.12f) : new Color(0.05f, 0.45f, 0.38f));
                if (dayStamps[i] != null) dayStamps[i].SetActive(isClaimed);
            }
            if (todayTag != null)
            {
                float x0 = 0.051f + (focusDay - 1) * 0.1307f;
                Place(todayTag.transform, new Vector2(x0 + 0.012f, 0.245f), new Vector2(x0 + 0.102f, 0.295f));
            }
            if (claimButton != null)
            {
                claimButton.interactable = !claimed;
                var img = claimButton.GetComponent<Image>(); if (img != null) img.color = claimed ? new Color(0.55f, 0.55f, 0.55f) : new Color(0.04f, 0.65f, 0.55f);
            }
        }
        void DoClaimCheckin()
        {
            int pending; bool claimed; CheckinState(out pending, out claimed);
            if (claimed) return;
            CoinWallet.Add(CheckinRewards[pending - 1]);
            PlayerPrefs.SetString("tienlen_checkin_last", DateTime.Now.ToString("yyyy-MM-dd"));
            PlayerPrefs.SetInt("tienlen_checkin_streak", pending);
            PlayerPrefs.Save();
            SoundManager.Click();
            RefreshAll(); RefreshCheckinPanel();
        }
        void BuildCheckin(Transform parent)
        {
            checkinPanel = new GameObject("CheckinPanel"); checkinPanel.transform.SetParent(parent, false);
            var bg = checkinPanel.AddComponent<Image>(); bg.sprite = Rounded; bg.color = new Color(0.94f, 0.91f, 0.85f); bg.type = Image.Type.Sliced;
            Place(checkinPanel.transform, new Vector2(0.035f, 0.045f), new Vector2(0.965f, 0.955f));
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            var ribbon = MakePanel(checkinPanel.transform, new Color(0.04f, 0.42f, 0.36f), Rounded); Place(ribbon.transform, new Vector2(0.02f, 0.85f), new Vector2(0.98f, 0.96f));
            var title = MakeLabel(checkinPanel.transform, "checkintitle", "DAILY CHECK-IN", 38, TextAnchor.MiddleCenter); SetLabelColor(title, Color.white); Place(title.transform, new Vector2(0.25f, 0.865f), new Vector2(0.75f, 0.945f));
            var sub = MakeLabel(checkinPanel.transform, "checkinsub", "Come back every day - day 7 pays the most!", 20, TextAnchor.MiddleCenter); SetLabelColor(sub, brown); Place(sub.transform, new Vector2(0.10f, 0.775f), new Vector2(0.90f, 0.835f));
            checkinCloseButton = MakeButton(checkinPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(checkinCloseButton.transform, new Vector2(0.935f, 0.875f), new Vector2(0.982f, 0.945f));
            checkinCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; checkinPanel.SetActive(false); });
            var xT = checkinCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            var chipSp = ArtSprite("chip");
            for (int i = 0; i < 7; i++)
            {
                float x0 = 0.051f + i * 0.1307f;
                var cardImg = MakePanel(checkinPanel.transform, new Color(0.05f, 0.45f, 0.38f), Rounded);
                Place(cardImg.transform, new Vector2(x0, 0.30f), new Vector2(x0 + 0.114f, 0.755f));
                dayCardImgs[i] = cardImg;
                var dayL = MakeLabel(cardImg.transform, "day", "Day", 20, TextAnchor.MiddleCenter); SetLabelColor(dayL, Color.white); Place(dayL.transform, new Vector2(0.06f, 0.865f), new Vector2(0.58f, 0.965f));
                var dayN = MakeText(cardImg.transform, (i + 1).ToString(), 22, TextAnchor.MiddleLeft); dayN.fontStyle = FontStyle.Bold; dayN.color = Color.white; Place(dayN.transform, new Vector2(0.58f, 0.865f), new Vector2(0.94f, 0.965f));
                var glow = MakePanel(cardImg.transform, new Color(1f, 1f, 1f, 0.16f), Circle); glow.raycastTarget = false; Place(glow.transform, new Vector2(0.13f, 0.50f), new Vector2(0.87f, 0.845f));
                if (chipSp != null) { var ch = MakePanel(cardImg.transform, Color.white, chipSp); ch.preserveAspect = true; ch.raycastTarget = false; Place(ch.transform, new Vector2(0.24f, 0.545f), new Vector2(0.76f, 0.815f)); }
                var pill = MakePanel(cardImg.transform, new Color(1f, 0.8f, 0.24f), Rounded); Place(pill.transform, new Vector2(0.09f, 0.345f), new Vector2(0.91f, 0.475f));
                var amt = MakeText(pill.transform, FmtCoins(CheckinRewards[i]), 21, TextAnchor.MiddleCenter); amt.fontStyle = FontStyle.Bold; amt.color = new Color(0.35f, 0.2f, 0.05f); Place(amt.transform, Vector2.zero, Vector2.one);
                var coinsL = MakeLabel(cardImg.transform, "coins", "coins", 17, TextAnchor.MiddleCenter); SetLabelColor(coinsL, Color.white); Place(coinsL.transform, new Vector2(0.15f, 0.235f), new Vector2(0.85f, 0.325f));
                if (i == 6)
                {
                    var sp = MakePanel(cardImg.transform, new Color(0.85f, 0.25f, 0.2f), Rounded); Place(sp.transform, new Vector2(0.13f, 0.055f), new Vector2(0.87f, 0.175f));
                    var spL = MakeLabel(sp.transform, "special", "SPECIAL!", 16, TextAnchor.MiddleCenter); SetLabelColor(spL, Color.white); Place(spL.transform, new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f));
                }
                var stampHolder = new GameObject("Stamp" + i); stampHolder.transform.SetParent(cardImg.transform, false);
                var srt = stampHolder.AddComponent<RectTransform>(); Place(stampHolder.transform, new Vector2(0.0f, 0.55f), new Vector2(1.0f, 0.75f)); srt.localRotation = Quaternion.Euler(0, 0, -14);
                var stampL = MakeLabel(stampHolder.transform, "received", "RECEIVED", 17, TextAnchor.MiddleCenter); SetLabelColor(stampL, new Color(0.85f, 0.2f, 0.15f)); Place(stampL.transform, new Vector2(0.02f, 0.1f), new Vector2(0.98f, 0.9f));
                dayStamps[i] = stampHolder;
            }
            var tag = MakePanel(checkinPanel.transform, new Color(0.1f, 0.5f, 0.85f), Rounded); Place(tag.transform, new Vector2(0.063f, 0.245f), new Vector2(0.153f, 0.295f)); todayTag = tag.gameObject;
            var tagL = MakeLabel(tag.transform, "today", "Today", 16, TextAnchor.MiddleCenter); SetLabelColor(tagL, Color.white); Place(tagL.transform, new Vector2(0.03f, 0.08f), new Vector2(0.97f, 0.92f));
            claimButton = MakeButton(checkinPanel.transform, "claimcoins", "Claim", 300, 64, 22, new Color(0.04f, 0.65f, 0.55f));
            Place(claimButton.transform, new Vector2(0.235f, 0.065f), new Vector2(0.435f, 0.16f));
            claimButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoClaimCheckin(); });
            checkinAdButton = MakeButton(checkinPanel.transform, "watchad", "Watch Ad", 340, 64, 22, new Color(0.08f, 0.39f, 0.75f));
            Place(checkinAdButton.transform, new Vector2(0.455f, 0.065f), new Vector2(0.72f, 0.16f));
            checkinAdButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; WatchAdForCoins(); });
            var plus = MakeText(checkinAdButton.transform, "+5,000", 19, TextAnchor.MiddleCenter); plus.fontStyle = FontStyle.Bold; plus.color = Color.white; plus.raycastTarget = false; Place(plus.transform, new Vector2(0.76f, 0f), new Vector2(0.98f, 1f));
            checkinPanel.SetActive(false);
        }

        // ---------- JOIN TABLE panel (the design's second screen) ----------
        void BuildJoinTable(Transform parent)
        {
            joinPanel = new GameObject("JoinTable"); joinPanel.transform.SetParent(parent, false);
            var bgImg = joinPanel.AddComponent<Image>(); bgImg.sprite = Rounded; bgImg.color = new Color(0.94f, 0.91f, 0.85f); bgImg.type = Image.Type.Sliced; Place(joinPanel.transform, new Vector2(0.07f, 0.04f), new Vector2(0.93f, 0.96f));
            Color brown = new Color(0.30f, 0.13f, 0.08f);

            var title = MakeLabel(joinPanel.transform, "jointitle", "JOIN TABLE", 40, TextAnchor.MiddleCenter); SetLabelColor(title, brown); Place(title.transform, new Vector2(0.30f, 0.85f), new Vector2(0.70f, 0.95f));
            var div = MakePanel(joinPanel.transform, brown, Rounded); Place(div.transform, new Vector2(0.32f, 0.832f), new Vector2(0.68f, 0.85f));

            var vLabel = MakeLabel(joinPanel.transform, "variant", "Variant:", 24, TextAnchor.MiddleLeft); SetLabelColor(vLabel, brown); Place(vLabel.transform, new Vector2(0.13f, 0.70f), new Vector2(0.28f, 0.79f));
            joinLeftButton = MakeButton(joinPanel.transform, "<", 60, 60, 26, new Color(0.05f, 0.55f, 0.52f)); Place(joinLeftButton.transform, new Vector2(0.30f, 0.695f), new Vector2(0.365f, 0.795f));
            joinLeftButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CycleVariant(-1); });
            var vBox = MakePanel(joinPanel.transform, new Color(0.87f, 0.84f, 0.78f), Rounded); Place(vBox.transform, new Vector2(0.375f, 0.695f), new Vector2(0.625f, 0.795f));
            joinVariantText = MakeText(vBox.transform, "Fun", 26, TextAnchor.MiddleCenter); joinVariantText.color = brown; joinVariantText.fontStyle = FontStyle.Bold; Place(joinVariantText.transform, Vector2.zero, Vector2.one);
            joinRightButton = MakeButton(joinPanel.transform, ">", 60, 60, 26, new Color(0.05f, 0.55f, 0.52f)); Place(joinRightButton.transform, new Vector2(0.635f, 0.695f), new Vector2(0.70f, 0.795f));
            joinRightButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CycleVariant(1); });

            var pLabel = MakeLabel(joinPanel.transform, "players", "Number of player:", 22, TextAnchor.MiddleLeft); SetLabelColor(pLabel, brown); Place(pLabel.transform, new Vector2(0.13f, 0.55f), new Vector2(0.37f, 0.63f));
            for (int k = 0; k < 4; k++)
            {
                var dot = MakePanel(joinPanel.transform, new Color(0.30f, 0.16f, 0.10f), Circle);
                float dx = 0.135f + k * 0.062f;
                Place(dot.transform, new Vector2(dx, 0.435f), new Vector2(dx + 0.055f, 0.533f));
            }
            var pCount = MakeLabel(joinPanel.transform, "players4", "4 players", 20, TextAnchor.MiddleLeft); SetLabelColor(pCount, brown); Place(pCount.transform, new Vector2(0.13f, 0.36f), new Vector2(0.36f, 0.43f));

            var mLabel = MakeLabel(joinPanel.transform, "modelabel", "Choose a game mode:", 20, TextAnchor.MiddleLeft); SetLabelColor(mLabel, brown); Place(mLabel.transform, new Vector2(0.52f, 0.63f), new Vector2(0.88f, 0.70f));
            var modeCard = MakePanel(joinPanel.transform, new Color(0.07f, 0.45f, 0.42f), Rounded); Place(modeCard.transform, new Vector2(0.54f, 0.33f), new Vector2(0.86f, 0.62f));
            Card[] modeFaces = { new Card(Suit.Spades, 14), new Card(Suit.Hearts, 13), new Card(Suit.Diamonds, 12) };
            for (int f = 0; f < 3; f++)
            {
                var fsp = CardView.FaceSprite(modeFaces[f]);
                if (fsp != null)
                {
                    var fim = MakePanel(modeCard.transform, Color.white, fsp); fim.preserveAspect = true;
                    float fx = 0.10f + f * 0.27f;
                    Place(fim.transform, new Vector2(fx, 0.30f), new Vector2(fx + 0.24f, 0.80f));
                }
            }
            var medal = MakePanel(modeCard.transform, new Color(1f, 0.78f, 0.15f), Circle); Place(medal.transform, new Vector2(0.40f, 0.58f), new Vector2(0.60f, 0.97f));
            var medalT = MakeText(medal.transform, "1", 22, TextAnchor.MiddleCenter); medalT.fontStyle = FontStyle.Bold; medalT.color = new Color(0.35f, 0.22f, 0f); Place(medalT.transform, Vector2.zero, Vector2.one);
            var modeName = MakeText(modeCard.transform, "TIEN LEN", 20, TextAnchor.MiddleCenter); modeName.fontStyle = FontStyle.Bold; Place(modeName.transform, new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.28f));

            joinQuickButton = MakeButton(joinPanel.transform, "quickplay", "QUICK PLAY", 320, 64, 27, new Color(0.05f, 0.55f, 0.52f)); Place(joinQuickButton.transform, new Vector2(0.365f, 0.07f), new Vector2(0.635f, 0.185f));
            joinQuickButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; joinPanel.SetActive(false); TryStartGame(); });

            var xPanel = MakePanel(joinPanel.transform, new Color(0.78f, 0.16f, 0.12f), Circle); Place(xPanel.transform, new Vector2(0.895f, 0.875f), new Vector2(0.945f, 0.955f));
            joinCloseButton = xPanel.gameObject.AddComponent<Button>(); joinCloseButton.targetGraphic = xPanel;
            joinCloseButton.onClick.AddListener(() => { SoundManager.Click(); if (Time.time - lastManualTap < 0.5f) return; joinPanel.SetActive(false); });
            var xText = MakeText(xPanel.transform, "X", 24, TextAnchor.MiddleCenter); xText.fontStyle = FontStyle.Bold; Place(xText.transform, Vector2.zero, Vector2.one);

            joinPanel.SetActive(false);
        }
        void OpenJoinTable()
        {
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                if (menuMessageText != null) menuMessageText.text = Kh ? "កាក់មិនគ្រប់សម្រាប់បន្ទប់ " + GameManager.RoomName + " — ត្រូវការ " + FmtCoins(GameManager.EntryFee) + "។ រើសបន្ទប់តូចជាង។" : "Not enough coins for " + GameManager.RoomName + " - need " + FmtCoins(GameManager.EntryFee) + ". Pick a smaller room.";
                return;
            }
            if (joinVariantText != null) joinVariantText.text = GameManager.RoomName;
            joinPanel.SetActive(true);
        }
        void CycleVariant(int dir) { SelectRoom((selectedRoom + dir + RoomNames.Length) % RoomNames.Length); }

        // A room can only be entered with at least its entry fee in the wallet,
        // so nobody can play VIP for free (the fee is only taken on a loss).
        void TryStartGame()
        {
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                if (menuMessageText != null) menuMessageText.text = Kh ? "កាក់មិនគ្រប់សម្រាប់បន្ទប់ " + GameManager.RoomName + " — ត្រូវការ " + FmtCoins(GameManager.EntryFee) + "។ រើសបន្ទប់តូចជាង។" : "Not enough coins for " + GameManager.RoomName + " - need " + FmtCoins(GameManager.EntryFee) + ". Pick a smaller room.";
                return;
            }
            if (menuMessageText != null) menuMessageText.text = "";
            menuPanel.SetActive(false); Game.StartNewGame();
        }
        void TryPlayAgain()
        {
            gameOverPanel.SetActive(false);
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                menuPanel.SetActive(true);
                if (menuMessageText != null) menuMessageText.text = Kh ? "កាក់មិនគ្រប់សម្រាប់បន្ទប់ " + GameManager.RoomName + " — រើសបន្ទប់តូចជាង។" : "Not enough coins for " + GameManager.RoomName + " - pick a smaller room.";
                return;
            }
            Game.StartNewGame();
        }
        // ---------- SETTINGS (cream panel, Neang's reference design) ----------
        // All coordinates inside the panel are fractions of the PANEL
        // (the panel itself covers the right ~71% of the screen).
        Button SettingsRow(Transform parent, string key, string en, float y, Color brown, out Text stateText, out Image stateImg)
        {
            var lab = MakeLabel(parent, key, en, 26, TextAnchor.MiddleLeft); SetLabelColor(lab, brown); Place(lab.transform, new Vector2(0.05f, y), new Vector2(0.68f, y + 0.11f));
            var b = MakeButton(parent, "ON", 130, 56, 20, new Color(0.05f, 0.55f, 0.52f));
            Place(b.transform, new Vector2(0.72f, y), new Vector2(0.96f, y + 0.11f));
            stateText = b.GetComponentInChildren<Text>();
            stateImg = MakePanel(b.transform, Color.white, null); stateImg.preserveAspect = true; stateImg.raycastTarget = false;
            Place(stateImg.transform, new Vector2(0.10f, 0.18f), new Vector2(0.90f, 0.82f)); stateImg.gameObject.SetActive(false);
            return b;
        }
        Button SettingsWideRow(Transform parent, string key, string en, float y, Color brown, out Text valueText, out Image valueImg)
        {
            var b = MakeButton(parent, en, 600, 62, 22, new Color(0.87f, 0.84f, 0.78f));
            Place(b.transform, new Vector2(0.035f, y), new Vector2(0.965f, y + 0.115f));
            var t = b.GetComponentInChildren<Text>();
            if (t != null) { t.color = brown; t.alignment = TextAnchor.MiddleLeft; var rt = t.GetComponent<RectTransform>(); rt.anchorMin = new Vector2(0.03f, 0f); rt.anchorMax = new Vector2(0.62f, 1f); rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero; }
            if (Kh)
            {
                var sp = LabelSprite(key);
                if (sp != null && t != null)
                {
                    t.gameObject.SetActive(false);
                    var li = MakePanel(b.transform, Color.white, sp); li.color = brown; li.preserveAspect = true; li.raycastTarget = false;
                    Place(li.transform, new Vector2(0.03f, 0.14f), new Vector2(0.62f, 0.86f));
                }
            }
            valueText = MakeText(b.transform, "", 20, TextAnchor.MiddleCenter); valueText.fontStyle = FontStyle.Bold; valueText.color = brown; Place(valueText.transform, new Vector2(0.66f, 0.05f), new Vector2(0.97f, 0.95f));
            valueImg = MakePanel(b.transform, Color.white, null); valueImg.color = brown; valueImg.preserveAspect = true; valueImg.raycastTarget = false;
            Place(valueImg.transform, new Vector2(0.68f, 0.16f), new Vector2(0.95f, 0.84f)); valueImg.gameObject.SetActive(false);
            return b;
        }
        void BuildSettings(Transform parent)
        {
            Color brown = new Color(0.37f, 0.16f, 0.09f);
            settingsPanel = new GameObject("Settings"); settingsPanel.transform.SetParent(parent, false);
            var bgI = settingsPanel.AddComponent<Image>(); bgI.color = new Color(0.95f, 0.93f, 0.87f); Place(settingsPanel.transform, new Vector2(0.36f, 0.07f), new Vector2(0.985f, 0.93f));
            var title = MakeLabel(settingsPanel.transform, "settings", "SETTING", 40, TextAnchor.MiddleCenter); SetLabelColor(title, brown); Place(title.transform, new Vector2(0.10f, 0.86f), new Vector2(0.90f, 0.96f));
            var div = MakePanel(settingsPanel.transform, brown, Rounded); Place(div.transform, new Vector2(0.10f, 0.845f), new Vector2(0.90f, 0.858f));
            settingsCloseButton = MakeButton(settingsPanel.transform, "X", 54, 54, 22, new Color(0.87f, 0.84f, 0.78f));
            Place(settingsCloseButton.transform, new Vector2(0.90f, 0.90f), new Vector2(0.975f, 0.975f));
            settingsCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; settingsPanel.SetActive(false); });
            var xT = settingsCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = brown;
            var sysBar = MakePanel(settingsPanel.transform, new Color(0.05f, 0.05f, 0.06f), Rounded); Place(sysBar.transform, new Vector2(0.035f, 0.735f), new Vector2(0.965f, 0.825f));
            var sysT = MakeLabel(sysBar.transform, "system", "System", 26, TextAnchor.MiddleLeft); SetLabelColor(sysT, new Color(1f, 0.96f, 0.84f)); Place(sysT.transform, new Vector2(0.03f, 0.05f), new Vector2(0.6f, 0.95f));

            musicToggleButton = SettingsRow(settingsPanel.transform, "music", "Music", 0.615f, brown, out musicStateText, out musicStateImg);
            musicToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SoundManager.SetMusic(!SoundManager.MusicOn); RefreshSettingsTexts(); });
            soundToggleButton = SettingsRow(settingsPanel.transform, "sound", "Sound", 0.475f, brown, out soundStateText, out soundStateImg);
            soundToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SoundManager.SetSound(!SoundManager.SoundOn); RefreshSettingsTexts(); });
            energyToggleButton = SettingsRow(settingsPanel.transform, "energy", "Energy saving mode", 0.335f, brown, out energyStateText, out energyStateImg);
            energyToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SetEnergy(PlayerPrefs.GetInt("tienlen_energy", 0) == 0); RefreshSettingsTexts(); });

            cardTypeButton = SettingsWideRow(settingsPanel.transform, "cardtype", "Choose card type", 0.155f, brown, out cardTypeValueText, out cardTypeValueImg);
            cardTypeButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CycleCardType(); });
            languageButton = SettingsWideRow(settingsPanel.transform, "language", "Change language", 0.03f, brown, out langValueText, out langValueImg);
            languageButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SwitchLanguage(); });
            RefreshSettingsTexts();
            settingsPanel.SetActive(false);
        }
        void SetStateVisual(Text txt, Image img, bool on)
        {
            if (Kh) { if (txt != null) txt.gameObject.SetActive(false); if (img != null) { img.sprite = LabelSprite(on ? "on" : "off"); img.gameObject.SetActive(img.sprite != null); } }
            else { if (img != null) img.gameObject.SetActive(false); if (txt != null) { txt.gameObject.SetActive(true); txt.text = on ? "ON" : "OFF"; } }
        }
        void SetValueVisual(Text txt, Image img, string enValue, string khKey)
        {
            if (Kh) { if (txt != null) txt.gameObject.SetActive(false); if (img != null) { img.sprite = LabelSprite(khKey); img.gameObject.SetActive(img.sprite != null); } }
            else { if (img != null) img.gameObject.SetActive(false); if (txt != null) { txt.gameObject.SetActive(true); txt.text = enValue; } }
        }
        void RefreshSettingsTexts()
        {
            SetStateVisual(musicStateText, musicStateImg, SoundManager.MusicOn);
            SetStateVisual(soundStateText, soundStateImg, SoundManager.SoundOn);
            SetStateVisual(energyStateText, energyStateImg, PlayerPrefs.GetInt("tienlen_energy", 0) == 1);
            bool simple = PlayerPrefs.GetInt("tienlen_cards", 0) == 1;
            SetValueVisual(cardTypeValueText, cardTypeValueImg, simple ? "Cartoon" : "Classic", simple ? "cardsimple" : "cardpic");
            SetValueVisual(langValueText, langValueImg, "English", "langname");
        }
        void ApplyEnergy() { Application.targetFrameRate = PlayerPrefs.GetInt("tienlen_energy", 0) == 1 ? 30 : 60; }
        void SetEnergy(bool on) { PlayerPrefs.SetInt("tienlen_energy", on ? 1 : 0); PlayerPrefs.Save(); ApplyEnergy(); }
        void CycleCardType() { PlayerPrefs.SetInt("tienlen_cards", PlayerPrefs.GetInt("tienlen_cards", 0) == 0 ? 1 : 0); PlayerPrefs.Save(); RefreshSettingsTexts(); RefreshAll(); }
        void SwitchLanguage() { PlayerPrefs.SetInt("tienlen_lang", Kh ? 0 : 1); PlayerPrefs.Save(); RebuildUI(); }
        // Solitaire checks this so its own tap fallback stays quiet while the
        // shared Settings panel (which sits above it) is open.
        public bool IsSettingsOpen { get { return settingsPanel != null && settingsPanel.activeSelf; } }
        void RebuildUI()
        {
            foreach (Transform child in transform) Destroy(child.gameObject);
            BuildUI();
            settingsPanel.SetActive(true); RefreshSettingsTexts();
        }
        void BuildGameOver(Transform parent)
        {
            gameOverPanel = new GameObject("GameOver"); gameOverPanel.transform.SetParent(parent, false);
            gameOverPanel.AddComponent<Image>().color = new Color(0.02f, 0.08f, 0.25f, 0.92f); Place(gameOverPanel.transform, Vector2.zero, Vector2.one);
            gameOverText = MakeText(gameOverPanel.transform, "", 36, TextAnchor.MiddleCenter); Place(gameOverText.transform, Kh ? new Vector2(0.2f, 0.44f) : new Vector2(0.2f, 0.48f), Kh ? new Vector2(0.8f, 0.74f) : new Vector2(0.8f, 0.92f));
            if (Kh) { gameOverImg = MakePanel(gameOverPanel.transform, Color.white, null); gameOverImg.preserveAspect = true; gameOverImg.raycastTarget = false; Place(gameOverImg.transform, new Vector2(0.25f, 0.78f), new Vector2(0.75f, 0.94f)); gameOverImg.gameObject.SetActive(false); }
            var col = new GameObject("OverButtons"); col.transform.SetParent(gameOverPanel.transform, false);
            col.AddComponent<VerticalLayoutGroup>().spacing = 10; Place(col.transform, new Vector2(0.43f, 0.14f), new Vector2(0.57f, 0.44f));
            playAgainButton = MakeButton(col.transform, "playagain", "Play Again", 220, 58, 22, new Color(0.95f, 0.65f, 0.05f));
            playAgainButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; TryPlayAgain(); });
            mainMenuButton = MakeButton(col.transform, "mainmenu", "Main Menu", 220, 58, 22, new Color(0.1f, 0.5f, 0.22f));
            mainMenuButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; gameOverPanel.SetActive(false); menuPanel.SetActive(true); });
            gameOverPanel.SetActive(false);
        }

        // Safety net: a second, independent tap path.
        // The V5 phone build rendered the buttons but their clicks never fired
        // (root cause found in V13: the project's input handler was unset).
        // The critical taps are ALSO checked here from the raw touch/mouse
        // position each time the finger goes down. Whichever path works, the
        // game responds; when this fallback acts it stamps the time, and the
        // normal Button listeners ignore the duplicate click that follows.
        void Update()
        {
            // Check real touch first, then mouse (Editor).
            Vector2 pos = Vector2.zero; bool pressed = false;
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) { pos = Input.GetTouch(0).position; pressed = true; }
            else if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; pressed = true; }
            if (!pressed) return;

            if (settingsPanel != null && settingsPanel.activeSelf)
            {
                if (musicToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(musicToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SoundManager.SetMusic(!SoundManager.MusicOn); RefreshSettingsTexts(); }
                else if (soundToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(soundToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SoundManager.SetSound(!SoundManager.SoundOn); RefreshSettingsTexts(); }
                else if (settingsCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(settingsCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; settingsPanel.SetActive(false); }
                else if (energyToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(energyToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SetEnergy(PlayerPrefs.GetInt("tienlen_energy", 0) == 0); RefreshSettingsTexts(); }
                else if (cardTypeButton != null && RectTransformUtility.RectangleContainsScreenPoint(cardTypeButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CycleCardType(); }
                else if (languageButton != null && RectTransformUtility.RectangleContainsScreenPoint(languageButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SwitchLanguage(); }
                return;
            }

            if (profilePanel != null && profilePanel.activeSelf)
            {
                if (profileCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(profileCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; profilePanel.SetActive(false); }
                else
                {
                    for (int i = 0; i < 9; i++)
                    {
                        if (avatarPickButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(avatarPickButtons[i].GetComponent<RectTransform>(), pos, null)) { lastManualTap = Time.time; SelectAvatar(i); break; }
                        if (framePickButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(framePickButtons[i].GetComponent<RectTransform>(), pos, null)) { lastManualTap = Time.time; SelectFrame(i); break; }
                    }
                }
                return;
            }

            if (checkinPanel != null && checkinPanel.activeSelf)
            {
                if (checkinCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(checkinCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; checkinPanel.SetActive(false); }
                else if (claimButton != null && claimButton.interactable && RectTransformUtility.RectangleContainsScreenPoint(claimButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoClaimCheckin(); }
                else if (checkinAdButton != null && RectTransformUtility.RectangleContainsScreenPoint(checkinAdButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; WatchAdForCoins(); }
                return;
            }

            if (joinPanel != null && joinPanel.activeSelf)
            {
                if (joinQuickButton != null && RectTransformUtility.RectangleContainsScreenPoint(joinQuickButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; joinPanel.SetActive(false); TryStartGame(); }
                else if (joinCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(joinCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; joinPanel.SetActive(false); }
                else if (joinLeftButton != null && RectTransformUtility.RectangleContainsScreenPoint(joinLeftButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CycleVariant(-1); }
                else if (joinRightButton != null && RectTransformUtility.RectangleContainsScreenPoint(joinRightButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CycleVariant(1); }
                return;
            }

            // V21: Solitaire handles its own taps while it is open, and the
            // coming-soon panel only needs its Close button here. (The
            // Settings panel above is handled first, so it still works
            // when opened from inside Solitaire.)
            if (solitaire != null && solitaire.IsOpen) return;
            if (comingSoonPanel != null && comingSoonPanel.activeSelf)
            {
                if (comingSoonCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(comingSoonCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; comingSoonPanel.SetActive(false); }
                return;
            }

            // V21: Get Coins panel (watch ad / invite / buy) and Coin Shop.
            if (getCoinsPanel != null && getCoinsPanel.activeSelf)
            {
                if (getCoinsCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(getCoinsCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CloseGetCoins(); }
                else if (panelWatchAdButton != null && RectTransformUtility.RectangleContainsScreenPoint(panelWatchAdButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; WatchAdForCoins(); }
                else if (panelInviteButton != null && RectTransformUtility.RectangleContainsScreenPoint(panelInviteButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; ShareInviteLink(); }
                else if (panelBuyButton != null && RectTransformUtility.RectangleContainsScreenPoint(panelBuyButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; if (coinShopPanel != null) coinShopPanel.SetActive(true); getCoinsPanel.SetActive(false); }
                return;
            }
            if (coinShopPanel != null && coinShopPanel.activeSelf)
            {
                if (shopBackButton != null && RectTransformUtility.RectangleContainsScreenPoint(shopBackButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; coinShopPanel.SetActive(false); if (getCoinsPanel != null) getCoinsPanel.SetActive(true); }
                else if (packageButtons != null)
                {
                    for (int i = 0; i < packageButtons.Length; i++)
                        if (packageButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(packageButtons[i].GetComponent<RectTransform>(), pos, null))
                        { lastManualTap = Time.time; if (shopStatusText != null) shopStatusText.text = Kh ? "ការទិញកាក់៖ នឹងមាននៅពេលក្រោយ" : "Coin purchases come in a later version"; break; }
                }
                return;
            }

            if (menuPanel != null && menuPanel.activeSelf)
            {
                // Tap test: any touch on the menu shows "Tap 1", "Tap 2"... in
                // the gold text, so Neang can see touches reach the game.
                tapCount++;
                if (menuMessageText != null) menuMessageText.text = "Tap " + tapCount;
                if (menuPlayButton != null && menuPlayButton.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(menuPlayButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenJoinTable(); }
                else if (lobbyPlayButton != null && RectTransformUtility.RectangleContainsScreenPoint(lobbyPlayButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenJoinTable(); }
                else if (lobbyExitButton != null && RectTransformUtility.RectangleContainsScreenPoint(lobbyExitButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; Application.Quit(); }
                else if (menuSettingsButton != null && RectTransformUtility.RectangleContainsScreenPoint(menuSettingsButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; settingsPanel.SetActive(true); RefreshSettingsTexts(); }
                else if (profileButton != null && RectTransformUtility.RectangleContainsScreenPoint(profileButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenProfile(); }
                else if (storeButton != null && RectTransformUtility.RectangleContainsScreenPoint(storeButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoStore(); }
                else if (checkinButton != null && RectTransformUtility.RectangleContainsScreenPoint(checkinButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoCheckin(); }
                else if (coinBarButton != null && RectTransformUtility.RectangleContainsScreenPoint(coinBarButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenGetCoins(); }
                else if (noAdsButton != null && RectTransformUtility.RectangleContainsScreenPoint(noAdsButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoNoAds(); }
                else if (friendButton != null && RectTransformUtility.RectangleContainsScreenPoint(friendButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoFriend(); }
                else if (inboxButton != null && RectTransformUtility.RectangleContainsScreenPoint(inboxButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoInbox(); }
                else if (miniButtons != null)
                {
                    for (int i = 0; i < 4; i++)
                        if (miniButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(miniButtons[i].GetComponent<RectTransform>(), pos, null))
                        { lastManualTap = Time.time; OpenMiniGame(i); break; }
                }
                else if (roomButtons != null)
                {
                    for (int i = 0; i < RoomNames.Length; i++)
                        if (roomButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(roomButtons[i].GetComponent<RectTransform>(), pos, null))
                        { lastManualTap = Time.time; SelectRoom(i); break; }
                }
                return;
            }

            if (gameOverPanel != null && gameOverPanel.activeSelf)
            {
                if (playAgainButton != null && RectTransformUtility.RectangleContainsScreenPoint(playAgainButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; TryPlayAgain(); }
                else if (mainMenuButton != null && RectTransformUtility.RectangleContainsScreenPoint(mainMenuButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; gameOverPanel.SetActive(false); menuPanel.SetActive(true); }
                return;
            }

            // Table-screen corner buttons work on every tap, not only on the
            // human's turn.
            if (tableExitButton != null && RectTransformUtility.RectangleContainsScreenPoint(tableExitButton.GetComponent<RectTransform>(), pos, null))
            { lastManualTap = Time.time; menuPanel.SetActive(true); RefreshAll(); return; }
            if (tableSettingsButton != null && RectTransformUtility.RectangleContainsScreenPoint(tableSettingsButton.GetComponent<RectTransform>(), pos, null))
            { lastManualTap = Time.time; settingsPanel.SetActive(true); RefreshSettingsTexts(); return; }

            if (Game == null || !Game.WaitingForHuman) return;

            if (handArea != null)
            {
                foreach (Transform child in handArea)
                {
                    var v = child.GetComponent<CardView>(); if (v == null) continue;
                    if (RectTransformUtility.RectangleContainsScreenPoint(child.GetComponent<RectTransform>(), pos, null))
                    { v.lastManualTapTime = Time.time; v.Selected = !v.Selected; v.Refresh(); SoundManager.Card(); return; }
                }
            }
            if (playButton != null && playButton.interactable && RectTransformUtility.RectangleContainsScreenPoint(playButton.GetComponent<RectTransform>(), pos, null))
            { lastManualTap = Time.time; Game.HumanPlay(SelectedCards()); return; }
            if (passButton != null && passButton.interactable && RectTransformUtility.RectangleContainsScreenPoint(passButton.GetComponent<RectTransform>(), pos, null))
            { lastManualTap = Time.time; Game.HumanPass(); return; }
        }

        public List<Card> SelectedCards()
        {
            var list = new List<Card>();
            foreach (Transform child in handArea) { var v = child.GetComponent<CardView>(); if (v != null && v.Selected) list.Add(v.Card); }
            return list;
        }
        public void RefreshAll()
        {
            if (coinText == null) return;
            coinText.text = FmtCoins(CoinWallet.Balance);
            if (menuCoinText != null) menuCoinText.text = Kh ? FmtCoins(CoinWallet.Balance) : "Coins: " + FmtCoins(CoinWallet.Balance);
            if (getCoinsBalanceText != null) getCoinsBalanceText.text = "COIN BALANCE: " + FmtCoins(CoinWallet.Balance);
            if (levelText != null) levelText.text = "Lv " + (1 + PlayerPrefs.GetInt("tienlen_wins", 0) / 10);
            for (int i = 0; i < 3; i++) if (seatCoinTexts[i] != null) seatCoinTexts[i].text = FmtCoins(botCoins[i]);
            if (Game != null && Game.Players.Count == 4)
            {
                if (opponentsText != null) opponentsText.text = "Bot 1: " + Game.Players[1].Hand.Count + "   Bot 2: " + Game.Players[2].Hand.Count + "   Bot 3: " + Game.Players[3].Hand.Count;
                for (int i = 0; i < 3; i++) if (seatCountTexts[i] != null) seatCountTexts[i].text = Kh ? Game.Players[i + 1].Hand.Count.ToString() : Game.Players[i + 1].Hand.Count + " cards";
                foreach (Transform child in handArea) Destroy(child.gameObject);
                foreach (var card in Game.Human.Hand)
                {
                    var hv = CardView.Create(handArea, card, clickable: true);
                    var hle = hv.GetComponent<LayoutElement>();
                    if (hle != null) { hle.preferredWidth = 80f; hle.preferredHeight = 80f / 0.72f; }
                }
                // If the human must open with the 3 of Spades, pre-select it
                // (gold) so one tap on Play starts the game.
                if (Game.Current.IsHuman && Game.MustPlayThreeNow())
                {
                    foreach (Transform child in handArea)
                    {
                        var v = child.GetComponent<CardView>();
                        if (v != null && v.Card.IsThreeOfSpades) { v.Selected = true; v.Refresh(); }
                    }
                }
            }
        }
        public void SetHumanTurn(bool active, bool mustPlayThree)
        {
            if (Kh && turnImg != null)
            {
                turnText.text = "";
                turnImg.sprite = active ? LabelSprite(mustPlayThree ? "turn3" : "turn") : null;
                turnImg.gameObject.SetActive(active && turnImg.sprite != null);
            }
            else
            {
                if (turnImg != null) turnImg.gameObject.SetActive(false);
                turnText.text = active ? (mustPlayThree ? "Your turn - you MUST play the 3 of Spades" : "Your turn") : "";
            }
            if (playButton) playButton.interactable = active; if (passButton) passButton.interactable = active;
        }
        public void ShowMessage(string msg) { if (messageText) messageText.text = Kh ? TranslateMsg(msg) : msg; }
        // Khmer versions of GameManager's (English) message templates. These
        // transient lines use the Khmer font; fixed labels use pictures.
        string TranslateMsg(string msg)
        {
            if (msg == "Tap a card first, then tap Play") return "ចុចជ្រើសបៀរសិន រួចចុចលេង";
            if (msg == "Not a valid combo") return "បៀរនេះលេងមិនបានទេ";
            if (msg.StartsWith("First turn:")) return "វេនដំបូង៖ ត្រូវលេងលេខ 3 មុនគេ";
            if (msg.StartsWith("Too weak")) return "ខ្សោយពេក — ឈ្នះលើតុមិនបាន";
            if (msg.StartsWith("You are leading")) return "អ្នកដឹកនាំ — រំលងមិនបាន";
            if (msg.EndsWith(" passes")) return msg.Substring(0, msg.Length - 7) + " រំលង";
            if (msg.Contains(" starts (has the 3")) { var n = msg.Substring(0, msg.IndexOf(" starts")); return n + " ចាប់ផ្តើមមុន (មាន 3)"; }
            if (msg.StartsWith("New round - ") && msg.EndsWith(" leads")) { var n = msg.Substring(12, msg.Length - 18); return "ជុំថ្មី — " + n + " ដឹកនាំ"; }
            return msg;
        }
        public void ShowPlayed(Player player, List<Card> cards)
        {
            ShowMessage(Kh ? player.Name + " លេងបៀរ " + cards.Count : player.Name + " played " + cards.Count + " card(s)");
            foreach (Transform child in tableArea) Destroy(child.gameObject);
            int n = cards.Count;
            float w = Mathf.Min(92f, (680f - (n - 1) * 4f) / Mathf.Max(1, n));
            foreach (var c in cards)
            {
                var v = CardView.Create(tableArea, c, clickable: false);
                var le = v.GetComponent<LayoutElement>();
                if (le != null) { le.preferredWidth = w; le.preferredHeight = w / 0.72f; }
            }
            // Slide the played cards in from the player's seat (Neang asked
            // for a slide when cards come down on the table): the whole
            // combo glides from that player's side to the centre.
            if (tableArea != null && tableHomeSet)
            {
                Vector2 off = new Vector2(0f, -340f); // human: from below
                if (!player.IsHuman)
                {
                    if (player.Name.Contains("1")) off = new Vector2(-480f, 0f);      // Bot 1: left seat
                    else if (player.Name.Contains("2")) off = new Vector2(0f, 300f); // Bot 2: top seat
                    else if (player.Name.Contains("3")) off = new Vector2(480f, 0f); // Bot 3: right seat
                }
                if (tableSlideCo != null) StopCoroutine(tableSlideCo);
                tableSlideCo = StartCoroutine(SlideTable(tableHomePos + off));
            }
            if (bombBanner != null && HandEvaluator.Evaluate(cards).IsBomb)
            {
                if (bombCo != null) StopCoroutine(bombCo);
                bombCo = StartCoroutine(BombBannerCo());
            }
            RefreshAll();
        }
        System.Collections.IEnumerator BombBannerCo()
        {
            bombBanner.SetActive(true);
            var rt = bombBanner.GetComponent<RectTransform>();
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / 0.18f;
                float c = Mathf.Clamp01(t);
                float s = 0.6f + 0.4f * (1f - (1f - c) * (1f - c)); // pop-in ease-out
                rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            rt.localScale = Vector3.one;
            yield return new WaitForSeconds(1.4f);
            bombBanner.SetActive(false);
            bombCo = null;
        }
        System.Collections.IEnumerator SlideTable(Vector2 from)
        {
            var rt = tableArea.GetComponent<RectTransform>();
            float t = 0f;
            rt.anchoredPosition = from;
            while (t < 1f)
            {
                t += Time.deltaTime / 0.28f;
                float c = Mathf.Clamp01(t);
                float e = 1f - (1f - c) * (1f - c) * (1f - c); // ease-out cubic
                rt.anchoredPosition = Vector2.Lerp(from, tableHomePos, e);
                yield return null;
            }
            rt.anchoredPosition = tableHomePos;
            tableSlideCo = null;
        }
        public void ClearTable()
        {
            if (tableSlideCo != null) { StopCoroutine(tableSlideCo); tableSlideCo = null; }
            if (tableArea)
            {
                if (tableHomeSet) tableArea.GetComponent<RectTransform>().anchoredPosition = tableHomePos;
                foreach (Transform child in tableArea) Destroy(child.gameObject);
            }
        }
        public void ShowGameOver(int winnerIndex, string winnerName, bool humanWon, bool instant)
        {
            // Flavour: bot display balances follow the result, and the
            // player's win count (for the lobby level badge) is remembered.
            if (humanWon)
            {
                PlayerPrefs.SetInt("tienlen_wins", PlayerPrefs.GetInt("tienlen_wins", 0) + 1); PlayerPrefs.Save();
                for (int i = 0; i < 3; i++) botCoins[i] = Math.Max(0, botCoins[i] - GameManager.EntryFee);
            }
            else
            {
                for (int i = 0; i < 3; i++) botCoins[i] = Math.Max(0, botCoins[i] - GameManager.EntryFee);
                if (winnerIndex >= 1 && winnerIndex <= 3) botCoins[winnerIndex - 1] += GameManager.WinReward + GameManager.EntryFee;
            }
            if (Kh && gameOverImg != null)
            {
                gameOverImg.sprite = LabelSprite(humanWon ? "winyou" : "winbot" + winnerIndex);
                gameOverImg.gameObject.SetActive(gameOverImg.sprite != null);
                gameOverText.text = (humanWon ? "+" + FmtCoins(GameManager.WinReward) : "-" + FmtCoins(GameManager.EntryFee)) + " កាក់\nសរុប " + FmtCoins(CoinWallet.Balance) + (CoinWallet.Balance <= 0 ? "\n" : "");
            }
            else
            {
                gameOverText.text = (humanWon ? "YOU WIN! " : winnerName + " wins. ") + (instant ? "(Instant win!) " : "") + (humanWon ? "+" + GameManager.WinReward : "-" + GameManager.EntryFee) + " coins\nCoins: " + CoinWallet.Balance + (CoinWallet.Balance <= 0 ? "\nNo coins? Tap 'Free Coins' in the menu." : "");
            }
            // Announce the winner on the table itself for 2 seconds first
            // (Neang's request), then show the results panel.
            if (winCo != null) StopCoroutine(winCo);
            winCo = StartCoroutine(WinnerThenPanel(winnerIndex, winnerName, humanWon));
            RefreshAll();
        }
        System.Collections.IEnumerator WinnerThenPanel(int winnerIndex, string winnerName, bool humanWon)
        {
            if (winnerBanner != null)
            {
                string key = humanWon ? "winyou" : "winbot" + winnerIndex;
                string fb = humanWon ? "YOU WIN!" : winnerName + " wins!";
                var sp = Kh ? LabelSprite(key) : null;
                if (winBannerImg != null) { winBannerImg.sprite = sp; winBannerImg.gameObject.SetActive(sp != null); }
                if (winBannerText != null) { winBannerText.gameObject.SetActive(sp == null); if (sp == null) winBannerText.text = fb; }
                winnerBanner.SetActive(true);
                var rt = winnerBanner.GetComponent<RectTransform>();
                float t = 0f;
                while (t < 1f)
                {
                    t += Time.deltaTime / 0.2f;
                    float c = Mathf.Clamp01(t);
                    float s = 0.7f + 0.3f * (1f - (1f - c) * (1f - c));
                    rt.localScale = new Vector3(s, s, 1f);
                    yield return null;
                }
                rt.localScale = Vector3.one;
            }
            yield return new WaitForSeconds(2f);
            if (winnerBanner != null) winnerBanner.SetActive(false);
            gameOverPanel.SetActive(true);
            winCo = null;
        }
    }
}
