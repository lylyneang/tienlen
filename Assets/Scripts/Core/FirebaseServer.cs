using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TienLen.Game;

namespace TienLen.Core
{
    // Firebase Server account + coins via REST (no SDK bloat):
    // Identity Toolkit email/password + Firestore users/{uid}.
    // Offline: game plays with local SecureStore coins; syncs when online.
    // On login the SERVER coin value wins (anti-cheat / multi-device).
    // Email verification: REGISTER sends a VERIFY_EMAIL link; coin sync /
    // account features stay locked until lookup says emailVerified=true.
    // Account gate (user rule): create account / login first, verified
    // email required to enter the game. No guest entry. A cached verified
    // session may enter offline; logout returns to the gate.
    public class FirebaseServer : MonoBehaviour
    {
        const string ApiKey = "AIzaSyC1IlTbaYhiOm7d8UN8B8KPd6fiOQWB6FY";
        const string ProjectId = "tien-len-5d6eb";
        const string AuthBase = "https://identitytoolkit.googleapis.com/v1/accounts:";
        const string FsBase = "https://firestore.googleapis.com/v1/projects/" + ProjectId + "/databases/(default)/documents/users/";

        public static FirebaseServer Instance { get; private set; }
        public static bool LoggedIn { get { return Instance != null && !string.IsNullOrEmpty(Instance.uid); } }
        public static bool EmailVerified { get { return Instance != null && Instance.emailVerified; } }
        // Coin sync / account features unlock only for a verified account.
        public static bool CanSync { get { return LoggedIn && EmailVerified; } }
        // Gate: only a logged-in verified account enters the game. The
        // verified flag is cached, so a returning verified user enters
        // offline; lookup on refresh corrects it when back online.
        public static bool CanEnter { get { return CanSync; } }
        public static string Email { get { return Instance != null ? Instance.email : ""; } }

        const string VerifyMsgKh = "សូមផ្ទៀងផ្ទាត់ Gmail — បើក Gmail ចុច Link";
        const string VerifyMsgEn = "Please verify your Gmail — open Gmail and tap the link. Coin sync is locked until verified.";
        const string GateMsgKh = "ត្រូវបង្កើតគណនី ឬ Login មុនចូលហ្គេម";
        const string GateMsgEn = "Create an account or login first to enter the game.";

        string uid = "", email = "", idToken = "", refreshToken = "";
        float tokenExpiry = 0f, syncAt = -1f, resendReadyAt = 0f;
        bool busy = false, applyingServer = false, emailVerified = false;

        GameObject panel, gateBlocker; Text statusText, accountBtnText; InputField emailInput, passInput;
        Button loginBtn, registerBtn, logoutBtn, resendBtn, checkBtn, closeBtn;
        bool wasGate = true;

        void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            email = PlayerPrefs.GetString("tl_fb_email", "");
            refreshToken = PlayerPrefs.GetString("tl_fb_refresh", "");
            uid = PlayerPrefs.GetString("tl_fb_uid", "");
            emailVerified = PlayerPrefs.GetInt("tl_fb_verified", 0) == 1;
            CoinWallet.OnCoinsChanged += QueueSync;
            BuildUI();
            if (!string.IsNullOrEmpty(refreshToken)) StartCoroutine(RefreshAndSync());
            UpdateUI();
        }
        void OnDestroy() { CoinWallet.OnCoinsChanged -= QueueSync; }

        void Update()
        {
            if (syncAt > 0 && Time.time >= syncAt && CanSync && !busy)
            { syncAt = -1f; StartCoroutine(PushCoins()); }
            if (resendBtn != null && resendBtn.gameObject.activeSelf)
                resendBtn.interactable = !busy && Time.time >= resendReadyAt;
        }
        void QueueSync() { if (!applyingServer && CanSync) syncAt = Time.time + 3f; }

        // ---------------- Auth ----------------
        public void Login() { StartCoroutine(Auth("signInWithPassword")); }
        public void Register() { StartCoroutine(Auth("signUp")); }
        public void Logout()
        {
            uid = ""; idToken = ""; refreshToken = ""; emailVerified = false; syncAt = -1f;
            PlayerPrefs.DeleteKey("tl_fb_refresh"); PlayerPrefs.DeleteKey("tl_fb_uid");
            PlayerPrefs.DeleteKey("tl_fb_verified"); PlayerPrefs.Save();
            if (passInput != null) passInput.text = "";
            SetStatus(GateMsgKh + "\n" + GateMsgEn); UpdateUI(); // back to gate
        }
        public void ResendVerification() { if (!busy && LoggedIn && !emailVerified) StartCoroutine(SendVerificationEmail()); }
        public void CheckVerification() { if (!busy && LoggedIn) StartCoroutine(CheckVerificationCo()); }

