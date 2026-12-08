using System; using System.Collections.Generic;
using UnityEngine; using UnityEngine.UI;
using TienLen.Game;
namespace TienLen.UI
{
    // Snooker (Neang's variant) vs a bot. Free play: no entry fee, no coin
    // selection — the shared results panel shows +0 for now.
    // Only 6 balls on the table (yellow 1, green 2, brown 3, blue 4, pink 5,
    // black 6) + the cue ball. Balls must be potted IN ORDER, smallest
    // number first. Pot the target ball = shoot again; miss = turn passes
    // to the bot. Potting a non-target ball is a foul: it is re-spotted and
    // the turn passes. Potting the cue ball is a foul too. The player who
    // pots ball 6 (the last ball in order) wins.
    // Aim: drag on the table (cue-ball line + target-ball line + ghost
    // ball). Power: drag the POWER bar, then SHOOT.
    public class Snooker : MonoBehaviour
    {
        public UIManager UI;
        private const float TX0 = 120f, TY0 = 170f, TX1 = 1800f, TY1 = 930f;
        private const float R = 17f;
        private const float DT = 1f / 120f;
        private const int BALLS = 7; // 0 = cue, 1..6 = numbered balls
        private readonly Vector2[] home = new Vector2[BALLS];
        private readonly Color[] ballColor = new Color[BALLS];
        private readonly Vector2[] pos = new Vector2[BALLS];
        private readonly Vector2[] vel = new Vector2[BALLS];
        private readonly bool[] active = new bool[BALLS];
        private readonly int[] pottedBy = new int[BALLS]; // 0 = human, 1 = bot, -1 = not potted
        private readonly Vector2[] pockets = new Vector2[6];
        private bool humanTurn = true;
        private bool gameOver; private bool simulating;
        private float simTime; private float acc;
        private float botTimer = -1f;
        private Vector2 aimDir = Vector2.right;
        private bool aiming;
        private int targetBall; private Vector2 ghostPos, targetDir;
        private float power = 0.55f;
        private readonly List<int> pottedThisShot = new List<int>();
        private int shotTarget = -1;
        private int[] score = new int[2];

        private GameObject panel;
        private RectTransform tableRect;
        private Image[] ballImgs = new Image[BALLS];
        private Image[] pocketImgs = new Image[6];
        private Image cueLine, targetLine, ghostImg, powerFill, powerBarImg;
        private RectTransform powerBarRt;
        private Text statusText, turnText, scoreText, targetText, coinsText, powerText;
        private Button shootBtn, exitBtn, settingsBtn;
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
        private int LowestBall()
        {
            for (int i = 1; i < BALLS; i++) if (active[i]) return i;
            return -1;
        }
        private void SetStatus(string s) { if (statusText != null) statusText.text = s; }
        private void RefreshScore()
        {
            if (scoreText != null) scoreText.text = (IsKh ? "អ្នក " : "You ") + score[0] + "  —  " + score[1] + (IsKh ? " បុត" : " Bot");
            int t = LowestBall();
            if (targetText != null) targetText.text = t < 0 ? "" : (IsKh ? "បាល់ត្រូវបាញ់៖ លេខ " : "Ball to pot: ") + t;
            if (turnText != null) turnText.text = gameOver ? "" : (humanTurn ? (IsKh ? "វេនអ្នក" : "Your turn") : (IsKh ? "វេនបុត" : "Bot's turn"));
            if (powerText != null) powerText.text = Mathf.RoundToInt(power * 100f) + "%";
        }

