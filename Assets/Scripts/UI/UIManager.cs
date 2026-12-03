using System.Collections.Generic; using UnityEngine; using UnityEngine.UI;
using TienLen.Core; using TienLen.Game; using TienLen.Monetization;
namespace TienLen.UI
{
    // Builds ALL UI in code with uGUI, so the scene needs no manual setup.
    // V2 look (original, in the style of classic phone card games):
    // blue gradient background, dark-green felt oval table in the centre,
    // player seats around the table (human at the bottom, 3 AI bots with
    // avatar circles + card counts), gold Play button on the main menu.
    public class UIManager : MonoBehaviour
    {
        public GameManager Game;
        private Text messageText, coinText, menuCoinText, opponentsText, turnText;
        private Transform tableArea, handArea;
        private Button playButton, passButton;
        private Button menuPlayButton, playAgainButton, mainMenuButton;
        private Button menuSettingsButton, musicToggleButton, soundToggleButton, settingsCloseButton;
        private Button[] roomButtons; private Text roomLabel, menuMessageText; private int selectedRoom;
        private GameObject settingsPanel;
        private float lastManualTap = -10f;
        private int tapCount; // V11 tap test: counts touches seen by Update()
        private GameObject menuPanel, gameOverPanel;
        private Text gameOverText;
        private readonly Text[] seatCountTexts = new Text[3];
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
        private static Sprite CircleSprite()
        {
            int s = 128; var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color32[s * s]; float c = (s - 1) / 2f;
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                px[y * s + x] = d <= c ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        }
        private static Sprite RoundedSprite()
        {
            int w = 96, h = 96, r = 22; var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int cx = Mathf.Clamp(x, r, w - 1 - r), cy = Mathf.Clamp(y, r, h - 1 - r);
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                bool inside = (x >= r && x <= w - 1 - r) || (y >= r && y <= h - 1 - r) || d <= r;
                px[y * w + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
        }
        private static Sprite circleSprite, roundedSprite;
        private static Sprite Circle { get { if (circleSprite == null) circleSprite = CircleSprite(); return circleSprite; } }
        private static Sprite Rounded { get { if (roundedSprite == null) roundedSprite = RoundedSprite(); return roundedSprite; } }
        private static Sprite BlueGradient { get { return GradientSprite(new Color(0.35f, 0.65f, 0.98f), new Color(0.04f, 0.16f, 0.48f)); } }

        // ---------- widget helpers ----------
        private Text MakeText(Transform parent, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>(); t.raycastTarget = false; t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = text; t.fontSize = size; t.alignment = anchor; t.color = Color.white; return t;
        }
        private Image MakePanel(Transform parent, Color color, Sprite sprite)
        {
            var go = new GameObject("Panel"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = color; if (sprite != null) img.sprite = sprite; return img;
        }
        private Button MakeButton(Transform parent, string text) { return MakeButton(parent, text, 170, 54, 22, new Color(0.1f, 0.5f, 0.22f)); }
        private Button MakeButton(Transform parent, string text, float width, float height, int fontSize, Color color)
        {
            var go = new GameObject("Btn_" + text); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = Rounded; img.color = color;
            var b = go.AddComponent<Button>(); b.targetGraphic = img; b.onClick.AddListener(() => SoundManager.Click());
            var t = MakeText(go.transform, text, fontSize, TextAnchor.MiddleCenter); t.fontStyle = FontStyle.Bold;
            var rt = t.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var le = go.AddComponent<LayoutElement>(); le.preferredWidth = width; le.preferredHeight = height;
            return b;
        }
        private void Stretch(RectTransform rt, Vector2 min, Vector2 max) { rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero; }
        private void Place(Transform t, Vector2 min, Vector2 max) { Stretch(t.GetComponent<RectTransform>(), min, max); }

        // One AI seat: dark pill + avatar circle with initials + name/count text.
        private Text MakeSeat(Transform parent, string name, string initials, Color avatarColor, Vector2 min, Vector2 max)
        {
            var panel = MakePanel(parent, new Color(0, 0, 0, 0.35f), Rounded); Place(panel.transform, min, max);
            var avatar = MakePanel(panel.transform, avatarColor, Circle);
            Place(avatar.transform, new Vector2(0.28f, 0.48f), new Vector2(0.72f, 0.97f));
            var ini = MakeText(avatar.transform, initials, 20, TextAnchor.MiddleCenter); ini.fontStyle = FontStyle.Bold; Place(ini.transform, Vector2.zero, Vector2.one);
            var nm = MakeText(panel.transform, name, 17, TextAnchor.MiddleCenter); nm.fontStyle = FontStyle.Bold; Place(nm.transform, new Vector2(0, 0.24f), new Vector2(1, 0.5f));
            var count = MakeText(panel.transform, "", 16, TextAnchor.MiddleCenter); Place(count.transform, new Vector2(0, 0.0f), new Vector2(1, 0.26f));
            return count;
        }

        public void BuildUI()
        {
            // V12: LANDSCAPE, as Neang asked (like the reference game).
            // The UI below is now designed WIDE (1920x1080) - V5's stretched
            // ovals came from forcing landscape on a portrait-designed UI.
            // Lock landscape at runtime too, not only in PlayerSettings.
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            if (SoundManager.Instance == null) { var smGo = new GameObject("SoundManager"); smGo.AddComponent<SoundManager>(); }
            var canvasGo = new GameObject("Canvas"); canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            { var es = new GameObject("EventSystem"); es.AddComponent<UnityEngine.EventSystems.EventSystem>(); es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>(); }

            // Blue gradient background (whole game)
            var bg = MakePanel(canvasGo.transform, Color.white, BlueGradient); Place(bg.transform, Vector2.zero, Vector2.one);

            // Dark-green felt oval table in the centre
            var felt = MakePanel(canvasGo.transform, new Color(0.03f, 0.36f, 0.15f), Circle); Place(felt.transform, new Vector2(0.17f, 0.15f), new Vector2(0.83f, 0.87f));
            var feltInner = MakePanel(canvasGo.transform, new Color(0.05f, 0.46f, 0.2f), Circle); Place(feltInner.transform, new Vector2(0.20f, 0.19f), new Vector2(0.80f, 0.83f));

            // Coin pill, top-left
            var coinPill = MakePanel(canvasGo.transform, new Color(0, 0, 0, 0.4f), Rounded); Place(coinPill.transform, new Vector2(0.01f, 0.90f), new Vector2(0.19f, 0.985f));
            coinText = MakeText(coinPill.transform, "", 22, TextAnchor.MiddleCenter); coinText.fontStyle = FontStyle.Bold; Place(coinText.transform, Vector2.zero, Vector2.one);
            opponentsText = MakeText(canvasGo.transform, "", 16, TextAnchor.UpperRight); Place(opponentsText.transform, new Vector2(0.68f, 0.915f), new Vector2(0.99f, 0.985f));

            // AI seats around the table: left, top, right (human is at the bottom)
            seatCountTexts[0] = MakeSeat(canvasGo.transform, "Bot 1", "B1", new Color(0.95f, 0.55f, 0.15f), new Vector2(0.005f, 0.36f), new Vector2(0.115f, 0.68f));
            seatCountTexts[1] = MakeSeat(canvasGo.transform, "Bot 2", "B2", new Color(0.55f, 0.35f, 0.9f), new Vector2(0.435f, 0.86f), new Vector2(0.565f, 0.995f));
            seatCountTexts[2] = MakeSeat(canvasGo.transform, "Bot 3", "B3", new Color(0.1f, 0.65f, 0.7f), new Vector2(0.885f, 0.36f), new Vector2(0.995f, 0.68f));
            var youLabel = MakeText(canvasGo.transform, "YOU", 17, TextAnchor.MiddleLeft); youLabel.fontStyle = FontStyle.Bold; Place(youLabel.transform, new Vector2(0.015f, 0.27f), new Vector2(0.10f, 0.33f));

            messageText = MakeText(canvasGo.transform, "", 22, TextAnchor.MiddleCenter); Place(messageText.transform, new Vector2(0.30f, 0.74f), new Vector2(0.70f, 0.84f));
            turnText = MakeText(canvasGo.transform, "", 20, TextAnchor.MiddleCenter); Place(turnText.transform, new Vector2(0.30f, 0.265f), new Vector2(0.70f, 0.325f));

            var tableGo = new GameObject("Table"); tableGo.transform.SetParent(canvasGo.transform, false);
            var tl = tableGo.AddComponent<HorizontalLayoutGroup>(); tl.spacing = 4; tl.childAlignment = TextAnchor.MiddleCenter;
            Place(tableGo.transform, new Vector2(0.32f, 0.32f), new Vector2(0.68f, 0.70f)); tableArea = tableGo.transform;

            var handGo = new GameObject("Hand"); handGo.transform.SetParent(canvasGo.transform, false);
            var hl = handGo.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 4; hl.childAlignment = TextAnchor.MiddleCenter;
            Place(handGo.transform, new Vector2(0.10f, 0.02f), new Vector2(0.72f, 0.25f)); handArea = handGo.transform;

            var btnRow = new GameObject("Buttons"); btnRow.transform.SetParent(canvasGo.transform, false);
            btnRow.AddComponent<VerticalLayoutGroup>().spacing = 8;
            Place(btnRow.transform, new Vector2(0.75f, 0.02f), new Vector2(0.90f, 0.25f));
            playButton = MakeButton(btnRow.transform, "Play", 150, 56, 22, new Color(0.85f, 0.6f, 0.05f));
            passButton = MakeButton(btnRow.transform, "Pass", 150, 56, 22, new Color(0.25f, 0.3f, 0.4f));
            playButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Game.HumanPlay(SelectedCards()); });
            passButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Game.HumanPass(); });