        IEnumerator Auth(string mode)
        {
            string em = emailInput.text.Trim(), pw = passInput.text;
            if (em.Length < 3 || pw.Length < 6) { SetStatus("Email + password (6+) required"); yield break; }
            if (Application.internetReachability == NetworkReachability.NotReachable)
            { SetStatus("គ្មាន Internet — ត្រូវ Login មុនចូលហ្គេម\nNo internet. Login needs internet first."); yield break; }
            busy = true; SetStatus("Connecting...");
            string body = "{\"email\":\"" + JsonEsc(em) + "\",\"password\":\"" + JsonEsc(pw) + "\",\"returnSecureToken\":true}";
            using (var req = Post(AuthBase + mode + "?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest();
                busy = false;
                if (req.result != UnityWebRequest.Result.Success)
                { SetStatus("Failed: " + FriendlyError(req.downloadHandler.text)); yield break; }
                var j = req.downloadHandler.text;
                uid = JsonGet(j, "localId"); idToken = JsonGet(j, "idToken");
                refreshToken = JsonGet(j, "refreshToken"); email = JsonGet(j, "email");
                tokenExpiry = Time.time + 3300f;
                if (mode == "signUp")
                {
                    // New account: unverified until the Gmail link is tapped.
                    emailVerified = false; SaveSession(); UpdateUI();
                    yield return SendVerificationEmail();
                    yield break;
                }
                SaveSession();
                // Existing user: check verification, prompt if unverified.
                yield return LookupVerified();
                UpdateUI();
                if (emailVerified) { SetStatus("Welcome " + email + " ✓ Verified"); yield return PullCoins(true); }
                else SetStatus(VerifyMsgKh + "\n" + VerifyMsgEn);
            }
        }

        // Identity Toolkit sendOobCode VERIFY_EMAIL (register + resend).
        IEnumerator SendVerificationEmail()
        {
            if (!LoggedIn) yield break;
            yield return EnsureToken();
            if (string.IsNullOrEmpty(idToken)) { SetStatus("គ្មាន Internet — ផ្ទៀងផ្ទាត់មិនបាន\nNo internet. Cannot verify yet."); yield break; }
            busy = true; SetStatus("Sending verification email...");
            string body = "{\"requestType\":\"VERIFY_EMAIL\",\"idToken\":\"" + JsonEsc(idToken) + "\"}";
            using (var req = Post(AuthBase + "sendOobCode?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest();
                busy = false;
                if (req.result == UnityWebRequest.Result.Success)
                {
                    resendReadyAt = Time.time + 60f; // avoid spam / quota
                    SetStatus(VerifyMsgKh + "\n" + VerifyMsgEn + "\nEmail sent to " + email);
                }
                else
                    SetStatus("Could not send email: " + FriendlyError(req.downloadHandler.text) +
                        "\n" + VerifyMsgKh);
                UpdateUI();
            }
        }

        // accounts:lookup -> users[0].emailVerified
        IEnumerator LookupVerified()
        {
            if (!LoggedIn || string.IsNullOrEmpty(idToken)) yield break;
            busy = true;
            string body = "{\"idToken\":\"" + JsonEsc(idToken) + "\"}";
            using (var req = Post(AuthBase + "lookup?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest();
                busy = false;
                if (req.result == UnityWebRequest.Result.Success)
                {
                    emailVerified = JsonBool(req.downloadHandler.text, "emailVerified");
                    SaveSession();
                }
                // On network failure keep the last known state; sync stays
                // locked for unverified, verified users retry later.
            }
        }

        IEnumerator CheckVerificationCo()
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            { SetStatus("គ្មាន Internet — ផ្ទៀងផ្ទាត់មិនបាន\nNo internet. Cannot check yet."); yield break; }
            yield return EnsureToken();
            yield return LookupVerified();
            UpdateUI();
            if (emailVerified)
            {
                SetStatus(email + " ✓ Verified / បានផ្ទៀងផ្ទាត់ហើយ");
                yield return PullCoins(true); // unlock: sync as before
            }
            else SetStatus(VerifyMsgKh + "\n" + VerifyMsgEn + "\nNot verified yet.");
        }

        IEnumerator RefreshAndSync()
        {
            string body = "{\"grant_type\":\"refresh_token\",\"refresh_token\":\"" + JsonEsc(refreshToken) + "\"}";
            using (var req = Post("https://securetoken.googleapis.com/v1/token?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { UpdateUI(); yield break; }
                var j = req.downloadHandler.text;
                idToken = JsonGet(j, "id_token"); refreshToken = JsonGet(j, "refresh_token");
                uid = JsonGet(j, "user_id"); tokenExpiry = Time.time + 3300f;
                SaveSession();
                yield return LookupVerified();
                UpdateUI();
                if (emailVerified) yield return PullCoins(true);
                else SetStatus(VerifyMsgKh + "\n" + VerifyMsgEn);
            }
        }

        void SaveSession()
        {
            PlayerPrefs.SetString("tl_fb_email", email);
            PlayerPrefs.SetString("tl_fb_refresh", refreshToken);
            PlayerPrefs.SetString("tl_fb_uid", uid);
            PlayerPrefs.SetInt("tl_fb_verified", emailVerified ? 1 : 0);
            PlayerPrefs.Save();
        }

        IEnumerator EnsureToken()
        {
            if (Time.time < tokenExpiry && !string.IsNullOrEmpty(idToken)) yield break;
            yield return RefreshAndSync();
        }

        // ---------------- Firestore coins ----------------
        IEnumerator PullCoins(bool serverWins)
        {
            if (!CanSync) yield break; // locked until email verified
            busy = true;
            using (var req = UnityWebRequest.Get(FsBase + uid))
            {
                req.SetRequestHeader("Authorization", "Bearer " + idToken);
                req.timeout = 15;
                yield return req.SendWebRequest();
                busy = false;
                if (req.responseCode == 404)
                { yield return PushCoins(); yield break; } // first login: upload local
                if (req.result != UnityWebRequest.Result.Success)
                { SetStatus("Sync failed (offline coins kept)"); yield break; }
                var j = req.downloadHandler.text;
                long coins = JsonIntField(j, "coins", -1);
                if (coins >= 0 && serverWins)
                {
                    applyingServer = true;
                    CoinWallet.Set((int)Mathf.Min(coins, int.MaxValue));
                    applyingServer = false;
                }
                long streak = JsonIntField(j, "checkinStreak", -1);
                string last = JsonStrField(j, "checkinLast");
                if (streak >= 0) PlayerPrefs.SetInt("tienlen_checkin_streak", (int)streak);
                if (!string.IsNullOrEmpty(last)) PlayerPrefs.SetString("tienlen_checkin_last", last);
                long wins = JsonIntField(j, "wins", -1);
                if (wins > PlayerPrefs.GetInt("tienlen_wins", 0)) PlayerPrefs.SetInt("tienlen_wins", (int)wins);
                string name = JsonStrField(j, "name");
                if (!string.IsNullOrEmpty(name) && PlayerPrefs.GetString("tienlen_name", "") == "")
                    PlayerPrefs.SetString("tienlen_name", name);
                PlayerPrefs.Save();
                SetStatus("Synced. Coins: " + CoinWallet.Balance.ToString("N0"));
            }
        }

        IEnumerator PushCoins()
        {
            if (!CanSync) yield break; // locked until email verified
            yield return EnsureToken();
            busy = true;
            string mask = "updateMask.fieldPaths=coins&updateMask.fieldPaths=checkinStreak&updateMask.fieldPaths=checkinLast&updateMask.fieldPaths=wins&updateMask.fieldPaths=name&updateMask.fieldPaths=email&updateMask.fieldPaths=updatedAt";
            string body = "{\"fields\":{" +
                "\"coins\":{\"integerValue\":\"" + CoinWallet.Balance + "\"}," +
                "\"checkinStreak\":{\"integerValue\":\"" + PlayerPrefs.GetInt("tienlen_checkin_streak", 0) + "\"}," +
                "\"checkinLast\":{\"stringValue\":\"" + JsonEsc(PlayerPrefs.GetString("tienlen_checkin_last", "")) + "\"}," +
                "\"wins\":{\"integerValue\":\"" + PlayerPrefs.GetInt("tienlen_wins", 0) + "\"}," +
                "\"name\":{\"stringValue\":\"" + JsonEsc(PlayerPrefs.GetString("tienlen_name", "")) + "\"}," +
                "\"email\":{\"stringValue\":\"" + JsonEsc(email) + "\"}," +
                "\"updatedAt\":{\"timestampValue\":\"" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + "\"}}}";
            using (var req = Post(FsBase + uid + "?" + mask, body, idToken, "PATCH"))
            {
                yield return req.SendWebRequest();
                busy = false;
                if (req.result == UnityWebRequest.Result.Success)
                    SetStatus("Synced. Coins: " + CoinWallet.Balance.ToString("N0"));
                else syncAt = Time.time + 30f; // retry later, offline play continues
            }
        }

        // ---------------- helpers ----------------
        static UnityWebRequest Post(string url, string body, string bearer, string method = "POST")
        {
            var req = new UnityWebRequest(url, method);
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrEmpty(bearer)) req.SetRequestHeader("Authorization", "Bearer " + bearer);
            req.timeout = 15;
            return req;
        }
        static string JsonEsc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
        static string JsonGet(string j, string key)
        {
            string pat = "\"" + key + "\""; int i = j.IndexOf(pat); if (i < 0) return "";
            i = j.IndexOf(':', i + pat.Length); if (i < 0) return "";
            i = j.IndexOf('"', i); if (i < 0) return "";
            int e = j.IndexOf('"', i + 1); if (e < 0) return "";
            return j.Substring(i + 1, e - i - 1);
        }
        static bool JsonBool(string j, string key)
        {
            string pat = "\"" + key + "\""; int i = j.IndexOf(pat); if (i < 0) return false;
            i = j.IndexOf(':', i + pat.Length); if (i < 0) return false;
            string rest = j.Substring(i + 1).TrimStart();
            return rest.StartsWith("true");
        }
        static string JsonStrField(string j, string field)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return "";
            return JsonGet(j.Substring(i), "stringValue");
        }
        static long JsonIntField(string j, string field, long def)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return def;
            string v = JsonGet(j.Substring(i), "integerValue");
            long n; return long.TryParse(v, out n) ? n : def;
        }
        static string FriendlyError(string j)
        {
            string m = JsonGet(j, "message");
            if (m.Contains("EMAIL_EXISTS")) return "Email already registered - Login";
            if (m.Contains("INVALID_LOGIN_CREDENTIALS") || m.Contains("INVALID_PASSWORD") || m.Contains("EMAIL_NOT_FOUND"))
                return "Wrong email/password";
            if (m.Contains("WEAK_PASSWORD")) return "Password 6+ characters";
            if (m.Contains("INVALID_EMAIL")) return "Invalid email";
            if (m.Contains("TOO_MANY_ATTEMPTS")) return "Too many tries - wait a bit, then RESEND";
            if (m.Contains("INVALID_ID_TOKEN") || m.Contains("TOKEN_EXPIRED")) return "Session expired - Login again";
            return m == "" ? "network error" : m;
        }