        // ---------- build ----------
        public void Build(Transform canvas)
        {
            pockets[0] = new Vector2(TX0 + 20, TY0 + 20); pockets[1] = new Vector2((TX0 + TX1) / 2, TY0 + 20); pockets[2] = new Vector2(TX1 - 20, TY0 + 20);
            pockets[3] = new Vector2(TX0 + 20, TY1 - 20); pockets[4] = new Vector2((TX0 + TX1) / 2, TY1 - 20); pockets[5] = new Vector2(TX1 - 20, TY1 - 20);
            home[0] = new Vector2(400, 550);
            home[1] = new Vector2(1150, 550); home[2] = new Vector2(1300, 460); home[3] = new Vector2(1300, 640);
            home[4] = new Vector2(1480, 420); home[5] = new Vector2(1480, 550); home[6] = new Vector2(1480, 680);
            ballColor[0] = new Color(0.96f, 0.96f, 0.96f);
            ballColor[1] = new Color(1f, 0.85f, 0.1f); ballColor[2] = new Color(0.15f, 0.65f, 0.25f); ballColor[3] = new Color(0.6f, 0.38f, 0.15f);
            ballColor[4] = new Color(0.15f, 0.35f, 0.9f); ballColor[5] = new Color(0.95f, 0.55f, 0.7f); ballColor[6] = new Color(0.15f, 0.15f, 0.15f);

            panel = new GameObject("SnookerPanel"); panel.transform.SetParent(canvas, false);
            var bg = panel.AddComponent<Image>();
            var wood = Resources.Load<Texture2D>("Art/wood"); bg.sprite = wood != null ? Sprite.Create(wood, new Rect(0, 0, wood.width, wood.height), new Vector2(0.5f, 0.5f), 100f) : null; bg.color = Color.white;
            var prt = panel.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;

            var title = MakeText(panel.transform, "SNOOKER", 40, TextAnchor.MiddleLeft); title.fontStyle = FontStyle.Bold;
            PlacePx(title.transform, 30, 12, 420, 70);
            if (IsKh)
            {
                var sp = LabelSprite("snooker");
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

            statusText = MakeText(panel.transform, "", 20, TextAnchor.MiddleLeft); statusText.color = new Color(1f, 0.85f, 0.4f); PlacePx(statusText.transform, 30, 100, 900, 50);
            scoreText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); scoreText.fontStyle = FontStyle.Bold; PlacePx(scoreText.transform, 950, 100, 420, 50);
            targetText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); targetText.fontStyle = FontStyle.Bold; targetText.color = new Color(1f, 0.85f, 0.4f); PlacePx(targetText.transform, 1380, 100, 500, 50);

            // Table: wood rim + green felt
            var rim = MakePanel(panel.transform, new Color(0.45f, 0.28f, 0.12f), CardView.RoundedSprite);
            PlacePx(rim.transform, TX0 - 26, TY0 - 26, (TX1 - TX0) + 52, (TY1 - TY0) + 52);
            var felt = MakePanel(panel.transform, new Color(0.07f, 0.55f, 0.30f), CardView.RoundedSprite);
            PlacePx(felt.transform, TX0, TY0, TX1 - TX0, TY1 - TY0);
            tableRect = felt.GetComponent<RectTransform>();
            for (int i = 0; i < 6; i++)
            {
                var pk = MakePanel(panel.transform, new Color(0.05f, 0.08f, 0.05f), CircleSprite());
                PlacePx(pk.transform, pockets[i].x - 30, pockets[i].y - 30, 60, 60);
                pocketImgs[i] = pk;
            }
            cueLine = MakeLine(panel.transform, new Color(1f, 1f, 1f, 0.75f));
            targetLine = MakeLine(panel.transform, new Color(1f, 0.85f, 0.2f, 0.9f));
            ghostImg = MakePanel(panel.transform, new Color(1f, 1f, 1f, 0.9f), RingSprite()); ghostImg.raycastTarget = false;
            ghostImg.gameObject.SetActive(false);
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
            // Power bar + SHOOT
            var powerLabel = MakeText(panel.transform, "", 22, TextAnchor.MiddleLeft); powerLabel.fontStyle = FontStyle.Bold;
            if (IsKh)
            {
                var sp = LabelSprite("power");
                if (sp != null)
                {
                    powerLabel.gameObject.SetActive(false);
                    var pi = MakePanel(panel.transform, Color.white, sp); pi.preserveAspect = true; pi.raycastTarget = false;
                    PlacePx(pi.transform, 120, 968, 150, 56);
                }
                else powerLabel.text = "POWER";
            }
            else powerLabel.text = "POWER";
            PlacePx(powerLabel.transform, 120, 968, 150, 56);
            var barBg = MakePanel(panel.transform, new Color(0.15f, 0.15f, 0.15f), CardView.RoundedSprite);
            PlacePx(barBg.transform, 290, 980, 580, 34);
            powerBarImg = barBg; powerBarRt = barBg.GetComponent<RectTransform>();
            powerFill = MakePanel(panel.transform, new Color(0.95f, 0.65f, 0.05f), CardView.RoundedSprite);
            powerFill.raycastTarget = false;
            powerText = MakeText(panel.transform, "", 22, TextAnchor.MiddleCenter); powerText.fontStyle = FontStyle.Bold;
            PlacePx(powerText.transform, 880, 975, 90, 44);
            shootBtn = MakeButton(panel.transform, "shoot", "SHOOT", 1500, 968, 300, 60, 24, new Color(0.95f, 0.65f, 0.05f));
            shootBtn.onClick.AddListener(OnShoot);

