using System.Collections;
using UnityEngine; using UnityEngine.Networking;
using TienLen.Game; using TienLen.UI; using TienLen.Monetization;
namespace TienLen
{
    // Scene loader / bootstrap: add this ONE component to any empty scene and press Play.
    // It creates GameManager, UIManager, AdManager and IAPManager and builds all UI in code.
    public class Bootstrap : MonoBehaviour
    {
        void Awake()
        {
            TienLen.Core.IntegrityCheck.RunOnce(); // v17: log-only root/debugger/emulator checks
            Application.targetFrameRate = 60;
            var fb = new GameObject("FirebaseServer"); fb.AddComponent<TienLen.Core.FirebaseServer>();
            var ads = new GameObject("AdManager"); ads.AddComponent<AdManager>();
            var iap = new GameObject("IAPManager"); iap.AddComponent<IAPManager>();
            // Language default by IP country (KH/VN/TH/LA, else
            // English) before the lobby UI is built, unless the user
            // already chose a language manually. Cached country is
            // instant; a fresh install waits briefly for the IP lookup.
            if (TienLen.Core.Lang.HasManualChoice
                || PlayerPrefs.GetString("tienlen_country", "") != "")
                BuildGame();
            else
                StartCoroutine(ResolveCountryThenBuild());
        }
        IEnumerator ResolveCountryThenBuild()
        {
            string cc = null;
            string[] urls = { "https://ipwho.is/?fields=success,country_code",
                              "https://api.country.is/", "https://ipapi.co/country/" };
            foreach (string url in urls)
            {
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 3;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                        cc = ParseCountry(req.downloadHandler.text);
                }
                if (cc != null) break;
            }
            if (cc != null)
            {
                PlayerPrefs.SetString("tienlen_country", cc);
                PlayerPrefs.SetString("tienlen_country_src", "ip");
                PlayerPrefs.SetInt("tienlen_country_at",
                    (int)System.DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                PlayerPrefs.Save();
                TienLen.Core.Lang.ApplyCountryDefault(cc);
            }
            BuildGame();
        }
        static string ParseCountry(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            string t = body.Trim().ToUpperInvariant();
            if (t.Length == 2 && t[0] >= 'A' && t[0] <= 'Z' && t[1] >= 'A' && t[1] <= 'Z')
                return t;
            foreach (string key in new[] { "\"COUNTRY_CODE\"", "\"COUNTRY\"" })
            {
                int i = t.IndexOf(key); if (i < 0) continue;
                int q1 = t.IndexOf('"', t.IndexOf(':', i + key.Length));
                if (q1 < 0) continue;
                int q2 = t.IndexOf('"', q1 + 1);
                if (q2 - q1 == 3) return t.Substring(q1 + 1, 2);
            }
            return null;
        }
        void BuildGame()
        {
            var uiGo = new GameObject("UIManager"); var ui = uiGo.AddComponent<UIManager>();
            var gmGo = new GameObject("GameManager"); var gm = gmGo.AddComponent<GameManager>();
            gm.UI = ui; ui.Game = gm;
            ui.BuildUI();
            Debug.Log("Tien Len ready. Coins: " + CoinWallet.Balance + " (virtual coins, no cash-out)");
        }
    }
}
