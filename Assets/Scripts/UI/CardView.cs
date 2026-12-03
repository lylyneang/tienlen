using UnityEngine; using UnityEngine.UI; using TienLen.Core; using TienLen.Game;
namespace TienLen.UI
{
    // One card drawn with uGUI (built in code, no prefab/art needed).
    // V2 look: white card with rounded corners, red for hearts/diamonds,
    // black for spades/clubs, big centre suit, selected card tints gold and lifts up.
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

        public static CardView Create(Transform parent, Card card, bool clickable)
        {
            var go = new GameObject("Card_" + card.ToString());
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<CardView>(); view.Card = card;
            view.bg = go.AddComponent<Image>(); view.bg.sprite = RoundedSprite; view.bg.color = Color.white;
            var layout = go.AddComponent<LayoutElement>(); layout.preferredWidth = 56; layout.preferredHeight = 78;
            Color ink = card.IsRed ? new Color(0.82f, 0.08f, 0.12f) : new Color(0.08f, 0.08f, 0.1f);

            // Corner: rank over suit, top-left
            var txtGo = new GameObject("Text"); txtGo.transform.SetParent(go.transform, false);
            view.label = txtGo.AddComponent<Text>();
            view.label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            view.label.alignment = TextAnchor.UpperCenter; view.label.fontSize = 20; view.label.fontStyle = FontStyle.Bold;
            view.label.raycastTarget = false;
            view.label.text = card.RankText + "\n" + card.SuitText;
            view.label.color = ink;
            var rt = txtGo.GetComponent<RectTransform>(); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

            // Big centre suit
            var cenGo = new GameObject("CentreSuit"); cenGo.transform.SetParent(go.transform, false);
            var cen = cenGo.AddComponent<Text>();
            cen.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            cen.alignment = TextAnchor.MiddleCenter; cen.fontSize = 30;
            cen.raycastTarget = false; cen.text = card.SuitText; cen.color = ink;
            var crt = cenGo.GetComponent<RectTransform>(); crt.anchorMin = new Vector2(0, 0.05f); crt.anchorMax = new Vector2(1, 0.55f); crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;

            if (clickable)
            {
                view.Button = go.AddComponent<Button>(); view.Button.targetGraphic = view.bg;
                view.Button.onClick.AddListener(() => { if (Time.time - view.lastManualTapTime < 0.5f) return; view.Selected = !view.Selected; view.Refresh(); SoundManager.Card(); if (view.OnClicked != null) view.OnClicked(view); });
            }
            view.Refresh(); return view;
        }
        public void Refresh()
        {
            if (bg != null) bg.color = Selected ? new Color(1f, 0.93f, 0.55f) : Color.white;
            transform.localPosition = new Vector3(transform.localPosition.x, Selected ? 16 : 0, 0);
        }
    }
}
