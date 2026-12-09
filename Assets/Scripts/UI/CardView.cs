using UnityEngine; using UnityEngine.UI; using TienLen.Core; using TienLen.Game;
namespace TienLen.UI
{
    // One card drawn with uGUI (built in code, no prefab/art needed).
    // V2 look: white card with rounded corners, red for hearts/diamonds,
    // black for spades/clubs, big centre suit, selected card tints gold and lifts up.
    // V14: the suit symbols are drawn as generated Sprites, NOT font glyphs -
    // on Android the built-in font has no ♠♣♦♥ characters, so the V13 cards
    // showed the rank but a blank suit on the phone (the Editor's desktop
    // fonts hid the bug). Shapes are rasterised once, in code, and tinted
    // red/black through Image.color.
    public class CardView : MonoBehaviour
    {
        public Card Card; public bool Selected; public float lastManualTapTime = -10f;
        public Button Button; private Text label; private Image bg;
        public System.Action<CardView> OnClicked;

        private static Sprite roundedSprite;
        public static Sprite RoundedSprite
        {
            get
            {
                if (roundedSprite != null) return roundedSprite;
                int w = 96, h = 128, r = 18;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    // rounded-rect mask with a light grey 2px edge
                    int cx = Mathf.Clamp(x, r, w - 1 - r), cy = Mathf.Clamp(y, r, h - 1 - r);
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    bool inside = x >= 0 && x < w && y >= 0 && y < h && (x >= r && x <= w - 1 - r || y >= r && y <= h - 1 - r || d <= r);
                    bool edge = inside && (x < 2 || x > w - 3 || y < 2 || y > h - 3 || d > r - 2);
                    px[y * w + x] = !inside ? new Color32(0, 0, 0, 0) : edge ? new Color32(205, 208, 214, 255) : new Color32(255, 255, 255, 255);
                }
                tex.SetPixels32(px); tex.Apply();
                roundedSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
                return roundedSprite;
            }
        }

        // ---- Room polish (round 5): canvas size in UI units, mirroring
        // the CanvasScaler (ScaleWithScreenSize, match 0.5, reference
        // 1920x1080). The mini-games lay out in absolute 1920-wide
        // coordinates; on wider screens the canvas is wider than 1920
        // (and shorter than 1080), so rooms centre themselves with
        // ox = (w - 1920) / 2 and size boards to h.
        public static void CanvasSize(out float w, out float h)
        {
            float match = 0.5f;
            float logW = Mathf.Log(Screen.width / 1920f, 2f);
            float logH = Mathf.Log(Screen.height / 1080f, 2f);
            float scale = Mathf.Pow(2f, logW * (1f - match) + logH * match);
            if (scale < 0.01f) scale = 1f;
            w = Screen.width / scale;
            h = Screen.height / scale;
        }

        // ---- Round 8 (Neang's phone test): Android safe-area insets in
        // canvas units. On a real phone the status bar covers the top of
        // the screen and the nav/gesture bar covers the right edge, so
        // top bars placed at y=12 sit underneath the clock and battery
        // icons. On desktop / WebGL Screen.safeArea is the whole screen
        // and every inset is 0, so layouts there are unchanged.
        public static void SafeInsets(out float top, out float right, out float bottom, out float left)
        {
            float w, h; CanvasSize(out w, out h);
            Rect sa = Screen.safeArea;
            float scale = Screen.width / w;
            if (scale < 0.01f) scale = 1f;
            left = sa.xMin / scale;
            right = (Screen.width - sa.xMax) / scale;
            bottom = sa.yMin / scale;
            top = (Screen.height - sa.yMax) / scale;
        }

        // ---- Room polish (round 5): glossy 9-slice button art ----
        private static Sprite goldGlossSprite, redGlossSprite;
        public static Sprite GlossSprite(bool gold)
        {
            if (gold)
            {
                if (goldGlossSprite != null) return goldGlossSprite;
                var tex = Resources.Load<Texture2D>("Art/gold_gloss");
                if (tex == null) return null;
                goldGlossSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(28, 28, 28, 28));
                return goldGlossSprite;
            }
            if (redGlossSprite != null) return redGlossSprite;
            var tex2 = Resources.Load<Texture2D>("Art/red_gloss");
            if (tex2 == null) return null;
            redGlossSprite = Sprite.Create(tex2, new Rect(0, 0, tex2.width, tex2.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(28, 28, 28, 28));
            return redGlossSprite;
        }