            NewGame();
            panel.SetActive(false);
        }

        public void Show() { if (gameOver) NewGame(); panel.SetActive(true); RefreshCoins(); RefreshProfileAvatar(); RefreshScore(); UpdateGuide(); SetStatus(""); }
        public void Hide() { panel.SetActive(false); }
        public void RefreshCoins() { if (coinsText != null) coinsText.text = CoinWallet.Balance.ToString("N0"); }
        private void RefreshProfileAvatar()
        {
            if (UI == null) return;
            var av = UI.GetAvatarSprite(); var fr = UI.GetFrameSprite();
            if (profileAvatarImg != null && av != null) profileAvatarImg.sprite = av;
            if (profileFrameImg != null && fr != null) profileFrameImg.sprite = fr;
        }

        // ---------- game flow ----------
        public void NewGame()
        {
            for (int i = 0; i < BALLS; i++) { pos[i] = home[i]; vel[i] = Vector2.zero; active[i] = true; pottedBy[i] = -1; }
            score[0] = 0; score[1] = 0;
            humanTurn = true; gameOver = false; simulating = false; botTimer = -1f;
            aiming = false; power = 0.55f;
            if (UI != null) UI.HideMiniGameResult();
            SetStatus(IsKh ? "អ្នកចាប់ផ្តើម — អូសលើតុដើម្បីតម្រង់ទិស រួចចុច SHOOT" : "You start — drag on the table to aim, then tap SHOOT");
            RefreshScore(); RebuildBalls(); UpdatePowerFill(); UpdateGuide();
        }
        private void UpdatePowerFill()
        {
            if (powerFill == null) return;
            PlacePx(powerFill.transform, 290, 980, 580f * power, 34);
        }
        private void RebuildBalls()
        {
            for (int i = 0; i < BALLS; i++)
            {
                if (ballImgs[i] == null) continue;
                ballImgs[i].gameObject.SetActive(active[i]);
                if (active[i]) PlacePx(ballImgs[i].transform, pos[i].x - R, pos[i].y - R, R * 2, R * 2);
            }
        }
        private Vector2 ScreenToTable(Vector2 screenPos)
        {
            Vector2 local;
            if (tableRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(tableRect, screenPos, null, out local)) return new Vector2(-1, -1);
            return new Vector2(local.x + 960f, 550f - local.y);
        }
        private void UpdateGuide()
        {
            if (gameOver || simulating || !active[0]) { if (cueLine != null) cueLine.gameObject.SetActive(false); if (targetLine != null) targetLine.gameObject.SetActive(false); if (ghostImg != null) ghostImg.gameObject.SetActive(false); return; }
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
                if (aimDir.x > 0.01f) t = Mathf.Min(t, (TX1 - R - pos[0].x) / aimDir.x);
                if (aimDir.x < -0.01f) t = Mathf.Min(t, (TX0 + R - pos[0].x) / aimDir.x);
                if (aimDir.y > 0.01f) t = Mathf.Min(t, (TY1 - R - pos[0].y) / aimDir.y);
                if (aimDir.y < -0.01f) t = Mathf.Min(t, (TY0 + R - pos[0].y) / aimDir.y);
                if (t != float.MaxValue) cueLen = Mathf.Min(320f, t);
            }
            SetLine(cueLine, pos[0], pos[0] + aimDir * cueLen, 4f);
        }
        private void OnShoot()
        {
            if (gameOver || simulating || !humanTurn || !active[0]) return;
            if (power < 0.05f) { SetStatus(IsKh ? "កម្លាំងតិចពេក — អូសរបារកម្លាំង" : "Too little power — drag the power bar"); return; }
            Shoot(aimDir, power);
        }
        private void Shoot(Vector2 dir, float p)
        {
            shotTarget = LowestBall();
            pottedThisShot.Clear();
            float speed = 300f + p * 1300f;
            vel[0] = dir.normalized * speed;
            simulating = true; simTime = 0f; acc = 0f;
            if (cueLine != null) cueLine.gameObject.SetActive(false);
            if (targetLine != null) targetLine.gameObject.SetActive(false);
            if (ghostImg != null) ghostImg.gameObject.SetActive(false);
            SoundManager.Card();
            SetStatus("");
        }
        private void Step(float dt)
        {
            float damp = Mathf.Exp(-0.8f * dt);
            for (int i = 0; i < BALLS; i++)
            {
                if (!active[i]) continue;
                pos[i] += vel[i] * dt;
                vel[i] *= damp;
                if (vel[i].magnitude < 10f) vel[i] = Vector2.zero;
                if (pos[i].x < TX0 + R) { pos[i].x = TX0 + R; vel[i].x = -vel[i].x * 0.75f; }
                if (pos[i].x > TX1 - R) { pos[i].x = TX1 - R; vel[i].x = -vel[i].x * 0.75f; }
                if (pos[i].y < TY0 + R) { pos[i].y = TY0 + R; vel[i].y = -vel[i].y * 0.75f; }
                if (pos[i].y > TY1 - R) { pos[i].y = TY1 - R; vel[i].y = -vel[i].y * 0.75f; }
            }
            for (int i = 0; i < BALLS; i++)
            {
                if (!active[i]) continue;
                for (int j = i + 1; j < BALLS; j++)
                {
                    if (!active[j]) continue;
                    Vector2 d = pos[j] - pos[i];
                    float dist = d.magnitude;
                    if (dist < 2f * R && dist > 0.001f)
                    {
                        Vector2 n = d / dist;
                        float overlap = 2f * R - dist;
                        pos[i] -= n * overlap * 0.5f; pos[j] += n * overlap * 0.5f;
                        float vi = Vector2.Dot(vel[i], n), vj = Vector2.Dot(vel[j], n);
                        if (vi - vj > 0f)
                        {
                            vel[i] += n * (vj - vi);
                            vel[j] += n * (vi - vj);
                        }
                    }
                }
            }
            for (int i = 0; i < BALLS; i++)
            {
                if (!active[i]) continue;
                for (int k = 0; k < 6; k++)
                {
                    if (Vector2.Distance(pos[i], pockets[k]) < 30f)
                    {
                        active[i] = false; vel[i] = Vector2.zero;
                        pottedThisShot.Add(i);
                        break;
                    }
                }
            }
        }
        private bool AllStopped()
        {
            for (int i = 0; i < BALLS; i++) if (active[i] && vel[i] != Vector2.zero) return false;
            return true;
        }
        private void Respot(int ball)
        {
            Vector2 spot = home[ball];
            Vector2[] tries = { spot, spot + new Vector2(40, 0), spot + new Vector2(-40, 0), spot + new Vector2(0, 40), spot + new Vector2(0, -40), spot + new Vector2(80, 0), spot + new Vector2(-80, 0) };
            foreach (var t in tries)
            {
                bool free = true;
                for (int i = 0; i < BALLS; i++)
                {
                    if (i == ball || !active[i]) continue;
                    if (Vector2.Distance(t, pos[i]) < 2f * R + 2f) { free = false; break; }
                }
                if (free) { pos[ball] = t; active[ball] = true; return; }
            }
            pos[ball] = spot; active[ball] = true;
        }
        private void FinishShot()
        {
            simulating = false;
            int shooter = humanTurn ? 0 : 1;
            bool targetPotted = shotTarget >= 0 && pottedThisShot.Contains(shotTarget);
            bool cuePotted = pottedThisShot.Contains(0);
            // Score the target ball if potted.
            if (targetPotted)
            {
                pottedBy[shotTarget] = shooter; score[shooter]++;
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
                SetStatus((humanTurn ? (IsKh ? "អ្នក" : "You") : "Bot") + (IsKh ? " បាញ់ចូលលេខ " : " potted ball ") + shotTarget + (IsKh ? " — បាញ់ម្តងទៀត" : " — shoot again"));
            }
            else
            {
                humanTurn = !humanTurn;
                if (cuePotted) SetStatus((IsKh ? "បាល់ស ត្រូវបាញ់ចូល — ហ្វូល! " : "Cue ball potted — foul! ") + (humanTurn ? (IsKh ? "វេនអ្នក" : "Your turn") : (IsKh ? "វេនបុត" : "Bot's turn")));
                else if (!targetPotted && pottedThisShot.Count > 0) SetStatus((IsKh ? "បាញ់ចូលបាល់ខុសលេខ — ហ្វូល! " : "Wrong ball potted — foul! ") + (humanTurn ? (IsKh ? "វេនអ្នក" : "Your turn") : (IsKh ? "វេនបុត" : "Bot's turn")));
                else SetStatus((humanTurn ? (IsKh ? "វេនអ្នក" : "Your turn") : (IsKh ? "វេនបុត" : "Bot's turn")));
            }
            RefreshScore();
            if (!gameOver && !humanTurn) botTimer = 1.2f;
            else if (!gameOver) UpdateGuide();
        }
        private void EndGame(int winner)
        {
            gameOver = true;
            RefreshScore();
            SetStatus(winner == 0 ? (IsKh ? "អ្នកឈ្នះ! បាញ់ចូលបាល់ទាំង 6" : "You win! You potted all 6 balls") : (IsKh ? "បុតឈ្នះ! បុតបាញ់ចូលបាល់ទាំង 6" : "Bot wins! Bot potted all 6 balls"));
            if (UI != null) UI.ShowMiniGameResult(winner == 0, 0);
        }
        private void BotTurn()
        {
            if (gameOver || humanTurn || simulating) return;
            int target = LowestBall();
            if (target < 0) return;
            // Aim at the ghost-ball spot so the target ball heads for its
            // nearest pocket, with a small random error.
            int bestPocket = 0; float bestDist = float.MaxValue;
            for (int i = 0; i < 6; i++)
            {
                float d = Vector2.Distance(pockets[i], pos[target]);
                if (d < bestDist) { bestDist = d; bestPocket = i; }
            }
            Vector2 toPocket = (pockets[bestPocket] - pos[target]).normalized;
            Vector2 ghost = pos[target] - toPocket * (2f * R);
            Vector2 dir = (ghost - pos[0]).normalized;
            float err = UnityEngine.Random.Range(-0.07f, 0.07f);
            float cs = Mathf.Cos(err), sn = Mathf.Sin(err);
            dir = new Vector2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
            float dist = Vector2.Distance(pos[0], ghost);
            float p = Mathf.Clamp(dist / 1200f + UnityEngine.Random.Range(0f, 0.3f), 0.35f, 0.95f);
            aimDir = dir;
            Shoot(dir, p);
        }

        // ---------- input ----------
        void Update()
        {
            if (panel == null || !panel.activeSelf) return;
            if (simulating)
            {
                acc += Time.deltaTime; simTime += Time.deltaTime;
                int steps = 0;
                while (acc >= DT && steps < 10) { Step(DT); acc -= DT; steps++; }
                RebuildBalls();
                if (AllStopped() || simTime > 8f)
                {
                    for (int i = 0; i < BALLS; i++) vel[i] = Vector2.zero;
                    RebuildBalls();
                    FinishShot();
                }
                return;
            }
            if (UI != null && UI.IsOverlayOpen) return;
            if (!gameOver && !humanTurn && botTimer > 0f)
            {
                botTimer -= Time.deltaTime;
                if (botTimer <= 0f) { botTimer = -1f; BotTurn(); }
            }
            if (gameOver || !humanTurn) return;
            if (shootBtn != null) shootBtn.interactable = true;
            Vector2 pos = Vector2.zero; bool down = false, held = false;
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                pos = t.position;
                down = t.phase == TouchPhase.Began; held = t.phase == TouchPhase.Moved || t.phase == TouchPhase.Began || t.phase == TouchPhase.Stationary;
            }
            else
            {
                pos = Input.mousePosition;
                down = Input.GetMouseButtonDown(0); held = Input.GetMouseButton(0);
            }
            if (!down && !held) { aiming = false; return; }
            // Power bar drag?
            if (powerBarRt != null && RectTransformUtility.RectangleContainsScreenPoint(powerBarRt, pos, null))
            {
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(powerBarRt, pos, null, out local))
                {
                    float w = powerBarRt.rect.width;
                    power = Mathf.Clamp01((local.x + w / 2f) / w);
                    UpdatePowerFill(); RefreshScore();
                }
                return;
            }
            // Aim drag on the table only (not on buttons / the power bar).
            if (tableRect == null || !RectTransformUtility.RectangleContainsScreenPoint(tableRect, pos, null)) { aiming = false; return; }
            Vector2 tp = ScreenToTable(pos);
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
