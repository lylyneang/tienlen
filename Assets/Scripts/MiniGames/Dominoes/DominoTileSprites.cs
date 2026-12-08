using System.Collections.Generic;
using UnityEngine;

// Domino tile artwork drawn procedurally in code (uGUI Images with pips).
// No external image assets are needed. Sprites are generated once and cached.
namespace TienLen.MiniGames.Dominoes
{
    public static class DominoTileSprites
    {
        private static readonly Dictionary<string, Sprite> tileSprites = new Dictionary<string, Sprite>();
        private static Sprite backSprite;

        // Horizontal ivory tile, 128x64 px: left half shows a, right half shows b.
        public static Sprite TileSprite(int a, int b)
        {
            string key = a + "-" + b;
            Sprite sp;
            if (tileSprites.TryGetValue(key, out sp)) return sp;
            int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            Color32 ivory = new Color32(240, 235, 220, 255);
            Color32 pip = new Color32(40, 35, 30, 255);
            Color32 line = new Color32(120, 110, 95, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Rounded corners (radius 10).
                    bool corner = (x < 10 && y < 10 && (x - 10) * (x - 10) + (y - 10) * (y - 10) > 100)
                        || (x >= w - 10 && y < 10 && (x - (w - 11)) * (x - (w - 11)) + (y - 10) * (y - 10) > 100)
                        || (x < 10 && y >= h - 10 && (x - 10) * (x - 10) + (y - (h - 11)) * (y - (h - 11)) > 100)
                        || (x >= w - 10 && y >= h - 10 && (x - (w - 11)) * (x - (w - 11)) + (y - (h - 11)) * (y - (h - 11)) > 100);
                    if (corner) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    // Centre divider line.
                    if (x >= 63 && x <= 64 && y >= 6 && y < h - 6) { px[y * w + x] = line; continue; }
                    px[y * w + x] = ivory;
                }
            DrawPips(px, w, h, a, 32, pip);
            DrawPips(px, w, h, b, 96, pip);
            tex.SetPixels32(px);
            tex.Apply();
            sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            tileSprites[key] = sp;
            return sp;
        }

        // Face-down tile back (navy with a pale diamond), 64x32 px.
        public static Sprite BackSprite()
        {
            if (backSprite != null) return backSprite;
            int w = 64, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            Color32 navy = new Color32(22, 53, 122, 255);
            Color32 edge = new Color32(240, 244, 255, 255);
            Color32 dia = new Color32(127, 168, 224, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool border = x < 3 || x >= w - 3 || y < 3 || y >= h - 3;
                    float du = Mathf.Abs(x - w / 2f) / 14f, dv = Mathf.Abs(y - h / 2f) / 9f;
                    px[y * w + x] = border ? edge : (du + dv <= 1f ? dia : navy);
                }
            tex.SetPixels32(px);
            tex.Apply();
            backSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return backSprite;
        }

        // Pips on a 3x3 grid inside one half (centres at offsets -18/0/+18 x,
        // -16/0/+16 y around the half centre). Texture y grows upward from the
        // bottom row of the pixel array, so row 0 is the top visually.
        private static void DrawPips(Color32[] px, int w, int h, int v, int cx, Color32 pip)
        {
            int n = 0;
            int[] xs = new int[6];
            int[] ys = new int[6];
            switch (v)
            {
                case 1: xs[0] = 1; ys[0] = 1; n = 1; break;
                case 2: xs[0] = 0; ys[0] = 0; xs[1] = 2; ys[1] = 2; n = 2; break;
                case 3: xs[0] = 0; ys[0] = 0; xs[1] = 1; ys[1] = 1; xs[2] = 2; ys[2] = 2; n = 3; break;
                case 4: xs[0] = 0; ys[0] = 0; xs[1] = 2; ys[1] = 0; xs[2] = 0; ys[2] = 2; xs[3] = 2; ys[3] = 2; n = 4; break;
                case 5: xs[0] = 0; ys[0] = 0; xs[1] = 2; ys[1] = 0; xs[2] = 1; ys[2] = 1; xs[3] = 0; ys[3] = 2; xs[4] = 2; ys[4] = 2; n = 5; break;
                case 6: xs[0] = 0; ys[0] = 0; xs[1] = 0; ys[1] = 1; xs[2] = 0; ys[2] = 2; xs[3] = 2; ys[3] = 0; xs[4] = 2; ys[4] = 1; xs[5] = 2; ys[5] = 2; n = 6; break;
            }
            for (int i = 0; i < n; i++)
            {
                int pcx = cx + (xs[i] - 1) * 18, pcy = 32 + (ys[i] - 1) * 16;
                for (int y = pcy - 7; y <= pcy + 7; y++)
                    for (int x = pcx - 7; x <= pcx + 7; x++)
                    {
                        if (x < 0 || x >= w || y < 0 || y >= h) continue;
                        if ((x - pcx) * (x - pcx) + (y - pcy) * (y - pcy) <= 49) px[y * w + x] = pip;
                    }
            }
        }
    }
}