        // Pick the button art for a colour: glossy gold / glossy red for
        // the premium action buttons, flat rounded rect otherwise. Returns
        // the sprite to use and the Image colour to pair with it (gloss
        // art is drawn white so its gradient shows).
        public static Sprite ButtonSpriteFor(Color color, out Color imageColor)
        {
            if (color.r >= 0.8f && color.g >= 0.5f && color.b <= 0.3f)
            {
                var g = GlossSprite(true);
                if (g != null) { imageColor = Color.white; return g; }
            }
            if (color.r >= 0.7f && color.g <= 0.35f && color.b <= 0.3f)
            {
                var r = GlossSprite(false);
                if (r != null) { imageColor = Color.white; return r; }
            }
            imageColor = color;
            return RoundedSprite;
        }

        // ---- V14: procedural suit sprites (white shape, tinted by Image.color) ----
        private static readonly Sprite[] suitSprites = new Sprite[4];

        public static Sprite SuitSprite(Suit suit)
        {
            int idx = (int)suit;
            if (suitSprites[idx] != null) return suitSprites[idx];
            const int S = 144, SS = 3; // texture size, supersample factor
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < SS; sy++) for (int sx = 0; sx < SS; sx++)
                {
                    float u = (x + (sx + 0.5f) / SS) / S;          // 0..1 left to right
                    float v = (y + (sy + 0.5f) / SS) / S;          // 0..1 bottom to top
                    if (InsideSuit(suit, u, v)) hits++;
                }
                byte a = (byte)(255 * hits / (SS * SS));
                px[y * S + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px); tex.Apply();
            suitSprites[idx] = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            suitSprites[idx].name = "Suit_" + suit;
            return suitSprites[idx];
        }

        private static bool InCircle(float u, float v, float cu, float cv, float r)
        {
            float du = u - cu, dv = v - cv;
            return du * du + dv * dv <= r * r;
        }

        private static bool InTri(float u, float v, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (u - bx) * (ay - by) - (ax - bx) * (v - by);
            float d2 = (u - cx) * (by - cy) - (bx - cx) * (v - cy);
            float d3 = (u - ax) * (cy - ay) - (cx - ax) * (v - ay);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0;
            bool pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        private static bool InsideHeart(float u, float v)
        {
            return InCircle(u, v, 0.35f, 0.64f, 0.185f)
                || InCircle(u, v, 0.65f, 0.64f, 0.185f)
                || InTri(u, v, 0.185f, 0.58f, 0.815f, 0.58f, 0.5f, 0.10f);
        }

        private static bool InsideSuit(Suit suit, float u, float v)
        {
            switch (suit)
            {
                case Suit.Hearts:
                    return InsideHeart(u, v);
                case Suit.Spades: // heart flipped vertically + stem
                    return InsideHeart(u, 1f - v)
                        || InTri(u, v, 0.40f, 0.05f, 0.60f, 0.05f, 0.5f, 0.30f);
                case Suit.Clubs:
                    return InCircle(u, v, 0.5f, 0.72f, 0.19f)
                        || InCircle(u, v, 0.31f, 0.46f, 0.19f)
                        || InCircle(u, v, 0.69f, 0.46f, 0.19f)
                        || InTri(u, v, 0.41f, 0.05f, 0.59f, 0.05f, 0.5f, 0.33f);
                default: // Diamonds
                    return Mathf.Abs(u - 0.5f) / 0.30f + Mathf.Abs(v - 0.5f) / 0.44f <= 1f;
            }
        }

        // ---- V15: real card-face artwork (Kenney boardgame pack, CC0) ----
        // Faces live in Assets/Resources/Cards/card{Suit}{Rank}.png and are
        // loaded as Texture2D (default import), then wrapped in Sprites.
        private static readonly System.Collections.Generic.Dictionary<string, Sprite> faceCache =
            new System.Collections.Generic.Dictionary<string, Sprite>();

        public static Sprite FaceSprite(Card card)
        {
            // Settings > Choose card type: 0 = classic deck (Cards), 1 = cartoon deck (Cards2).
            string folder = PlayerPrefs.GetInt("tienlen_cards", 0) == 1 ? "Cards2" : "Cards";
            string name = "card" + card.Suit + card.RankText; // cardSpades3, cardHeartsA, cardClubs2...
            string key = folder + "/" + name;
            Sprite sp;
            if (faceCache.TryGetValue(key, out sp)) return sp;
            var tex = Resources.Load<Texture2D>(key);
            sp = tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            if (sp != null) sp.name = name;
            faceCache[key] = sp;
            return sp;
        }

        public static CardView Create(Transform parent, Card card, bool clickable)
        {
            var go = new GameObject("Card_" + card.ToString());
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<CardView>(); view.Card = card;
            view.bg = go.AddComponent<Image>(); view.bg.sprite = RoundedSprite; view.bg.color = Color.white;
            var layout = go.AddComponent<LayoutElement>(); layout.preferredWidth = 56; layout.preferredHeight = 78;
            Color ink = card.IsRed ? new Color(0.82f, 0.08f, 0.12f) : new Color(0.08f, 0.08f, 0.1f);

            // V15: if the real face artwork exists, it replaces the drawn card.
            var face = FaceSprite(card);
            if (face != null) view.bg.sprite = face;

            if (face == null)
            {
            // Corner rank (letters/digits render fine in the built-in font)
            var txtGo = new GameObject("Text"); txtGo.transform.SetParent(go.transform, false);
            view.label = txtGo.AddComponent<Text>();
            view.label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            view.label.alignment = TextAnchor.UpperCenter; view.label.fontSize = 20; view.label.fontStyle = FontStyle.Bold;
            view.label.raycastTarget = false;
            view.label.text = card.RankText;
            view.label.color = ink;
            var rt = txtGo.GetComponent<RectTransform>(); rt.anchorMin = new Vector2(0, 0.70f); rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

            // Corner suit (V14: sprite image, not a font glyph)
            var csGo = new GameObject("CornerSuit"); csGo.transform.SetParent(go.transform, false);
            var cs = csGo.AddComponent<Image>();
            cs.sprite = SuitSprite(card.Suit); cs.color = ink; cs.raycastTarget = false; cs.preserveAspect = true;
            var csrt = csGo.GetComponent<RectTransform>(); csrt.anchorMin = new Vector2(0.5f, 0.665f); csrt.anchorMax = new Vector2(0.5f, 0.665f);
            csrt.pivot = new Vector2(0.5f, 0.5f); csrt.sizeDelta = new Vector2(15, 15); csrt.anchoredPosition = Vector2.zero;

            // Big centre suit (V14: sprite image, not a font glyph)
            var cenGo = new GameObject("CentreSuit"); cenGo.transform.SetParent(go.transform, false);
            var cen = cenGo.AddComponent<Image>();
            cen.sprite = SuitSprite(card.Suit); cen.color = ink; cen.raycastTarget = false; cen.preserveAspect = true;
            var crt = cenGo.GetComponent<RectTransform>(); crt.anchorMin = new Vector2(0.22f, 0.08f); crt.anchorMax = new Vector2(0.78f, 0.52f); crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
            }

            if (clickable)
            {
                view.Button = go.AddComponent<Button>(); view.Button.targetGraphic = view.bg;
                view.Button.onClick.AddListener(() => { if (Time.time - view.lastManualTapTime < 0.5f) return; view.Selected = !view.Selected; view.Refresh(); SoundManager.Card(); if (view.OnClicked != null) view.OnClicked(view); });
                // Hit pad: a transparent rect LARGER than the card
                // (10 px on the sides/top, 28 px at the bottom) so the
                // whole card — including its bottom edge — is always
                // tappable. (14 px at the bottom still left the bottom
                // ~20 px dead: a tap at the card's bottom edge missed.)
                // Child graphics route their clicks to the parent Button.
                var padGo = new GameObject("HitPad"); padGo.transform.SetParent(go.transform, false);
                var pad = padGo.AddComponent<Image>(); pad.sprite = RoundedSprite; pad.color = new Color(0, 0, 0, 0); pad.raycastTarget = true;
                var prt = padGo.GetComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
                prt.offsetMin = new Vector2(-10, -28); prt.offsetMax = new Vector2(10, 10);
            }
            view.Refresh(); return view;
        }
        public void Refresh()
        {
            if (bg != null)
            {
                // Re-apply the face so Settings > Choose card type swaps decks live.
                var face = FaceSprite(Card);
                if (face != null) bg.sprite = face;
                bg.color = Selected ? new Color(1f, 0.93f, 0.55f) : Color.white;
            }
            transform.localPosition = new Vector3(transform.localPosition.x, Selected ? 16 : 0, 0);
        }
    }
}