            BuildMenu(canvasGo.transform); BuildGameOver(canvasGo.transform); BuildSettings(canvasGo.transform);
            RefreshAll();
        }

        void BuildMenu(Transform parent)
        {
            // Main menu: blue gradient, big title, coin balance at top, big Play button.
            menuPanel = new GameObject("MainMenu"); menuPanel.transform.SetParent(parent, false);
            var menuBg = menuPanel.AddComponent<Image>(); menuBg.sprite = BlueGradient; menuBg.color = Color.white; Place(menuPanel.transform, Vector2.zero, Vector2.one);

            var coinPill = MakePanel(menuPanel.transform, new Color(0, 0, 0, 0.4f), Rounded); Place(coinPill.transform, new Vector2(0.41f, 0.925f), new Vector2(0.59f, 0.99f));
            menuCoinText = MakeText(coinPill.transform, "", 22, TextAnchor.MiddleCenter); menuCoinText.fontStyle = FontStyle.Bold; Place(menuCoinText.transform, Vector2.zero, Vector2.one);

            menuMessageText = MakeText(menuPanel.transform, "", 20, TextAnchor.MiddleCenter); menuMessageText.color = new Color(1f, 0.85f, 0.4f); Place(menuMessageText.transform, new Vector2(0.28f, 0.86f), new Vector2(0.72f, 0.92f));
            var felt = MakePanel(menuPanel.transform, new Color(0.03f, 0.36f, 0.15f), Circle); Place(felt.transform, new Vector2(0.30f, 0.58f), new Vector2(0.70f, 0.85f));
            var title = MakeText(menuPanel.transform, "TI\u1EBEN L\u00CAN", 68, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; Place(title.transform, new Vector2(0.31f, 0.61f), new Vector2(0.69f, 0.83f));
            var sub = MakeText(menuPanel.transform, "Tien Len Mien Nam - Card Game", 22, TextAnchor.MiddleCenter); Place(sub.transform, new Vector2(0.31f, 0.52f), new Vector2(0.69f, 0.58f));

            var col = new GameObject("MenuButtons"); col.transform.SetParent(menuPanel.transform, false);
            var v = col.AddComponent<VerticalLayoutGroup>(); v.spacing = 8; v.childAlignment = TextAnchor.MiddleCenter;
            Place(col.transform, new Vector2(0.415f, 0.04f), new Vector2(0.585f, 0.36f));
            menuPlayButton = MakeButton(col.transform, "PLAY", 280, 64, 30, new Color(0.95f, 0.65f, 0.05f));
            menuPlayButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; Debug.Log("PLAY tapped - starting game"); TryStartGame(); });
            MakeButton(col.transform, "Free Coins (Ad)", 240, 42, 18, new Color(0.1f, 0.55f, 0.3f)).onClick.AddListener(() => AdManager.Instance.ShowRewarded(ok => { if (ok) { CoinWallet.Add(200); RefreshAll(); ShowMessage("+200 coins"); } }));
            MakeButton(col.transform, "Shop - Buy Coins", 240, 42, 18, new Color(0.2f, 0.4f, 0.85f)).onClick.AddListener(() => IAPManager.Instance.BuyProduct(IAPManager.CoinsSmall));
            MakeButton(col.transform, "Remove Ads", 240, 42, 18, new Color(0.45f, 0.3f, 0.8f)).onClick.AddListener(() => IAPManager.Instance.BuyProduct(IAPManager.RemoveAds));
            menuSettingsButton = MakeButton(col.transform, "Settings", 240, 42, 18, new Color(0.35f, 0.35f, 0.42f));
            menuSettingsButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; settingsPanel.SetActive(true); RefreshSettingsTexts(); });
            BuildRooms(menuPanel.transform);

            // V6: how to play, in plain words, so a new player is never stuck
            // tapping Play with no card chosen.
            var hint = MakeText(menuPanel.transform, "How to play: tap PLAY, then tap your 3 of Spades card, then tap Play", 18, TextAnchor.MiddleCenter);
            Place(hint.transform, new Vector2(0.01f, 0.01f), new Vector2(0.40f, 0.08f));
        }
        // ---------- Rooms (added at Neang's request, like the reference game) ----------
        void BuildRooms(Transform parent)
        {
            var roomRow = new GameObject("RoomRow"); roomRow.transform.SetParent(parent, false);
            var hg = roomRow.AddComponent<HorizontalLayoutGroup>(); hg.spacing = 10; hg.childAlignment = TextAnchor.MiddleCenter;
            Place(roomRow.transform, new Vector2(0.30f, 0.435f), new Vector2(0.70f, 0.50f));
            roomButtons = new Button[3];
            roomButtons[0] = MakeButton(roomRow.transform, "FUN", 200, 48, 20, new Color(0.95f, 0.65f, 0.05f));
            roomButtons[1] = MakeButton(roomRow.transform, "PRO", 200, 48, 20, new Color(0.25f, 0.3f, 0.4f));
            roomButtons[2] = MakeButton(roomRow.transform, "VIP", 200, 48, 20, new Color(0.25f, 0.3f, 0.4f));
            for (int i = 0; i < 3; i++) { int idx = i; roomButtons[i].onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SelectRoom(idx); }); }
            roomLabel = MakeText(parent, "", 19, TextAnchor.MiddleCenter); Place(roomLabel.transform, new Vector2(0.30f, 0.385f), new Vector2(0.70f, 0.43f));
            selectedRoom = 0; GameManager.SetRoom("Fun", 100, 300); RefreshRoomUI();
        }
        void SelectRoom(int i)
        {
            selectedRoom = i;
            if (i == 0) GameManager.SetRoom("Fun", 100, 300);
            else if (i == 1) GameManager.SetRoom("Pro", 500, 1500);
            else GameManager.SetRoom("VIP", 2000, 6000);
            if (menuMessageText != null) menuMessageText.text = "";
            RefreshRoomUI();
        }
        void RefreshRoomUI()
        {
            for (int i = 0; i < 3; i++) if (roomButtons != null && roomButtons[i] != null)
                roomButtons[i].GetComponent<Image>().color = i == selectedRoom ? new Color(0.95f, 0.65f, 0.05f) : new Color(0.25f, 0.3f, 0.4f);
            if (roomLabel != null) roomLabel.text = "Room: " + GameManager.RoomName + "   -   Win +" + GameManager.WinReward + " / Lose -" + GameManager.EntryFee;
        }
        // A room can only be entered with at least its entry fee in the wallet,
        // so nobody can play VIP for free (the fee is only taken on a loss).
        void TryStartGame()
        {
            if (CoinWallet.Balance < GameManager.EntryFee)
            {
                if (menuMessageText != null) menuMessageText.text = "Not enough coins for " + GameManager.RoomName + " - need " + GameManager.EntryFee + ". Pick a smaller room.";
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
                if (menuMessageText != null) menuMessageText.text = "Not enough coins for " + GameManager.RoomName + " - pick a smaller room.";
                return;
            }
            Game.StartNewGame();
        }
        void BuildSettings(Transform parent)
        {
            settingsPanel = new GameObject("Settings"); settingsPanel.transform.SetParent(parent, false);
            settingsPanel.AddComponent<Image>().color = new Color(0.02f, 0.08f, 0.25f, 0.96f); Place(settingsPanel.transform, Vector2.zero, Vector2.one);
            var title = MakeText(settingsPanel.transform, "SETTINGS", 40, TextAnchor.MiddleCenter); title.fontStyle = FontStyle.Bold; Place(title.transform, new Vector2(0.1f, 0.78f), new Vector2(0.9f, 0.9f));
            var col = new GameObject("SettingsButtons"); col.transform.SetParent(settingsPanel.transform, false);
            col.AddComponent<VerticalLayoutGroup>().spacing = 12; Place(col.transform, new Vector2(0.40f, 0.22f), new Vector2(0.60f, 0.74f));
            musicToggleButton = MakeButton(col.transform, "Music: ON", 260, 64, 24, new Color(0.1f, 0.55f, 0.3f));
            musicToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SoundManager.SetMusic(!SoundManager.MusicOn); RefreshSettingsTexts(); });
            soundToggleButton = MakeButton(col.transform, "Sound: ON", 260, 64, 24, new Color(0.2f, 0.4f, 0.85f));
            soundToggleButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; SoundManager.SetSound(!SoundManager.SoundOn); RefreshSettingsTexts(); });
            settingsCloseButton = MakeButton(col.transform, "Close", 260, 64, 24, new Color(0.95f, 0.65f, 0.05f));
            settingsCloseButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; settingsPanel.SetActive(false); });
            RefreshSettingsTexts();
            settingsPanel.SetActive(false);
        }
        void RefreshSettingsTexts()
        {
            if (musicToggleButton != null) { var t = musicToggleButton.GetComponentInChildren<Text>(); if (t != null) t.text = SoundManager.MusicOn ? "Music: ON" : "Music: OFF"; }
            if (soundToggleButton != null) { var t = soundToggleButton.GetComponentInChildren<Text>(); if (t != null) t.text = SoundManager.SoundOn ? "Sound: ON" : "Sound: OFF"; }
        }
        void BuildGameOver(Transform parent)
        {
            gameOverPanel = new GameObject("GameOver"); gameOverPanel.transform.SetParent(parent, false);
            gameOverPanel.AddComponent<Image>().color = new Color(0.02f, 0.08f, 0.25f, 0.92f); Place(gameOverPanel.transform, Vector2.zero, Vector2.one);
            gameOverText = MakeText(gameOverPanel.transform, "", 36, TextAnchor.MiddleCenter); Place(gameOverText.transform, new Vector2(0.2f, 0.48f), new Vector2(0.8f, 0.92f));
            var col = new GameObject("OverButtons"); col.transform.SetParent(gameOverPanel.transform, false);
            col.AddComponent<VerticalLayoutGroup>().spacing = 10; Place(col.transform, new Vector2(0.43f, 0.14f), new Vector2(0.57f, 0.44f));
            playAgainButton = MakeButton(col.transform, "Play Again", 220, 58, 22, new Color(0.95f, 0.65f, 0.05f));
            playAgainButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; TryPlayAgain(); });
            mainMenuButton = MakeButton(col.transform, "Main Menu", 220, 58, 22, new Color(0.1f, 0.5f, 0.22f));
            mainMenuButton.onClick.AddListener(() => { if (Time.time - lastManualTap < 0.5f) return; gameOverPanel.SetActive(false); menuPanel.SetActive(true); });
            gameOverPanel.SetActive(false);
        }

        // V8 safety net: a second, independent tap path.
        // The V5 phone build rendered the buttons but their clicks never fired,
        // and the exact cause cannot be proved from code alone. So the critical
        // taps (menu PLAY, card selection, Play/Pass, game-over buttons) are
        // ALSO checked here from the raw touch/mouse position each time the
        // finger goes down. Whichever path works, the game responds; when this
        // fallback acts it stamps the time, and the normal Button listeners
        // ignore the duplicate click that follows.
        void Update()
        {
            // V11: check real touch first, then mouse (Editor). V10 only used
            // GetMouseButtonDown, so if a phone touch never became a mouse
            // event, both tap paths stayed silent.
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
                return;
            }

            if (menuPanel != null && menuPanel.activeSelf)
            {
                // V11 tap test: any touch on the menu shows "Tap 1", "Tap 2"...
                // in the gold text at the top, so Neang can see whether the
                // phone's touch reaches the game at all.
                tapCount++;
                if (menuMessageText != null) menuMessageText.text = "Tap " + tapCount;
                if (menuPlayButton != null && RectTransformUtility.RectangleContainsScreenPoint(menuPlayButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; TryStartGame(); }
                else if (menuSettingsButton != null && RectTransformUtility.RectangleContainsScreenPoint(menuSettingsButton.GetComponent<RectTransform>(), pos, null))
                { lastManualTap = Time.time; settingsPanel.SetActive(true); RefreshSettingsTexts(); }
                else if (roomButtons != null)
                {
                    for (int i = 0; i < 3; i++)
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
            coinText.text = "Coins: " + CoinWallet.Balance;
            if (menuCoinText != null) menuCoinText.text = "Coins: " + CoinWallet.Balance;
            if (Game != null && Game.Players.Count == 4)
            {
                opponentsText.text = "Bot 1: " + Game.Players[1].Hand.Count + "   Bot 2: " + Game.Players[2].Hand.Count + "   Bot 3: " + Game.Players[3].Hand.Count;
                for (int i = 0; i < 3; i++) if (seatCountTexts[i] != null) seatCountTexts[i].text = Game.Players[i + 1].Hand.Count + " cards";
                foreach (Transform child in handArea) Destroy(child.gameObject);
                foreach (var card in Game.Human.Hand) CardView.Create(handArea, card, clickable: true);
                // V6: if the human must open with the 3 of Spades, pre-select it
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
        { turnText.text = active ? (mustPlayThree ? "Your turn - you MUST play the 3\u2660" : "Your turn") : ""; if (playButton) playButton.interactable = active; if (passButton) passButton.interactable = active; }
        public void ShowMessage(string msg) { if (messageText) messageText.text = msg; }
        public void ShowPlayed(Player player, List<Card> cards)
        {
            ShowMessage(player.Name + " played " + cards.Count + " card(s)");
            foreach (Transform child in tableArea) Destroy(child.gameObject);
            foreach (var c in cards) CardView.Create(tableArea, c, clickable: false);
            RefreshAll();
        }
        public void ClearTable() { if (tableArea) foreach (Transform child in tableArea) Destroy(child.gameObject); }
        public void ShowGameOver(int winnerIndex, string winnerName, bool humanWon, bool instant)
        {
            gameOverText.text = (humanWon ? "YOU WIN! " : winnerName + " wins. ") + (instant ? "(Instant win!) " : "") + (humanWon ? "+" + GameManager.WinReward : "-" + GameManager.EntryFee) + " coins\nCoins: " + CoinWallet.Balance + (CoinWallet.Balance <= 0 ? "\nNo coins? Tap 'Free Coins (Ad)' in the menu." : "");
            gameOverPanel.SetActive(true); RefreshAll();
        }
    }
}
