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
        public static bool CanSync { get { return LoggedIn && !Instance.banned; } }
        // Gate: only a logged-in account enters the game. The session is
        // cached, so a returning user enters offline.
        public static bool CanEnter { get { return LoggedIn && !Instance.banned; } }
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
        // Ban enforcement (2027-01-01): 'banned' on users/{uid} is set
        // only by owner/Admin (Firestore rules stop players changing
        // it). Cached so a banned account stays blocked offline too.
        bool banned = false;

        GameObject panel, gateBlocker, accountBtnGo, accountCanvasGo, cardTrim; Text statusText, accountBtnText; InputField emailInput, passInput, nameInput;
        // Login card: FIXED size in 1920x1080 reference units (like the
        // reference image, card ~620 wide). Anchor-fraction sizing made
        // a tall narrow 'portrait' card whenever the screen/emulator
        // started portrait; a fixed size cannot do that.
        const float CardW = 540f, CardH = 640f, CardRestY = -110f, CardLiftY = 95f; // Gemini spec 2026-12-21
        CanvasScaler scaler;
        Button loginBtn, registerBtn, logoutBtn, closeBtn; bool rememberMe = true; bool showPass = false; Text rememberText, eyeText, logoTitle;
        bool wasGate = true;

        void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            email = PlayerPrefs.GetString("tl_fb_email", "");
            refreshToken = SecureStore.GetString("tl_fb_refresh", "tl_fb_refresh"); // Keystore, migrates legacy plaintext
            uid = PlayerPrefs.GetString("tl_fb_uid", "");
            banned = PlayerPrefs.GetInt("tl_banned", 0) == 1;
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
            // Keyboard must not cover the fields: LIFT the whole card
            // (same 620x760 size, trim follows) while any field is typed.
            if (panel != null && panel.activeSelf)
            {
                bool typing = (nameInput != null && nameInput.isFocused)
                    || (emailInput != null && emailInput.isFocused)
                    || (passInput != null && passInput.isFocused);
                float targetY = typing ? CardLiftY : CardRestY;
                float curY = ((RectTransform)panel.transform).anchoredPosition.y;
                float y = Mathf.Lerp(curY, targetY, 1f - Mathf.Exp(-12f * Time.deltaTime));
                if (Mathf.Abs(y - targetY) < 0.5f) y = targetY;
                if (Mathf.Abs(y - curY) > 0.01f) PlaceCard(y);
            }
            if (syncAt > 0 && Time.time >= syncAt && CanSync && !busy)
            { syncAt = -1f; StartCoroutine(PushCoins()); }
        }
        void QueueSync() { if (!applyingServer && CanSync) syncAt = Time.time + 3f; }

        // ---------------- Auth ----------------
        void HideKeyboard()
        {
            if (nameInput != null) nameInput.DeactivateInputField();
            if (emailInput != null) emailInput.DeactivateInputField();
            if (passInput != null) passInput.DeactivateInputField();
        }
        public void Login() { HideKeyboard(); StartCoroutine(Auth("signInWithPassword")); }
        public void Register() { HideKeyboard(); StartCoroutine(Auth("signUp")); }
        public void Logout()
        {
            uid = ""; idToken = ""; refreshToken = ""; syncAt = -1f; banned = false;
            PlayerPrefs.DeleteKey("tl_banned");
            SecureStore.DeleteString("tl_fb_refresh", "tl_fb_refresh"); PlayerPrefs.DeleteKey("tl_fb_uid");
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
                SecureStore.SetString("tl_fb_refresh", refreshToken);
                PlayerPrefs.SetString("tl_fb_uid", uid);
            }
            else
            {
                // Remember Me off: no saved session may survive, not
                // even one from an earlier login.
                SecureStore.DeleteString("tl_fb_refresh", "tl_fb_refresh");
                PlayerPrefs.DeleteKey("tl_fb_uid");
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
            string pw = SecureStore.GetString("tl_fb_pw_" + fbId, "tl_fb_pw_" + fbId); // Keystore, migrates legacy; never delete/rotate, fallback account depends on it
            if (string.IsNullOrEmpty(pw))
            { pw = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"); SecureStore.SetString("tl_fb_pw_" + fbId, pw); }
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
            if (!LoggedIn) yield break; // locked until logged in (banned still checks unban)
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
                banned = JsonBoolField(j, "banned");
                PlayerPrefs.SetInt("tl_banned", banned ? 1 : 0);
                PlayerPrefs.Save();
                if (banned)
                {
                    UpdateUI();
                    SetStatus("This account is banned. Contact the owner.");
                    yield break;
                }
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
        static bool JsonBoolField(string j, string field)
        {
            int i = j.IndexOf("\"" + field + "\"", FieldsAt(j)); if (i < 0) return false;
            int b = j.IndexOf("booleanValue", i); if (b < 0) return false;
            int t = j.IndexOf("true", b); int fl = j.IndexOf("false", b);
            return t >= 0 && (fl < 0 || t < fl);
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

        // ---------------- UI: landscape login gate (reference image) ----------------
        // Casino background, TIEN LEN logo top-center, language pill
        // top-left, LOGIN card center. Gemini spec: card 540x640
        // dark #12141B, gold #C9A24D 9-slice border, inputs 440x58
        // dark #0B0D12 gold border, gold LOGIN, Facebook #1877F2,
        // CanvasScaler 1920x1080 match 0.5.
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
            if (tex == null) return null;
            // 9-slice border for the rounded panel/button art so
            // corners keep their radius instead of stretching oval.
            var border = name == "login_rounded"
                ? new Vector4(48f, 48f, 48f, 48f) : Vector4.zero;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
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
            // Background on its own child so the 16:9 casino art can
            // envelope-crop (never stretch) on wider phones, without
            // moving the logo/language/trim children of the gate.
            var bgGo = new GameObject("LoginBg"); bgGo.transform.SetParent(gateBlocker.transform, false);
            var gateBg = bgGo.AddComponent<RawImage>();
            gateBg.texture = Resources.Load<Texture2D>("Art/login_bg");
            gateBg.color = Color.white; gateBg.raycastTarget = true; // blocks lobby clicks
            PlaceFixed(bgGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var bgFit = bgGo.AddComponent<AspectRatioFitter>();
            bgFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            bgFit.aspectRatio = 1344f / 756f;
            var shade = MakeImage(gateBlocker.transform, rounded, new Color(0.10f, 0.02f, 0.02f, 0.18f), Vector2.zero, Vector2.one);
            shade.raycastTarget = false;
            // Logo top-center, above the card (reference). Fixed size so
            // it keeps its place at any aspect; pulse scale in Update().
            logoTitle = MakeText(gateBlocker.transform, "TIEN LEN", 92, Vector2.zero, Vector2.one, new Color(1f, 0.80f, 0.25f));
            logoTitle.raycastTarget = false;
            PlaceFixed(logoTitle.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(900f, 110f));
            var logoSub = MakeText(gateBlocker.transform, "SOUTHERN POKER - PLAY ONLINE", 24, Vector2.zero, Vector2.one, new Color(1f, 0.88f, 0.60f));
            logoSub.raycastTarget = false;
            PlaceFixed(logoSub.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(700f, 32f));

            cardTrim = new GameObject("LoginGoldTrim"); cardTrim.transform.SetParent(gateBlocker.transform, false);
            var trimImg = cardTrim.AddComponent<Image>(); trimImg.sprite = rounded; trimImg.type = Image.Type.Sliced;
            trimImg.color = new Color(0.788f, 0.635f, 0.302f, 1f); // #C9A24D trimImg.raycastTarget = false;
            panel = new GameObject("LoginCardPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var bg = panel.AddComponent<Image>();
            bg.sprite = rounded; bg.type = Image.Type.Sliced; // 9-slice card
            bg.color = new Color(0.071f, 0.078f, 0.106f, 0.98f); // #12141B
            PlaceCard(CardRestY); // 540x640 center, gold trim 4px proud
            var content = new GameObject("CardContent");
            content.transform.SetParent(panel.transform, false);
            Place(content.transform, Vector2.zero, Vector2.one);
            var contentRt = (RectTransform)content.transform;
            contentRt.offsetMin = new Vector2(50f, 20f);   // 440 wide inside
            contentRt.offsetMax = new Vector2(-50f, -20f); // 600 tall inside
            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 3f; vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childAlignment = TextAnchor.UpperCenter;
            System.Action<GameObject, float> LE = (go, h) => { var le = go.AddComponent<LayoutElement>(); le.preferredHeight = h; le.flexibleHeight = 0f; };
            System.Func<float, Transform> Row = (h) => {
                var r = new GameObject("Row"); r.transform.SetParent(content.transform, false);
                var hlg = r.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 12f; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
                hlg.childControlWidth = true; hlg.childControlHeight = true;
                LE(r, h); return r.transform;
            };

            // Card rows top->bottom (reference order, Name kept).
            // Heights+spacing ~588 of 600 inside: fits 640 card.
            // Every field/button is full content width (440).
            System.Func<string, Text> Label = (txt) => {
                var l = MakeText(content.transform, txt, 19, Vector2.zero, Vector2.one, new Color(0.96f, 0.92f, 0.84f));
                l.alignment = TextAnchor.MiddleLeft; l.verticalOverflow = VerticalWrapMode.Overflow; LE(l.gameObject, 22f); return l;
            };
            var loginTitle = MakeText(content.transform, "LOGIN", 38, Vector2.zero, Vector2.one, new Color(1f, 0.84f, 0.30f));
            loginTitle.verticalOverflow = VerticalWrapMode.Overflow; LE(loginTitle.gameObject, 44f);
            statusText = MakeText(content.transform, "", 20, Vector2.zero, Vector2.one, new Color(1f, 0.85f, 0.4f));
            statusText.resizeTextForBestFit = true; statusText.resizeTextMinSize = 14; statusText.resizeTextMaxSize = 20;
            LE(statusText.gameObject, 24f);
            Label("Name (Sign Up only)");
            nameInput = MakeInput(content.transform, "Enter your name", false, Vector2.zero, Vector2.one, rounded);
            LE(nameInput.gameObject, 58f);
            if (PlayerPrefs.GetString("tienlen_name", "") != "") nameInput.text = PlayerPrefs.GetString("tienlen_name", "");
            Label("Gmail / Email");
            emailInput = MakeInput(content.transform, "Enter Gmail address", false, Vector2.zero, Vector2.one, rounded);
            LE(emailInput.gameObject, 58f);
            if (!string.IsNullOrEmpty(email)) emailInput.text = email;
            Label("Password");
            passInput = MakeInput(content.transform, "Enter password", true, Vector2.zero, Vector2.one, rounded);
            LE(passInput.gameObject, 58f);
            var eyeBtn = MakeButton(passInput.transform, "SHOW", Vector2.zero, Vector2.one, new Color(0.35f, 0.20f, 0.08f), rounded, Color.white);
            PlaceFixed(eyeBtn.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(82f, 42f));
            eyeText = eyeBtn.GetComponentInChildren<Text>(); eyeText.fontSize = 20;
            eyeBtn.onClick.AddListener(() => {
                showPass = !showPass;
                passInput.contentType = showPass ? InputField.ContentType.Standard : InputField.ContentType.Password;
                passInput.ForceLabelUpdate();
                if (eyeText != null) eyeText.text = showPass ? "HIDE" : "SHOW";
            });
            loginBtn = MakeButton(content.transform, "LOGIN", Vector2.zero, Vector2.one, new Color(0.788f, 0.635f, 0.302f), rounded, new Color(0.071f, 0.078f, 0.106f)); // gold #C9A24D
            LE(loginBtn.gameObject, 62f);
            loginBtn.onClick.AddListener(Login);
            registerBtn = MakeButton(content.transform, "Don't have an account? Sign Up", Vector2.zero, Vector2.one, new Color(0.20f, 0.08f, 0.05f, 0.0f), rounded, new Color(1f, 0.84f, 0.30f));
            LE(registerBtn.gameObject, 36f);
            registerBtn.GetComponentInChildren<Text>().fontSize = 24;
            registerBtn.onClick.AddListener(Register);
            var divider = MakeText(content.transform, "- OR CONTINUE WITH -", 18, Vector2.zero, Vector2.one, new Color(0.85f, 0.78f, 0.62f));
            divider.verticalOverflow = VerticalWrapMode.Overflow; LE(divider.gameObject, 22f);
            var fbBtn = MakeButton(content.transform, "Facebook", Vector2.zero, Vector2.one, new Color(0.094f, 0.467f, 0.949f), rounded, Color.white); // #1877F2
            LE(fbBtn.gameObject, 56f);
            fbBtn.GetComponentInChildren<Text>().fontSize = 27;
            fbBtn.onClick.AddListener(FacebookLogin);
            var optRow = Row(36f);
            var forgotBtn = MakeButton(optRow, "Forgot Password?", Vector2.zero, Vector2.one, new Color(0.20f, 0.08f, 0.05f, 0.0f), rounded, new Color(1f, 0.84f, 0.30f));
            var forgotText = forgotBtn.GetComponentInChildren<Text>();
            forgotText.fontSize = 22; forgotText.alignment = TextAnchor.MiddleLeft;
            forgotBtn.onClick.AddListener(ForgotPassword);
            var remBtn = MakeButton(optRow, "[x] Remember Me", Vector2.zero, Vector2.one, new Color(0.20f, 0.08f, 0.05f, 0.0f), rounded, Color.white);
            rememberText = remBtn.GetComponentInChildren<Text>();
            rememberText.fontSize = 22; rememberText.alignment = TextAnchor.MiddleRight;
            remBtn.onClick.AddListener(() => {
                rememberMe = !rememberMe;
                if (rememberText != null) rememberText.text = (rememberMe ? "[x] " : "[ ] ") + "Remember Me";
            });
            var foot = MakeText(content.transform, "Login once, then offline play works.", 19, Vector2.zero, Vector2.one, new Color(0.90f, 0.82f, 0.70f));
            LE(foot.gameObject, 22f);
            // Language pill top-left (reference), outside the card so it
            // never squeezes the form; manual override, same handler.
            var langBtn = MakeButton(gateBlocker.transform, "Language: " + Lang.NativeName(Lang.Current), Vector2.zero, Vector2.one, new Color(0.08f, 0.06f, 0.04f, 0.75f), rounded, Color.white);
            PlaceFixed(langBtn.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(240f, 56f));
            var langText = langBtn.GetComponentInChildren<Text>();
            langText.fontSize = 21; langText.resizeTextForBestFit = true;
            langText.resizeTextMinSize = 15; langText.resizeTextMaxSize = 21;
            langBtn.onClick.AddListener(() => {
                Lang.Set((Lang.Current + 1) % Lang.Count);
                langBtn.GetComponentInChildren<Text>().text = "Language: " + Lang.NativeName(Lang.Current);
                SetStatus("Language changed - restart game to apply everywhere");
            });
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
                PlaceCard(CardRestY);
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
        // Fixed-size placement in reference units: one anchor point,
        // one pivot, exact size. Used for card/logo/language so the
        // layout cannot stretch into a portrait shape.
        static void PlaceFixed(Transform t, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var rt = t as RectTransform;
            if (rt == null) rt = t.gameObject.AddComponent<RectTransform>();
            rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }
        // Card + gold trim always move together (rest and keyboard lift).
        void PlaceCard(float centerY)
        {
            if (cardTrim != null)
                PlaceFixed(cardTrim.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, centerY), new Vector2(CardW + 8f, CardH + 8f));
            if (panel != null)
                PlaceFixed(panel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, centerY), new Vector2(CardW, CardH));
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
            var img = go.AddComponent<Image>(); img.sprite = rounded; img.type = Image.Type.Sliced; img.color = c;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            Place(go.transform, min, max);
            MakeText(go.transform, label, 34, Vector2.zero, Vector2.one, textColor);
            return b;
        }
        static InputField MakeInput(Transform parent, string placeholder, bool password, Vector2 min, Vector2 max, Sprite rounded)
        {
            var go = new GameObject("Input_" + placeholder); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = rounded; img.type = Image.Type.Sliced;
            img.color = new Color(0.788f, 0.635f, 0.302f, 1f); // gold border #C9A24D
            Place(go.transform, min, max);
            var inner = new GameObject("Field"); inner.transform.SetParent(go.transform, false);
            var innerImg = inner.AddComponent<Image>(); innerImg.sprite = rounded; innerImg.type = Image.Type.Sliced;
            innerImg.color = new Color(0.043f, 0.051f, 0.071f, 1f); // #0B0D12
            innerImg.raycastTarget = false;
            Place(inner.transform, Vector2.zero, Vector2.one);
            var innerRt = (RectTransform)inner.transform;
            innerRt.offsetMin = new Vector2(2f, 2f); innerRt.offsetMax = new Vector2(-2f, -2f);
            var text = MakeText(go.transform, "", 28, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), Color.white);
            text.alignment = TextAnchor.MiddleLeft; text.fontStyle = FontStyle.Normal;
            var ph = MakeText(go.transform, placeholder, 28, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), new Color(0.78f, 0.74f, 0.66f));
            ph.alignment = TextAnchor.MiddleLeft; ph.fontStyle = FontStyle.Normal;
            var input = go.AddComponent<InputField>();
            input.textComponent = text; input.placeholder = ph;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.EmailAddress;
            input.keyboardType = password ? TouchScreenKeyboardType.Default : TouchScreenKeyboardType.EmailAddress;
            input.caretColor = new Color(1f, 0.84f, 0.30f);
            return input;
        }
    }
}
