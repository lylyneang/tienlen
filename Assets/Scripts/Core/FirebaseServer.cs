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
    // No email verification: register/login with email + password and
    // play immediately; the email is stored on the server user doc.
    // Account gate (user rule): create account / login first to enter
    // the game. No guest entry. A cached logged-in session may enter
    // offline; logout returns to the gate.
    public class FirebaseServer : MonoBehaviour
    {
        const string ApiKey = "AIzaSyC1IlTbaYhiOm7d8UN8B8KPd6fiOQWB6FY";
        const string ProjectId = "tien-len-5d6eb";
        public const string FacebookAppId = "999370889658808";
        const string AuthBase = "https://identitytoolkit.googleapis.com/v1/accounts:";
        const string FsBase = "https://firestore.googleapis.com/v1/projects/" + ProjectId + "/databases/(default)/documents/users/";

        public static FirebaseServer Instance { get; private set; }
        public static bool LoggedIn { get { return Instance != null && !string.IsNullOrEmpty(Instance.uid); } }
        // Coin sync / account features unlock for any logged-in account.
        public static bool CanSync { get { return LoggedIn; } }
        // Gate: only a logged-in account enters the game. The session is
        // cached, so a returning user enters offline.
        public static bool CanEnter { get { return LoggedIn; } }
        public static string Email { get { return Instance != null ? Instance.email : ""; } }
        // For OnlineRoom (Firestore rooms/{code} REST calls).
        public static string Uid { get { return Instance != null ? Instance.uid : ""; } }
        public static string IdToken { get { return Instance != null ? Instance.idToken : ""; } }
        public static string ApiKeyPublic { get { return ApiKey; } }
        public static string ProjectIdPublic { get { return ProjectId; } }
        public static IEnumerator EnsureFreshToken()
        {
            if (Instance != null) yield return Instance.EnsureToken();
        }

        // Khmer is shown ONLY as pre-shaped label images (login_kh_*):
        // legacy Unity Text breaks Khmer subscripts (user screenshot).
        const string GateMsgEn = "Create an account or login first to enter the game.";

        string uid = "", email = "", idToken = "", refreshToken = "";
        float tokenExpiry = 0f, syncAt = -1f;
        bool busy = false, applyingServer = false;

        GameObject panel, gateBlocker, accountBtnGo, accountCanvasGo; Text statusText, accountBtnText; InputField emailInput, passInput, nameInput;
        CanvasScaler scaler;
        Button loginBtn, registerBtn, logoutBtn, closeBtn; bool rememberMe = true; bool showPass = false; Text rememberText, eyeText, logoTitle;
        bool wasGate = true;

        void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            email = PlayerPrefs.GetString("tl_fb_email", "");
            refreshToken = PlayerPrefs.GetString("tl_fb_refresh", "");
            uid = PlayerPrefs.GetString("tl_fb_uid", "");
            PlayerPrefs.DeleteKey("tl_fb_verified"); // legacy, no longer used
            CoinWallet.OnCoinsChanged += QueueSync;
            try { BuildUI(); } catch (System.Exception ex) { Debug.LogError("[Firebase] BuildUI failed: " + ex); }
            Application.deepLinkActivated += OnDeepLink;
            if (!string.IsNullOrEmpty(Application.absoluteURL)) OnDeepLink(Application.absoluteURL);
            if (!string.IsNullOrEmpty(refreshToken)) StartCoroutine(RefreshAndSync());
            UpdateUI();
        }
        void OnDestroy() { CoinWallet.OnCoinsChanged -= QueueSync; Application.deepLinkActivated -= OnDeepLink; }

        // Hard gate enforcement (bug 2026-12-21: fresh install entered
        // lobby with 'Not logged in' and no Login screen). Every frame,
        // if not logged in, the gate MUST exist and be visible on top;
        // rebuild it if it was destroyed or never built.
        public void ShowGate() { EnsureUI(); UpdateUI(); }
        void EnsureUI()
        {
            if (panel == null || gateBlocker == null || accountCanvasGo == null)
            {
                try { BuildUI(); } catch (System.Exception ex) { Debug.LogError("[Firebase] BuildUI retry failed: " + ex); }
            }
        }
        void Update()
        {
            if (!CanEnter)
            {
                EnsureUI();
                if ((gateBlocker != null && !gateBlocker.activeSelf) || (panel != null && !panel.activeSelf))
                    UpdateUI();
            }
            if (logoTitle != null && gateBlocker != null && gateBlocker.activeSelf)
            { float sc = 1f + Mathf.Sin(Time.time * 2f) * 0.03f; logoTitle.transform.localScale = new Vector3(sc, sc, 1f); }
            // Keyboard must not cover the login panel: lift it while typing.
            if (panel != null && panel.activeSelf)
            {
                bool typing = (emailInput != null && emailInput.isFocused) || (passInput != null && passInput.isFocused);
                Place(panel.transform, new Vector2(0.24f, typing ? 0.20f : 0.06f), new Vector2(0.76f, typing ? 0.98f : 0.85f));
            }
            if (syncAt > 0 && Time.time >= syncAt && CanSync && !busy)
            { syncAt = -1f; StartCoroutine(PushCoins()); }
        }
        void QueueSync() { if (!applyingServer && CanSync) syncAt = Time.time + 3f; }

        // ---------------- Auth ----------------
        void HideKeyboard()
        {
            if (emailInput != null) emailInput.DeactivateInputField();
            if (passInput != null) passInput.DeactivateInputField();
        }
        public void Login() { HideKeyboard(); StartCoroutine(Auth("signInWithPassword")); }
        public void Register() { HideKeyboard(); StartCoroutine(Auth("signUp")); }
        public void Logout()
        {
            uid = ""; idToken = ""; refreshToken = ""; syncAt = -1f;
            PlayerPrefs.DeleteKey("tl_fb_refresh"); PlayerPrefs.DeleteKey("tl_fb_uid");
            PlayerPrefs.DeleteKey("tl_fb_verified"); PlayerPrefs.Save();
            if (passInput != null) passInput.text = "";
            SetStatus(GateMsgEn); UpdateUI(); // back to gate
        }

        IEnumerator Auth(string mode)
        {
            string em = emailInput.text.Trim().ToLowerInvariant(), pw = passInput.text;
            // Gmail only: must end with @gmail.com, then accept immediately
            // (no verification email). Something must come before the @.
            if (!em.EndsWith("@gmail.com") || em.Length <= "@gmail.com".Length || pw.Length < 6)
            { SetStatus("Use Gmail (@gmail.com) + password (6+)"); yield break; }
            if (Application.internetReachability == NetworkReachability.NotReachable)
            { SetStatus("No internet. Login needs internet first."); yield break; }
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
                // Register and login both enter immediately. PullCoins
                // creates the server user doc (with email) on first login
                // via its 404 -> PushCoins path; otherwise server wins.
                if (nameInput != null && nameInput.text.Trim() != "")
                { PlayerPrefs.SetString("tienlen_name", nameInput.text.Trim()); PlayerPrefs.Save(); }
                SaveSession(); UpdateUI();
                SetStatus("Welcome " + email);
                yield return PullCoins(true);
            }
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
                UpdateUI();
                yield return PullCoins(true);
            }
        }

        void SaveSession()
        {
            PlayerPrefs.SetString("tl_fb_email", email);
            if (rememberMe)
            {
                PlayerPrefs.SetString("tl_fb_refresh", refreshToken);
                PlayerPrefs.SetString("tl_fb_uid", uid);
            }
            PlayerPrefs.Save();
        }

        // ---- Facebook Login (App ID only, no secret in app) ----
        // Opens Facebook OAuth dialog; Facebook redirects to
        // fb<appid>://authorize#access_token=... (deep link in
        // AndroidManifest). Token verified via Graph /me, then
        // Firebase signInWithIdp (facebook.com provider). That last
        // step needs owner to enable Facebook provider + App Secret
        // in Firebase Console; until then a device-bound Firebase
        // account fallback keeps coins syncing (see below).
        public void FacebookLogin()
        {
            HideKeyboard();
            if (Application.internetReachability == NetworkReachability.NotReachable)
            { SetStatus("No internet. Facebook login needs internet."); return; }
            string redirect = UnityWebRequest.EscapeURL("fb" + FacebookAppId + "://authorize");
            string url = "https://www.facebook.com/v19.0/dialog/oauth?client_id=" + FacebookAppId
                + "&redirect_uri=" + redirect + "&response_type=token&scope=public_profile,email";
            SetStatus("Opening Facebook...");
            Application.OpenURL(url);
        }
        void OnDeepLink(string url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("fb" + FacebookAppId + "://")) return;
            string token = UrlParam(url, "access_token");
            if (string.IsNullOrEmpty(token))
            { SetStatus("Facebook login cancelled"); return; }
            StartCoroutine(FacebookTokenLogin(token));
        }
        static string UrlParam(string url, string key)
        {
            int i = url.IndexOf(key + "="); if (i < 0) return "";
            i += key.Length + 1; int e = url.IndexOf('&', i);
            string v = e < 0 ? url.Substring(i) : url.Substring(i, e - i);
            return UnityWebRequest.UnEscapeURL(v);
        }
        IEnumerator FacebookTokenLogin(string fbToken)
        {
            busy = true; SetStatus("Checking Facebook...");
            string fbId = "", fbName = "", fbEmail = "";
            using (var req = UnityWebRequest.Get("https://graph.facebook.com/me?fields=id,name,email&access_token=" + UnityWebRequest.EscapeURL(fbToken)))
            {
                req.timeout = 15; yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                { busy = false; SetStatus("Facebook check failed"); yield break; }
                var j = req.downloadHandler.text;
                fbId = JsonGet(j, "id"); fbName = JsonGet(j, "name"); fbEmail = JsonGet(j, "email");
            }
            if (string.IsNullOrEmpty(fbId)) { busy = false; SetStatus("Facebook check failed"); yield break; }
            if (!string.IsNullOrEmpty(fbName)) PlayerPrefs.SetString("tienlen_name", fbName);
            // Preferred: real Firebase Facebook provider.
            string body = "{\"postBody\":\"access_token=" + UnityWebRequest.EscapeURL(fbToken)
                + "&providerId=facebook.com\",\"requestUri\":\"https://" + ProjectId + ".firebaseapp.com/__/auth/handler\",\"returnIdpCredential\":true,\"returnSecureToken\":true}";
            using (var req = Post(AuthBase + "signInWithIdp?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    var j = req.downloadHandler.text;
                    uid = JsonGet(j, "localId"); idToken = JsonGet(j, "idToken");
                    refreshToken = JsonGet(j, "refreshToken");
                    email = JsonGet(j, "email"); if (string.IsNullOrEmpty(email)) email = fbEmail;
                    tokenExpiry = Time.time + 3300f; busy = false;
                    SaveSession(); UpdateUI(); SetStatus("Welcome " + fbName);
                    yield return PullCoins(true); yield break;
                }
                Debug.Log("[Firebase] Facebook provider not ready: " + req.downloadHandler.text);
            }
            // Fallback until owner enables FB provider+secret in
            // Firebase Console: device-bound Firebase account keyed
            // by verified FB id, random password stored on device.
            string em = "tienlen.fb." + fbId + "@gmail.com";
            string pw = PlayerPrefs.GetString("tl_fb_pw_" + fbId, "");
            if (string.IsNullOrEmpty(pw))
            { pw = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("tl_fb_pw_" + fbId, pw); PlayerPrefs.Save(); }
            busy = false;
            yield return AuthDirect("signInWithPassword", em, pw, fbEmail);
            if (!LoggedIn) yield return AuthDirect("signUp", em, pw, fbEmail);
            if (LoggedIn) SetStatus("Welcome " + fbName);
            else SetStatus("Facebook OK, server login failed - try again");
        }
        IEnumerator AuthDirect(string mode, string em, string pw, string displayEmail)
        {
            busy = true;
            string body = "{\"email\":\"" + JsonEsc(em) + "\",\"password\":\"" + JsonEsc(pw) + "\",\"returnSecureToken\":true}";
            using (var req = Post(AuthBase + mode + "?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest(); busy = false;
                if (req.result != UnityWebRequest.Result.Success) yield break;
                var j = req.downloadHandler.text;
                uid = JsonGet(j, "localId"); idToken = JsonGet(j, "idToken");
                refreshToken = JsonGet(j, "refreshToken");
                email = string.IsNullOrEmpty(displayEmail) ? em : displayEmail;
                tokenExpiry = Time.time + 3300f;
                SaveSession(); UpdateUI();
                yield return PullCoins(true);
            }
        }
        public void ForgotPassword() { HideKeyboard(); StartCoroutine(ResetPassword()); }
        IEnumerator ResetPassword()
        {
            string em = emailInput.text.Trim().ToLowerInvariant();
            if (!em.EndsWith("@gmail.com")) { SetStatus("Type your Gmail first"); yield break; }
            busy = true; SetStatus("Sending reset email...");
            string body = "{\"requestType\":\"PASSWORD_RESET\",\"email\":\"" + JsonEsc(em) + "\"}";
            using (var req = Post(AuthBase + "sendOobCode?key=" + ApiKey, body, null))
            {
                yield return req.SendWebRequest(); busy = false;
                SetStatus(req.result == UnityWebRequest.Result.Success
                    ? "Reset email sent - check Gmail" : "Failed: " + FriendlyError(req.downloadHandler.text));
            }
        }

        IEnumerator EnsureToken()
        {
            if (Time.time < tokenExpiry && !string.IsNullOrEmpty(idToken)) yield break;
            yield return RefreshAndSync();
        }

        // ---------------- Firestore coins ----------------
        IEnumerator PullCoins(bool serverWins)
        {
            if (!CanSync) yield break; // locked until logged in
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
                { SetStatus("Coins kept on this phone"); yield break; }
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
                SetStatus("Coins saved: " + CoinWallet.Balance.ToString("N0"));
            }
        }

        IEnumerator PushCoins()
        {
            if (!CanSync) yield break; // locked until logged in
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
                    SetStatus("Coins saved: " + CoinWallet.Balance.ToString("N0"));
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
        // Field reads start inside "fields": the document resource
        // name ("name": "projects/.../documents/...") comes first in
        // the JSON and must not be mistaken for fields.name.
        static int FieldsAt(string j)
        {
            int i = j.IndexOf("\"fields\"");
            return i < 0 ? 0 : i;
        }
        static string JsonStrField(string j, string field)
        {
            int i = j.IndexOf("\"" + field + "\"", FieldsAt(j)); if (i < 0) return "";
            return JsonGet(j.Substring(i), "stringValue");
        }
        static long JsonIntField(string j, string field, long def)
        {
            int i = j.IndexOf("\"" + field + "\"", FieldsAt(j)); if (i < 0) return def;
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
            if (m.Contains("TOO_MANY_ATTEMPTS")) return "Too many tries - wait a bit";
            if (m.Contains("INVALID_ID_TOKEN") || m.Contains("TOKEN_EXPIRED")) return "Session expired - Login again";
            return m == "" ? "network error" : m;
        }

        // ---------------- UI: portrait login gate, landscape game ----------------
        // User order: login screen PORTRAIT first (keyboard full width at
        // the bottom, form visible above it); after login the
        // game switches to LANDSCAPE as before.
        public static void ApplyOrientation(bool gate)
        {
            // Login is LANDSCAPE again (luxury red/gold reference,
            // Neang 2026-12-21); game is landscape too.
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
        }
        static Sprite Art(string name)
        {
            var tex = Resources.Load<Texture2D>("Art/" + name);
            return tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        static Sprite CardArt(string name)
        {
            var tex = Resources.Load<Texture2D>("Cards/" + name);
            return tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        void BuildUI()
        {
            var canvasGo = new GameObject("AccountCanvas"); accountCanvasGo = canvasGo;
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200; // gate above lobby/profile/everything
            scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); // landscape login + game
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }
            var rounded = Art("login_rounded");

            // Layers (Neang workflow): 1) background RawImage bottom,
            // 2) TIEN LEN logo separate + animated, 3) Login Card Panel
            // 9-slice with VerticalLayoutGroup, real controls inside.
            // CanvasScaler 1920x1080 above.
            gateBlocker = new GameObject("AccountGate");
            gateBlocker.transform.SetParent(canvasGo.transform, false);
            Place(gateBlocker.transform, Vector2.zero, Vector2.one);
            var gateBg = gateBlocker.AddComponent<RawImage>();
            gateBg.texture = Resources.Load<Texture2D>("Art/login_bg");
            gateBg.color = Color.white; gateBg.raycastTarget = true;
            var shade = MakeImage(gateBlocker.transform, rounded, new Color(0.10f, 0.02f, 0.02f, 0.35f), Vector2.zero, Vector2.one);
            shade.raycastTarget = false;
            logoTitle = MakeText(gateBlocker.transform, "TIEN LEN", 64, new Vector2(0.25f, 0.86f), new Vector2(0.75f, 0.98f), new Color(1f, 0.84f, 0.30f));
            logoTitle.raycastTarget = false;

            var trimGo = new GameObject("LoginGoldTrim"); trimGo.transform.SetParent(gateBlocker.transform, false);
            var trimImg = trimGo.AddComponent<Image>(); trimImg.sprite = rounded; trimImg.type = Image.Type.Sliced;
            trimImg.color = new Color(0.85f, 0.64f, 0.20f, 0.95f); trimImg.raycastTarget = false;
            Place(trimGo.transform, new Vector2(0.236f, 0.052f), new Vector2(0.764f, 0.858f));
            panel = new GameObject("LoginCardPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var bg = panel.AddComponent<Image>();
            bg.sprite = rounded; bg.type = Image.Type.Sliced; // 9-slice card
            bg.color = new Color(0.03f, 0.10f, 0.07f, 0.96f); // dark green-black like reference
            Place(panel.transform, new Vector2(0.24f, 0.06f), new Vector2(0.76f, 0.85f));
            var content = new GameObject("CardContent");
            content.transform.SetParent(panel.transform, false);
            Place(content.transform, new Vector2(0.06f, 0.03f), new Vector2(0.94f, 0.97f));
            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f; vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            System.Action<GameObject, float> LE = (go, h) => { var le = go.AddComponent<LayoutElement>(); le.preferredHeight = h; le.flexibleHeight = 0f; };
            System.Func<float, Transform> Row = (h) => {
                var r = new GameObject("Row"); r.transform.SetParent(content.transform, false);
                var hlg = r.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 12f; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
                hlg.childControlWidth = true; hlg.childControlHeight = true;
                LE(r, h); return r.transform;
            };

            var loginTitle = MakeText(content.transform, "LOGIN", 40, Vector2.zero, Vector2.one, new Color(1f, 0.84f, 0.30f));
            LE(loginTitle.gameObject, 56f);
            statusText = MakeText(content.transform, "", 22, Vector2.zero, Vector2.one, new Color(1f, 0.85f, 0.4f));
            LE(statusText.gameObject, 34f);
            nameInput = MakeInput(content.transform, "Name (Sign Up)", false, Vector2.zero, Vector2.one, rounded);
            LE(nameInput.gameObject, 58f);
            if (PlayerPrefs.GetString("tienlen_name", "") != "") nameInput.text = PlayerPrefs.GetString("tienlen_name", "");
            emailInput = MakeInput(content.transform, "Gmail / Email", false, Vector2.zero, Vector2.one, rounded);
            LE(emailInput.gameObject, 58f);
            if (!string.IsNullOrEmpty(email)) emailInput.text = email;
            var passRow = Row(58f);
            passInput = MakeInput(passRow, "Password", true, Vector2.zero, Vector2.one, rounded);
            var eyeBtn = MakeButton(passRow, "SHOW", Vector2.zero, Vector2.one, new Color(0.35f, 0.20f, 0.08f), rounded, Color.white);
            var eyeLe = eyeBtn.gameObject.AddComponent<LayoutElement>(); eyeLe.preferredWidth = 110f; eyeLe.flexibleWidth = 0f;
            eyeText = eyeBtn.GetComponentInChildren<Text>(); eyeText.fontSize = 20;
            eyeBtn.onClick.AddListener(() => {
                showPass = !showPass;
                passInput.contentType = showPass ? InputField.ContentType.Standard : InputField.ContentType.Password;
                passInput.ForceLabelUpdate();
                if (eyeText != null) eyeText.text = showPass ? "HIDE" : "SHOW";
            });
            var optRow = Row(42f);
            var remBtn = MakeButton(optRow, "[x] Remember Me", Vector2.zero, Vector2.one, new Color(0.20f, 0.08f, 0.05f, 0.0f), rounded, Color.white);
            rememberText = remBtn.GetComponentInChildren<Text>(); rememberText.fontSize = 22; rememberText.alignment = TextAnchor.MiddleLeft;
            remBtn.onClick.AddListener(() => {
                rememberMe = !rememberMe;
                if (rememberText != null) rememberText.text = (rememberMe ? "[x] " : "[ ] ") + "Remember Me";
            });
            var forgotBtn = MakeButton(optRow, "Forgot Password?", Vector2.zero, Vector2.one, new Color(0.20f, 0.08f, 0.05f, 0.0f), rounded, new Color(1f, 0.84f, 0.30f));
            forgotBtn.GetComponentInChildren<Text>().fontSize = 22;
            forgotBtn.onClick.AddListener(ForgotPassword);
            loginBtn = MakeButton(content.transform, "LOGIN", Vector2.zero, Vector2.one, new Color(0.95f, 0.72f, 0.15f), rounded, new Color(0.20f, 0.10f, 0.02f));
            LE(loginBtn.gameObject, 72f);
            loginBtn.onClick.AddListener(Login);
            registerBtn = MakeButton(content.transform, "New here? Sign Up", Vector2.zero, Vector2.one, new Color(0.20f, 0.08f, 0.05f, 0.0f), rounded, new Color(1f, 0.84f, 0.30f));
            LE(registerBtn.gameObject, 48f);
            registerBtn.GetComponentInChildren<Text>().fontSize = 26;
            registerBtn.onClick.AddListener(Register);
            var botRow = Row(56f);
            var langBtn = MakeButton(botRow, "Language: " + Lang.NativeName(Lang.Current), Vector2.zero, Vector2.one, new Color(0.15f, 0.25f, 0.45f), rounded, Color.white);
            langBtn.GetComponentInChildren<Text>().fontSize = 20;
            langBtn.onClick.AddListener(() => {
                Lang.Set((Lang.Current + 1) % Lang.Count);
                langBtn.GetComponentInChildren<Text>().text = "Language: " + Lang.NativeName(Lang.Current);
                SetStatus("Language changed - restart game to apply everywhere");
            });
            var fbBtn = MakeButton(botRow, "Facebook", Vector2.zero, Vector2.one, new Color(0.10f, 0.30f, 0.70f), rounded, Color.white);
            fbBtn.GetComponentInChildren<Text>().fontSize = 22;
            fbBtn.onClick.AddListener(FacebookLogin);
            var foot = MakeText(content.transform, "Login once, then offline play works.", 20, Vector2.zero, Vector2.one, new Color(0.90f, 0.82f, 0.70f));
            LE(foot.gameObject, 30f);
            logoutBtn = null; closeBtn = null; // logout in Profile only
            accountBtnGo = null; accountBtnText = null;
            // Gate state applied NOW, not only in Awake's UpdateUI:
            // fresh install (not logged in) must see Login first.
            bool gateNow = !CanEnter;
            gateBlocker.SetActive(gateNow);
            panel.SetActive(gateNow);
            wasGate = gateNow;
        }
        void SetStatus(string s) { if (statusText != null) statusText.text = s; Debug.Log("[Firebase] " + s); }
        void UpdateUI()
        {
            bool gate = !CanEnter;
            if (gate != wasGate)
            {
                ApplyOrientation(gate);
                scaler.referenceResolution = new Vector2(1920, 1080);
                if (panel != null)
                    Place(panel.transform, new Vector2(0.24f, 0.06f), new Vector2(0.76f, 0.85f));
            }
            if (gateBlocker != null) gateBlocker.SetActive(gate);
            if (accountBtnGo != null) accountBtnGo.SetActive(!gate);
            if (panel != null)
            {
                if (gate) panel.SetActive(true);            // gate: panel forced open
                else if (wasGate) panel.SetActive(false);   // just entered: close it
            }
            wasGate = gate;
            if (closeBtn != null) closeBtn.gameObject.SetActive(false); // language/Facebook row instead
            if (accountBtnText != null)
                accountBtnText.text = "ACCOUNT";
            if (logoutBtn != null) { logoutBtn.gameObject.SetActive(false); } // logout lives in Profile
            if (LoggedIn)
                SetStatus(email + ". Coins: " + CoinWallet.Balance.ToString("N0"));
            else if (!LoggedIn && (statusText == null || string.IsNullOrEmpty(statusText.text)))
                SetStatus(GateMsgEn);
        }
        static void Place(Transform t, Vector2 min, Vector2 max)
        {
            // A fresh GameObject has a plain Transform until a Graphic
            // is added; casting it throws InvalidCastException and
            // killed BuildUI before Login ever showed. Convert first.
            var rt = t as RectTransform;
            if (rt == null) rt = t.gameObject.AddComponent<RectTransform>();
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }
        static Image MakeImage(Transform parent, Sprite sprite, Color c, Vector2 min, Vector2 max)
        {
            var go = new GameObject("Img"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = sprite; img.color = c;
            Place(go.transform, min, max);
            return img;
        }
        static Text MakeText(Transform parent, string s, int size, Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.text = s; t.fontSize = size; t.color = c; t.alignment = TextAnchor.MiddleCenter;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false; Place(go.transform, min, max);
            return t;
        }
        static Button MakeButton(Transform parent, string label, Vector2 min, Vector2 max, Color c, Sprite rounded, Color textColor)
        {
            var go = new GameObject("Btn_" + label); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = rounded; img.color = c;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            Place(go.transform, min, max);
            MakeText(go.transform, label, 34, Vector2.zero, Vector2.one, textColor);
            return b;
        }
        static InputField MakeInput(Transform parent, string placeholder, bool password, Vector2 min, Vector2 max, Sprite rounded)
        {
            var go = new GameObject("Input_" + placeholder); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = rounded; img.color = Color.white;
            Place(go.transform, min, max);
            var text = MakeText(go.transform, "", 32, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), Color.black);
            text.alignment = TextAnchor.MiddleLeft; text.fontStyle = FontStyle.Normal;
            var ph = MakeText(go.transform, placeholder, 32, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), new Color(0.5f, 0.5f, 0.5f));
            ph.alignment = TextAnchor.MiddleLeft; ph.fontStyle = FontStyle.Normal;
            var input = go.AddComponent<InputField>();
            input.textComponent = text; input.placeholder = ph;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.EmailAddress;
            input.keyboardType = password ? TouchScreenKeyboardType.Default : TouchScreenKeyboardType.EmailAddress;
            return input;
        }
    }
}
