using System; using System.Collections.Generic; using System.Globalization;
using UnityEngine; using UnityEngine.UI;
using TienLen.Core; using TienLen.Game; using TienLen.Monetization;
namespace TienLen.UI
{
    // Builds ALL UI in code with uGUI, so the scene needs no manual setup.
    // V16 look (Neang's design, from his 3 reference screens, drawn our way):
    // LOBBY - top bar in fixed non-overlapping slots (profile, Store,
    // ACCOUNT [owned by FirebaseServer, slot reserved here], title, coins,
    // Check-in, Settings, Exit), one row of 6 equal CARDS (FUN 1K / PRO 10K
    // / VIP 100K / LEGEND 1M + Khmer Chess + Snooker, each with entry,
    // win/lose and its own PLAY button), Online / Missions / Tournament /
    // Free Coins in a bottom row kept ABOVE the reserved banner-ad band.
    // JOIN TABLE panel - cream card: Variant arrows, "4 players", one
    // TIEN LEN mode card, big QUICK PLAY button, red X.
    // TABLE - wood background, diamond felt table (Khmer-pattern felt art),
    // seats with avatar + name + coin balance + card count, the human's own
    // seat bottom-left, Settings + Exit buttons top-right.
    public class UIManager : MonoBehaviour
    {
        public GameManager Game;
        private Text messageText, coinText, menuCoinText, opponentsText, turnText, levelText, tienlenTallyText;
        private Transform tableArea, handArea;
        private Vector2 tableHomePos; private bool tableHomeSet;
        private Coroutine tableSlideCo;
        private GameObject bombBanner; private Coroutine bombCo;
        private GameObject winnerBanner; private Image winBannerImg; private Text winBannerText; private Coroutine winCo;
        private Text lobbyNameText, seatNameText, profileNameText; private InputField profileNameInput;
        private Button playButton, passButton;
        private Button menuPlayButton, playAgainButton, mainMenuButton;
        private Button menuSettingsButton, musicToggleButton, soundToggleButton, settingsCloseButton;
        private Button storeButton, checkinButton, friendButton, inboxButton, tournamentButton, freeCoinsLobbyButton;
        private Button lobbyExitButton, lobbyPlayButton, coinBarButton;
        private GameObject getCoinsPanel, coinShopPanel;
        private Button getCoinsCloseButton, panelWatchAdButton, panelInviteButton;
        private Button shopBackButton;
        private Text getCoinsBalanceText, getCoinsStatusText, shopStatusText;
        private Button[] miniButtons; private Button[] miniPlayButtons;
        private GameObject comingSoonPanel; private Button comingSoonCloseButton;
        private Image comingSoonNameImg; private Text comingSoonNameText;
        // V21: mini-game INFO panel (opens before the game itself).
        private GameObject miniInfoPanel; private Button miniInfoCloseButton, miniInfoPlayButton;
        private Button[] deckPickButtons = new Button[2];
        private GameObject[] deckSelTags = new GameObject[2];
        private Image miniInfoNameImg, miniInfoHowtoImg;
        private Text miniInfoNameText, miniInfoHowtoText, miniInfoWinValue, miniInfoStatusText;
        private int miniInfoGame;
        // V21: shared mini-game RESULTS panel (win/lose) + SHOP (frames/decks for coins).
        private GameObject miniResultsPanel; private Button miniResultsAgainButton, miniResultsLobbyButton;
        private Text miniResultsCoinsText, miniResultsStatusText, miniResultsTitleText;
        private Image miniResultsTitleImg;
        private readonly Image[] miniConfetti = new Image[36];
        private readonly float[] miniConfettiSpeed = new float[36];
        private Coroutine miniConfettiCo;
        private int lastMiniGame, lastMiniWinReward;
        // Match sets (Neang's rule): 1 / 3 / 5 games per set, shared by all
        // 3 games. Play ALL chosen games; most wins takes the set; a draw
        // counts as a played game with no win/loss; a tie at the end
        // (e.g. 1-1 with 1 draw in best-of-3) = set drawn. Coins unchanged.
        private string matchGameKey;
        private int matchLength = 1, matchWins, matchLosses, matchDraws;
        private bool matchActive;
        private static readonly int[] MatchSetLengths = { 1, 3, 5 };
        private Button[] matchLenButtons = new Button[3];
        private Text miniResultsTallyText, miniResultsFinalText, profileRecordText;
        private GameObject shopReturnPanel;
        private Button shopCloseButton;
        private readonly Button[] shopFrameButtons = new Button[9];
        private readonly Image[] shopFrameAvatars = new Image[9];
        private readonly Image[] shopFrameRings = new Image[9];
        private readonly Text[] shopFramePriceTexts = new Text[9];
        private readonly Button[] shopDeckButtons = new Button[2];
        private readonly Text[] shopDeckPriceTexts = new Text[2];
        private Text shopBalanceText;
        private static readonly int[] ShopFramePrices = { 0, 25000, 25000, 25000, 25000, 25000, 25000, 25000, 25000 };
        private const int ShopCartoonPrice = 75000;
        private TienLen.MiniGames.Ouk.OukGame khmerChess;
        private TienLen.MiniGames.SnookerGame snooker;
        private Button tableSettingsButton, tableExitButton;
        private Button energyToggleButton, cardTypeButton, languageButton, consentToggleButton;
        private Text consentValueText; private Image consentValueImg;
        private GameObject consentPanel; private Text consentBodyText; private Button consentBtnA, consentBtnB; private int consentStep;
        private Text musicStateText, soundStateText, energyStateText, cardTypeValueText, langValueText;
        // v13 ads diagnostics: live status in Settings + placeholder text
        // in the lobby banner strip (visible until a real banner shows).
        private Text bannerStripText;
        private float adsDiagTimer;
        private Image musicStateImg, soundStateImg, energyStateImg, cardTypeValueImg, langValueImg;
        private Image roomLabelImg, turnImg, gameOverImg, menuCoinChip;
        // Per-room TABLE THEMES (Neang 2026-12-20): every coin room has
        // its own table - 1K green, 10K blue, 100K purple, 1M gold
        // luxury. Refs to the table background / glow / trim / felt, the
        // lobby background (room-selection preview) and the table badge
        // so ApplyTableTheme can re-theme them all on a room change.
        private Image tableBgImg, tableGlowImg, tableTrimImg, tableFeltImg, tableFeltInnerImg;
        private bool tableFeltIsSprite;
        private Image lobbyBgImg;
        private GameObject goldTableBadge; private Image tableBadgeImg; private Text tableBadgeText;
        private Button[] roomButtons; private Button[] roomPlayButtons; private Image[] roomCardImages; private Image[] roomRimImages;
        // One-row lobby: the 4 Tien Len room cards and the 2 mini-game
        // cards share a single row of 6 equal cards, centred. Slot i starts
        // at LobbyRowX0 + i * LobbySlotStep; every card is LobbyCardW wide
        // and spans LobbyRowY0..LobbyRowY1 (canvas fractions), so all 6
        // cards are exactly the same height and their PLAY buttons align.
        private const float LobbyCardW = 0.115f; // 7 cards incl. Online
        private const float LobbySlotStep = 0.124f; // card width + gap
        private const float LobbyRowX0 = 0.07f; // centres 6 cards: (1 - (5*step + cardW)) / 2
        private const float LobbyRowY0 = 0.305f;
        private const float LobbyRowY1 = 0.765f;
        // Banner-ad safe area: the native Unity Ads banner (BOTTOM_CENTER)
        // is taller on real phones than the old 0.095 strip - it covered
        // the bottom buttons. Reserve the bottom 0.16 of the screen for
        // the banner ONLY; every lobby button/text sits above 0.17.
        private const float BannerReserveH = 0.16f;
        private const float BottomBarY0 = 0.17f;
        private const float BottomBarY1 = 0.25f;
        // The bottom strip (y 0-BannerReserveH) is the ADS area: the Unity
        // Ads banner anchors BOTTOM_CENTER there, and the bottom button
        // row (BottomBarY0..BottomBarY1) sits fully above it. v16 gate:
        // allowed in lobby, check-in, free coins, Tien Len table and
        // Snooker (smaller/raised table); blocked in Ouk, the pre-game
        // info panels and Settings (see RefreshBannerGate).
        // TestMode stays ON until publishing.
        // Round 8 safe area (fractions of the canvas the Android status /
        // nav bars cover), computed once in BuildUI and used by the table
        // seats, buttons and hand as well as the lobby (BuildMenu has its
        // own locals with the same values).
        private float safeTopPad, safeRightPad, safeBotPad, safeLeftPad;
        private Text roomLabel, menuMessageText; private int selectedRoom;
        private GameObject settingsPanel;
        private GameObject langPickerPanel;
        private GameObject profilePanel, checkinPanel;
        private Button profileButton, profileCloseButton, checkinCloseButton, claimButton, checkinAdButton;
        private Image lobbyAvatarImg, lobbyFrameImg, humanAvatarImg, humanFrameImg, profileAvatarImg, profileFrameImg;
        private Text profileCoinText, profileWinsText, profileLevelText;
        private Text profileEmailText, profileAccountText; private Button profileLogoutButton;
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
        // Rooms (Neang 2026-12-20): 4 coin rooms - 1K / 10K / 100K / 1M.
        // Default room is 1K (index 0). Win = 3x entry, loss = -entry.
        // Each room has its own TABLE THEME (ApplyTableTheme): 1K emerald
        // green, 10K sapphire blue, 100K royal purple, 1M gold luxury.
        // Felt + lobby art per theme lives in Resources/Art as
        // felt_<theme>.jpg / lobby_<theme>.jpg (the old felt art is deep
        // red, so a colour tint alone could never turn it green/blue -
        // the themed art keeps the same diamond-lattice pattern).
        private static readonly string[] RoomNames = { "Fun", "Pro", "VIP", "LEGEND" };
        private static readonly string[] RoomThemes = { "green", "blue", "purple", "gold" };
        // Diamond trim + soft glow behind the table, per room.
        private static readonly Color[] ThemeTrim = {
            new Color(0.90f, 0.70f, 0.24f),  // green room: antique gold
            new Color(0.62f, 0.82f, 1.00f),  // blue room: ice platinum
            new Color(0.82f, 0.64f, 1.00f),  // purple room: lilac silver
            new Color(1.00f, 0.84f, 0.25f),  // gold room: bright gold
        };
        private static readonly Color[] ThemeGlow = {
            new Color(0.10f, 0.75f, 0.38f, 0.50f),
            new Color(0.15f, 0.45f, 1.00f, 0.50f),
            new Color(0.58f, 0.25f, 1.00f, 0.50f),
            new Color(1.00f, 0.72f, 0.15f, 0.55f),
        };
        // Wood table background tint per room (multiplies the wood art).
        private static readonly Color[] ThemeBgTint = {
            new Color(0.55f, 0.72f, 0.58f),  // dark olive-brown
            new Color(0.40f, 0.55f, 0.95f),  // dark slate
            new Color(0.62f, 0.48f, 0.85f),  // dark plum-brown
            new Color(0.40f, 0.30f, 0.14f),  // near-black bronze (luxury)
        };
        // Lobby room-card faces: bright when selected, deep when not.
        private static readonly Color[] ThemeCardSel = {
            new Color(0.06f, 0.44f, 0.25f), new Color(0.07f, 0.32f, 0.66f),
            new Color(0.40f, 0.17f, 0.64f), new Color(0.55f, 0.40f, 0.08f),
        };
        private static readonly Color[] ThemeCardUnsel = {
            new Color(0.03f, 0.23f, 0.13f), new Color(0.04f, 0.15f, 0.34f),
            new Color(0.21f, 0.09f, 0.36f), new Color(0.33f, 0.24f, 0.05f),
        };
        // Table badge (FUN / PRO / VIP / GOLD TABLE), per room.
        private static readonly Color[] ThemeBadgeBg = {
            new Color(0.02f, 0.20f, 0.11f, 0.92f), new Color(0.03f, 0.10f, 0.28f, 0.92f),
            new Color(0.16f, 0.06f, 0.30f, 0.92f), new Color(0.16f, 0.11f, 0.02f, 0.92f),
        };
        private static readonly Color[] ThemeBadgeText = {
            new Color(0.62f, 0.98f, 0.74f), new Color(0.65f, 0.85f, 1.00f),
            new Color(0.85f, 0.70f, 1.00f), new Color(1.00f, 0.84f, 0.25f),
        };
        // Fallback felt colours if the themed felt art is ever missing
        // (plain ovals, no sprite): outer + inner, per room.
        private static readonly Color[] ThemeFeltOuter = {
            new Color(0.03f, 0.34f, 0.17f), new Color(0.04f, 0.18f, 0.45f),
            new Color(0.24f, 0.10f, 0.44f), new Color(0.42f, 0.30f, 0.07f),
        };
        private static readonly Color[] ThemeFeltInner = {
            new Color(0.06f, 0.48f, 0.25f), new Color(0.07f, 0.30f, 0.68f),
            new Color(0.38f, 0.18f, 0.66f), new Color(0.64f, 0.48f, 0.12f),
        };
        private static readonly int[] RoomEntries = { 1000, 10000, 100000, 1000000 };
        private static readonly int[] RoomWins = { 3000, 30000, 300000, 3000000 };
        private static readonly int[] RoomFaceStrengths = { 3, 10, 13, 15 }; // 3, 10, K, 2
        private static readonly Suit[] RoomFaceSuitA = { Suit.Spades, Suit.Spades, Suit.Spades, Suit.Spades };
        private static readonly Suit[] RoomFaceSuitB = { Suit.Clubs, Suit.Diamonds, Suit.Hearts, Suit.Hearts };
        // Khmer room-line label images keep their original file numbers
        // (kh_roomline0 = Fun 1K, kh_roomline1 = Pro 10K,
        // kh_roomline2 = VIP 100K regenerated 2026-12-20,
        // kh_roomline4 = LEGEND 1M), so map room index -> image number.
        private static readonly int[] RoomLabelLines = { 0, 1, 2, 4 };
        private static Sprite FrameSprite(string name) { return LoadSprite("Frames", name); }
        private float lastManualTap = -10f;
        private GameObject menuPanel, gameOverPanel, joinPanel;
        private Text gameOverText, joinVariantText;
        private Button joinQuickButton, joinCloseButton, joinLeftButton, joinRightButton;
        private readonly Text[] seatCountTexts = new Text[3];
        private readonly Text[] seatCoinTexts = new Text[3];
        private readonly int[] botCoins = { 84000, 253000, 1030000 }; // display balances (flavour)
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
        // v17: five languages (Lang.cs). Khmer fixed labels remain label
        // PNGs; EN/VI/TH/LO render as text with bundled Noto fonts.
        private static bool Kh { get { return Lang.IsKh; } }
        private static Sprite LabelSprite(string key) { return LoadSprite("Labels", "kh_" + key); }
        private Font UiFont { get { return Lang.CurrentFont; } }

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
            var t = MakeText(parent, Lang.KeyText(key, en), size, anchor); t.fontStyle = FontStyle.Bold;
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
            t.text = Lang.Tr(text); t.fontSize = size; t.alignment = anchor; t.color = Color.white; go.AddComponent<LabelOverlay>(); return t; // v19 label images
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
            var img = go.AddComponent<Image>(); Color ic; img.sprite = CardView.ButtonSpriteFor(color, out ic); img.color = ic; img.type = Image.Type.Sliced;
            var b = go.AddComponent<Button>(); b.targetGraphic = img; b.onClick.AddListener(() => SoundManager.Click());
            var t = MakeText(go.transform, text, fontSize, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var le = go.AddComponent<LayoutElement>(); le.preferredWidth = width; le.preferredHeight = height;
            return b;
        }
        // Button whose caption becomes a Khmer label picture in Khmer mode.
        private Button MakeButton(Transform parent, string key, string text, float width, float height, int fontSize, Color color)
        {
            var b = MakeButton(parent, Lang.KeyText(key, text), width, height, fontSize, color);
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
        private void Place(Transform t, Vector2 min, Vector2 max)
        {
            var rt = t.GetComponent<RectTransform>();
            if (rt == null) rt = t.gameObject.AddComponent<RectTransform>(); // guard: bare GameObjects (v8/v11 boot NREs)
            Stretch(rt, min, max);
        }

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
            var panel = MakePanel(parent, new Color(0, 0, 0, 0.35f), Rounded); Place(panel.transform, new Vector2(0.005f, 0.105f + safeBotPad), new Vector2(0.098f, 0.355f + safeBotPad)); // lifted above the reserved bottom ad band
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
            // Portrait login gate first; landscape only after login
            // enters the game (FirebaseServer flips it back).
            TienLen.Core.FirebaseServer.ApplyOrientation(!TienLen.Core.FirebaseServer.CanEnter);
            Screen.sleepTimeout = SleepTimeout.NeverSleep; // keep the screen on while playing (bot turns need no touch)
            ApplyEnergy();
            if (SoundManager.Instance == null) { var smGo = new GameObject("SoundManager"); smGo.AddComponent<SoundManager>(); }
            var canvasGo = new GameObject("Canvas"); canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Round 8 safe area: fractions of the canvas the Android
            // status bar (top) and nav bar (right) cover.
            float scw, sch; CardView.CanvasSize(out scw, out sch);
            float st, sr, sb, sl; CardView.SafeInsets(out st, out sr, out sb, out sl);
            safeTopPad = st / sch; safeRightPad = sr / scw; safeBotPad = sb / sch; safeLeftPad = sl / scw;
            var scaler = canvasGo.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f; // balanced: on wider-than-16:9 screens the canvas grows wider (rooms centre with ox) instead of cropping the bottom of the game off
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            { var es = new GameObject("EventSystem"); es.AddComponent<UnityEngine.EventSystems.EventSystem>(); es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>(); }

            // Background: wood art (fallback: blue gradient)
            var wood = ArtSprite("wood");
            var bg = MakePanel(canvasGo.transform, Color.white, wood != null ? wood : BlueGradient); Place(bg.transform, Vector2.zero, Vector2.one);
            tableBgImg = bg;

            // Table: diamond felt (a square panel rotated 45 degrees, Khmer-
            // pattern felt art, re-themed per coin room - see
            // ApplyTableTheme). Fallback: plain coloured ovals.
            // Soft themed glow behind the table, then a slightly larger
            // diamond backing behind the felt as the premium trim.
            var tableGlow = MakePanel(canvasGo.transform, ThemeGlow[0], GlowSprite());
            Place(tableGlow.transform, new Vector2(0.20f, 0.02f), new Vector2(0.80f, 0.98f));
            tableGlow.raycastTarget = false;
            tableGlowImg = tableGlow;
            var goldDiamond = MakePanel(canvasGo.transform, ThemeTrim[0], Rounded);
            Place(goldDiamond.transform, new Vector2(0.322f, 0.185f), new Vector2(0.678f, 0.815f));
            goldDiamond.transform.localRotation = Quaternion.Euler(0, 0, 45);
            goldDiamond.raycastTarget = false;
            tableTrimImg = goldDiamond;
            var feltSp = ArtSprite("felt_" + RoomThemes[0]);
            if (feltSp == null) feltSp = ArtSprite("felt"); // pre-theme art
            if (feltSp != null)
            {
                var diamond = MakePanel(canvasGo.transform, Color.white, feltSp);
                Place(diamond.transform, new Vector2(0.33125f, 0.20f), new Vector2(0.66875f, 0.80f)); // centred square, fully on screen
                diamond.transform.localRotation = Quaternion.Euler(0, 0, 45);
                tableFeltImg = diamond; tableFeltIsSprite = true;
            }
            else
            {
                var felt = MakePanel(canvasGo.transform, ThemeFeltOuter[0], Circle); Place(felt.transform, new Vector2(0.17f, 0.15f), new Vector2(0.83f, 0.87f));
                var feltInner = MakePanel(canvasGo.transform, ThemeFeltInner[0], Circle); Place(feltInner.transform, new Vector2(0.20f, 0.19f), new Vector2(0.80f, 0.83f));
                tableFeltImg = felt; tableFeltInnerImg = feltInner; tableFeltIsSprite = false;
            }

            opponentsText = MakeText(canvasGo.transform, "", 16, TextAnchor.UpperRight); Place(opponentsText.transform, new Vector2(0.68f, 0.915f), new Vector2(0.99f, 0.985f));
            opponentsText.gameObject.SetActive(false); // seat badges carry this info now

            // AI seats around the table: left, top, right (human is at the bottom)
            seatCountTexts[0] = MakeSeat(canvasGo.transform, "Bot 1", "B1", new Color(0.95f, 0.55f, 0.15f), new Vector2(0.005f + safeLeftPad, 0.36f), new Vector2(0.115f + safeLeftPad, 0.68f), 1);
            seatCountTexts[1] = MakeSeat(canvasGo.transform, "Bot 2", "B2", new Color(0.55f, 0.35f, 0.9f), new Vector2(0.435f, 0.86f - safeTopPad), new Vector2(0.565f, 0.995f - safeTopPad), 2);
            seatCountTexts[2] = MakeSeat(canvasGo.transform, "Bot 3", "B3", new Color(0.1f, 0.65f, 0.7f), new Vector2(0.885f - safeRightPad, 0.36f), new Vector2(0.995f - safeRightPad, 0.68f), 3);
            MakeHumanSeat(canvasGo.transform);

            // Table-screen corner buttons (design: gear + door, top-right).
            // Settings is red + gold to match the lobby theme (was grey-blue).
            tableSettingsButton = MakeButton(canvasGo.transform, "settings", "Settings", 120, 48, 15, new Color(0.38f, 0.09f, 0.09f));
            Place(tableSettingsButton.transform, new Vector2(0.862f - safeRightPad, 0.905f - safeTopPad), new Vector2(0.938f - safeRightPad, 0.98f - safeTopPad));
            TintButtonLabel(tableSettingsButton, new Color(1f, 0.85f, 0.4f));
            tableSettingsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenSettings(); });
            tableExitButton = MakeButton(canvasGo.transform, "exit", "Exit", 90, 48, 15, new Color(0.55f, 0.22f, 0.16f));
            Place(tableExitButton.transform, new Vector2(0.943f - safeRightPad, 0.905f - safeTopPad), new Vector2(0.995f - safeRightPad, 0.98f - safeTopPad));
            tableExitButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; EndMatchSet(); if (Game != null) Game.StopGame(); menuPanel.SetActive(true); RefreshAll(); });

            // Table badge: FUN / PRO / VIP / GOLD TABLE in the room's
            // theme colours (ApplyTableTheme sets text + colours).
            // English label, accent on dark.
            var gtb = MakePanel(canvasGo.transform, ThemeBadgeBg[0], Rounded); gtb.raycastTarget = false;
            Place(gtb.transform, new Vector2(0.845f - safeRightPad, 0.84f - safeTopPad), new Vector2(0.995f - safeRightPad, 0.895f - safeTopPad));
            var gtbText = MakeText(gtb.transform, "FUN TABLE", 20, TextAnchor.MiddleCenter);
            gtbText.fontStyle = FontStyle.Bold; gtbText.color = ThemeBadgeText[0]; gtbText.raycastTarget = false;
            Place(gtbText.transform, Vector2.zero, Vector2.one);
            goldTableBadge = gtb.gameObject; tableBadgeImg = gtb; tableBadgeText = gtbText;

            messageText = MakeText(canvasGo.transform, "", 22, TextAnchor.MiddleCenter); Place(messageText.transform, new Vector2(0.30f, 0.74f), new Vector2(0.70f, 0.84f));
            // Live match-set tally (O5): same format as Snooker / Ouk,
            // top-left of the table screen where the wood is empty
            // (top-right holds Settings / Exit, top-centre holds Bot 2's
            // seat). Hidden when no set is active; refreshed in RefreshAll.
            tienlenTallyText = MakeText(canvasGo.transform, "", 20, TextAnchor.MiddleLeft); tienlenTallyText.fontStyle = FontStyle.Bold; tienlenTallyText.color = new Color(1f, 0.85f, 0.4f);
            Place(tienlenTallyText.transform, new Vector2(0.008f, 0.905f), new Vector2(0.40f, 0.98f));
            tienlenTallyText.gameObject.SetActive(false);
            turnText = MakeText(canvasGo.transform, "", 20, TextAnchor.MiddleCenter); Place(turnText.transform, new Vector2(0.30f, 0.315f), new Vector2(0.70f, 0.375f));
            turnImg = MakePanel(canvasGo.transform, Color.white, null); turnImg.preserveAspect = true; turnImg.raycastTarget = false; Place(turnImg.transform, new Vector2(0.22f, 0.31f), new Vector2(0.78f, 0.38f)); turnImg.gameObject.SetActive(false);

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

            // Reserved banner-ad band along the bottom edge (Neang
            // 2026-12-13): y 0-0.09 stays clear — hand, Play/Pass and the
            // human seat all sit above it. No live banner is wired yet;
            // Unity Ads anchors BOTTOM_CENTER when ads go live at Play
            // Store release, and this band is where it will sit.
            var handGo = new GameObject("Hand"); handGo.transform.SetParent(canvasGo.transform, false);
            var hl = handGo.AddComponent<HorizontalLayoutGroup>(); hl.spacing = -10; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false; // hand cards keep ONE fixed size, however many are left
            Place(handGo.transform, new Vector2(0.16f, 0.095f + safeBotPad), new Vector2(0.76f, 0.325f + safeBotPad)); handArea = handGo.transform; // centred between the player seat and the buttons: the hand stays in the middle at any count

            var btnRow = new GameObject("Buttons"); btnRow.transform.SetParent(canvasGo.transform, false);
            btnRow.AddComponent<VerticalLayoutGroup>().spacing = 8;
            Place(btnRow.transform, new Vector2(0.75f, 0.095f), new Vector2(0.90f, 0.325f));
            playButton = MakeButton(btnRow.transform, "play", "Play", 150, 56, 22, new Color(0.85f, 0.6f, 0.05f));
            passButton = MakeButton(btnRow.transform, "pass", "Pass", 150, 56, 22, new Color(0.25f, 0.3f, 0.4f));
            playButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Game.HumanPlay(SelectedCards()); });
            passButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Game.HumanPass(); });

            BuildMenu(canvasGo.transform); BuildJoinTable(canvasGo.transform);
            // FINAL (team build): the two MiniGames modules, built before
            // Settings/Profile/Check-in so those panels render above them
            // when opened from inside a mini-game.
            // Each module build is isolated: if one throws, the lobby and
            // the other panels must still build (the FINAL-build boot bug
            // was a module throwing inside Build, aborting all of BuildUI
            // and leaving its panel covering the lobby).
            var oukGo = new GameObject("KhmerChess"); oukGo.transform.SetParent(canvasGo.transform, false);
            try { khmerChess = oukGo.AddComponent<TienLen.MiniGames.Ouk.OukGame>(); khmerChess.UI = this; khmerChess.Build(canvasGo.transform); }
            catch (System.Exception e) { Debug.LogError("Ouk Build failed: " + e.Message + "\n" + e.StackTrace); }
            finally { if (khmerChess != null) khmerChess.Hide(); }
            var snkGo = new GameObject("Snooker"); snkGo.transform.SetParent(canvasGo.transform, false);
            try { snooker = snkGo.AddComponent<TienLen.MiniGames.SnookerGame>(); snooker.UI = this; snooker.Build(canvasGo.transform); }
            catch (System.Exception e) { Debug.LogError("Snooker Build failed: " + e.Message + "\n" + e.StackTrace); }
            finally { if (snooker != null) snooker.Hide(); }
            BuildGameOver(canvasGo.transform); BuildSettings(canvasGo.transform); BuildProfile(canvasGo.transform); BuildCheckin(canvasGo.transform); BuildComingSoon(canvasGo.transform); BuildGetCoins(canvasGo.transform); BuildCoinShop(canvasGo.transform); BuildMiniInfo(canvasGo.transform); BuildMiniResults(canvasGo.transform); BuildConsent(canvasGo.transform); ApplyProfileVisuals(); RefreshPlayerName();
            RefreshAll();
            SetBannerVisible(true); // lobby is the first screen: banner in the bottom strip
        }

        // ---------- LOBBY (Neang's opening-screen design) ----------
        void BuildMenu(Transform parent)
        {
            menuPanel = new GameObject("MainMenu"); menuPanel.transform.SetParent(parent, false);
            // Round 8 safe area: on a real phone the status bar covers the
            // top of the screen and the nav bar covers the right edge, so
            // the top bar (title / coins / EXIT) sits underneath them.
            // Shift the top cluster down and the right buttons left.
            // On desktop/WebGL all insets are 0 and nothing moves.
            float mcw, mch; CardView.CanvasSize(out mcw, out mch);
            float msT, msR, msB, msL; CardView.SafeInsets(out msT, out msR, out msB, out msL);
            float topPad = msT / mch, rightPad = msR / mcw;
            // (The bottom bar is intentionally NOT shifted: the band above
            // it is reserved for ads, and the nav bar is on the right in
            // landscape, so the bottom inset is 0 on the reported phone.)
            // Luxury lobby: rich dark felt background (generated art),
            // re-themed per selected coin room so picking a room previews
            // its table colour right in the lobby (ApplyTableTheme swaps
            // lobby_<theme>). Falls back to the old art / wood if missing.
            var wood = ArtSprite("wood");
            var feltBg = ArtSprite("lobby_" + RoomThemes[0]);
            if (feltBg == null) feltBg = ArtSprite("lobby_bg");
            var menuBg = menuPanel.AddComponent<Image>(); menuBg.sprite = feltBg != null ? feltBg : (wood != null ? wood : BlueGradient); menuBg.color = Color.white; Place(menuPanel.transform, Vector2.zero, Vector2.one);
            lobbyBgImg = menuBg;
            // Card fan as a faded shadow in the background (Neang
            // 2026-12-13): the solid A/K/Q/J fan that sat under the title
            // is gone; the same fan now sits large and faint behind the
            // whole lobby ("put it as a shadow under the game"). Pure
            // decoration: no raycast, never blocks a tap.
            var fanShadow = new GameObject("FanShadow"); fanShadow.transform.SetParent(menuPanel.transform, false);
            fanShadow.AddComponent<RectTransform>(); // bare GameObject has no RectTransform — Place() would NRE (v11 boot bug)
            Place(fanShadow.transform, new Vector2(0.10f, 0.02f), new Vector2(0.90f, 0.86f));
            Card[] shadowCards = { new Card(Suit.Spades, 14), new Card(Suit.Spades, 13), new Card(Suit.Spades, 12), new Card(Suit.Spades, 11) };
            float[] shadowX0 = { 0.04f, 0.27f, 0.50f, 0.73f };
            float[] shadowRot = { -22f, -8f, 8f, 22f };
            for (int f = 0; f < 4; f++)
            {
                var ssp = CardView.FaceSprite(shadowCards[f]);
                if (ssp == null) continue;
                var sim = MakePanel(fanShadow.transform, new Color(1f, 1f, 1f, 0.15f), ssp); sim.preserveAspect = true; sim.raycastTarget = false;
                Place(sim.transform, new Vector2(shadowX0[f], 0.05f), new Vector2(shadowX0[f] + 0.28f, 0.95f));
                sim.GetComponent<RectTransform>().localRotation = Quaternion.Euler(0, 0, shadowRot[f]);
            }
            // Gold ornate corners framing the whole screen (Luxury look).
            AddGoldCorners(menuPanel.transform, 90f);

            // Dark wood top bar (Luxury look) with a thin gold line under it.
            var topBarSp = ArtSprite("topbar_wood");
            var topBar = MakePanel(menuPanel.transform, new Color(0.10f, 0.06f, 0.03f), topBarSp); topBar.raycastTarget = false;
            Place(topBar.transform, new Vector2(0f, 0.885f - topPad), new Vector2(1f, 1f - topPad));
            var topGold = MakePanel(menuPanel.transform, new Color(0.85f, 0.68f, 0.25f), null); topGold.raycastTarget = false;
            Place(topGold.transform, new Vector2(0f, 0.880f - topPad), new Vector2(1f, 0.885f - topPad));

            // Top bar in fixed, non-overlapping slots (canvas fractions,
            // y 0.902-0.982 less the safe-area top pad):
            //   profile 0.008-0.168 | Store 0.176-0.288 |
            //   ACCOUNT 0.298-0.420 (button owned by FirebaseServer.cs -
            //   slot reserved here, nothing of ours may enter it) |
            //   title 0.428-coins | coins / Check-in / Settings / Exit
            //   anchored from the right edge (less the nav-bar pad), so a
            //   right inset squeezes only the title, never overlaps.
            float topY0 = 0.902f - topPad, topY1 = 0.982f - topPad;
            float exitX1 = 0.99f - rightPad, exitX0 = exitX1 - 0.085f;
            float setX1 = exitX0 - 0.008f, setX0 = setX1 - 0.105f;
            float chkX1 = setX0 - 0.008f, chkX0 = chkX1 - 0.115f;
            float coinX1 = chkX0 - 0.008f, coinX0 = coinX1 - 0.12f;
            float titleX0 = 0.298f, titleX1 = coinX0 - 0.008f; // ACCOUNT button removed: title takes its slot

            // Dark name plate behind the avatar + name + level, fully
            // inside the top bar (it used to hang below it over the cards).
            var namePlate = MakePanel(menuPanel.transform, new Color(0, 0, 0, 0.45f), Rounded); namePlate.raycastTarget = false;
            Place(namePlate.transform, new Vector2(0.005f, 0.892f - topPad), new Vector2(0.171f, 0.992f - topPad));

            // Top-left: player avatar (inside the bar) + name + level badge
            var avFrame = MakePanel(menuPanel.transform, new Color(1f, 0.8f, 0.25f), Circle); Place(avFrame.transform, new Vector2(0.012f, 0.902f - topPad), new Vector2(0.062f, 0.985f - topPad));
            var avImg = MakePanel(avFrame.transform, new Color(0.15f, 0.6f, 0.3f), Circle); Place(avImg.transform, new Vector2(0.07f, 0.07f), new Vector2(0.93f, 0.93f));
            var youSp = AvatarSprite("you");
            if (youSp != null) { var im = avImg.GetComponent<Image>(); im.sprite = youSp; im.color = Color.white; im.preserveAspect = true; }
            lobbyAvatarImg = avImg.GetComponent<Image>();
            var lobbyFrame = MakePanel(menuPanel.transform, Color.white, FrameSprite("frame1")); lobbyFrame.preserveAspect = true; lobbyFrame.raycastTarget = false;
            Place(lobbyFrame.transform, new Vector2(0.009f, 0.898f - topPad), new Vector2(0.065f, 0.989f - topPad)); lobbyFrameImg = lobbyFrame;
            var profGo = new GameObject("ProfileBtn"); profGo.transform.SetParent(menuPanel.transform, false);
            var profImg = profGo.AddComponent<Image>(); profImg.color = new Color(0, 0, 0, 0);
            profileButton = profGo.AddComponent<Button>(); profileButton.targetGraphic = profImg;
            Place(profGo.transform, new Vector2(0.005f, 0.892f - topPad), new Vector2(0.171f, 0.992f - topPad));
            profileButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenProfile(); });
            lobbyNameText = MakeText(menuPanel.transform, DisplayName(), 19, TextAnchor.MiddleLeft); lobbyNameText.fontStyle = FontStyle.Bold; lobbyNameText.color = Color.white; lobbyNameText.raycastTarget = false; Place(lobbyNameText.transform, new Vector2(0.068f, 0.938f - topPad), new Vector2(0.168f, 0.982f - topPad));
            var lvPill = MakePanel(menuPanel.transform, new Color(1f, 0.8f, 0.25f), Rounded); lvPill.raycastTarget = false; Place(lvPill.transform, new Vector2(0.068f, 0.902f - topPad), new Vector2(0.128f, 0.934f - topPad));
            levelText = MakeText(lvPill.transform, "Lv 1", 14, TextAnchor.MiddleCenter); levelText.fontStyle = FontStyle.Bold; levelText.color = new Color(0.25f, 0.15f, 0f); Place(levelText.transform, Vector2.zero, Vector2.one);

            // Store (gold pill, dark label). Next slot right is ACCOUNT
            // (FirebaseServer's button, x 0.298-0.420) - left empty here.
            storeButton = MakeButton(menuPanel.transform, "store", "Store", 150, 52, 19, new Color(0.95f, 0.76f, 0.22f)); Place(storeButton.transform, new Vector2(0.176f, topY0), new Vector2(0.288f, topY1));
            TintButtonLabel(storeButton, new Color(0.35f, 0.22f, 0.0f));
            storeButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoStore(); });
            // v18 earn-only launch: No Ads purchase stub removed
            // (no IAP at launch - Play Store compliance).

            // Gold PLAY TIEN LEN title in its own slot between ACCOUNT and
            // the coins pill: stacked PLAY over TIEN LEN, never under either.
            var titlePlay = MakeLabel(menuPanel.transform, "play", "PLAY", 26, TextAnchor.MiddleCenter); SetLabelColor(titlePlay, new Color(1f, 0.85f, 0.4f)); Place(titlePlay.transform, new Vector2(titleX0, 0.94f - topPad), new Vector2(titleX1, 0.982f - topPad));
            AddTextShadow(titlePlay);
            var titleName = MakeText(menuPanel.transform, "TIEN LEN", 16, TextAnchor.MiddleCenter); titleName.fontStyle = FontStyle.Bold; titleName.color = new Color(1f, 0.85f, 0.4f); titleName.raycastTarget = false; Place(titleName.transform, new Vector2(titleX0, topY0), new Vector2(titleX1, 0.94f - topPad));
            AddTextShadow(titleName.gameObject);

            // Gold coins pill: gold pill, dark number. Tappable: opens the
            // Get Coins panel (watch ad / invite / buy).
            var coinPill = MakePanel(menuPanel.transform, new Color(0.95f, 0.76f, 0.22f), Rounded); Place(coinPill.transform, new Vector2(coinX0, topY0), new Vector2(coinX1, topY1));
            menuCoinText = MakeText(coinPill.transform, "", 21, TextAnchor.MiddleCenter); menuCoinText.fontStyle = FontStyle.Bold; menuCoinText.color = new Color(0.25f, 0.15f, 0f); Place(menuCoinText.transform, Vector2.zero, Vector2.one);
            // Set the balance right here too: if anything later in BuildUI
            // ever aborts before RefreshAll(), the pill must still show coins.
            menuCoinText.text = Lang.Tr("Coins: ", "") + FmtCoins(CoinWallet.Balance);
            if (Kh)
            {
                var chipSp2 = ArtSprite("chip");
                if (chipSp2 != null) { menuCoinChip = MakePanel(coinPill.transform, Color.white, chipSp2); menuCoinChip.preserveAspect = true; menuCoinChip.raycastTarget = false; Place(menuCoinChip.transform, new Vector2(0.05f, 0.14f), new Vector2(0.25f, 0.86f)); Place(menuCoinText.transform, new Vector2(0.26f, 0f), Vector2.one); }
            }
            coinBarButton = coinPill.gameObject.AddComponent<Button>(); coinBarButton.targetGraphic = coinPill;
            coinBarButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenGetCoins(); });
            // CHECK-IN right of the coins counter: calendar icon + label in
            // its own slot (label shrunk right of the icon, no overlap).
            checkinButton = MakeButton(menuPanel.transform, "checkin", "Check-in", 170, 52, 19, new Color(0.55f, 0.12f, 0.10f)); Place(checkinButton.transform, new Vector2(chkX0, topY0), new Vector2(chkX1, topY1));
            ShrinkButtonLabel(checkinButton, new Vector2(0.24f, 0.16f), new Vector2(0.97f, 0.84f));
            TintButtonLabel(checkinButton, new Color(1f, 0.85f, 0.4f));
            var calSp = ArtSprite("calendar");
            if (calSp != null)
            {
                // Gold disc behind the dark calendar glyph so it reads on
                // the dark-red button (the glyph art is dark brown).
                var calDisc = MakePanel(checkinButton.transform, new Color(0.95f, 0.76f, 0.22f), Circle); calDisc.raycastTarget = false; Place(calDisc.transform, new Vector2(0.025f, 0.13f), new Vector2(0.205f, 0.87f));
                var cal = MakePanel(checkinButton.transform, Color.white, calSp); cal.preserveAspect = true; cal.raycastTarget = false; Place(cal.transform, new Vector2(0.03f, 0.15f), new Vector2(0.20f, 0.85f));
            }
            checkinButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoCheckin(); });

            // Top-right: SETTINGS + red EXIT, anchored from the right edge.
            menuSettingsButton = MakeButton(menuPanel.transform, "settings", "Settings", 170, 52, 17, new Color(0.38f, 0.09f, 0.09f)); Place(menuSettingsButton.transform, new Vector2(setX0, topY0), new Vector2(setX1, topY1));
            menuSettingsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenSettings(); });
            TintButtonLabel(menuSettingsButton, new Color(1f, 0.85f, 0.4f));
            lobbyExitButton = MakeButton(menuPanel.transform, "exit", "Exit", 170, 52, 17, new Color(0.85f, 0.25f, 0.2f)); Place(lobbyExitButton.transform, new Vector2(exitX0, topY0), new Vector2(exitX1, topY1));
            lobbyExitButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Application.Quit(); });

            // Subtitle centred under the top bar. The solid card fan that
            // used to fill this space is now the faded background shadow
            // (Neang 2026-12-13); PLAY lives on the selected room card.
            var plaqueSub = MakeText(menuPanel.transform, Lang.Tr("Classic Vietnamese Card Game  -  2-4 Players", "ហ្គេមបៀរ ទៀនឡែន"), 19, TextAnchor.MiddleCenter); plaqueSub.color = new Color(1f, 0.95f, 0.8f); plaqueSub.raycastTarget = false; Place(plaqueSub.transform, new Vector2(0.28f, 0.832f - topPad), new Vector2(0.72f, 0.864f - topPad));
            AddTextShadow(plaqueSub.gameObject);
            menuMessageText = MakeText(menuPanel.transform, "", 20, TextAnchor.MiddleCenter); menuMessageText.color = new Color(1f, 0.85f, 0.4f); Place(menuMessageText.transform, new Vector2(0.24f, 0.772f - topPad), new Vector2(0.76f, 0.808f - topPad));

            BuildRoomCards(menuPanel.transform);
            BuildOnlineCard(menuPanel.transform);
            BuildMiniGames(menuPanel.transform);
            // Selected-room line between the cards (bottom 0.305) and the
            // bottom bar (top 0.25): clear of both and of the banner band.
            roomLabel = MakeText(menuPanel.transform, "", 22, TextAnchor.MiddleCenter); Place(roomLabel.transform, new Vector2(0.28f, 0.256f), new Vector2(0.72f, 0.298f));
            if (Kh) { roomLabelImg = MakePanel(menuPanel.transform, Color.white, null); roomLabelImg.preserveAspect = true; roomLabelImg.raycastTarget = false; Place(roomLabelImg.transform, new Vector2(0.24f, 0.254f), new Vector2(0.76f, 0.3f)); roomLabel.gameObject.SetActive(false); }

            // Dark bottom band with a thin gold line on top (Luxury look).
            // The whole row sits ABOVE the reserved banner band
            // (y 0-BannerReserveH): the native banner can never cover
            // Online / Missions / Tournament / Free Coins or their text.
            var botBar = MakePanel(menuPanel.transform, new Color(0.02f, 0.05f, 0.04f, 0.85f), null); botBar.raycastTarget = false;
            Place(botBar.transform, new Vector2(0f, BottomBarY0), new Vector2(1f, BottomBarY1));
            var botGold = MakePanel(menuPanel.transform, new Color(0.85f, 0.68f, 0.25f), null); botGold.raycastTarget = false;
            Place(botGold.transform, new Vector2(0f, BottomBarY1), new Vector2(1f, BottomBarY1 + 0.005f));
            // Banner strip (y 0-BannerReserveH): dark band + centred
            // placeholder text while no real banner is showing, so the
            // reserved strip is visible and its state is readable in a
            // screenshot (v13 diagnostics). The real Unity Ads banner
            // overlays BOTTOM_CENTER on top of this; the text hides itself
            // once the banner actually shows.
            var strip = MakePanel(menuPanel.transform, new Color(0f, 0f, 0f, 0.55f), null); strip.raycastTarget = false;
            Place(strip.transform, new Vector2(0f, 0f), new Vector2(1f, BannerReserveH));
            bannerStripText = MakeText(menuPanel.transform, "Ads loading...", 20, TextAnchor.MiddleCenter);
            bannerStripText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); // ASCII diagnostics
            bannerStripText.color = new Color(1f, 0.9f, 0.6f); bannerStripText.raycastTarget = false;
            Place(bannerStripText.transform, new Vector2(0.05f, 0.01f), new Vector2(0.95f, BannerReserveH - 0.01f));

            // Bottom row, all inside the band above the banner:
            // ONLINE / MISSIONS / TOURNAMENT left, disclaimer+hint centre,
            // Free Coins right. Equal button height, gaps between slots.
            float botY0 = BottomBarY0 + 0.012f, botY1 = BottomBarY1 - 0.012f;
            friendButton = MakeButton(menuPanel.transform, "online", "ONLINE", 150, 52, 18, new Color(0.04f, 0.55f, 0.45f)); Place(friendButton.transform, new Vector2(0.015f, botY0), new Vector2(0.145f, botY1));
            friendButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OnlineRoom.Open(); });
            inboxButton = MakeButton(menuPanel.transform, "missions", "MISSIONS", 150, 52, 17, new Color(0.55f, 0.30f, 0.85f)); Place(inboxButton.transform, new Vector2(0.155f, botY0), new Vector2(0.285f, botY1));
            inboxButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Progression.Open(); });
            tournamentButton = MakeButton(menuPanel.transform, "tournament", "TOURNAMENT", 160, 52, 16, new Color(0.75f, 0.45f, 0.05f)); Place(tournamentButton.transform, new Vector2(0.295f, botY0), new Vector2(0.435f, botY1));
            tournamentButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Progression.Open(); });

            // Bottom-right: Free Coins. Opens the same GET FREE COINS
            // panel as the top coins bar (Watch Ad +5,000 / Invite /
            // Buy) — it used to fire WatchAdForCoins() directly, which
            // is a silent no-op where no ad is ready (WebGL), so the
            // bar looked dead and no panel ever opened. Label shrunk to
            // the left so the +5,000 amount never overlaps it.
            freeCoinsLobbyButton = MakeButton(menuPanel.transform, "freecoins", "Free Coins", 200, 52, 17, new Color(0.1f, 0.55f, 0.3f)); Place(freeCoinsLobbyButton.transform, new Vector2(0.705f, botY0), new Vector2(0.985f, botY1));
            ShrinkButtonLabel(freeCoinsLobbyButton, new Vector2(0.04f, 0.16f), new Vector2(0.68f, 0.84f));
            var freeAmt = MakeText(freeCoinsLobbyButton.transform, "+5,000", 21, TextAnchor.MiddleCenter); freeAmt.fontStyle = FontStyle.Bold; freeAmt.color = new Color(1f, 0.85f, 0.4f); freeAmt.raycastTarget = false; Place(freeAmt.transform, new Vector2(0.70f, 0.05f), new Vector2(0.98f, 0.95f));
            freeCoinsLobbyButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenGetCoins(); });

            // Centre of the bottom band: v18 virtual-coins disclaimer over
            // the hint, both fully above the banner band.
            var disclaimer = MakeText(menuPanel.transform, Lang.Tr("Virtual coins only. Coins have no real-money value and cannot be exchanged.", "កាក់និម្មិតតែប៉ុណ្ណោះ។ កាក់គ្មានតម្លៃជាលុយពិត ហើយប្តូរមិនបាន។"), 14, TextAnchor.MiddleCenter);
            disclaimer.color = new Color(1f, 0.9f, 0.6f); disclaimer.raycastTarget = false;
            Place(disclaimer.transform, new Vector2(0.445f, BottomBarY0 + 0.042f), new Vector2(0.695f, BottomBarY1 - 0.004f));
            var hint = MakeLabel(menuPanel.transform, "hint", "How to play: pick a room, tap PLAY, then Quick play", 15, TextAnchor.MiddleCenter);
            if (hint.GetComponent<Text>() != null) hint.GetComponent<Text>().fontStyle = FontStyle.Normal;
            Place(hint.transform, new Vector2(0.445f, BottomBarY0 + 0.006f), new Vector2(0.695f, BottomBarY0 + 0.042f));

            selectedRoom = 0; GameManager.SetRoom(RoomNames[0], RoomEntries[0], RoomWins[0]); RefreshRoomUI();
        }

        // One lobby card's shared skeleton, identical on all 6 cards so
        // the row reads as one set (same slots, same PLAY position):
        //   name 0.915-0.995 (tall band, big title) | entry pill
        //   0.790-0.875 (big entry text; clear gap under the title
        //   so the pill never covers it, Neang 2026-12-21) |
        //   win/lose pill 0.690-0.765 (+win green / -lose pink) |
        //   art 0.36-0.675 | PLAY 0.055-0.215.
        // Returns the PLAY button; the caller wires its click. Khmer
        // labels stay label pictures (entry / play) with preserveAspect,
        // so they are never stretched.
        Button BuildLobbyCardShell(Image card, GameObject nameLabel, string entryText, string winText, string loseText)
        {
            Place(nameLabel.transform, new Vector2(0.02f, 0.915f), new Vector2(0.98f, 0.995f));
            nameLabel.transform.SetAsLastSibling(); // title always on top
            var entryPill = MakePanel(card.transform, new Color(0f, 0f, 0f, 0.35f), Rounded); entryPill.raycastTarget = false;
            Place(entryPill.transform, new Vector2(0.04f, 0.790f), new Vector2(0.96f, 0.875f));
            if (Kh)
            {
                var el = MakeLabel(entryPill.transform, "entry", "Entry", 25, TextAnchor.MiddleCenter); Place(el.transform, new Vector2(0.02f, 0.04f), new Vector2(0.36f, 0.96f));
                // LEGEND entry "1,000,000" must fit whole on the card:
                // wider number slot + best-fit shrink instead of clipping.
                var num = MakeText(entryPill.transform, entryText, 26, TextAnchor.MiddleLeft); num.fontStyle = FontStyle.Bold; num.color = new Color(1f, 0.85f, 0.4f);
                num.resizeTextForBestFit = true; num.resizeTextMinSize = 14; num.resizeTextMaxSize = 26;
                num.horizontalOverflow = HorizontalWrapMode.Overflow; num.verticalOverflow = VerticalWrapMode.Overflow;
                Place(num.transform, new Vector2(0.38f, 0f), new Vector2(0.99f, 1f));
            }
            else { var en = MakeText(entryPill.transform, Lang.Tr("Entry ") + entryText, 25, TextAnchor.MiddleCenter); en.fontStyle = FontStyle.Bold; en.color = new Color(1f, 0.85f, 0.4f); en.resizeTextForBestFit = true; en.resizeTextMinSize = 13; en.resizeTextMaxSize = 25; en.horizontalOverflow = HorizontalWrapMode.Overflow; Place(en.transform, new Vector2(0.01f, 0f), new Vector2(0.99f, 1f)); }
            var wlPill = MakePanel(card.transform, new Color(0f, 0f, 0f, 0.35f), Rounded); wlPill.raycastTarget = false;
            Place(wlPill.transform, new Vector2(0.04f, 0.690f), new Vector2(0.96f, 0.765f));
            var win = MakeText(wlPill.transform, winText, 20, TextAnchor.MiddleCenter); win.fontStyle = FontStyle.Bold; win.color = new Color(0.55f, 1f, 0.65f); Place(win.transform, new Vector2(0.02f, 0.5f), new Vector2(0.98f, 1f));
            var lose = MakeText(wlPill.transform, loseText, 20, TextAnchor.MiddleCenter); lose.fontStyle = FontStyle.Bold; lose.color = new Color(1f, 0.62f, 0.58f); Place(lose.transform, new Vector2(0.02f, 0f), new Vector2(0.98f, 0.5f));
            var play = MakeButton(card.transform, "play", "PLAY", 190, 64, 24, new Color(0.95f, 0.65f, 0.05f));
            Place(play.transform, new Vector2(0.09f, 0.055f), new Vector2(0.91f, 0.215f));
            nameLabel.transform.SetAsLastSibling(); // title never buried
            return play;
        }

        // Room CARDS: slots 0-3 of the one-row lobby; mini-games share
        // the row in slots 4-5, all 6 the same size. Each card shows
        // name, entry, win/lose, two card faces, a chip and its OWN
        // PLAY button (tapping PLAY selects that room and opens the
        // join panel; tapping the card body only selects). 4 rooms
        // (1K / 10K / 100K / 1M), win = 3x entry, loss = -entry.
        void BuildRoomCards(Transform parent)
        {
            int n = RoomNames.Length;
            roomButtons = new Button[n]; roomPlayButtons = new Button[n]; roomCardImages = new Image[n]; roomRimImages = new Image[n];
            var chipSp = ArtSprite("chip");
            for (int i = 0; i < n; i++)
            {
                float x0 = LobbyRowX0 + i * LobbySlotStep;
                // Themed rim in the room's table-trim colour, just larger
                // than the card (green/blue/purple/gold per room; the
                // selected room's rim burns full-bright, RefreshRoomUI).
                var rim = MakePanel(parent, ThemeTrim[i], Rounded); rim.raycastTarget = false;
                Place(rim.transform, new Vector2(x0 - 0.004f, LobbyRowY0 - 0.004f), new Vector2(x0 + LobbyCardW + 0.004f, LobbyRowY1 + 0.004f));
                roomRimImages[i] = rim;
                var cardImg = MakePanel(parent, ThemeCardUnsel[i], Rounded);
                Place(cardImg.transform, new Vector2(x0, LobbyRowY0), new Vector2(x0 + LobbyCardW, LobbyRowY1));
                roomCardImages[i] = cardImg;
                var btn = cardImg.gameObject.AddComponent<Button>(); btn.targetGraphic = cardImg;
                int idx = i;
                btn.onClick.AddListener(() => { SoundManager.Click(); if (Time.time - lastManualTap < 0.5f) return; SelectRoom(idx); });
                roomButtons[i] = btn;

                var nm = MakeText(cardImg.transform, RoomNames[i].ToUpperInvariant(), 30, TextAnchor.MiddleCenter);
                // Room names are Latin in every language (FUN/PRO/VIP/
                // LEGEND). They vanished in Khmer mode (Neang screenshot
                // 2026-12-21): no label picture exists for them outside
                // English and the Khmer font path hid them. Render as
                // plain Latin text, no label overlay, always visible.
                var lo = nm.GetComponent<LabelOverlay>(); if (lo != null) Destroy(lo);
                nm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                nm.text = RoomNames[i].ToUpperInvariant();
                nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                nm.verticalOverflow = VerticalWrapMode.Overflow;
                nm.fontStyle = FontStyle.Bold; nm.color = ThemeBadgeText[i]; AddTextShadow(nm.gameObject);
                var play = BuildLobbyCardShell(cardImg, nm.gameObject, FmtCoins(RoomEntries[i]),
                    "+" + FmtCoins(RoomWins[i]), "-" + FmtCoins(RoomEntries[i]));
                play.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SelectRoom(idx); OpenJoinTable(); });
                roomPlayButtons[i] = play;
                Card[] faces = { new Card(RoomFaceSuitA[i], RoomFaceStrengths[i]), new Card(RoomFaceSuitB[i], RoomFaceStrengths[i]) };
                for (int f = 0; f < 2; f++)
                {
                    var fsp = CardView.FaceSprite(faces[f]);
                    if (fsp != null)
                    {
                        var fim = MakePanel(cardImg.transform, Color.white, fsp); fim.preserveAspect = true; fim.raycastTarget = false;
                        Place(fim.transform, f == 0 ? new Vector2(0.05f, 0.36f) : new Vector2(0.51f, 0.36f), f == 0 ? new Vector2(0.49f, 0.675f) : new Vector2(0.95f, 0.675f));
                    }
                }
                if (chipSp != null)
                {
                    var cim = MakePanel(cardImg.transform, Color.white, chipSp); cim.preserveAspect = true; cim.raycastTarget = false;
                    Place(cim.transform, new Vector2(0.36f, 0.27f), new Vector2(0.64f, 0.39f));
                }
                AddGoldCorners(cardImg.transform, 38f);
            }
        }

        // Gold ornate corner flourishes (Luxury lobby): one corner sprite
        // (drawn for the top-left corner) rotated to all four corners of
        // the parent rect. No-op when the art is missing.
        private void AddGoldCorners(Transform parent, float size)
        {
            var sp = ArtSprite("corner_gold");
            if (sp == null) return;
            Vector2[] anchors = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
            float[] rots = { 0f, -90f, 180f, 90f };
            for (int i = 0; i < 4; i++)
            {
                var im = MakePanel(parent, Color.white, sp);
                im.preserveAspect = true; im.raycastTarget = false;
                var rt = im.GetComponent<RectTransform>();
                rt.anchorMin = anchors[i]; rt.anchorMax = anchors[i];
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = Vector2.zero;
                rt.localRotation = Quaternion.Euler(0, 0, rots[i]);
            }
        }

        // ---------- MINI-GAMES in the lobby row ----------
        // Khmer Chess + Snooker sit in slots 4-5 of the SAME row as the
        // Tien Len room cards, same size and same skeleton (name, entry
        // 0, +5,000 / -5,000, icon, PLAY). PLAY opens that module's own
        // info panel first (how-to + PLAY); PLAY there starts the game.
        // Online real-people room card (slot 4): entry 10K, premium
        // red/gold. PLAY opens existing Firebase OnlineRoom.
        void BuildOnlineCard(Transform parent)
        {
            float x0 = LobbyRowX0 + RoomNames.Length * LobbySlotStep;
            var rim = MakePanel(parent, new Color(0.95f, 0.76f, 0.22f), Rounded); rim.raycastTarget = false;
            Place(rim.transform, new Vector2(x0 - 0.004f, LobbyRowY0 - 0.004f), new Vector2(x0 + LobbyCardW + 0.004f, LobbyRowY1 + 0.004f));
            var card = MakePanel(parent, new Color(0.35f, 0.05f, 0.08f), Rounded);
            Place(card.transform, new Vector2(x0, LobbyRowY0), new Vector2(x0 + LobbyCardW, LobbyRowY1));
            var nm = MakeLabel(card.transform, "online", "ONLINE", 28, TextAnchor.MiddleCenter);
            SetLabelColor(nm, new Color(1f, 0.84f, 0.30f));
            var play = BuildLobbyCardShell(card, nm, "10,000", "+30,000", "-10,000");
            play.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OnlineRoom.Open(); });
            var sp = ArtSprite("login_bg");
            if (sp != null) { var im = MakePanel(card.transform, Color.white, sp); im.preserveAspect = true; im.raycastTarget = false; Place(im.transform, new Vector2(0.04f, 0.30f), new Vector2(0.96f, 0.675f)); }
            AddGoldCorners(card.transform, 38f);
        }
        void BuildMiniGames(Transform parent)
        {
            miniButtons = new Button[2]; miniPlayButtons = new Button[2];
            string[] en = { "Khmer Chess", "Snooker" };
            string[] keys = { "ouk", "snooker" };
            Color[] faces = { new Color(0.38f, 0.10f, 0.12f), new Color(0.04f, 0.34f, 0.18f) }; // Ouk maroon / Snooker felt green
            for (int i = 0; i < 2; i++)
            {
                float x0 = LobbyRowX0 + (RoomNames.Length + 1 + i) * LobbySlotStep; // +1 Online card
                var rim = MakePanel(parent, new Color(0.95f, 0.75f, 0.2f), Rounded); rim.raycastTarget = false;
                Place(rim.transform, new Vector2(x0 - 0.004f, LobbyRowY0 - 0.004f), new Vector2(x0 + LobbyCardW + 0.004f, LobbyRowY1 + 0.004f));
                var card = MakePanel(parent, faces[i], Rounded);
                Place(card.transform, new Vector2(x0, LobbyRowY0), new Vector2(x0 + LobbyCardW, LobbyRowY1));
                var nm = MakeLabel(card.transform, keys[i], en[i], 28, TextAnchor.MiddleCenter);
                SetLabelColor(nm, new Color(1f, 0.85f, 0.4f));
                var play = BuildLobbyCardShell(card, nm, "0", "+5,000", "-5,000");
                int idx = i;
                play.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenMiniGame(idx); });
                miniPlayButtons[i] = play;
                string icon = i == 0 ? "icon_ouk" : "icon_snooker";
                var sp = LoadSprite("MiniGames", icon);
                if (sp != null) { var im = MakePanel(card.transform, Color.white, sp); im.preserveAspect = true; im.raycastTarget = false; Place(im.transform, new Vector2(0.08f, 0.30f), new Vector2(0.92f, 0.675f)); }
                var btn = card.gameObject.AddComponent<Button>(); btn.targetGraphic = card;
                btn.onClick.AddListener(() => { SoundManager.Click(); if (Time.time - lastManualTap < 0.5f) return; OpenMiniGame(idx); });
                miniButtons[i] = btn;
                AddGoldCorners(card.transform, 38f);
            }
        }
        void OpenMiniGame(int i)
        {
            // Tapping a mini-game card opens that module's own info panel
            // first (how-to + PLAY); PLAY there starts the game. Snooker
            // shows its info panel from inside Show() on first open.
            lastMiniGame = i;
            if (i == 0) { if (khmerChess != null) khmerChess.ShowInfo(); }
            else { if (snooker != null) snooker.Show(); }
            RefreshBannerGate(); // info panel open: banner blocked
        }
        // Banner gate (v16, Neang 2026-12-13). One decision point for
        // every screen; AdManager enforces it in ShowBanner and in
        // every load/show callback and retry, so a banner that
        // finishes loading after a screen change cannot pop up over
        // a blocked screen. Allowed: lobby, check-in panel, free
        // coins panel, Tien Len table, Snooker. Blocked: Ouk, the
        // Online room overlay (PLAY/PASS sit in the banner band),
        // the Progression overlay, the pre-Ouk/pre-Snooker info
        // panels, Settings (native banner
        // always renders over Unity UI, so hiding is the only way to
        // put Settings above ads), and other full panels not in the
        // allowed list. RefreshBannerGate runs every frame from
        // Update, so direct panel SetActive paths are covered too.
        bool BannerAllowedOnCurrentScreen()
        {
            if (OnlineRoom.IsOpen) return false;
            if (Progression.IsOpen) return false;
            if (consentPanel != null && consentPanel.activeSelf) return false;
            if (settingsPanel != null && settingsPanel.activeSelf) return false;
            if (miniInfoPanel != null && miniInfoPanel.activeSelf) return false;
            if (khmerChess != null && khmerChess.IsInfoOpen) return false;
            if (snooker != null && (snooker.IsInfoOpen || snooker.IsHowToOpen)) return false;
            if (profilePanel != null && profilePanel.activeSelf) return false;
            if (coinShopPanel != null && coinShopPanel.activeSelf) return false;
            if (comingSoonPanel != null && comingSoonPanel.activeSelf) return false;
            if (joinPanel != null && joinPanel.activeSelf) return false;
            if (getCoinsPanel != null && getCoinsPanel.activeSelf) return true;
            if (checkinPanel != null && checkinPanel.activeSelf) return true;
            if (khmerChess != null && khmerChess.IsOpen) return false;
            if (snooker != null && snooker.IsOpen) return true;
            return true; // lobby or Tien Len table
        }
        public void RefreshBannerGate()
        {
            if (AdManager.Instance == null) return;
            AdManager.Instance.SetBannerAllowed(BannerAllowedOnCurrentScreen());
        }
        // Legacy call sites: "show" now means "re-evaluate the gate"
        // (never force a banner over a blocked screen); "hide" blocks
        // immediately until the next gate refresh.
        public void SetBannerVisible(bool show)
        {
            if (AdManager.Instance == null) return;
            if (show) RefreshBannerGate();
            else AdManager.Instance.SetBannerAllowed(false);
        }
        void OpenKhmerChess()
        {
            if (khmerChess == null) return;
            menuPanel.SetActive(false);
            khmerChess.Show();
            RefreshBannerGate();
        }
        void OpenSnooker()
        {
            if (snooker == null) return;
            menuPanel.SetActive(false);
            snooker.Show();
            RefreshBannerGate();
        }
        // Called by a mini-game EXIT button and by the mini-game Settings gear.
        public void ReturnToLobby()
        {
            EndMatchSet(); // going back to the lobby abandons the set
            if (khmerChess != null) khmerChess.Hide();
            if (snooker != null) snooker.Hide();
            if (menuPanel != null) menuPanel.SetActive(true);
            RefreshBannerGate();
            RefreshAll();
        }
        public void OpenSettings()
        {
            if (settingsPanel != null) { settingsPanel.SetActive(true); RefreshSettingsTexts(); }
            RefreshBannerGate(); // Settings above ads: banner hidden while open
        }
        public void CloseSettings()
        {
            if (settingsPanel != null) settingsPanel.SetActive(false);
            RefreshBannerGate(); // restore banner if the screen below allows it
        }
        // Tint a button's caption gold (label picture in Khmer mode, text in English).
        // NEVER tint the button's own background Image: buttons are built
        // with CardView's RoundedSprite, which is a DIFFERENT object from
        // UIManager.Rounded, so the old sprite check let the background
        // through — the gold Store button turned dark brown and the red
        // Check-in / Settings buttons turned gold, with the label tinted
        // the same colour as the background, so no label was readable.
        void TintButtonLabel(Button b, Color c)
        {
            if (b == null) return;
            var bg = b.GetComponent<Image>();
            foreach (var im in b.GetComponentsInChildren<Image>())
            {
                if (im == bg) continue;
                if (im.sprite != null && im.sprite != Rounded && im.sprite != Circle) im.color = c;
            }
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = c;
        }

        // ---------- V21: "coming soon" panel for Khmer Chess ----------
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
        // v18 programmatic gold-style icons for the Get Coins buttons
        // (Neang asked for clear icons): play triangle in a gold ring
        // for Watch Ads, two gold people for Invite Friends. Drawn
        // from the Circle sprite + a generated triangle sprite, so
        // no new art assets are needed.
        private static Sprite triangleSprite;
        static Sprite TriangleSprite()
        {
            if (triangleSprite != null) return triangleSprite;
            int w = 64, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // right-pointing triangle, centred
                    float fx = x / (float)w, fy = y / (float)h;
                    bool inside = fx > 0.18f && fx < 0.88f && fy > 0.5f - (0.88f - fx) * 0.55f && fy < 0.5f + (0.88f - fx) * 0.55f;
                    px[y * w + x] = inside ? Color.white : new Color(0, 0, 0, 0);
                }
            tex.SetPixels(px); tex.Apply();
            triangleSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            return triangleSprite;
        }
        void AddWatchIcon(Button b)
        {
            Color gold = new Color(1f, 0.85f, 0.4f);
            var ring = MakePanel(b.transform, gold, Circle); ring.preserveAspect = true; ring.raycastTarget = false;
            Place(ring.transform, new Vector2(0.30f, 0.66f), new Vector2(0.70f, 0.98f));
            var inner = MakePanel(b.transform, new Color(0.30f, 0.15f, 0.55f), Circle); inner.preserveAspect = true; inner.raycastTarget = false;
            Place(inner.transform, new Vector2(0.335f, 0.69f), new Vector2(0.665f, 0.95f));
            var tri = MakePanel(b.transform, Color.white, TriangleSprite()); tri.preserveAspect = true; tri.raycastTarget = false;
            Place(tri.transform, new Vector2(0.42f, 0.735f), new Vector2(0.60f, 0.905f));
        }
        void AddInviteIcon(Button b)
        {
            Color gold = new Color(1f, 0.85f, 0.4f);
            // back person (smaller, right) + front person (left)
            var head2 = MakePanel(b.transform, gold, Circle); head2.preserveAspect = true; head2.raycastTarget = false;
            Place(head2.transform, new Vector2(0.52f, 0.80f), new Vector2(0.68f, 0.96f));
            var body2 = MakePanel(b.transform, gold, Circle); body2.preserveAspect = true; body2.raycastTarget = false;
            Place(body2.transform, new Vector2(0.50f, 0.62f), new Vector2(0.72f, 0.84f));
            var head1 = MakePanel(b.transform, Color.white, Circle); head1.preserveAspect = true; head1.raycastTarget = false;
            Place(head1.transform, new Vector2(0.30f, 0.79f), new Vector2(0.50f, 0.99f));
            var body1 = MakePanel(b.transform, Color.white, Circle); body1.preserveAspect = true; body1.raycastTarget = false;
            Place(body1.transform, new Vector2(0.26f, 0.58f), new Vector2(0.54f, 0.86f));
        }

        void BuildGetCoins(Transform parent)
        {
            getCoinsPanel = new GameObject("GetCoins"); getCoinsPanel.transform.SetParent(parent, false);
            var rim = getCoinsPanel.AddComponent<Image>(); rim.sprite = Rounded; rim.color = new Color(0.85f, 0.68f, 0.25f); rim.type = Image.Type.Sliced;
            Place(getCoinsPanel.transform, new Vector2(0.19f, 0.10f), new Vector2(0.81f, 0.90f));
            var bg = MakePanel(getCoinsPanel.transform, new Color(0.32f, 0.07f, 0.08f), Rounded); Place(bg.transform, new Vector2(0.015f, 0.02f), new Vector2(0.985f, 0.98f));
            Color gold = new Color(1f, 0.85f, 0.4f);
            var title = MakeLabel(getCoinsPanel.transform, "getcoins", "GET FREE COINS", 34, TextAnchor.MiddleCenter); SetLabelColor(title, gold);
            Place(title.transform, new Vector2(0.10f, 0.84f), new Vector2(0.90f, 0.95f));
            var pill = MakePanel(getCoinsPanel.transform, new Color(0.95f, 0.76f, 0.22f), Rounded); Place(pill.transform, new Vector2(0.30f, 0.735f), new Vector2(0.70f, 0.815f));
            getCoinsBalanceText = MakeText(pill.transform, "", 20, TextAnchor.MiddleCenter); getCoinsBalanceText.fontStyle = FontStyle.Bold; getCoinsBalanceText.color = new Color(0.25f, 0.15f, 0f); Place(getCoinsBalanceText.transform, Vector2.zero, Vector2.one);
            getCoinsStatusText = MakeText(getCoinsPanel.transform, "", 16, TextAnchor.MiddleCenter); getCoinsStatusText.color = gold; Place(getCoinsStatusText.transform, new Vector2(0.05f, 0.265f), new Vector2(0.95f, 0.335f));

            // v18 earn-only: two balanced buttons (Buy removed).
            panelWatchAdButton = MakeButton(getCoinsPanel.transform, "watchad", "Watch Ad", 300, 64, 22, new Color(0.45f, 0.25f, 0.75f));
            Place(panelWatchAdButton.transform, new Vector2(0.05f, 0.36f), new Vector2(0.475f, 0.70f));
            ShrinkButtonLabel(panelWatchAdButton, new Vector2(0.08f, 0.34f), new Vector2(0.92f, 0.62f));
            AddWatchIcon(panelWatchAdButton);
            var waAmt = MakeText(panelWatchAdButton.transform, "+5,000 coins", 20, TextAnchor.MiddleCenter); waAmt.fontStyle = FontStyle.Bold; waAmt.color = Color.white; Place(waAmt.transform, new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.32f));
            panelWatchAdButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; WatchAdForCoins(); });

            panelInviteButton = MakeButton(getCoinsPanel.transform, "invite", "Invite Friends", 300, 64, 22, new Color(0.10f, 0.55f, 0.30f));
            Place(panelInviteButton.transform, new Vector2(0.525f, 0.36f), new Vector2(0.95f, 0.70f));
            ShrinkButtonLabel(panelInviteButton, new Vector2(0.08f, 0.34f), new Vector2(0.92f, 0.62f));
            AddInviteIcon(panelInviteButton);
            var inAmt = MakeText(panelInviteButton.transform, "+10,000 / friend", 20, TextAnchor.MiddleCenter); inAmt.fontStyle = FontStyle.Bold; inAmt.color = Color.white; Place(inAmt.transform, new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.32f));
            panelInviteButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; ShareInviteLink(); });

            // v18: Buy removed (earn-only launch, no IAP).

            // "Rewards stack" line sits above the reserved ad band: the
            // panel bottom (y 0.025-0.175) is kept clear for a banner ad
            // (Neang 2026-12-13). No live banner is wired yet — Unity Ads
            // banners anchor to screen edges, so placement is decided at
            // Play Store release; this band is the reserved space.
            var foot = MakeText(getCoinsPanel.transform, "Rewards stack  -  No purchase required for ad & invite", 14, TextAnchor.MiddleCenter); foot.color = new Color(0.75f, 0.85f, 0.75f); Place(foot.transform, new Vector2(0.05f, 0.195f), new Vector2(0.95f, 0.255f));
            getCoinsCloseButton = MakeButton(getCoinsPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(getCoinsCloseButton.transform, new Vector2(0.90f, 0.86f), new Vector2(0.97f, 0.96f));
            getCoinsCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CloseGetCoins(); });
            var xT = getCoinsCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            getCoinsPanel.SetActive(false);
        }

        // ---------- V21: SHOP panel (shared by lobby + mini-games) ----------
        // Coin packages (100K/500K/1M/5M — real-money IAP is a later step, so
        // tapping one says so honestly) + avatar frames and card decks that
        // are bought WITH coins. Frame 1 and the Classic deck are free;
        // other frames cost 25,000 coins, the Cartoon deck 75,000.
        // Buying also selects the item. Locked items in Profile/Settings
        // open this shop instead of switching.
        void BuildCoinShop(Transform parent)
        {
            coinShopPanel = new GameObject("CoinShop"); coinShopPanel.transform.SetParent(parent, false);
            var rim = coinShopPanel.AddComponent<Image>(); rim.sprite = Rounded; rim.color = new Color(0.85f, 0.68f, 0.25f); rim.type = Image.Type.Sliced;
            Place(coinShopPanel.transform, new Vector2(0.08f, 0.03f), new Vector2(0.92f, 0.97f));
            var bg = MakePanel(coinShopPanel.transform, new Color(0.32f, 0.07f, 0.08f), Rounded); Place(bg.transform, new Vector2(0.015f, 0.02f), new Vector2(0.985f, 0.98f));
            Color gold = new Color(1f, 0.85f, 0.4f);
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            var title = MakeLabel(coinShopPanel.transform, "store", "SHOP", 36, TextAnchor.MiddleCenter); SetLabelColor(title, gold);
            Place(title.transform, new Vector2(0.30f, 0.90f), new Vector2(0.70f, 0.97f));
            shopCloseButton = MakeButton(coinShopPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(shopCloseButton.transform, new Vector2(0.94f, 0.90f), new Vector2(0.985f, 0.96f));
            shopCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CloseCoinShop(); });
            var xT = shopCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            var pill = MakePanel(coinShopPanel.transform, new Color(0.95f, 0.76f, 0.22f), Rounded); Place(pill.transform, new Vector2(0.30f, 0.835f), new Vector2(0.70f, 0.885f));
            shopBalanceText = MakeText(pill.transform, "", 20, TextAnchor.MiddleCenter); shopBalanceText.fontStyle = FontStyle.Bold; shopBalanceText.color = new Color(0.25f, 0.15f, 0f); Place(shopBalanceText.transform, Vector2.zero, Vector2.one);

            // v18 earn-only launch: coin packages (real-money IAP)
            // removed - coins are earned free only. Frames/decks
            // below are bought WITH earned coins, which is fine.
            var earnNote = MakeText(coinShopPanel.transform, Lang.Tr("Coins are earned free: play, check in, watch ads, invite friends.", "កាក់រកបានឥតគិតថ្លៃ៖ លេង ទទួលរង្វាន់ប្រចាំថ្ងៃ មើលពាណិជ្ជកម្ម អញ្ជើញមិត្តភក្តិ។"), 19, TextAnchor.MiddleCenter);
            earnNote.fontStyle = FontStyle.Bold; earnNote.color = gold; earnNote.raycastTarget = false;
            Place(earnNote.transform, new Vector2(0.06f, 0.765f), new Vector2(0.94f, 0.825f));
            var shopDisclaimer = MakeText(coinShopPanel.transform, Lang.Tr("Virtual coins only. Coins have no real-money value and cannot be exchanged.", "កាក់និម្មិតតែប៉ុណ្ណោះ។ កាក់គ្មានតម្លៃជាលុយពិត ហើយប្តូរមិនបាន។"), 15, TextAnchor.MiddleCenter);
            shopDisclaimer.color = new Color(1f, 0.9f, 0.6f); shopDisclaimer.raycastTarget = false;
            Place(shopDisclaimer.transform, new Vector2(0.06f, 0.715f), new Vector2(0.94f, 0.76f));

            // Avatar frames for coins (frame 1 free, others 25,000).
            var frTitle = MakeLabel(coinShopPanel.transform, "frame", "Frames", 24, TextAnchor.MiddleLeft); SetLabelColor(frTitle, gold); Place(frTitle.transform, new Vector2(0.06f, 0.645f), new Vector2(0.30f, 0.695f));
            for (int i = 0; i < 9; i++)
            {
                int idx = i;
                float x0 = 0.06f + i * 0.10f;
                var item = new GameObject("ShopFrame" + i); item.transform.SetParent(coinShopPanel.transform, false);
                var ring = item.AddComponent<Image>(); ring.sprite = Rounded; ring.type = Image.Type.Sliced; ring.color = new Color(0.95f, 0.65f, 0.05f); ring.raycastTarget = false;
                Place(item.transform, new Vector2(x0, 0.475f), new Vector2(x0 + 0.088f, 0.635f));
                shopFrameRings[i] = ring;
                var av = MakePanel(item.transform, Color.white, AvatarSprite(AvatarNames[PlayerPrefs.GetInt("tienlen_avatar", 0)])); av.preserveAspect = true; Place(av.transform, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
                shopFrameAvatars[i] = av;
                var fr = MakePanel(item.transform, Color.white, FrameSprite("frame" + (i + 1))); fr.preserveAspect = true; fr.raycastTarget = false; Place(fr.transform, Vector2.zero, Vector2.one);
                var btn = item.AddComponent<Button>(); btn.targetGraphic = av; shopFrameButtons[i] = btn;
                btn.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; BuyFrame(idx); });
                var pr = MakeText(coinShopPanel.transform, "", 14, TextAnchor.MiddleCenter); pr.fontStyle = FontStyle.Bold; Place(pr.transform, new Vector2(x0, 0.43f), new Vector2(x0 + 0.088f, 0.47f));
                shopFramePriceTexts[i] = pr;
            }

            // Card decks for coins (Classic free, Cartoon 75,000).
            var dkTitle = MakeLabel(coinShopPanel.transform, "cardtype", "Choose card type", 24, TextAnchor.MiddleLeft); SetLabelColor(dkTitle, gold); Place(dkTitle.transform, new Vector2(0.06f, 0.355f), new Vector2(0.45f, 0.405f));
            string[] deckKeys = { "cardpic", "cardsimple" };
            string[] deckEn = { "Classic", "Cartoon" };
            for (int d = 0; d < 2; d++)
            {
                int dd = d;
                float x0 = d == 0 ? 0.06f : 0.52f;
                var db = MakeButton(coinShopPanel.transform, deckKeys[d], deckEn[d], 300, 64, 20, new Color(0.10f, 0.35f, 0.32f));
                Place(db.transform, new Vector2(x0, 0.115f), new Vector2(x0 + 0.42f, 0.34f));
                ShrinkButtonLabel(db, new Vector2(0.05f, 0.68f), new Vector2(0.95f, 0.95f));
                Card[] fan = { new Card(Suit.Spades, 14), new Card(Suit.Hearts, 13), new Card(Suit.Diamonds, 12) };
                float[] fx = { 0.26f, 0.44f, 0.62f }; float[] fr2 = { -14f, 0f, 14f };
                for (int f = 0; f < 3; f++)
                {
                    var fsp = DeckFace(d, fan[f]);
                    if (fsp == null) continue;
                    var fim = MakePanel(db.transform, Color.white, fsp); fim.preserveAspect = true; fim.raycastTarget = false;
                    Place(fim.transform, new Vector2(fx[f], 0.30f), new Vector2(fx[f] + 0.12f, 0.65f));
                    fim.GetComponent<RectTransform>().localRotation = Quaternion.Euler(0, 0, fr2[f]);
                }
                var pr = MakeText(db.transform, "", 16, TextAnchor.MiddleCenter); pr.fontStyle = FontStyle.Bold; pr.color = gold; Place(pr.transform, new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.28f));
                shopDeckPriceTexts[d] = pr;
                shopDeckButtons[d] = db;
                db.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; BuyDeck(dd); });
            }

            shopStatusText = MakeText(coinShopPanel.transform, "", 16, TextAnchor.MiddleCenter); shopStatusText.color = gold; Place(shopStatusText.transform, new Vector2(0.30f, 0.015f), new Vector2(0.94f, 0.07f));
            shopBackButton = MakeButton(coinShopPanel.transform, "BACK", 150, 52, 18, new Color(0.05f, 0.55f, 0.5f));
            Place(shopBackButton.transform, new Vector2(0.06f, 0.015f), new Vector2(0.26f, 0.07f));
            shopBackButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CloseCoinShop(); });
            coinShopPanel.SetActive(false);
        }

        // ---------- SHOP: ownership (bitmasks) + buying with coins ----------
        // Frames owned: bit i = frame i (bit 0 = frame 1, free). Decks owned:
        // bit 0 = Classic (free), bit 1 = Cartoon. On first use, whatever
        // frame/deck the player already has selected is granted as owned,
        // so nobody loses what they already use.
        bool IsFrameOwned(int i)
        {
            if (!PlayerPrefs.HasKey("tienlen_frames_owned"))
                PlayerPrefs.SetInt("tienlen_frames_owned", 1 | (1 << Mathf.Clamp(PlayerPrefs.GetInt("tienlen_frame", 0), 0, 8)));
            return (PlayerPrefs.GetInt("tienlen_frames_owned", 1) & (1 << i)) != 0;
        }
        void SetFrameOwned(int i) { PlayerPrefs.SetInt("tienlen_frames_owned", PlayerPrefs.GetInt("tienlen_frames_owned", 1) | (1 << i)); PlayerPrefs.Save(); }
        bool IsDeckOwned(int d)
        {
            if (!PlayerPrefs.HasKey("tienlen_decks_owned"))
                PlayerPrefs.SetInt("tienlen_decks_owned", 1 | (1 << Mathf.Clamp(PlayerPrefs.GetInt("tienlen_cards", 0), 0, 1)));
            return (PlayerPrefs.GetInt("tienlen_decks_owned", 1) & (1 << d)) != 0;
        }
        void SetDeckOwned(int d) { PlayerPrefs.SetInt("tienlen_decks_owned", PlayerPrefs.GetInt("tienlen_decks_owned", 1) | (1 << d)); PlayerPrefs.Save(); }

        void BuyFrame(int i)
        {
            if (IsFrameOwned(i)) { SelectFrame(i); RefreshShop(); return; }
            int price = ShopFramePrices[i];
            if (CoinWallet.Balance < price)
            {
                if (shopStatusText != null) shopStatusText.text = Lang.Tr("Not enough coins - need ", "កាក់មិនគ្រប់ — ត្រូវការ ") + FmtCoins(price);
                return;
            }
            CoinWallet.Add(-price); SetFrameOwned(i); SelectFrame(i); RefreshAll(); RefreshShop();
            if (shopStatusText != null) shopStatusText.text = Lang.Tr("Frame bought!", "បានទិញស៊ុមហើយ!");
        }
        void BuyDeck(int d)
        {
            if (IsDeckOwned(d)) { SelectDeck(d); RefreshShop(); return; }
            if (CoinWallet.Balance < ShopCartoonPrice)
            {
                if (shopStatusText != null) shopStatusText.text = Lang.Tr("Not enough coins - need ", "កាក់មិនគ្រប់ — ត្រូវការ ") + FmtCoins(ShopCartoonPrice);
                return;
            }
            CoinWallet.Add(-ShopCartoonPrice); SetDeckOwned(d); SelectDeck(d); RefreshAll(); RefreshShop();
            if (shopStatusText != null) shopStatusText.text = Lang.Tr("Deck bought!", "បានទិញប្រភេទបៀរហើយ!");
        }

        // Open the shop from anywhere (lobby Store, Get Coins BUY, a locked
        // frame in Profile, a locked deck in Settings / the info panel).
        // The panel that was open is hidden and re-shown by Back / X.
        void OpenCoinShop()
        {
            if (coinShopPanel == null) return;
            shopReturnPanel = null;
            if (getCoinsPanel != null && getCoinsPanel.activeSelf) { shopReturnPanel = getCoinsPanel; getCoinsPanel.SetActive(false); }
            else if (profilePanel != null && profilePanel.activeSelf) { shopReturnPanel = profilePanel; profilePanel.SetActive(false); }
            else if (settingsPanel != null && settingsPanel.activeSelf) { shopReturnPanel = settingsPanel; settingsPanel.SetActive(false); }
            else if (miniInfoPanel != null && miniInfoPanel.activeSelf) { shopReturnPanel = miniInfoPanel; miniInfoPanel.SetActive(false); }
            RefreshShop();
            coinShopPanel.SetActive(true);
        }
        void CloseCoinShop()
        {
            if (coinShopPanel != null) coinShopPanel.SetActive(false);
            if (shopReturnPanel != null) { shopReturnPanel.SetActive(true); shopReturnPanel = null; }
        }
        void RefreshShop()
        {
            if (shopBalanceText != null) shopBalanceText.text = Lang.Tr("Coins: ", "សមតុល្យកាក់៖ ") + FmtCoins(CoinWallet.Balance);
            if (shopStatusText != null) shopStatusText.text = "";
            int curFrame = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_frame", 0), 0, 8);
            int curDeck = PlayerPrefs.GetInt("tienlen_cards", 0);
            var avSp = GetAvatarSprite();
            for (int i = 0; i < 9; i++)
            {
                if (shopFrameAvatars[i] != null && avSp != null) shopFrameAvatars[i].sprite = avSp;
                if (shopFrameRings[i] != null) shopFrameRings[i].enabled = i == curFrame;
                if (shopFramePriceTexts[i] != null)
                {
                    if (IsFrameOwned(i)) { shopFramePriceTexts[i].text = i == curFrame ? (Lang.Tr("SELECTED", "បានជ្រើស")) : (Lang.Tr("OWNED", "មានហើយ")); shopFramePriceTexts[i].color = new Color(0.4f, 0.9f, 0.5f); }
                    else if (ShopFramePrices[i] == 0) { shopFramePriceTexts[i].text = Lang.Tr("FREE", "ឥតគិតថ្លៃ"); shopFramePriceTexts[i].color = new Color(1f, 0.85f, 0.4f); }
                    else { shopFramePriceTexts[i].text = FmtCoins(ShopFramePrices[i]); shopFramePriceTexts[i].color = new Color(1f, 0.85f, 0.4f); }
                }
            }
            Color gold = new Color(0.95f, 0.73f, 0.22f); Color teal = new Color(0.10f, 0.35f, 0.32f);
            for (int d = 0; d < 2; d++)
            {
                if (shopDeckButtons[d] != null)
                {
                    var img = shopDeckButtons[d].GetComponent<Image>();
                    if (img != null) img.color = d == curDeck ? gold : teal;
                    var cb = shopDeckButtons[d].colors;
                    cb.normalColor = d == curDeck ? gold : teal;
                    cb.highlightedColor = d == curDeck ? new Color(1f, 0.8f, 0.35f) : new Color(0.14f, 0.45f, 0.42f);
                    cb.pressedColor = new Color(0.85f, 0.6f, 0.15f);
                    shopDeckButtons[d].colors = cb;
                }
                if (shopDeckPriceTexts[d] != null)
                {
                    if (IsDeckOwned(d)) { shopDeckPriceTexts[d].text = d == curDeck ? (Lang.Tr("SELECTED", "បានជ្រើស")) : (Lang.Tr("OWNED", "មានហើយ")); shopDeckPriceTexts[d].color = new Color(0.4f, 0.9f, 0.5f); }
                    else if (d == 0) { shopDeckPriceTexts[d].text = Lang.Tr("FREE", "ឥតគិតថ្លៃ"); shopDeckPriceTexts[d].color = gold; }
                    else { shopDeckPriceTexts[d].text = FmtCoins(ShopCartoonPrice); shopDeckPriceTexts[d].color = gold; }
                }
            }
        }

        // ---------- V21: MINI-GAME INFO panel (before the game itself) ----------
        // Title, how-to, win reward, deck picker (Classic/Cartoon — the same
        // two decks as Tien Len), big PLAY. Mini-games are FREE: no coin
        // selector, no entry fee, no balance check (coin selection stays
        // ONLY for the Tien Len rooms). The mini-game win reward is still
        // to be decided by the user, so it shows +0 for now.
        // NOTE (match sets): this shared mini-game info panel is LEGACY —
        // OpenMiniInfo is never called; the lobby cards open each module's
        // OWN info panel (Ouk.ShowInfo / Snooker.Show),
        // so NO match-length selector is added here. The three module leads
        // place their selectors in their own info panels and call
        // StartMatchSet / RecordMatchGame (see the match-set contract above).
        void BuildMiniInfo(Transform parent)
        {
            miniInfoPanel = new GameObject("MiniInfo"); miniInfoPanel.transform.SetParent(parent, false);
            var bg = miniInfoPanel.AddComponent<Image>(); bg.sprite = Rounded; bg.color = new Color(0.94f, 0.91f, 0.85f); bg.type = Image.Type.Sliced;
            Place(miniInfoPanel.transform, new Vector2(0.20f, 0.10f), new Vector2(0.80f, 0.90f));
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            Color gold = new Color(1f, 0.85f, 0.4f);
            miniInfoNameImg = MakePanel(miniInfoPanel.transform, Color.white, null); miniInfoNameImg.preserveAspect = true; miniInfoNameImg.raycastTarget = false;
            Place(miniInfoNameImg.transform, new Vector2(0.10f, 0.84f), new Vector2(0.90f, 0.95f)); miniInfoNameImg.gameObject.SetActive(false);
            miniInfoNameText = MakeText(miniInfoPanel.transform, "", 34, TextAnchor.MiddleCenter); miniInfoNameText.fontStyle = FontStyle.Bold; miniInfoNameText.color = brown;
            Place(miniInfoNameText.transform, new Vector2(0.05f, 0.84f), new Vector2(0.95f, 0.95f));
            miniInfoHowtoImg = MakePanel(miniInfoPanel.transform, Color.white, null); miniInfoHowtoImg.preserveAspect = true; miniInfoHowtoImg.raycastTarget = false;
            Place(miniInfoHowtoImg.transform, new Vector2(0.05f, 0.75f), new Vector2(0.95f, 0.83f)); miniInfoHowtoImg.gameObject.SetActive(false);
            miniInfoHowtoText = MakeText(miniInfoPanel.transform, "", 18, TextAnchor.MiddleCenter); miniInfoHowtoText.color = brown;
            Place(miniInfoHowtoText.transform, new Vector2(0.05f, 0.75f), new Vector2(0.95f, 0.83f));

            // Win reward pill (mini-games are FREE — no entry fee, no coin
            // selector; the reward amount is still to be decided by the
            // user, so it shows +0 for now).
            var winPill = MakePanel(miniInfoPanel.transform, new Color(0.32f, 0.07f, 0.08f), Rounded); Place(winPill.transform, new Vector2(0.06f, 0.62f), new Vector2(0.94f, 0.72f));
            var winL = MakeLabel(winPill.transform, "winreward", "WIN REWARD", 16, TextAnchor.MiddleLeft); SetLabelColor(winL, gold); Place(winL.transform, new Vector2(0.05f, 0.10f), new Vector2(0.48f, 0.90f));
            miniInfoWinValue = MakeText(winPill.transform, "", 18, TextAnchor.MiddleLeft); miniInfoWinValue.fontStyle = FontStyle.Bold; miniInfoWinValue.color = gold; Place(miniInfoWinValue.transform, new Vector2(0.52f, 0.05f), new Vector2(0.95f, 0.95f));

            // Deck picker: Classic / Cartoon, same two decks as Tien Len.
            var deckTitle = MakeLabel(miniInfoPanel.transform, "cardtype", "Choose card type", 20, TextAnchor.MiddleCenter); SetLabelColor(deckTitle, brown); Place(deckTitle.transform, new Vector2(0.10f, 0.52f), new Vector2(0.90f, 0.58f));
            string[] deckKeys = { "cardpic", "cardsimple" };
            string[] deckEn = { "Classic", "Cartoon" };
            for (int d = 0; d < 2; d++)
            {
                float x0 = d == 0 ? 0.06f : 0.52f;
                var db = MakeButton(miniInfoPanel.transform, deckKeys[d], deckEn[d], 300, 64, 20, new Color(0.10f, 0.35f, 0.32f));
                Place(db.transform, new Vector2(x0, 0.28f), new Vector2(x0 + 0.42f, 0.50f));
                ShrinkButtonLabel(db, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.30f));
                Card[] fan = { new Card(Suit.Spades, 14), new Card(Suit.Hearts, 13), new Card(Suit.Diamonds, 12) };
                float[] fx = { 0.26f, 0.44f, 0.62f }; float[] fr = { -14f, 0f, 14f };
                for (int f = 0; f < 3; f++)
                {
                    var fsp = DeckFace(d, fan[f]);
                    if (fsp == null) continue;
                    var fim = MakePanel(db.transform, Color.white, fsp); fim.preserveAspect = true; fim.raycastTarget = false;
                    Place(fim.transform, new Vector2(fx[f], 0.38f), new Vector2(fx[f] + 0.12f, 0.92f));
                    fim.GetComponent<RectTransform>().localRotation = Quaternion.Euler(0, 0, fr[f]);
                }
                var tag = MakePanel(db.transform, new Color(0.95f, 0.73f, 0.22f), Rounded); Place(tag.transform, new Vector2(0.66f, 0.80f), new Vector2(0.97f, 0.97f));
                var tagL = MakeLabel(tag.transform, "selected", "SELECTED", 14, TextAnchor.MiddleCenter); SetLabelColor(tagL, brown); Place(tagL.transform, new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f));
                deckSelTags[d] = tag.gameObject;
                int dd = d;
                db.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SelectDeck(dd); });
                deckPickButtons[d] = db;
            }

            miniInfoStatusText = MakeText(miniInfoPanel.transform, "", 15, TextAnchor.MiddleCenter); miniInfoStatusText.color = new Color(0.85f, 0.2f, 0.15f); Place(miniInfoStatusText.transform, new Vector2(0.05f, 0.135f), new Vector2(0.95f, 0.16f));
            miniInfoPlayButton = MakeButton(miniInfoPanel.transform, "play", "PLAY", 300, 64, 22, new Color(0.95f, 0.65f, 0.05f));
            Place(miniInfoPlayButton.transform, new Vector2(0.25f, 0.02f), new Vector2(0.75f, 0.11f));
            miniInfoPlayButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; MiniInfoPlay(); });
            miniInfoCloseButton = MakeButton(miniInfoPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(miniInfoCloseButton.transform, new Vector2(0.90f, 0.88f), new Vector2(0.97f, 0.96f));
            miniInfoCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; miniInfoPanel.SetActive(false); });
            var xT = miniInfoCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            miniInfoPanel.SetActive(false);
        }
        // ---------- MATCH SETS (1 / 3 / 5 games, shared by all 3 games) ----------
        // Contract for the mini-game modules (Snooker / Ouk leads):
        // - call StartMatchSet(gameKey, MatchLenPref(gameKey)) from the info
        //   panel PLAY button, before the first game starts;
        // - call RecordMatchGame(won, isDraw) EXACTLY ONCE per completed
        //   game, BEFORE ShowMiniGameResult (the results panel shows the
        //   tally recorded so far). Practice games must NOT call it.
        // - PLAY AGAIN / LOBBY are handled here (MiniResultsPlayAgain /
        //   ReturnToLobby): mid-set PLAY AGAIN continues the same set,
        //   PLAY AGAIN after the set is over starts a new set of the same
        //   length, LOBBY abandons the set.
        public bool MatchSetActive { get { return matchActive; } }
        public bool MatchSetOver { get { return matchActive && (matchWins + matchLosses + matchDraws) >= matchLength; } }
        public int MatchGamesLeft { get { return matchActive ? Mathf.Max(0, matchLength - matchWins - matchLosses - matchDraws) : 0; } }
        public int MatchSetLength { get { return matchLength; } }
        public void StartMatchSet(string gameKey, int length)
        {
            matchGameKey = gameKey;
            matchLength = length >= 5 ? 5 : (length >= 3 ? 3 : 1);
            matchWins = 0; matchLosses = 0; matchDraws = 0;
            matchActive = true;
            // Banner gate re-evaluates from the actual screen: the
            // info panel is still open at this call, so it stays
            // blocked until PLAY closes it; then Snooker/Tien Len
            // allow it and Ouk keeps it blocked.
            RefreshBannerGate();
        }
        public void RecordMatchGame(bool won, bool isDraw)
        {
            Progression.OnGameFinished(won, isDraw, matchGameKey == "tienlen"); // missions/rank all games; tournament wins = Tien Len only
            if (isDraw)
            {
                // A draw counts as a played game with no win/loss, and
                // records no lifetime win or loss for either side.
                if (matchActive) matchDraws++;
                PlayerPrefs.Save();
                return;
            }
            if (matchActive) { if (won) matchWins++; else matchLosses++; }
            // Lifetime record. Tien Len wins already use the existing
            // "tienlen_wins" key (incremented in ShowGameOver), so only
            // the loss is added here; the mini-games get their own W/L keys.
            if (matchGameKey == "tienlen") { if (!won) PlayerPrefs.SetInt("tienlen_losses", PlayerPrefs.GetInt("tienlen_losses", 0) + 1); }
            else if (matchGameKey == "ouk") PlayerPrefs.SetInt(won ? "tienlen_w_ouk" : "tienlen_l_ouk", PlayerPrefs.GetInt(won ? "tienlen_w_ouk" : "tienlen_l_ouk", 0) + 1);
            else if (matchGameKey == "snooker") PlayerPrefs.SetInt(won ? "tienlen_w_snooker" : "tienlen_l_snooker", PlayerPrefs.GetInt(won ? "tienlen_w_snooker" : "tienlen_l_snooker", 0) + 1);
            PlayerPrefs.Save();
        }
        public void EndMatchSet()
        {
            matchActive = false;
            matchGameKey = null;
            matchWins = 0; matchLosses = 0; matchDraws = 0;
        }
        public string MatchSetTallyText()
        {
            if (!matchActive) return "";
            return string.Format(Lang.Tr("W {0} - {1} L - {2} left", "ឈ្នះ {0} - {1} ចាញ់ - នៅសល់ {2} ហ្គេម"), matchWins, matchLosses, MatchGamesLeft);
        }
        public string MatchSetFinalText()
        {
            if (!MatchSetOver) return "";
            string fmt = matchWins > matchLosses ? Lang.Tr("SET WON {0}-{1}!", "ឈ្នះសិត {0}-{1}!")
                : (matchLosses > matchWins ? Lang.Tr("SET LOST {0}-{1}", "ចាញ់សិត {0}-{1}") : Lang.Tr("SET DRAW {0}-{1}", "សិតស្មើ {0}-{1}"));
            return string.Format(fmt, matchWins, matchLosses);
        }
        // Remembered set length per game (1/3/5, default 1). Public so the
        // mini-game modules can read it for their own selectors.
        public int MatchLenPref(string gameKey)
        {
            int v = PlayerPrefs.GetInt("tienlen_matchlen_" + gameKey, 1);
            return v >= 5 ? 5 : (v >= 3 ? 3 : 1);
        }
        public void SetMatchLenPref(string gameKey, int length)
        {
            PlayerPrefs.SetInt("tienlen_matchlen_" + gameKey, length >= 5 ? 5 : (length >= 3 ? 3 : 1));
            PlayerPrefs.Save();
        }
        string MiniGameKey(int i) { return i == 0 ? "ouk" : "snooker"; }
        // ---------- V21: shared mini-game RESULTS panel (win/lose) ----------
        // Gold YOU WIN (+5,000 coins, confetti) or red YOU LOSE
        // (-5,000 coins), with PLAY AGAIN and LOBBY.
        // Ouk / Snooker call ShowMiniGameResult.
        void BuildMiniResults(Transform parent)
        {
            miniResultsPanel = new GameObject("MiniResults"); miniResultsPanel.transform.SetParent(parent, false);
            var rim = miniResultsPanel.AddComponent<Image>(); rim.sprite = Rounded; rim.color = new Color(0.85f, 0.68f, 0.25f); rim.type = Image.Type.Sliced;
            Place(miniResultsPanel.transform, new Vector2(0.26f, 0.18f), new Vector2(0.74f, 0.82f));
            var bg = MakePanel(miniResultsPanel.transform, new Color(0.32f, 0.07f, 0.08f), Rounded); Place(bg.transform, new Vector2(0.015f, 0.02f), new Vector2(0.985f, 0.98f));
            miniResultsTitleImg = MakePanel(miniResultsPanel.transform, Color.white, null); miniResultsTitleImg.preserveAspect = true; miniResultsTitleImg.raycastTarget = false;
            Place(miniResultsTitleImg.transform, new Vector2(0.10f, 0.68f), new Vector2(0.90f, 0.88f)); miniResultsTitleImg.gameObject.SetActive(false);
            miniResultsTitleText = MakeText(miniResultsPanel.transform, "YOU WIN!", 44, TextAnchor.MiddleCenter); miniResultsTitleText.fontStyle = FontStyle.Bold; miniResultsTitleText.color = new Color(1f, 0.85f, 0.4f);
            Place(miniResultsTitleText.transform, new Vector2(0.10f, 0.68f), new Vector2(0.90f, 0.88f));
            miniResultsCoinsText = MakeText(miniResultsPanel.transform, "", 36, TextAnchor.MiddleCenter); miniResultsCoinsText.fontStyle = FontStyle.Bold; miniResultsCoinsText.color = new Color(1f, 0.85f, 0.4f);
            Place(miniResultsCoinsText.transform, new Vector2(0.10f, 0.45f), new Vector2(0.90f, 0.62f));
            miniResultsStatusText = MakeText(miniResultsPanel.transform, "", 16, TextAnchor.MiddleCenter); miniResultsStatusText.color = new Color(1f, 0.6f, 0.5f);
            Place(miniResultsStatusText.transform, new Vector2(0.05f, 0.30f), new Vector2(0.95f, 0.38f));
            // Match-set lines: the final set result sits right under the
            // title (shown only when the set is over), the live tally
            // sits under the coins line after every game.
            miniResultsFinalText = MakeText(miniResultsPanel.transform, "", 20, TextAnchor.MiddleCenter); miniResultsFinalText.fontStyle = FontStyle.Bold; miniResultsFinalText.color = new Color(1f, 0.85f, 0.4f);
            Place(miniResultsFinalText.transform, new Vector2(0.05f, 0.625f), new Vector2(0.95f, 0.675f));
            miniResultsFinalText.gameObject.SetActive(false);
            miniResultsTallyText = MakeText(miniResultsPanel.transform, "", 17, TextAnchor.MiddleCenter); miniResultsTallyText.color = new Color(1f, 0.85f, 0.4f);
            Place(miniResultsTallyText.transform, new Vector2(0.05f, 0.385f), new Vector2(0.95f, 0.445f));
            miniResultsAgainButton = MakeButton(miniResultsPanel.transform, "playagain", "PLAY AGAIN", 300, 64, 22, new Color(0.95f, 0.65f, 0.05f));
            Place(miniResultsAgainButton.transform, new Vector2(0.08f, 0.10f), new Vector2(0.48f, 0.28f));
            miniResultsAgainButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; MiniResultsPlayAgain(); });
            miniResultsLobbyButton = MakeButton(miniResultsPanel.transform, "mainmenu", "LOBBY", 300, 64, 22, new Color(0.05f, 0.55f, 0.5f));
            Place(miniResultsLobbyButton.transform, new Vector2(0.52f, 0.10f), new Vector2(0.92f, 0.28f));
            miniResultsLobbyButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; HideMiniGameResult(); ReturnToLobby(); });
            // Confetti pieces (gold/teal/white/red), hidden until a win.
            Color[] confettiColors = { new Color(1f, 0.85f, 0.4f), new Color(0.1f, 0.8f, 0.7f), Color.white, new Color(1f, 0.4f, 0.4f), new Color(0.95f, 0.65f, 0.05f) };
            for (int i = 0; i < miniConfetti.Length; i++)
            {
                var p = MakePanel(miniResultsPanel.transform, confettiColors[i % confettiColors.Length], Rounded);
                p.raycastTarget = false; p.gameObject.SetActive(false);
                Place(p.transform, new Vector2(0.03f, 0.94f), new Vector2(0.05f, 0.98f));
                miniConfetti[i] = p;
            }
            miniResultsPanel.SetActive(false);
        }
        void RefreshMiniResultsSetTexts()
        {
            if (miniResultsTallyText != null) miniResultsTallyText.text = MatchSetTallyText();
            if (miniResultsFinalText != null)
            {
                string fin = MatchSetFinalText();
                miniResultsFinalText.text = fin;
                miniResultsFinalText.gameObject.SetActive(fin != "");
                if (fin != "") miniResultsFinalText.color = matchWins >= matchLosses ? new Color(1f, 0.85f, 0.4f) : new Color(1f, 0.35f, 0.3f);
            }
        }
        // coinsDelta: +5,000 on a win, -5,000 on a loss (per game;
        // draws and Snooker practice pass 0).
        // isDraw: stalemate in Khmer Chess — nobody wins.
        public void ShowMiniGameResult(bool won, int coinsDelta, bool isDraw = false)
        {
            if (miniResultsPanel == null) return;
            Color gold = new Color(1f, 0.85f, 0.4f);
            Color red = new Color(1f, 0.35f, 0.3f);
            if (isDraw)
            {
                if (Kh)
                {
                    var sp = LabelSprite("draw");
                    if (miniResultsTitleImg != null) { miniResultsTitleImg.sprite = sp; miniResultsTitleImg.color = gold; miniResultsTitleImg.gameObject.SetActive(sp != null); }
                    if (miniResultsTitleText != null) miniResultsTitleText.gameObject.SetActive(sp == null);
                    if (sp == null && miniResultsTitleText != null) { miniResultsTitleText.text = Lang.Tr("DRAW"); miniResultsTitleText.color = gold; }
                }
                else
                {
                    if (miniResultsTitleImg != null) miniResultsTitleImg.gameObject.SetActive(false);
                    if (miniResultsTitleText != null) { miniResultsTitleText.gameObject.SetActive(true); miniResultsTitleText.text = Lang.Tr("DRAW"); miniResultsTitleText.color = gold; }
                }
                if (miniResultsCoinsText != null) { miniResultsCoinsText.text = Lang.Tr("DRAW - no winner", "ស្មើ — គ្មានអ្នកឈ្នះ"); miniResultsCoinsText.color = gold; }
                if (miniResultsStatusText != null) miniResultsStatusText.text = "";
                RefreshMiniResultsSetTexts();
                miniResultsPanel.SetActive(true);
                return;
            }
            if (Kh)
            {
                var sp = LabelSprite(won ? "win" : "lose");
                if (miniResultsTitleImg != null) { miniResultsTitleImg.sprite = sp; miniResultsTitleImg.color = won ? gold : red; miniResultsTitleImg.gameObject.SetActive(sp != null); }
                if (miniResultsTitleText != null) miniResultsTitleText.gameObject.SetActive(sp == null);
                if (sp == null && miniResultsTitleText != null) { miniResultsTitleText.text = won ? Lang.Tr("YOU WIN!") : Lang.Tr("YOU LOSE"); miniResultsTitleText.color = won ? gold : red; }
            }
            else
            {
                if (miniResultsTitleImg != null) miniResultsTitleImg.gameObject.SetActive(false);
                if (miniResultsTitleText != null) { miniResultsTitleText.gameObject.SetActive(true); miniResultsTitleText.text = won ? Lang.Tr("YOU WIN!") : Lang.Tr("YOU LOSE"); miniResultsTitleText.color = won ? gold : red; }
            }
            if (miniResultsCoinsText != null)
            {
                miniResultsCoinsText.text = won
                    ? "+" + FmtCoins(coinsDelta) + (Lang.Tr(" coins won", " កាក់ឈ្នះ"))
                    : FmtCoins(coinsDelta) + (Lang.Tr(" coins", " កាក់"));
                miniResultsCoinsText.color = won ? gold : red;
            }
            if (miniResultsStatusText != null) miniResultsStatusText.text = "";
            RefreshMiniResultsSetTexts();
            miniResultsPanel.SetActive(true);
            // Apply the coin change here (the panel only displays the
            // amount): wins credit +5,000, losses deduct -5,000.
            // CoinWallet.Add floors the balance at 0, so a loss never
            // takes the player negative. Draws/practice pass 0.
            if (coinsDelta != 0)
            {
                CoinWallet.Add(coinsDelta);
                if (coinText != null) coinText.text = FmtCoins(CoinWallet.Balance);
            }
            if (won) StartConfetti();
        }
        public void HideMiniGameResult()
        {
            if (miniConfettiCo != null) { StopCoroutine(miniConfettiCo); miniConfettiCo = null; }
            for (int i = 0; i < miniConfetti.Length; i++) if (miniConfetti[i] != null) miniConfetti[i].gameObject.SetActive(false);
            if (miniResultsPanel != null) miniResultsPanel.SetActive(false);
        }
        void MiniResultsPlayAgain()
        {
            // Mid-set PLAY AGAIN continues the SAME set (no new
            // StartMatchSet). When the set is over, PLAY AGAIN starts a NEW
            // set of the same remembered length. If no set is active at
            // all (e.g. Snooker practice) nothing is started here.
            string key = MiniGameKey(lastMiniGame);
            if (lastMiniGame == 0)
            {
                HideMiniGameResult();
                if (MatchSetOver) StartMatchSet(key, MatchLenPref(key));
                if (khmerChess != null) { khmerChess.NewGame(); khmerChess.RefreshCoins(); }
                RefreshAll();
            }
            else if (lastMiniGame == 1)
            {
                HideMiniGameResult();
                if (MatchSetOver) StartMatchSet(key, MatchLenPref(key));
                // Rematch: start straight into the game, no how-to panel again.
                if (snooker != null) { snooker.NewGameDirect(); snooker.RefreshCoins(); }
                RefreshAll();
            }
            else { HideMiniGameResult(); }
        }
        void StartConfetti()
        {
            if (miniConfettiCo != null) StopCoroutine(miniConfettiCo);
            for (int i = 0; i < miniConfetti.Length; i++)
            {
                if (miniConfetti[i] == null) continue;
                miniConfetti[i].gameObject.SetActive(true);
                float x = UnityEngine.Random.Range(0.03f, 0.93f);
                Place(miniConfetti[i].transform, new Vector2(x, 0.94f), new Vector2(x + 0.02f, 0.98f));
                miniConfettiSpeed[i] = UnityEngine.Random.Range(0.25f, 0.55f);
            }
            miniConfettiCo = StartCoroutine(MiniConfettiCo());
        }
        System.Collections.IEnumerator MiniConfettiCo()
        {
            float t = 0f;
            while (t < 3.5f)
            {
                t += Time.deltaTime;
                for (int i = 0; i < miniConfetti.Length; i++)
                {
                    if (miniConfetti[i] == null || !miniConfetti[i].gameObject.activeSelf) continue;
                    var rt = miniConfetti[i].GetComponent<RectTransform>();
                    float y0 = rt.anchorMin.y - miniConfettiSpeed[i] * Time.deltaTime;
                    float x0 = rt.anchorMin.x + Mathf.Sin((t * 2f + i) * 1.7f) * 0.002f;
                    if (y0 < 0.05f) y0 = 0.98f; // loop while the celebration lasts
                    Place(rt, new Vector2(x0, y0), new Vector2(x0 + 0.02f, y0 + 0.04f));
                }
                yield return null;
            }
            for (int i = 0; i < miniConfetti.Length; i++) if (miniConfetti[i] != null) miniConfetti[i].gameObject.SetActive(false);
            miniConfettiCo = null;
        }
        // Card face from one deck directly (ignores the current deck pref),
        // so both decks can be previewed side by side. 0 = Classic, 1 = Cartoon.
        Sprite DeckFace(int deck, Card card)
        {
            string folder = deck == 1 ? "Cards2" : "Cards";
            string name = "card" + card.Suit + card.RankText;
            var tex = Resources.Load<Texture2D>(folder + "/" + name);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }
        void OpenMiniInfo(int i)
        {
            miniInfoGame = i;
            lastMiniWinReward = 5000; // mini-game win reward: +5,000 coins (Neang's fixed number)
            RefreshMiniInfo();
            miniInfoPanel.SetActive(true);
        }
        void RefreshMiniInfo()
        {
            string[] en = { "Khmer Chess", "Snooker" };
            string[] keys = { "ouk", "snooker" };
            string[] enHowto = {
                "Khmer chess - checkmate the enemy king to win.",
                "Pot balls 1-6 in order. Pot = shoot again, miss = turn passes."
            };
            if (Kh)
            {
                var sp = LabelSprite(keys[miniInfoGame]);
                miniInfoNameImg.sprite = sp; miniInfoNameImg.gameObject.SetActive(sp != null);
                miniInfoNameText.gameObject.SetActive(sp == null);
                if (sp == null) miniInfoNameText.text = en[miniInfoGame];
                var hw = LabelSprite("howto_" + keys[miniInfoGame]);
                miniInfoHowtoImg.sprite = hw; miniInfoHowtoImg.gameObject.SetActive(hw != null);
                miniInfoHowtoText.gameObject.SetActive(hw == null);
                if (hw == null) miniInfoHowtoText.text = enHowto[miniInfoGame];
            }
            else
            {
                miniInfoNameImg.gameObject.SetActive(false); miniInfoNameText.gameObject.SetActive(true); miniInfoNameText.text = en[miniInfoGame];
                miniInfoHowtoImg.gameObject.SetActive(false); miniInfoHowtoText.gameObject.SetActive(true); miniInfoHowtoText.text = enHowto[miniInfoGame];
            }
            if (miniInfoWinValue != null) miniInfoWinValue.text = "+" + FmtCoins(lastMiniWinReward) + " / -" + FmtCoins(lastMiniWinReward); // win +5,000 / lose -5,000 coins
            if (miniInfoStatusText != null) miniInfoStatusText.text = "";
            RefreshMiniInfoDeck();
        }
        void RefreshMiniInfoDeck()
        {
            int sel = PlayerPrefs.GetInt("tienlen_cards", 0);
            Color gold = new Color(0.95f, 0.73f, 0.22f); Color teal = new Color(0.10f, 0.35f, 0.32f);
            for (int d = 0; d < 2; d++)
            {
                if (deckPickButtons[d] == null) continue;
                var img = deckPickButtons[d].GetComponent<Image>();
                if (img != null) img.color = d == sel ? gold : teal;
                var cb = deckPickButtons[d].colors;
                cb.normalColor = d == sel ? gold : teal;
                cb.highlightedColor = d == sel ? new Color(1f, 0.8f, 0.35f) : new Color(0.14f, 0.45f, 0.42f);
                cb.pressedColor = new Color(0.85f, 0.6f, 0.15f);
                deckPickButtons[d].colors = cb;
                if (deckSelTags[d] != null) deckSelTags[d].SetActive(d == sel);
            }
        }
        void SelectDeck(int d)
        {
            if (!IsDeckOwned(d)) { OpenCoinShop(); return; }
            PlayerPrefs.SetInt("tienlen_cards", d); PlayerPrefs.Save();
            RefreshSettingsTexts(); RefreshMiniInfoDeck(); RefreshAll();
        }
        void MiniInfoPlay()
        {
            // All mini-games are FREE: no entry fee, no balance check.
            miniInfoPanel.SetActive(false);
            if (miniInfoGame == 0)
            {
                lastMiniGame = 0;
                OpenKhmerChess();
            }
            else
            {
                lastMiniGame = 1;
                OpenSnooker();
            }
        }

        void OpenComingSoon(int i)
        {
            string[] en = { "Khmer Chess", "Snooker" };
            string[] keys = { "ouk", "snooker" };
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
            if (i < 0 || i >= RoomNames.Length) i = 0; // never a broken room index
            selectedRoom = i;
            GameManager.SetRoom(RoomNames[i], RoomEntries[i], RoomWins[i]);
            if (menuMessageText != null) menuMessageText.text = "";
            RefreshRoomUI();
        }
        void RefreshRoomUI()
        {
            if (selectedRoom < 0 || selectedRoom >= RoomNames.Length) selectedRoom = 0;
            int n = RoomNames.Length;
            for (int i = 0; i < n; i++)
            {
                // Each room card wears its table theme (1K green / 10K
                // blue / 100K purple / 1M gold): bright face + full trim
                // rim when selected, deep face + dimmed rim otherwise.
                if (roomCardImages != null && i < roomCardImages.Length && roomCardImages[i] != null)
                    roomCardImages[i].color = i == selectedRoom ? ThemeCardSel[i] : ThemeCardUnsel[i];
                if (roomRimImages != null && i < roomRimImages.Length && roomRimImages[i] != null)
                    roomRimImages[i].color = i == selectedRoom ? ThemeTrim[i]
                        : new Color(ThemeTrim[i].r * 0.55f, ThemeTrim[i].g * 0.55f, ThemeTrim[i].b * 0.55f);
                // PLAY stays visible on EVERY room card; the selected
                // room's PLAY is full-bright, the others slightly dimmed.
                if (roomPlayButtons != null && roomPlayButtons[i] != null)
                {
                    roomPlayButtons[i].gameObject.SetActive(true);
                    var pbColors = roomPlayButtons[i].colors;
                    pbColors.normalColor = i == selectedRoom ? Color.white : new Color(0.72f, 0.72f, 0.72f);
                    roomPlayButtons[i].colors = pbColors;
                }
            }
            menuPlayButton = roomPlayButtons != null && selectedRoom < roomPlayButtons.Length ? roomPlayButtons[selectedRoom] : null;
            if (roomLabel != null) roomLabel.text = Lang.Tr("Room: ") + GameManager.RoomName + Lang.Tr("   -   Win +") + FmtCoins(GameManager.WinReward) + Lang.Tr(" / Lose -") + FmtCoins(GameManager.EntryFee);
            if (roomLabelImg != null) roomLabelImg.sprite = LabelSprite("roomline" + RoomLabelLines[selectedRoom]);
            ApplyTableTheme();
            if (joinVariantText != null) joinVariantText.text = GameManager.RoomName;
        }

        // Per-room TABLE THEME (Neang 2026-12-20): 1K emerald green,
        // 10K sapphire blue, 100K royal purple, 1M gold luxury. Themes
        // the in-game table (felt art + trim + glow + wood tint + badge)
        // AND the lobby background, so selecting a room previews its
        // table colour in the lobby before PLAY. Called on every room
        // change (RefreshRoomUI) and again when a game starts
        // (TryStartGame), so the table always matches the room.
        void ApplyTableTheme()
        {
            int i = selectedRoom;
            if (i < 0 || i >= RoomThemes.Length) i = 0;
            string theme = RoomThemes[i];
            // Lobby preview: whole lobby backdrop takes the room colour.
            if (lobbyBgImg != null)
            {
                var lobbySp = ArtSprite("lobby_" + theme);
                if (lobbySp != null) { lobbyBgImg.sprite = lobbySp; lobbyBgImg.color = Color.white; }
            }
            // In-game table.
            if (tableBgImg != null) tableBgImg.color = ThemeBgTint[i];
            if (tableGlowImg != null) tableGlowImg.color = ThemeGlow[i];
            if (tableTrimImg != null) tableTrimImg.color = ThemeTrim[i];
            if (tableFeltImg != null)
            {
                if (tableFeltIsSprite)
                {
                    var feltSp = ArtSprite("felt_" + theme);
                    if (feltSp != null) tableFeltImg.sprite = feltSp;
                    tableFeltImg.color = Color.white; // colour is in the art
                }
                else tableFeltImg.color = ThemeFeltOuter[i];
            }
            if (tableFeltInnerImg != null) tableFeltInnerImg.color = ThemeFeltInner[i];
            if (goldTableBadge != null) goldTableBadge.SetActive(true);
            if (tableBadgeImg != null) tableBadgeImg.color = ThemeBadgeBg[i];
            if (tableBadgeText != null)
            {
                tableBadgeText.text = i == RoomThemes.Length - 1 ? "GOLD TABLE" : RoomNames[i].ToUpperInvariant() + " TABLE";
                tableBadgeText.color = ThemeBadgeText[i];
            }
        }

        // ---------- lobby button actions (shared by clicks + fallback taps) ----------
        // The shop is not live yet (Unity Purchasing is not configured), so
        // say so honestly instead of leaving a silent button.
        void DoStore() { OpenCoinShop(); }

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
            // Immediate feedback: without this the tap looks dead for up
            // to 20s while the ad loads / the watchdog runs (Neang
            // reported Watch Ad as silent on v12).
            if (menuMessageText != null) menuMessageText.text = Lang.Tr("Loading ad...", "កំពុងផ្ទុកពាណិជ្ជកម្ម...");
            if (getCoinsStatusText != null) getCoinsStatusText.text = Lang.Tr("Loading ad...", "កំពុងផ្ទុកពាណិជ្ជកម្ម...");
            if (AdManager.Instance == null)
            {
                if (getCoinsStatusText != null) getCoinsStatusText.text = Lang.Tr("No ad ready, try again", "គ្មានពាណិជ្ជកម្មទេ - សាកម្តងទៀត");
                if (menuMessageText != null) menuMessageText.text = Lang.Tr("No ad ready, try again", "គ្មានពាណិជ្ជកម្មទេ - សាកម្តងទៀត");
                return;
            }
            AdManager.Instance.ShowRewarded(ok =>
            {
                if (!ok)
                {
                    // A failed ad must not fail silently: say so.
                    if (menuMessageText != null) menuMessageText.text = Lang.Tr("No ad ready, try again", "គ្មានពាណិជ្ជកម្មទេ - សាកម្តងទៀត");
                    if (getCoinsStatusText != null) getCoinsStatusText.text = Lang.Tr("No ad ready, try again", "គ្មានពាណិជ្ជកម្មទេ - សាកម្តងទៀត");
                    return;
                }
                CoinWallet.Add(5000); Progression.OnAdWatched(); RefreshAll();
                if (checkinPanel != null && checkinPanel.activeSelf) RefreshCheckinPanel();
                if (menuMessageText != null) menuMessageText.text = Lang.Tr("+5,000 coins!", "+5,000 កាក់!");
                if (getCoinsStatusText != null) getCoinsStatusText.text = Lang.Tr("+5,000 coins!", "+5,000 កាក់!");
            });
        }
        public void OpenGetCoins()
        {
            if (getCoinsPanel == null) return;
            if (getCoinsBalanceText != null) getCoinsBalanceText.text = Lang.Tr("Coins: ", "សមតុល្យកាក់៖ ") + FmtCoins(CoinWallet.Balance);
            if (getCoinsStatusText != null) getCoinsStatusText.text = "";
            if (coinShopPanel != null) coinShopPanel.SetActive(false);
            getCoinsPanel.SetActive(true);
        }
        void CloseGetCoins() { if (getCoinsPanel != null) getCoinsPanel.SetActive(false); if (coinShopPanel != null) coinShopPanel.SetActive(false); }

        // Public accessors for the mini-games (Ouk / Snooker top bar, results panel).
        public Sprite GetAvatarSprite() { return AvatarSprite(AvatarNames[Mathf.Clamp(PlayerPrefs.GetInt("tienlen_avatar", 0), 0, 8)]); }
        public Sprite GetFrameSprite() { return FrameSprite("frame" + (Mathf.Clamp(PlayerPrefs.GetInt("tienlen_frame", 0), 0, 8) + 1)); }
        public bool IsOverlayOpen
        {
            get
            {
                return (settingsPanel != null && settingsPanel.activeSelf)
                    || (profilePanel != null && profilePanel.activeSelf)
                    || (checkinPanel != null && checkinPanel.activeSelf)
                    || (getCoinsPanel != null && getCoinsPanel.activeSelf)
                    || (coinShopPanel != null && coinShopPanel.activeSelf)
                    || (miniInfoPanel != null && miniInfoPanel.activeSelf)
                    || (miniResultsPanel != null && miniResultsPanel.activeSelf)
                    || (comingSoonPanel != null && comingSoonPanel.activeSelf);
            }
        }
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
                if (getCoinsStatusText != null) getCoinsStatusText.text = Lang.Tr("Shared! +10,000 coins", "បានចែករំលែក! +10,000 កាក់");
            }
        }

        // ---------- PROFILE panel: pick an avatar picture + a frame ----------
        // ---------- PLAYER NAME (editable in the Profile panel) ----------
        string PlayerNamePref() { return PlayerPrefs.GetString("tienlen_name", ""); }
        string DisplayName() { string n = PlayerNamePref().Trim(); return n == "" ? (Lang.Tr("You", "អ្នក")) : n; }
        void RefreshPlayerName()
        {
            string d = DisplayName();
            if (lobbyNameText != null) lobbyNameText.text = d;
            if (seatNameText != null) seatNameText.text = d;
            if (profileNameText != null) profileNameText.text = d;
            // Boot guard: Players is EMPTY until StartNewGame runs, so
            // Game.Human (Players[0]) used to throw ArgumentOutOfRangeException
            // here once at boot, aborting BuildUI just before RefreshAll()
            // and leaving the lobby coins pill empty.
            if (Game != null && Game.Players.Count > 0 && Game.Human != null) { string n = PlayerNamePref().Trim(); Game.Human.Name = n == "" ? "You" : n; }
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
        public void OpenProfile() { RefreshPlayerName(); RefreshProfilePanel(); profilePanel.SetActive(true); }
        void RefreshProfilePanel()
        {
            ApplyProfileVisuals();
            if (profileCoinText != null) profileCoinText.text = FmtCoins(CoinWallet.Balance);
            if (profileWinsText != null) profileWinsText.text = PlayerPrefs.GetInt("tienlen_wins", 0).ToString();
            if (profileLevelText != null) profileLevelText.text = Progression.RankProgressText();
            if (profileRecordText != null) profileRecordText.text = LifetimeRecordText();
            // Account info in Profile: email, name (above), coins, wins.
            if (profileEmailText != null)
                profileEmailText.text = FirebaseServer.LoggedIn && FirebaseServer.Email != "" ? FirebaseServer.Email : "-";
            if (profileAccountText != null)
            {
                if (!FirebaseServer.LoggedIn) { profileAccountText.text = "Not logged in"; profileAccountText.color = new Color(0.85f, 0.25f, 0.2f); }
                else { profileAccountText.text = "Logged in"; profileAccountText.color = new Color(0.08f, 0.55f, 0.35f); }
            }
            if (profileLogoutButton != null)
            {
                profileLogoutButton.interactable = true;
                var lt = profileLogoutButton.GetComponentInChildren<Text>();
                if (lt != null) lt.text = FirebaseServer.LoggedIn ? "LOGOUT" : "LOGIN";
            }
        }
        // Lifetime W-L per game. One compact line on the Avatar-title row
        // (x 0.50-0.93, y 0.85-0.905 was free: the "Avatar" title only
        // spans x 0.295-0.50 and the X button starts at 0.935).
        string LifetimeRecordText()
        {
            int tw = PlayerPrefs.GetInt("tienlen_wins", 0), tl = PlayerPrefs.GetInt("tienlen_losses", 0);
            int ow = PlayerPrefs.GetInt("tienlen_w_ouk", 0), ol = PlayerPrefs.GetInt("tienlen_l_ouk", 0);
            int sw = PlayerPrefs.GetInt("tienlen_w_snooker", 0), sl = PlayerPrefs.GetInt("tienlen_l_snooker", 0);
            if (Kh) return "ឈ្នះ-ចាញ់៖ ទៀនឡែន " + tw + "-" + tl + " • អុក " + ow + "-" + ol + " • ស្នូកឃ័រ " + sw + "-" + sl;
            return "Record: Tien Len " + tw + "-" + tl + " • Ouk " + ow + "-" + ol + " • Snooker " + sw + "-" + sl;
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
        void SelectFrame(int i)
        {
            if (!IsFrameOwned(i)) { OpenCoinShop(); return; }
            PlayerPrefs.SetInt("tienlen_frame", i); PlayerPrefs.Save(); ApplyProfileVisuals();
        }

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
            Place(bigAv.transform, new Vector2(0.05f, 0.53f), new Vector2(0.225f, 0.815f)); profileAvatarImg = bigAv;
            var bigFr = MakePanel(profilePanel.transform, Color.white, FrameSprite("frame1")); bigFr.preserveAspect = true; bigFr.raycastTarget = false;
            Place(bigFr.transform, new Vector2(0.043f, 0.515f), new Vector2(0.232f, 0.83f)); profileFrameImg = bigFr;
            profileNameText = MakeText(profilePanel.transform, DisplayName(), 20, TextAnchor.MiddleCenter); profileNameText.fontStyle = FontStyle.Bold; profileNameText.color = brown; profileNameText.raycastTarget = false; Place(profileNameText.transform, new Vector2(0.04f, 0.455f), new Vector2(0.235f, 0.515f));
            var lvPill = MakePanel(profilePanel.transform, new Color(1f, 0.8f, 0.25f), Rounded); Place(lvPill.transform, new Vector2(0.085f, 0.40f), new Vector2(0.19f, 0.45f));
            var lvT = MakeText(lvPill.transform, "Lv 1", 15, TextAnchor.MiddleCenter); lvT.fontStyle = FontStyle.Bold; lvT.color = new Color(0.25f, 0.15f, 0f); Place(lvT.transform, Vector2.zero, Vector2.one); profileLevelText = lvT;
            var chipSp = ArtSprite("chip");
            if (chipSp != null) { var ch = MakePanel(profilePanel.transform, Color.white, chipSp); ch.preserveAspect = true; ch.raycastTarget = false; Place(ch.transform, new Vector2(0.055f, 0.33f), new Vector2(0.105f, 0.39f)); }
            profileCoinText = MakeText(profilePanel.transform, "", 20, TextAnchor.MiddleLeft); profileCoinText.fontStyle = FontStyle.Bold; profileCoinText.color = brown; Place(profileCoinText.transform, new Vector2(0.115f, 0.33f), new Vector2(0.25f, 0.39f));
            var winsL = MakeLabel(profilePanel.transform, "wins", "Wins:", 18, TextAnchor.MiddleLeft); SetLabelColor(winsL, brown); Place(winsL.transform, new Vector2(0.055f, 0.27f), new Vector2(0.155f, 0.32f));
            profileWinsText = MakeText(profilePanel.transform, "0", 20, TextAnchor.MiddleLeft); profileWinsText.fontStyle = FontStyle.Bold; profileWinsText.color = brown; Place(profileWinsText.transform, new Vector2(0.16f, 0.27f), new Vector2(0.25f, 0.32f));
            // Editable player name (Neang's request): type your own name and
            // it is saved, then shown in the lobby, at the table and here.
            var nameGo = new GameObject("NameInput"); nameGo.transform.SetParent(profilePanel.transform, false);
            var nameImg = nameGo.AddComponent<Image>(); nameImg.sprite = Rounded; nameImg.type = Image.Type.Sliced; nameImg.color = Color.white;
            Place(nameGo.transform, new Vector2(0.04f, 0.095f), new Vector2(0.25f, 0.155f));
            var nameText = MakeText(nameGo.transform, "", 17, TextAnchor.MiddleCenter); nameText.color = brown; nameText.raycastTarget = false; Place(nameText.transform, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));
            var namePh = MakeText(nameGo.transform, "Your name...", 17, TextAnchor.MiddleCenter); namePh.color = new Color(0.55f, 0.5f, 0.45f); namePh.raycastTarget = false; Place(namePh.transform, new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f));
            // Single clear placeholder: no label-image overlay on the
            // input texts (it stacked repeated labels over the field).
            foreach (var t in new[] { nameText, namePh }) { var lo2 = t.GetComponent<LabelOverlay>(); if (lo2 != null) Destroy(lo2); t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; }
            profileNameInput = nameGo.AddComponent<InputField>();
            profileNameInput.targetGraphic = nameImg; profileNameInput.textComponent = nameText; profileNameInput.placeholder = namePh;
            profileNameInput.characterLimit = 14; profileNameInput.text = PlayerNamePref();
            profileNameInput.onEndEdit.AddListener(SavePlayerName);
            // Landscape keyboard covers the bottom half: lift the whole
            // Profile panel while typing the name, restore after.
            // (lift handled in Update via isFocused; legacy InputField
            // has no onSelect event)
            // Account info box in the empty top-right area of Profile
            // (Neang circled it 2026-12-21): ACCOUNT + email + status +
            // LOGOUT, only here (no ACCOUNT button in the lobby).
            var acctBox = MakePanel(profilePanel.transform, Color.white, Rounded); acctBox.raycastTarget = false;
            Place(acctBox.transform, new Vector2(0.695f, 0.855f), new Vector2(0.925f, 0.955f));
            var acctTitle = MakeText(acctBox.transform, "ACCOUNT", 18, TextAnchor.MiddleCenter);
            acctTitle.fontStyle = FontStyle.Bold; acctTitle.color = brown; acctTitle.raycastTarget = false;
            acctTitle.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var loA = acctTitle.GetComponent<LabelOverlay>(); if (loA != null) Destroy(loA);
            Place(acctTitle.transform, new Vector2(0.03f, 0.74f), new Vector2(0.97f, 0.98f));
            profileEmailText = MakeText(acctBox.transform, "-", 15, TextAnchor.MiddleCenter);
            profileEmailText.color = brown; profileEmailText.raycastTarget = false;
            profileEmailText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var loE = profileEmailText.GetComponent<LabelOverlay>(); if (loE != null) Destroy(loE);
            profileEmailText.resizeTextForBestFit = true; profileEmailText.resizeTextMinSize = 10; profileEmailText.resizeTextMaxSize = 15;
            Place(profileEmailText.transform, new Vector2(0.03f, 0.50f), new Vector2(0.97f, 0.74f));
            profileAccountText = MakeText(acctBox.transform, "", 16, TextAnchor.MiddleCenter);
            profileAccountText.fontStyle = FontStyle.Bold; profileAccountText.raycastTarget = false;
            profileAccountText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var loS = profileAccountText.GetComponent<LabelOverlay>(); if (loS != null) Destroy(loS);
            Place(profileAccountText.transform, new Vector2(0.03f, 0.08f), new Vector2(0.55f, 0.48f));
            profileLogoutButton = MakeButton(acctBox.transform, "LOGOUT", 200, 54, 16, new Color(0.85f, 0.25f, 0.2f));
            Place(profileLogoutButton.transform, new Vector2(0.58f, 0.08f), new Vector2(0.97f, 0.48f));
            profileLogoutButton.onClick.AddListener(() => {
                profilePanel.SetActive(false); // account gate shows again
                if (FirebaseServer.Instance != null)
                {
                    if (FirebaseServer.LoggedIn) FirebaseServer.Instance.Logout();
                    else FirebaseServer.Instance.ShowGate(); // not logged in: Login screen first
                }
            });
            var vdiv = MakePanel(profilePanel.transform, new Color(0.75f, 0.67f, 0.55f), Rounded); Place(vdiv.transform, new Vector2(0.268f, 0.06f), new Vector2(0.272f, 0.82f));
            // right: avatar picker grid (9 pictures)
            var avTitle = MakeLabel(profilePanel.transform, "avatar", "Avatar", 24, TextAnchor.MiddleLeft); SetLabelColor(avTitle, brown); Place(avTitle.transform, new Vector2(0.295f, 0.85f), new Vector2(0.50f, 0.905f));
            // Lifetime W-L per game, on the same row as the Avatar title.
            profileRecordText = MakeText(profilePanel.transform, "", 17, TextAnchor.MiddleRight); profileRecordText.fontStyle = FontStyle.Bold; profileRecordText.color = brown; Place(profileRecordText.transform, new Vector2(0.50f, 0.85f), new Vector2(0.685f, 0.905f));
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
                Place(todayTag.transform, new Vector2(x0 + 0.012f, 0.30f), new Vector2(x0 + 0.102f, 0.345f));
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
            Place(checkinPanel.transform, new Vector2(0.035f, 0.105f), new Vector2(0.965f, 0.995f)); // v18: panel raised, bottom clear of the banner band
            Color brown = new Color(0.30f, 0.13f, 0.08f);
            var ribbon = MakePanel(checkinPanel.transform, new Color(0.04f, 0.42f, 0.36f), Rounded); Place(ribbon.transform, new Vector2(0.02f, 0.865f), new Vector2(0.98f, 0.965f));
            var title = MakeLabel(checkinPanel.transform, "checkintitle", "DAILY CHECK-IN", 38, TextAnchor.MiddleCenter); SetLabelColor(title, Color.white); Place(title.transform, new Vector2(0.25f, 0.88f), new Vector2(0.75f, 0.955f));
            var sub = MakeLabel(checkinPanel.transform, "checkinsub", "Come back every day - day 7 pays the most!", 20, TextAnchor.MiddleCenter); SetLabelColor(sub, brown); Place(sub.transform, new Vector2(0.10f, 0.80f), new Vector2(0.90f, 0.855f));
            checkinCloseButton = MakeButton(checkinPanel.transform, "X", 54, 54, 22, new Color(0.85f, 0.25f, 0.2f));
            Place(checkinCloseButton.transform, new Vector2(0.935f, 0.875f), new Vector2(0.982f, 0.945f));
            checkinCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; checkinPanel.SetActive(false); });
            var xT = checkinCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = Color.white;
            var chipSp = ArtSprite("chip");
            for (int i = 0; i < 7; i++)
            {
                float x0 = 0.051f + i * 0.1307f;
                var cardImg = MakePanel(checkinPanel.transform, new Color(0.05f, 0.45f, 0.38f), Rounded);
                Place(cardImg.transform, new Vector2(x0, 0.36f), new Vector2(x0 + 0.114f, 0.785f));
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
            var tag = MakePanel(checkinPanel.transform, new Color(0.1f, 0.5f, 0.85f), Rounded); Place(tag.transform, new Vector2(0.063f, 0.30f), new Vector2(0.153f, 0.345f)); todayTag = tag.gameObject;
            var tagL = MakeLabel(tag.transform, "today", "Today", 16, TextAnchor.MiddleCenter); SetLabelColor(tagL, Color.white); Place(tagL.transform, new Vector2(0.03f, 0.08f), new Vector2(0.97f, 0.92f));
            // Claim / Watch Ad sit above the reserved ad band: the panel
            // bottom (y 0.03-0.155) is kept clear for a banner ad (Neang
            // 2026-12-13). No live banner is wired yet — Unity Ads banners
            // anchor to screen edges, so placement is decided at Play
            // Store release; this band is the reserved space.
            claimButton = MakeButton(checkinPanel.transform, "claimcoins", "Claim", 300, 64, 22, new Color(0.04f, 0.65f, 0.55f));
            Place(claimButton.transform, new Vector2(0.17f, 0.155f), new Vector2(0.44f, 0.26f));
            claimButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; DoClaimCheckin(); });
            checkinAdButton = MakeButton(checkinPanel.transform, "watchad", "Watch Ad", 340, 64, 22, new Color(0.08f, 0.39f, 0.75f));
            Place(checkinAdButton.transform, new Vector2(0.46f, 0.155f), new Vector2(0.83f, 0.26f));
            ShrinkButtonLabel(checkinAdButton, new Vector2(0.04f, 0.16f), new Vector2(0.68f, 0.84f)); // label left, +5,000 right: no overlap
            checkinAdButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; WatchAdForCoins(); });
            var plus = MakeText(checkinAdButton.transform, "+5,000", 19, TextAnchor.MiddleCenter); plus.fontStyle = FontStyle.Bold; plus.color = Color.white; plus.raycastTarget = false; Place(plus.transform, new Vector2(0.70f, 0f), new Vector2(0.97f, 1f));
            checkinPanel.SetActive(false);
        }

        // ---------- JOIN TABLE panel (the design's second screen) ----------
        void BuildJoinTable(Transform parent)
        {
            joinPanel = new GameObject("JoinTable"); joinPanel.transform.SetParent(parent, false);
            var bgImg = joinPanel.AddComponent<Image>(); bgImg.sprite = Rounded; bgImg.color = new Color(0.32f, 0.07f, 0.08f); bgImg.type = Image.Type.Sliced; Place(joinPanel.transform, new Vector2(0.07f, 0.04f), new Vector2(0.93f, 0.96f));
            Color brown = new Color(1f, 0.85f, 0.4f); // gold labels on the dark-red panel (was brown on cream)

            var title = MakeLabel(joinPanel.transform, "jointitle", "JOIN TABLE", 40, TextAnchor.MiddleCenter); SetLabelColor(title, brown); Place(title.transform, new Vector2(0.30f, 0.85f), new Vector2(0.70f, 0.95f));
            var div = MakePanel(joinPanel.transform, brown, Rounded); Place(div.transform, new Vector2(0.32f, 0.832f), new Vector2(0.68f, 0.85f));

            var vLabel = MakeLabel(joinPanel.transform, "variant", "Room:", 24, TextAnchor.MiddleLeft); SetLabelColor(vLabel, brown); Place(vLabel.transform, new Vector2(0.13f, 0.70f), new Vector2(0.28f, 0.79f));
            joinLeftButton = MakeButton(joinPanel.transform, "<", 60, 60, 26, new Color(0.95f, 0.65f, 0.05f)); Place(joinLeftButton.transform, new Vector2(0.30f, 0.695f), new Vector2(0.365f, 0.795f));
            joinLeftButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CycleVariant(-1); });
            var vBox = MakePanel(joinPanel.transform, new Color(0.20f, 0.05f, 0.06f), Rounded); Place(vBox.transform, new Vector2(0.375f, 0.695f), new Vector2(0.625f, 0.795f));
            joinVariantText = MakeText(vBox.transform, "Fun", 26, TextAnchor.MiddleCenter); joinVariantText.color = brown; joinVariantText.fontStyle = FontStyle.Bold; Place(joinVariantText.transform, Vector2.zero, Vector2.one);
            joinRightButton = MakeButton(joinPanel.transform, ">", 60, 60, 26, new Color(0.95f, 0.65f, 0.05f)); Place(joinRightButton.transform, new Vector2(0.635f, 0.695f), new Vector2(0.70f, 0.795f));
            joinRightButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CycleVariant(1); });

            var pLabel = MakeLabel(joinPanel.transform, "players", "Number of players:", 22, TextAnchor.MiddleLeft); SetLabelColor(pLabel, brown); Place(pLabel.transform, new Vector2(0.13f, 0.55f), new Vector2(0.37f, 0.63f));
            for (int k = 0; k < 4; k++)
            {
                var dot = MakePanel(joinPanel.transform, new Color(0.95f, 0.76f, 0.22f), Circle);
                float dx = 0.135f + k * 0.062f;
                Place(dot.transform, new Vector2(dx, 0.435f), new Vector2(dx + 0.055f, 0.533f));
            }
            var pCount = MakeLabel(joinPanel.transform, "players4", "4 players", 20, TextAnchor.MiddleLeft); SetLabelColor(pCount, brown); Place(pCount.transform, new Vector2(0.13f, 0.36f), new Vector2(0.36f, 0.43f));

            var mLabel = MakeLabel(joinPanel.transform, "modelabel", "Choose a game mode:", 20, TextAnchor.MiddleLeft); SetLabelColor(mLabel, brown); Place(mLabel.transform, new Vector2(0.52f, 0.63f), new Vector2(0.88f, 0.70f));
            var modeCard = MakePanel(joinPanel.transform, new Color(0.30f, 0.06f, 0.07f), Rounded); Place(modeCard.transform, new Vector2(0.54f, 0.33f), new Vector2(0.86f, 0.62f));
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

            // Match set: how many games to play (1 / 3 / 5). Remembered per
            // game in PlayerPrefs ("tienlen_matchlen_tienlen", default 1).
            // Free band y 0.20-0.32, between the players/mode rows and
            // QUICK PLAY (0.07-0.185). Selected button gold, others dark.
            var mlLabel = MakeText(joinPanel.transform, Lang.Tr("Number of games:", "ចំនួនហ្គេម៖"), 20, TextAnchor.MiddleLeft); mlLabel.fontStyle = FontStyle.Bold; mlLabel.color = brown; Place(mlLabel.transform, new Vector2(0.13f, 0.235f), new Vector2(0.38f, 0.305f));
            for (int i = 0; i < 3; i++)
            {
                int li = i;
                float x0 = 0.40f + i * 0.12f;
                var mb = MakeButton(joinPanel.transform, MatchSetLengths[i].ToString(), 100, 60, 24, new Color(0.20f, 0.05f, 0.06f));
                Place(mb.transform, new Vector2(x0, 0.21f), new Vector2(x0 + 0.10f, 0.31f));
                mb.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SetMatchLenPref("tienlen", MatchSetLengths[li]); RefreshMatchLenButtons(); });
                matchLenButtons[i] = mb;
            }
            RefreshMatchLenButtons();

            joinQuickButton = MakeButton(joinPanel.transform, "quickplay", "QUICK PLAY", 320, 64, 27, new Color(0.95f, 0.65f, 0.05f)); Place(joinQuickButton.transform, new Vector2(0.365f, 0.07f), new Vector2(0.635f, 0.185f));
            joinQuickButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; joinPanel.SetActive(false); TryStartGame(); });

            var xPanel = MakePanel(joinPanel.transform, new Color(0.78f, 0.16f, 0.12f), Circle); Place(xPanel.transform, new Vector2(0.895f, 0.875f), new Vector2(0.945f, 0.955f));
            joinCloseButton = xPanel.gameObject.AddComponent<Button>(); joinCloseButton.targetGraphic = xPanel;
            joinCloseButton.onClick.AddListener(() => { SoundManager.Click(); if (Time.time - lastManualTap < 0.5f) return; joinPanel.SetActive(false); });
            var xText = MakeText(xPanel.transform, "X", 24, TextAnchor.MiddleCenter); xText.fontStyle = FontStyle.Bold; Place(xText.transform, Vector2.zero, Vector2.one);

            joinPanel.SetActive(false);
        }
        void RefreshMatchLenButtons()
        {
            int sel = MatchLenPref("tienlen");
            Color gold = new Color(0.95f, 0.73f, 0.22f), dark = new Color(0.20f, 0.05f, 0.06f);
            for (int i = 0; i < 3; i++)
            {
                if (matchLenButtons[i] == null) continue;
                bool on = MatchSetLengths[i] == sel;
                var img = matchLenButtons[i].GetComponent<Image>();
                if (img != null) img.color = on ? gold : dark;
                var cb = matchLenButtons[i].colors;
                cb.normalColor = on ? gold : dark;
                cb.highlightedColor = on ? new Color(1f, 0.8f, 0.35f) : new Color(0.30f, 0.10f, 0.12f);
                cb.pressedColor = new Color(0.85f, 0.6f, 0.15f);
                matchLenButtons[i].colors = cb;
                var t = matchLenButtons[i].GetComponentInChildren<Text>();
                if (t != null) t.color = on ? new Color(0.35f, 0.22f, 0f) : Color.white;
            }
        }
        void OpenJoinTable()
        {
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                if (menuMessageText != null) menuMessageText.text = Lang.Tr("Not enough coins for ", "កាក់មិនគ្រប់សម្រាប់បន្ទប់ ") + GameManager.RoomName + Lang.Tr(" - need ", " — ត្រូវការ ") + FmtCoins(GameManager.EntryFee) + (selectedRoom > 0 ? Lang.Tr(". Pick a smaller room.", "។ រើសបន្ទប់តូចជាង។") : ".");
                return;
            }
            if (joinVariantText != null) joinVariantText.text = GameManager.RoomName;
            RefreshMatchLenButtons();
            joinPanel.SetActive(true);
        }
        void CycleVariant(int dir) { SelectRoom((selectedRoom + dir + RoomNames.Length) % RoomNames.Length); }

        // A room can only be entered with at least its entry fee in the wallet,
        // so nobody can play a room for free (the fee is only taken on a loss).
        void TryStartGame()
        {
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                if (menuMessageText != null) menuMessageText.text = Lang.Tr("Not enough coins for ", "កាក់មិនគ្រប់សម្រាប់បន្ទប់ ") + GameManager.RoomName + Lang.Tr(" - need ", " — ត្រូវការ ") + FmtCoins(GameManager.EntryFee) + (selectedRoom > 0 ? Lang.Tr(". Pick a smaller room.", "។ រើសបន្ទប់តូចជាង។") : ".");
                return;
            }
            if (menuMessageText != null) menuMessageText.text = "";
            ApplyTableTheme(); // table wears the chosen room's theme
            menuPanel.SetActive(false);
            StartMatchSet("tienlen", MatchLenPref("tienlen"));
            Game.StartNewGame();
        }
        void TryPlayAgain()
        {
            gameOverPanel.SetActive(false);
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                EndMatchSet(); // out of coins: back to the lobby, set abandoned
                menuPanel.SetActive(true);
                if (menuMessageText != null) menuMessageText.text = Lang.Tr("Not enough coins for ", "កាក់មិនគ្រប់សម្រាប់បន្ទប់ ") + GameManager.RoomName + (selectedRoom > 0 ? Lang.Tr(" - pick a smaller room.", " — រើសបន្ទប់តូចជាង។") : ".");
                return;
            }
            // Mid-set PLAY AGAIN continues the SAME set; when the set is
            // over it starts a NEW set of the same remembered length.
            if (MatchSetOver) StartMatchSet("tienlen", MatchLenPref("tienlen"));
            Game.StartNewGame();
        }
        // ---------- SETTINGS (cream panel, Neang's reference design) ----------
        // All coordinates inside the panel are fractions of the PANEL
        // (v20: small panel anchored to the RIGHT side of the screen).
        Button SettingsRow(Transform parent, string key, string en, float y, Color brown, out Text stateText, out Image stateImg, float x0 = 0.035f, float x1 = 0.965f, float h = 0.14f)
        {
            float w = x1 - x0;
            var lab = MakeLabel(parent, key, en, 26, TextAnchor.MiddleLeft); SetLabelColor(lab, brown); Place(lab.transform, new Vector2(x0 + 0.015f, y), new Vector2(x0 + w * 0.62f, y + h));
            var b = MakeButton(parent, "ON", 130, 56, 20, new Color(0.05f, 0.55f, 0.52f));
            Place(b.transform, new Vector2(x0 + w * 0.66f, y), new Vector2(x1, y + h));
            stateText = b.GetComponentInChildren<Text>();
            stateImg = MakePanel(b.transform, Color.white, null); stateImg.preserveAspect = true; stateImg.raycastTarget = false;
            Place(stateImg.transform, new Vector2(0.10f, 0.18f), new Vector2(0.90f, 0.82f)); stateImg.gameObject.SetActive(false);
            return b;
        }
        Button SettingsWideRow(Transform parent, string key, string en, float y, Color brown, out Text valueText, out Image valueImg, float x0 = 0.035f, float x1 = 0.965f, float h = 0.14f)
        {
            var b = MakeButton(parent, Lang.KeyText(key, en), 600, 62, 22, new Color(0.87f, 0.84f, 0.78f));
            Place(b.transform, new Vector2(x0, y), new Vector2(x1, y + h));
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
        // ---------- v18 CONSENT + AGE GATE (first launch) ----------
        // Ads do not initialise until the player chooses (AdManager
        // defers with "waiting-consent"). Step 1: age 18+ yes/no.
        // Step 2 (adults): personalised vs contextual, equal buttons,
        // no pre-tick. Under-18: contextual only. Changeable later
        // in Settings (consent row). All 5 languages.
        void BuildConsent(Transform parent)
        {
            consentPanel = new GameObject("Consent");
            consentPanel.transform.SetParent(parent, false);
            var dim = consentPanel.AddComponent<Image>(); dim.color = new Color(0f, 0f, 0f, 0.65f);
            Place(consentPanel.transform, Vector2.zero, Vector2.one);
            var card = MakePanel(consentPanel.transform, new Color(0.95f, 0.93f, 0.87f), Rounded);
            Place(card.transform, new Vector2(0.24f, 0.18f), new Vector2(0.76f, 0.82f));
            Color brown = new Color(0.37f, 0.16f, 0.09f);
            var title = MakeText(card.transform, Lang.Tr("Ads and privacy", "ពាណិជ្ជកម្ម និងឯកជនភាព"), 34, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold; title.color = brown; title.raycastTarget = false;
            Place(title.transform, new Vector2(0.05f, 0.84f), new Vector2(0.95f, 0.97f));
            consentBodyText = MakeText(card.transform, "", 24, TextAnchor.MiddleCenter);
            consentBodyText.color = brown; consentBodyText.raycastTarget = false;
            consentBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(consentBodyText.transform, new Vector2(0.07f, 0.44f), new Vector2(0.93f, 0.82f));
            consentBtnA = MakeButton(card.transform, "", 600, 64, 24, new Color(0.05f, 0.55f, 0.52f));
            Place(consentBtnA.transform, new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.40f));
            consentBtnA.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; lastManualTap = Time.time; ConsentChoice(true); });
            consentBtnB = MakeButton(card.transform, "", 600, 64, 24, new Color(0.45f, 0.45f, 0.50f));
            Place(consentBtnB.transform, new Vector2(0.08f, 0.05f), new Vector2(0.92f, 0.21f));
            consentBtnB.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; lastManualTap = Time.time; ConsentChoice(false); });
            consentStep = 0;
            RefreshConsentDialog();
            consentPanel.SetActive(!TienLen.Monetization.AdManager.ConsentDecided);
        }
        void SetConsentButtonText(Button b, string en, string kh)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) { t.text = Lang.Tr(en, kh); t.font = Lang.CurrentFont; }
        }
        void RefreshConsentDialog()
        {
            if (consentStep == 0)
            {
                consentBodyText.text = Lang.Tr("This game shows ads. Are you 18 or older?", "ហ្គេមនេះមានពាណិជ្ជកម្ម។ តើអ្នកមានអាយុ 18 ឆ្នាំឡើងទៅឬទេ?");
                SetConsentButtonText(consentBtnA, "I am 18 or older", "ខ្ញុំមានអាយុ 18 ឆ្នាំឡើងទៅ");
                SetConsentButtonText(consentBtnB, "I am under 18", "ខ្ញុំអាយុក្រោម 18 ឆ្នាំ");
                consentBtnB.gameObject.SetActive(true);
            }
            else if (consentStep == 1)
            {
                consentBodyText.text = Lang.Tr("Allow personalised ads? Personalised ads use your advertising ID. Contextual ads do not. You can change this in Settings.", "អនុញ្ញាតពាណិជ្ជកម្មផ្ទាល់ខ្លួនឬទេ? ពាណិជ្ជកម្មផ្ទាល់ខ្លួនប្រើលេខសម្គាល់ពាណិជ្ជកម្មរបស់អ្នក។ ពាណិជ្ជកម្មទូទៅមិនប្រើទេ។ អ្នកអាចប្តូរក្នុងការកំណត់បាន។");
                SetConsentButtonText(consentBtnA, "Allow personalised ads", "អនុញ្ញាតពាណិជ្ជកម្មផ្ទាល់ខ្លួន");
                SetConsentButtonText(consentBtnB, "Contextual ads only", "ពាណិជ្ជកម្មទូទៅតែប៉ុណ្ណោះ");
                consentBtnB.gameObject.SetActive(true);
            }
            else
            {
                consentBodyText.text = Lang.Tr("Ads will not be personalised.", "ពាណិជ្ជកម្មនឹងមិនមែនជាផ្ទាល់ខ្លួនទេ។");
                SetConsentButtonText(consentBtnA, "Continue", "បន្ត");
                consentBtnB.gameObject.SetActive(false);
            }
        }
        void ConsentChoice(bool first)
        {
            if (consentStep == 0)
            {
                if (first) { consentStep = 1; RefreshConsentDialog(); }
                else { consentStep = 2; RefreshConsentDialog(); }
                return;
            }
            if (consentStep == 1)
                TienLen.Monetization.AdManager.SetConsent(first, true);
            else
                TienLen.Monetization.AdManager.SetConsent(false, false); // under 18: contextual only
            consentPanel.SetActive(false);
            RefreshBannerGate();
            RefreshSettingsTexts();
        }
        void ToggleConsent()
        {
            bool age18 = TienLen.Monetization.AdManager.Age18;
            bool now = TienLen.Monetization.AdManager.PersonalisedAds;
            // Under-18 stays contextual; adults flip the choice.
            TienLen.Monetization.AdManager.SetConsent(age18 && !now, age18);
            RefreshSettingsTexts();
        }

        void BuildSettings(Transform parent)
        {
            Color brown = new Color(0.37f, 0.16f, 0.09f);
            settingsPanel = new GameObject("Settings"); settingsPanel.transform.SetParent(parent, false);
            // Own canvas above the online panel (sortingOrder 70) so
            // Settings opened from the online table shows on top.
            var setCanvas = settingsPanel.AddComponent<Canvas>();
            setCanvas.overrideSorting = true; setCanvas.sortingOrder = 80;
            settingsPanel.AddComponent<GraphicRaycaster>();
            // v21 (Neang): EXPAND Settings to the screen edges as a
            // right-side drawer - flush to the right edge (right
            // anchor 1.0, no right margin), full height top-to-bottom
            // (y anchors 0 to 1), same ~36% width as v20 (left anchor
            // 0.64). Single column of 6 rows spread across full height.
            var bgI = settingsPanel.AddComponent<Image>(); bgI.color = new Color(0.95f, 0.93f, 0.87f); Place(settingsPanel.transform, new Vector2(0.64f, 0f), new Vector2(1f, 1f));
            var title = MakeLabel(settingsPanel.transform, "settings", "SETTINGS", 34, TextAnchor.MiddleCenter); SetLabelColor(title, brown); Place(title.transform, new Vector2(0.04f, 0.945f), new Vector2(0.82f, 0.99f));
            var div = MakePanel(settingsPanel.transform, brown, Rounded); Place(div.transform, new Vector2(0.04f, 0.928f), new Vector2(0.96f, 0.938f));
            settingsCloseButton = MakeButton(settingsPanel.transform, "X", 54, 54, 22, new Color(0.87f, 0.84f, 0.78f));
            Place(settingsCloseButton.transform, new Vector2(0.855f, 0.945f), new Vector2(0.97f, 0.99f));
            settingsCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CloseSettings(); });
            var xT = settingsCloseButton.GetComponentInChildren<Text>(); if (xT != null) xT.color = brown;
            var sysBar = MakePanel(settingsPanel.transform, new Color(0.05f, 0.05f, 0.06f), Rounded); Place(sysBar.transform, new Vector2(0.04f, 0.862f), new Vector2(0.96f, 0.912f));
            var sysT = MakeLabel(sysBar.transform, "system", "System", 24, TextAnchor.MiddleLeft); SetLabelColor(sysT, new Color(1f, 0.96f, 0.84f)); Place(sysT.transform, new Vector2(0.03f, 0.05f), new Vector2(0.6f, 0.95f));

            musicToggleButton = SettingsRow(settingsPanel.transform, "music", "Music", 0.73f, brown, out musicStateText, out musicStateImg, 0.04f, 0.96f, 0.095f);
            musicToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SoundManager.SetMusic(!SoundManager.MusicOn); RefreshSettingsTexts(); });
            soundToggleButton = SettingsRow(settingsPanel.transform, "sound", "Sound", 0.602f, brown, out soundStateText, out soundStateImg, 0.04f, 0.96f, 0.095f);
            soundToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SoundManager.SetSound(!SoundManager.SoundOn); RefreshSettingsTexts(); });
            energyToggleButton = SettingsRow(settingsPanel.transform, "energy", "Energy saving mode", 0.474f, brown, out energyStateText, out energyStateImg, 0.04f, 0.96f, 0.095f);
            energyToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SetEnergy(PlayerPrefs.GetInt("tienlen_energy", 0) == 0); RefreshSettingsTexts(); });

            cardTypeButton = SettingsWideRow(settingsPanel.transform, "cardtype", "Choose card type", 0.346f, brown, out cardTypeValueText, out cardTypeValueImg, 0.04f, 0.96f, 0.095f);
            cardTypeButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; CycleCardType(); });
            languageButton = SettingsWideRow(settingsPanel.transform, "language", "Change language", 0.218f, brown, out langValueText, out langValueImg, 0.04f, 0.96f, 0.095f);
            languageButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; OpenLanguagePicker(); });
            // v18 consent row: tap toggles personalised/contextual
            // (under-18 stays contextual). Changeable any time.
            consentToggleButton = SettingsWideRow(settingsPanel.transform, "adsconsent", "Personalised ads", 0.09f, brown, out consentValueText, out consentValueImg, 0.04f, 0.96f, 0.095f);
            consentToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; ToggleConsent(); });
            // v19: ads diagnostics removed from Settings (Neang) - log/code only.
            RefreshSettingsTexts();
            settingsPanel.SetActive(false);
        }
        void SetStateVisual(Text txt, Image img, bool on)
        {
            if (Kh) { if (txt != null) txt.gameObject.SetActive(false); if (img != null) { img.sprite = LabelSprite(on ? "on" : "off"); img.gameObject.SetActive(img.sprite != null); } }
            else { if (img != null) img.gameObject.SetActive(false); if (txt != null) { txt.gameObject.SetActive(true); txt.text = on ? Lang.Tr("ON") : Lang.Tr("OFF"); } }
        }
        void SetValueVisual(Text txt, Image img, string enValue, string khKey)
        {
            if (Kh) { if (txt != null) txt.gameObject.SetActive(false); if (img != null) { img.sprite = LabelSprite(khKey); img.gameObject.SetActive(img.sprite != null); } }
            else { if (img != null) img.gameObject.SetActive(false); if (txt != null) { txt.gameObject.SetActive(true); txt.text = Lang.Tr(enValue); } }
        }
        void RefreshSettingsTexts()
        {
            SetStateVisual(musicStateText, musicStateImg, SoundManager.MusicOn);
            SetStateVisual(soundStateText, soundStateImg, SoundManager.SoundOn);
            SetStateVisual(energyStateText, energyStateImg, PlayerPrefs.GetInt("tienlen_energy", 0) == 1);
            bool simple = PlayerPrefs.GetInt("tienlen_cards", 0) == 1;
            SetValueVisual(cardTypeValueText, cardTypeValueImg, simple ? "Cartoon" : "Classic", simple ? "cardsimple" : "cardpic");
            bool personalised = TienLen.Monetization.AdManager.PersonalisedAds;
            SetValueVisual(consentValueText, consentValueImg, personalised ? "Personalised" : "Contextual", personalised ? "personalised" : "contextual");
            if (langValueImg != null) langValueImg.gameObject.SetActive(false);
            if (langValueText != null) { langValueText.gameObject.SetActive(true); langValueText.font = Lang.FontFor(Lang.Current); langValueText.fontSize = 30; langValueText.text = Lang.NativeName(Lang.Current); }
        }
        // Keep only printable ASCII (error strings from the ads SDK can
        // carry characters the runtime font blanks out).
        static string AsciiOnly(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            var sb = new System.Text.StringBuilder(t.Length);
            foreach (char c in t) sb.Append(c >= 32 && c < 127 ? c : '-');
            return sb.ToString();
        }
        void RefreshAdsDiagnostics()
        {
            var am = AdManager.Instance;
            if (bannerStripText != null)
            {
                string txt; bool show = true;
                if (am == null) txt = "Ads loading...";
                else if (am.BannerShown) { txt = ""; show = false; }
                else if (am.BannerState == "error") txt = "Ads banner error: " + AsciiOnly(am.LastBannerError);
                else if (am.BannerState == "simulated") txt = "Ads loading... (WebGL simulation - real banner on Android)";
                else txt = "Ads loading... (init: " + am.InitStateDisplay + ", banner: " + am.BannerState + ")";
                if (bannerStripText.text != txt) bannerStripText.text = txt;
                if (bannerStripText.gameObject.activeSelf != show) bannerStripText.gameObject.SetActive(show);
            }
        }
        void ApplyEnergy() { Application.targetFrameRate = PlayerPrefs.GetInt("tienlen_energy", 0) == 1 ? 30 : 60; }
        void SetEnergy(bool on) { PlayerPrefs.SetInt("tienlen_energy", on ? 1 : 0); PlayerPrefs.Save(); ApplyEnergy(); }
        void CycleCardType()
        {
            int next = PlayerPrefs.GetInt("tienlen_cards", 0) == 0 ? 1 : 0;
            if (!IsDeckOwned(next)) { OpenCoinShop(); return; }
            PlayerPrefs.SetInt("tienlen_cards", next); PlayerPrefs.Save(); RefreshSettingsTexts(); RefreshAll();
        }
        // v17 language picker: five options in their native names, each
        // rendered in its own font. Selecting applies live (full UI
        // rebuild, Settings reopens) - no app restart needed.
        void OpenLanguagePicker()
        {
            if (langPickerPanel != null) Destroy(langPickerPanel);
            Color brown = new Color(0.37f, 0.16f, 0.09f);
            langPickerPanel = new GameObject("LangPicker");
            // Parent to the CANVAS (settingsPanel's parent), not to this
            // MonoBehaviour's transform - the latter has no RectTransform
            // filling the screen, so the picker would be zero-size.
            langPickerPanel.transform.SetParent(settingsPanel.transform.parent, false);
            var dim = langPickerPanel.AddComponent<Image>(); dim.color = new Color(0f, 0f, 0f, 0.55f);
            Place(langPickerPanel.transform, Vector2.zero, Vector2.one);
            var card = MakePanel(langPickerPanel.transform, new Color(0.95f, 0.93f, 0.87f), Rounded);
            Place(card.transform, new Vector2(0.36f, 0.16f), new Vector2(0.72f, 0.84f));
            var title = MakeText(card.transform, Lang.Tr("Language", "ភាសា"), 30, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold; title.color = brown;
            Place(title.transform, new Vector2(0.05f, 0.885f), new Vector2(0.95f, 0.985f));
            for (int i = 0; i < Lang.Count; i++)
            {
                int id = i;
                float yTop = 0.865f - i * 0.155f;
                bool cur = Lang.Current == id;
                var b = MakeButton(card.transform, "", 600, 62, 26,
                    cur ? new Color(0.05f, 0.55f, 0.52f) : new Color(0.87f, 0.84f, 0.78f));
                Place(b.transform, new Vector2(0.06f, yTop - 0.135f), new Vector2(0.94f, yTop));
                var t = b.GetComponentInChildren<Text>();
                if (t != null)
                {
                    t.font = Lang.FontFor(id);
                    t.text = Lang.NativeName(id) + (cur ? "  \u2022" : "");
                    t.color = cur ? Color.white : brown;
                }
                b.onClick.AddListener(() =>
                {
                    if (Time.time - lastManualTap < 0.5f) return;
                    lastManualTap = Time.time;
                    Lang.Set(id);
                    RebuildUI();
                });
            }
            var close = MakeButton(card.transform, "X", 54, 54, 22, new Color(0.87f, 0.84f, 0.78f));
            Place(close.transform, new Vector2(0.88f, 0.90f), new Vector2(0.98f, 0.99f));
            var cx = close.GetComponentInChildren<Text>(); if (cx != null) cx.color = brown;
            close.onClick.AddListener(() => { if (langPickerPanel != null) langPickerPanel.SetActive(false); });
        }
        // The mini-games check this so their own tap fallbacks stay quiet
        // while the shared Settings panel (which sits above them) is open.
        public bool IsSettingsOpen { get { return settingsPanel != null && settingsPanel.activeSelf; } }
        void RebuildUI()
        {
            foreach (Transform child in transform) Destroy(child.gameObject);
            BuildUI();
            OpenSettings();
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
            mainMenuButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; EndMatchSet(); gameOverPanel.SetActive(false); menuPanel.SetActive(true); });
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
            RefreshBannerGate(); // v16: enforce the banner gate every frame
            // Profile name typing: lift panel above landscape keyboard.
            if (profilePanel != null && profilePanel.activeSelf && profileNameInput != null)
            {
                bool typing = profileNameInput.isFocused;
                var rt = (RectTransform)profilePanel.transform;
                float wantY = typing ? 0.38f : 0.045f;
                if (Mathf.Abs(rt.anchorMin.y - wantY) > 0.001f)
                    Place(profilePanel.transform, new Vector2(0.035f, wantY), new Vector2(0.965f, wantY + 0.91f));
            }
            // v13: keep the ads diagnostics live (Settings status line +
            // lobby banner-strip placeholder), twice a second.
            adsDiagTimer -= Time.deltaTime;
            if (adsDiagTimer <= 0f) { adsDiagTimer = 0.5f; RefreshAdsDiagnostics(); }
            // Check real touch first, then mouse (Editor).
            Vector2 pos = Vector2.zero; bool pressed = false;
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) { pos = Input.GetTouch(0).position; pressed = true; }
            else if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; pressed = true; }
            if (!pressed) return;

            // v17: while the language picker is open its own Buttons
            // handle taps; the raw-tap fallback must not fire the
            // Settings/Shop controls underneath it (it bought a frame
            // behind the picker in play-test).
            if (langPickerPanel != null && langPickerPanel.activeSelf) return;
            if (consentPanel != null && consentPanel.activeSelf) return; // v18: dialog buttons only

            if (settingsPanel != null && settingsPanel.activeSelf)
            {
                if (musicToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(musicToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SoundManager.SetMusic(!SoundManager.MusicOn); RefreshSettingsTexts(); }
                else if (soundToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(soundToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SoundManager.SetSound(!SoundManager.SoundOn); RefreshSettingsTexts(); }
                else if (settingsCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(settingsCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CloseSettings(); }
                else if (energyToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(energyToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; SetEnergy(PlayerPrefs.GetInt("tienlen_energy", 0) == 0); RefreshSettingsTexts(); }
                else if (cardTypeButton != null && RectTransformUtility.RectangleContainsScreenPoint(cardTypeButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CycleCardType(); }
                else if (languageButton != null && RectTransformUtility.RectangleContainsScreenPoint(languageButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenLanguagePicker(); }
                else if (consentToggleButton != null && RectTransformUtility.RectangleContainsScreenPoint(consentToggleButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; ToggleConsent(); }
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

            // V21: overlay panels are handled before the mini-game guard, so
            // Profile / Shop / Results still work when opened from inside
            // a mini-game. (Settings / Profile / Check-in above are already
            // handled first for the same reason.)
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
                return;
            }
            if (coinShopPanel != null && coinShopPanel.activeSelf)
            {
                if (shopBackButton != null && RectTransformUtility.RectangleContainsScreenPoint(shopBackButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CloseCoinShop(); }
                else if (shopCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(shopCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; CloseCoinShop(); }
                else
                {
                    bool hit = false;
                    if (shopFrameButtons != null)
                        for (int i = 0; i < 9; i++)
                            if (shopFrameButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(shopFrameButtons[i].GetComponent<RectTransform>(), pos, null))
                            { lastManualTap = Time.time; BuyFrame(i); hit = true; break; }
                    if (!hit && shopDeckButtons != null)
                        for (int d = 0; d < 2; d++)
                            if (shopDeckButtons[d] != null && RectTransformUtility.RectangleContainsScreenPoint(shopDeckButtons[d].GetComponent<RectTransform>(), pos, null))
                            { lastManualTap = Time.time; BuyDeck(d); break; }
                }
                return;
            }

            // V21: mini-game info panel (close / PLAY / deck picker / stake).
            if (miniInfoPanel != null && miniInfoPanel.activeSelf)
            {
                if (miniInfoCloseButton != null && RectTransformUtility.RectangleContainsScreenPoint(miniInfoCloseButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; miniInfoPanel.SetActive(false); }
                else if (miniInfoPlayButton != null && RectTransformUtility.RectangleContainsScreenPoint(miniInfoPlayButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; MiniInfoPlay(); }
                else
                {
                    if (deckPickButtons != null)
                        for (int d = 0; d < 2; d++)
                            if (deckPickButtons[d] != null && RectTransformUtility.RectangleContainsScreenPoint(deckPickButtons[d].GetComponent<RectTransform>(), pos, null))
                            { lastManualTap = Time.time; SelectDeck(d); break; }
                }
                return;
            }

            // V21: shared mini-game results panel (win/lose).
            if (miniResultsPanel != null && miniResultsPanel.activeSelf)
            {
                if (miniResultsAgainButton != null && RectTransformUtility.RectangleContainsScreenPoint(miniResultsAgainButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; MiniResultsPlayAgain(); }
                else if (miniResultsLobbyButton != null && RectTransformUtility.RectangleContainsScreenPoint(miniResultsLobbyButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; HideMiniGameResult(); ReturnToLobby(); }
                return;
            }

            // Defect #3: the Snooker info panel's X is a 54x54 target
            // owned by SnookerGame.cs, and taps a few px outside it do
            // nothing — the play-test clicked 2 px past its right edge
            // (measured: red X pixels end at screen x=1318, the clicks
            // landed at x=1320) and the panel stayed open. Give the X
            // a forgiving manual hit test here, before the IsOpen /
            // IsInfoOpen early-returns below swallow the tap: the X
            // sits at canvas (1290+ox, 220) 54x54, top-anchored, in
            // SnookerGame's 1920-wide layout, so recompute that rect
            // from the live canvas size with a 20 px margin and close
            // back to the lobby on a hit. Taps squarely on the X
            // still fire SnookerGame's own onClick as before.
            if (snooker != null && snooker.IsInfoOpen)
            {
                float cw3, ch3; CardView.CanvasSize(out cw3, out ch3);
                float sc3 = cw3 > 0.01f ? Screen.width / cw3 : 1f;
                float ox3 = Mathf.Max(0f, (cw3 - 1920f) / 2f);
                float m3 = 20f;
                float x0 = (1290f + ox3) * sc3 - m3;
                float x1 = (1290f + 54f + ox3) * sc3 + m3;
                float y1 = Screen.height - 220f * sc3 + m3;
                float y0 = Screen.height - (220f + 54f) * sc3 - m3;
                if (pos.x >= x0 && pos.x <= x1 && pos.y >= y0 && pos.y <= y1)
                { lastManualTap = Time.time; ReturnToLobby(); return; }
            }

            // Online / Progression overlays own their taps; the lobby
            // underneath must stay quiet (same for the account gate).
            if (OnlineRoom.IsOpen || Progression.IsOpen) return;
            if (!FirebaseServer.CanEnter) return;
            // V21: a mini-game handles its own taps while it is open.
            if (khmerChess != null && khmerChess.IsOpen) return;
            if (snooker != null && snooker.IsOpen) return;
            // A module info panel is open — its own buttons handle the tap,
            // so the lobby underneath must stay quiet.
            // Ouk/Snooker's info panels are children of their game panels,
            // so they are only really open when the game panel is open too:
            // a child left active while its parent is hidden (Snooker's
            // info panel at boot) used to swallow every tap here — including
            // all Tien Len card taps — while showing nothing, because
            // IsInfoOpen reads activeSelf, not visibility.
            if ((khmerChess != null && khmerChess.IsOpen && khmerChess.IsInfoOpen) || (snooker != null && snooker.IsOpen && snooker.IsInfoOpen)) return;

            if (menuPanel != null && menuPanel.activeSelf)
            {
                // Every card's PLAY first (they sit on top of the cards):
                // room PLAY selects that room then opens the join panel,
                // mini-game PLAY opens its info panel.
                bool playHit = false;
                if (roomPlayButtons != null)
                    for (int i = 0; i < roomPlayButtons.Length && !playHit; i++)
                        if (roomPlayButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(roomPlayButtons[i].GetComponent<RectTransform>(), pos, null))
                        { lastManualTap = Time.time; SelectRoom(i); OpenJoinTable(); playHit = true; }
                if (!playHit && miniPlayButtons != null)
                    for (int i = 0; i < miniPlayButtons.Length && !playHit; i++)
                        if (miniPlayButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(miniPlayButtons[i].GetComponent<RectTransform>(), pos, null))
                        { lastManualTap = Time.time; OpenMiniGame(i); playHit = true; }
                if (playHit) { }
                else if (lobbyPlayButton != null && RectTransformUtility.RectangleContainsScreenPoint(lobbyPlayButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenJoinTable(); }
                else if (lobbyExitButton != null && RectTransformUtility.RectangleContainsScreenPoint(lobbyExitButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; Application.Quit(); }
                else if (menuSettingsButton != null && RectTransformUtility.RectangleContainsScreenPoint(menuSettingsButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenSettings(); }
                else if (profileButton != null && RectTransformUtility.RectangleContainsScreenPoint(profileButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenProfile(); }
                else if (storeButton != null && RectTransformUtility.RectangleContainsScreenPoint(storeButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoStore(); }
                else if (checkinButton != null && RectTransformUtility.RectangleContainsScreenPoint(checkinButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; DoCheckin(); }
                else if (coinBarButton != null && RectTransformUtility.RectangleContainsScreenPoint(coinBarButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenGetCoins(); }
                else if (friendButton != null && RectTransformUtility.RectangleContainsScreenPoint(friendButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OnlineRoom.Open(); }
                else if (inboxButton != null && RectTransformUtility.RectangleContainsScreenPoint(inboxButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; Progression.Open(); }
                else if (tournamentButton != null && RectTransformUtility.RectangleContainsScreenPoint(tournamentButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; Progression.Open(); }
                else if (freeCoinsLobbyButton != null && RectTransformUtility.RectangleContainsScreenPoint(freeCoinsLobbyButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; OpenGetCoins(); }
                else
                {
                    bool cardHit = false;
                    if (miniButtons != null)
                        for (int i = 0; i < miniButtons.Length && !cardHit; i++)
                            if (miniButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(miniButtons[i].GetComponent<RectTransform>(), pos, null))
                            { lastManualTap = Time.time; OpenMiniGame(i); cardHit = true; }
                    if (!cardHit && roomButtons != null)
                        for (int i = 0; i < RoomNames.Length && !cardHit; i++)
                            if (roomButtons[i] != null && RectTransformUtility.RectangleContainsScreenPoint(roomButtons[i].GetComponent<RectTransform>(), pos, null))
                            { lastManualTap = Time.time; SelectRoom(i); cardHit = true; }
                }
                return;
            }

            if (gameOverPanel != null && gameOverPanel.activeSelf)
            {
                if (playAgainButton != null && RectTransformUtility.RectangleContainsScreenPoint(playAgainButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; TryPlayAgain(); }
                else if (mainMenuButton != null && RectTransformUtility.RectangleContainsScreenPoint(mainMenuButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; EndMatchSet(); gameOverPanel.SetActive(false); menuPanel.SetActive(true); }
                return;
            }

            // Table-screen corner buttons work on every tap, not only on the
            // human's turn.
            if (tableExitButton != null && RectTransformUtility.RectangleContainsScreenPoint(tableExitButton.GetComponent<RectTransform>(), pos, null))
            { lastManualTap = Time.time; EndMatchSet(); if (Game != null) Game.StopGame(); menuPanel.SetActive(true); RefreshAll(); return; }
            if (tableSettingsButton != null && RectTransformUtility.RectangleContainsScreenPoint(tableSettingsButton.GetComponent<RectTransform>(), pos, null))
            { lastManualTap = Time.time; OpenSettings(); return; }

            if (Game == null || !Game.WaitingForHuman) return;

            if (handArea != null)
            {
                // Rightmost first: hand cards overlap slightly (spacing
                // -10), so the topmost (right) card must win the tap,
                // matching what the player sees. Vertical margin 14 px
                // keeps the bottom edge tappable; no horizontal margin,
                // or it would steal taps from the neighbouring card.
                for (int ci = handArea.childCount - 1; ci >= 0; ci--)
                {
                    var child = handArea.GetChild(ci);
                    var v = child.GetComponent<CardView>(); if (v == null) continue;
                    var crt = child.GetComponent<RectTransform>();
                    var corners = new Vector3[4]; crt.GetWorldCorners(corners);
                    float minX = Mathf.Min(corners[0].x, corners[2].x), maxX = Mathf.Max(corners[0].x, corners[2].x);
                    float minY = Mathf.Min(corners[0].y, corners[2].y) - 14f, maxY = Mathf.Max(corners[0].y, corners[2].y) + 14f;
                    if (pos.x >= minX && pos.x <= maxX && pos.y >= minY && pos.y <= maxY)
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
            RefreshTienlenTally();
            if (menuCoinText != null) menuCoinText.text = Lang.Tr("Coins: ", "") + FmtCoins(CoinWallet.Balance);
            if (getCoinsBalanceText != null) getCoinsBalanceText.text = Lang.Tr("Coins: ", "សមតុល្យកាក់៖ ") + FmtCoins(CoinWallet.Balance);
            if (levelText != null) levelText.text = Progression.RankName();
            for (int i = 0; i < 3; i++) if (seatCoinTexts[i] != null) seatCoinTexts[i].text = FmtCoins(botCoins[i]);
            if (Game != null && Game.Players.Count == 4)
            {
                if (opponentsText != null) opponentsText.text = "Bot 1: " + Game.Players[1].Hand.Count + "   Bot 2: " + Game.Players[2].Hand.Count + "   Bot 3: " + Game.Players[3].Hand.Count;
                for (int i = 0; i < 3; i++) if (seatCountTexts[i] != null) seatCountTexts[i].text = Game.Players[i + 1].Hand.Count + Lang.Tr(" cards", "");
                foreach (Transform child in handArea) Destroy(child.gameObject);
                foreach (var card in Game.Human.Hand)
                {
                    var hv = CardView.Create(handArea, card, clickable: true);
                    var hle = hv.GetComponent<LayoutElement>();
                    // Bigger hand cards (Neang 2026-12-13): 96 wide with a
                    // slight overlap (spacing -10) — all 13 fit the hand
                    // area (13*96 - 12*10 = 1128 of 1152 px) and each
                    // exposed strip stays 86 px wide for tapping.
                    if (hle != null) { hle.preferredWidth = 96f; hle.preferredHeight = 96f / 0.72f; }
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
        // Live set tally on the Tien Len table (O5): same text as the
        // mini-games' RefreshTally — shown only while a match set is
        // active, using the shared MatchSetTallyText(). Called from
        // RefreshAll, which already runs on game start, after every
        // play / pass (each trick) and on game over.
        void RefreshTienlenTally()
        {
            if (tienlenTallyText == null) return;
            if (MatchSetActive)
            {
                tienlenTallyText.gameObject.SetActive(true);
                tienlenTallyText.text = MatchSetTallyText();
            }
            else tienlenTallyText.gameObject.SetActive(false);
        }
        public void ShowMessage(string msg) { if (messageText) messageText.text = TranslateMsg(msg); }
        // Khmer versions of GameManager's (English) message templates. These
        // transient lines use the Khmer font; fixed labels use pictures.
        string TranslateMsg(string msg)
        {
            if (!Kh)
            {
                // VI/TH/LO: exact template lookup, then pattern fragments.
                string exact = Lang.Tr(msg);
                if (exact != msg) return exact;
                if (msg.EndsWith(" passes")) return msg.Substring(0, msg.Length - 7) + Lang.Tr(" passes");
                if (msg.Contains(" starts (has the 3")) { var n2 = msg.Substring(0, msg.IndexOf(" starts")); return n2 + Lang.Tr(" starts (has the 3 of Spades)"); }
                if (msg.StartsWith("New round - ") && msg.EndsWith(" leads")) { var n3 = msg.Substring(12, msg.Length - 18); return string.Format(Lang.Tr("New round - {0} leads"), n3); }
                if (msg.StartsWith("First turn:")) return Lang.Tr("First turn: you must play the 3 of Spades");
                if (msg.StartsWith("Too weak")) return Lang.Tr("Too weak - cannot beat the table");
                if (msg.StartsWith("You are leading")) return Lang.Tr("You are leading - you cannot pass");
                return msg;
            }
            if (msg == "Tap a card first, then tap Play") return "ចុចជ្រើសបៀរសិន រួចចុចលេង";
            if (msg == "Not a valid combo") return "បៀរមិនត្រូវតាមច្បាប់";
            if (msg.StartsWith("First turn:")) return "វេនដំបូង៖ ត្រូវលេង ៣ ប៉ីក មុនគេ";
            if (msg.StartsWith("Too weak")) return "បៀរតូចជាងគេលើតុ វាយមិនឈ្នះ";
            if (msg.StartsWith("You are leading")) return "អ្នកនាំលេង — រំលងមិនបាន";
            if (msg.EndsWith(" passes")) return msg.Substring(0, msg.Length - 7) + " រំលង";
            if (msg.Contains(" starts (has the 3")) { var n = msg.Substring(0, msg.IndexOf(" starts")); return n + " ចាប់ផ្តើមមុន (មាន ៣ ប៉ីក)"; }
            if (msg.StartsWith("New round - ") && msg.EndsWith(" leads")) { var n = msg.Substring(12, msg.Length - 18); return "ជុំថ្មី — " + n + " នាំលេង"; }
            return msg;
        }
        public void ShowPlayed(Player player, List<Card> cards)
        {
            ShowMessage(player.Name + Lang.Tr(" played ", " លេងបៀរ ") + cards.Count + Lang.Tr(" card(s)", ""));
            foreach (Transform child in tableArea) Destroy(child.gameObject);
            int n = cards.Count;
            float w = Mathf.Min(100f, (700f - (n - 1) * 4f) / Mathf.Max(1, n)); // played cards a bit bigger too (was cap 92 / budget 680)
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
            // The completed game counts toward the match set (exactly once:
            // FinishGame calls this once per game) and toward the lifetime
            // record (Tien Len wins keep "tienlen_wins" below; losses are
            // added by RecordMatchGame as "tienlen_losses").
            RecordMatchGame(humanWon, false);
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
            string setLines = MatchSetActive ? "\n" + MatchSetTallyText() : "";
            if (MatchSetOver) setLines += "\n" + MatchSetFinalText();
            if (Kh && gameOverImg != null)
            {
                gameOverImg.sprite = LabelSprite(humanWon ? "winyou" : "winbot" + winnerIndex);
                gameOverImg.gameObject.SetActive(gameOverImg.sprite != null);
                gameOverText.text = (humanWon ? "+" + FmtCoins(GameManager.WinReward) : "-" + FmtCoins(GameManager.EntryFee)) + " កាក់\nសមតុល្យកាក់៖ " + FmtCoins(CoinWallet.Balance) + (CoinWallet.Balance <= 0 ? "\n" : "") + setLines;
            }
            else
            {
                gameOverText.text = (humanWon ? Lang.Tr("YOU WIN! ") : winnerName + Lang.Tr(" wins. ")) + (instant ? Lang.Tr("(Instant win!) ") : "") + (humanWon ? "+" + GameManager.WinReward : "-" + GameManager.EntryFee) + Lang.Tr(" coins\nCoins: ") + CoinWallet.Balance + (CoinWallet.Balance <= 0 ? Lang.Tr("\nNo coins? Tap 'Free Coins' in the menu.") : "") + setLines;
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