        // ---------------- UI (own canvas, lobby untouched) ----------------
        void BuildUI()
        {
            var canvasGo = new GameObject("AccountCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }
            var btn = MakeButton(canvasGo.transform, "ACCOUNT", new Vector2(0.298f, 0.905f), new Vector2(0.42f, 0.98f),
                new Color(0.10f, 0.35f, 0.55f));
            accountBtnText = btn.GetComponentInChildren<Text>();
            btn.onClick.AddListener(() => { panel.SetActive(!panel.activeSelf); UpdateUI(); });

            // Full-screen gate: blocks lobby/game until verified login.
            // Created after ACCOUNT button, before panel (panel stays on top).
            gateBlocker = new GameObject("AccountGate");
            gateBlocker.transform.SetParent(canvasGo.transform, false);
            var gateBg = gateBlocker.AddComponent<Image>();
            gateBg.color = new Color(0.04f, 0.06f, 0.12f, 1f); gateBg.raycastTarget = true;
            Place(gateBlocker.transform, Vector2.zero, Vector2.one);
            MakeText(gateBlocker.transform, GateMsgKh + "\nCreate account / Login to enter game", 36,
                new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.98f), new Color(1f, 0.85f, 0.4f));

            panel = new GameObject("AccountPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var bg = panel.AddComponent<Image>(); bg.color = new Color(0.08f, 0.10f, 0.18f, 0.97f);
            Place(panel.transform, new Vector2(0.30f, 0.22f), new Vector2(0.70f, 0.82f));
            MakeText(panel.transform, "ACCOUNT / គណនី Server", 34, new Vector2(0.05f, 0.88f), new Vector2(0.95f, 0.98f), Color.white);
            statusText = MakeText(panel.transform, "", 23, new Vector2(0.05f, 0.75f), new Vector2(0.95f, 0.88f), new Color(1f, 0.85f, 0.4f));
            emailInput = MakeInput(panel.transform, "Email", false, new Vector2(0.08f, 0.63f), new Vector2(0.92f, 0.74f));
            passInput = MakeInput(panel.transform, "Password", true, new Vector2(0.08f, 0.51f), new Vector2(0.92f, 0.62f));
            if (!string.IsNullOrEmpty(email)) emailInput.text = email;
            loginBtn = MakeButton(panel.transform, "LOGIN", new Vector2(0.08f, 0.38f), new Vector2(0.48f, 0.49f), new Color(0.04f, 0.65f, 0.55f));
            loginBtn.onClick.AddListener(Login);
            registerBtn = MakeButton(panel.transform, "REGISTER", new Vector2(0.52f, 0.38f), new Vector2(0.92f, 0.49f), new Color(0.95f, 0.76f, 0.22f));
            registerBtn.onClick.AddListener(Register);
            logoutBtn = MakeButton(panel.transform, "LOGOUT", new Vector2(0.08f, 0.25f), new Vector2(0.48f, 0.36f), new Color(0.85f, 0.25f, 0.2f));
            logoutBtn.onClick.AddListener(Logout);
            closeBtn = MakeButton(panel.transform, "CLOSE", new Vector2(0.52f, 0.25f), new Vector2(0.92f, 0.36f), new Color(0.35f, 0.35f, 0.4f));
            closeBtn.onClick.AddListener(() => { if (CanEnter) panel.SetActive(false); });
            // Shown only while logged in + unverified (see UpdateUI).
            resendBtn = MakeButton(panel.transform, "RESEND EMAIL", new Vector2(0.08f, 0.12f), new Vector2(0.48f, 0.23f), new Color(0.55f, 0.30f, 0.85f));
            resendBtn.onClick.AddListener(ResendVerification);
            checkBtn = MakeButton(panel.transform, "CHECK AGAIN", new Vector2(0.52f, 0.12f), new Vector2(0.92f, 0.23f), new Color(0.10f, 0.55f, 0.85f));
            checkBtn.onClick.AddListener(CheckVerification);
            MakeText(panel.transform, "Verified account required. Cached verified login works offline.", 20,
                new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.10f), new Color(0.8f, 0.85f, 0.95f));
            panel.SetActive(false);
        }
        void SetStatus(string s) { if (statusText != null) statusText.text = s; Debug.Log("[Firebase] " + s); }
        void UpdateUI()
        {
            bool unverified = LoggedIn && !emailVerified;
            bool gate = !CanEnter;
            if (gateBlocker != null) gateBlocker.SetActive(gate);
            if (panel != null)
            {
                if (gate) panel.SetActive(true);            // gate: panel forced open
                else if (wasGate) panel.SetActive(false);   // just entered: close it
            }
            wasGate = gate;
            if (closeBtn != null) closeBtn.gameObject.SetActive(!gate);
            if (accountBtnText != null)
                accountBtnText.text = !LoggedIn ? "ACCOUNT" : (emailVerified ? "ACCOUNT ✓" : "ACCOUNT !");
            if (logoutBtn != null) logoutBtn.interactable = LoggedIn;
            if (resendBtn != null) resendBtn.gameObject.SetActive(unverified);
            if (checkBtn != null) { checkBtn.gameObject.SetActive(unverified); checkBtn.interactable = !busy; }
            if (LoggedIn && emailVerified)
                SetStatus(email + "  ✓ Verified / បានផ្ទៀងផ្ទាត់  Coins: " + CoinWallet.Balance.ToString("N0"));
            else if (unverified && (statusText == null || string.IsNullOrEmpty(statusText.text)))
                SetStatus(VerifyMsgKh + "\n" + VerifyMsgEn);
            else if (!LoggedIn && (statusText == null || string.IsNullOrEmpty(statusText.text)))
                SetStatus(GateMsgKh + "\n" + GateMsgEn);
        }
        static void Place(Transform t, Vector2 min, Vector2 max)
        {
            var rt = (RectTransform)t;
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }
        static Text MakeText(Transform parent, string s, int size, Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.text = s; t.fontSize = size; t.color = c; t.alignment = TextAnchor.MiddleCenter;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.raycastTarget = false; Place(go.transform, min, max);
            return t;
        }
        static Button MakeButton(Transform parent, string label, Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject("Btn_" + label); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = c;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            Place(go.transform, min, max);
            MakeText(go.transform, label, 26, Vector2.zero, Vector2.one, Color.white);
            return b;
        }
        static InputField MakeInput(Transform parent, string placeholder, bool password, Vector2 min, Vector2 max)
        {
            var go = new GameObject("Input_" + placeholder); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = Color.white;
            Place(go.transform, min, max);
            var text = MakeText(go.transform, "", 26, new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), Color.black);
            text.alignment = TextAnchor.MiddleLeft;
            var ph = MakeText(go.transform, placeholder, 26, new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), new Color(0.5f, 0.5f, 0.5f));
            ph.alignment = TextAnchor.MiddleLeft;
            var input = go.AddComponent<InputField>();
            input.textComponent = text; input.placeholder = ph;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.EmailAddress;
            return input;
        }
    }
}
