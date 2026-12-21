using UnityEngine;

namespace TienLen.Core
{
    // v17: five in-game languages.
    //   0 English, 1 Khmer, 2 Vietnamese, 3 Thai, 4 Lao.
    // Khmer fixed labels stay as correctly-shaped label PNGs (Unity legacy
    // Text cannot shape Khmer subscripts); the other languages render as
    // text with bundled Noto fonts. Translations live in LangData.cs
    // (ByKey for keyed labels, ByEnglish for dynamic strings).
    //
    // Storage: new key tienlen_lang2. Migration from the old boolean
    // tienlen_lang (0 = English, 1 = Khmer): existing players keep their
    // language. A new install defaults by IP country (KH Khmer, VN
    // Vietnamese, TH Thai, LA Lao, unsupported English first); a manual
    // choice (Set) overrides the country default forever after.
    public static class Lang
    {
        public const int En = 0, Kh = 1, Vi = 2, Th = 3, Lo = 4;
        public const int Count = 5;

        private static int current = -1;

        public static int Current
        {
            get
            {
                if (current < 0)
                {
                    if (PlayerPrefs.HasKey("tienlen_lang2"))
                        current = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_lang2", Kh), 0, Count - 1);
                    else if (PlayerPrefs.HasKey("tienlen_lang"))
                        current = PlayerPrefs.GetInt("tienlen_lang", 0) == 1 ? Kh : En;
                    else
                        // New install: cached IP country if known,
                        // else English until Bootstrap resolves the IP.
                        current = ForCountry(PlayerPrefs.GetString("tienlen_country", ""));
                }
                return current;
            }
        }

        public static bool IsKh { get { return Current == Kh; } }

        public static int ForCountry(string cc)
        {
            switch ((cc ?? "").Trim().ToUpperInvariant())
            {
                case "KH": return Kh;
                case "VN": return Vi;
                case "TH": return Th;
                case "LA": return Lo;
                default: return En; // unsupported country: English first
            }
        }
        // True once the user picked a language themselves (or an old
        // install already stored one): country default must not win.
        public static bool HasManualChoice
        {
            get { return PlayerPrefs.GetInt("tienlen_lang_manual", 0) == 1
                || PlayerPrefs.HasKey("tienlen_lang2") || PlayerPrefs.HasKey("tienlen_lang"); }
        }
        // Apply the IP-country default (no manual flag is set).
        public static void ApplyCountryDefault(string cc)
        {
            if (HasManualChoice) return;
            current = ForCountry(cc);
        }

        public static void Set(int id)
        {
            current = Mathf.Clamp(id, 0, Count - 1);
            PlayerPrefs.SetInt("tienlen_lang_manual", 1);
            PlayerPrefs.SetInt("tienlen_lang2", current);
            // Keep the legacy key in sync for any old reader.
            PlayerPrefs.SetInt("tienlen_lang", current == Kh ? 1 : 0);
            PlayerPrefs.Save();
        }

        // Native name of each language, for the Settings picker.
        public static string NativeName(int id)
        {
            switch (id)
            {
                case En: return "English";
                case Kh: return "ខ្មែរ";
                case Vi: return "Tiếng Việt";
                case Th: return "ไทย";
                case Lo: return "ລາວ";
                default: return "English";
            }
        }

        // Index into a LangData [vi, th, lo] triple, or -1 for en/kh.
        private static int Tri { get { return Current == Vi ? 0 : Current == Th ? 1 : Current == Lo ? 2 : -1; } }

        // Dynamic string: English source + Khmer variant (the old
        // `Kh ? kh : en` ternaries). VI/TH/LO look up the English source.
        public static string Tr(string en, string kh)
        {
            if (Current == Kh) return kh;
            int i = Tri;
            if (i < 0 || en == null) return en;
            string[] t;
            if (LangData.ByEnglish.TryGetValue(en, out t) && t != null && i < t.Length && !string.IsNullOrEmpty(t[i]))
                return t[i];
            return en;
        }

        // Plain English literal (no Khmer variant existed; Khmer keeps the
        // English text exactly as before v17).
        public static string Tr(string en)
        {
            int i = Tri;
            if (i < 0 || en == null) return en;
            string[] t;
            if (LangData.ByEnglish.TryGetValue(en, out t) && t != null && i < t.Length && !string.IsNullOrEmpty(t[i]))
                return t[i];
            return en;
        }

        // Keyed fixed label text for non-Khmer languages (Khmer callers use
        // the label PNG and only fall back to this if the PNG is missing).
        public static string KeyText(string key, string en)
        {
            int i = Tri;
            if (i < 0) return en;
            string[] t;
            if (key != null && LangData.ByKey.TryGetValue(key, out t) && t != null && i < t.Length && !string.IsNullOrEmpty(t[i]))
                return t[i];
            return Tr(en);
        }

        private static readonly Font[] fonts = new Font[Count];

        public static Font FontFor(int id)
        {
            if (fonts[id] != null) return fonts[id];
            string path = null;
            switch (id)
            {
                case Kh: path = "Fonts/NotoSansKhmer-Regular"; break;
                case Vi: path = "Fonts/NotoSans-Regular"; break;
                case Th: path = "Fonts/NotoSansThai-Regular"; break;
                case Lo: path = "Fonts/NotoSansLao-Regular"; break;
            }
            Font f = path != null ? Resources.Load<Font>(path) : null;
            if (f == null) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            fonts[id] = f;
            return f;
        }

        public static Font CurrentFont { get { return FontFor(Current); } }
    }
}
