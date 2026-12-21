using System;
using UnityEngine;
using UnityEngine.Advertisements;
using TienLen.Game;

namespace TienLen.Monetization
{
    // REAL Unity Ads integration (com.unity.ads 4.17.0, Advertisement Legacy API).
    //
    // IDs are Neang's own, from Unity Cloud project "Tien Len":
    //   Unity Project ID : f2ce6199-7131-43e1-ae07-9e5ef1ae5b56
    //   Android Game ID  : 800456027
    //   iOS Game ID      : 800456028
    // Placements were created in the dashboard; Unity auto-added the "BP_" prefix,
    // so the code must use the BP_ IDs below exactly.
    //
    // *** IMPORTANT BEFORE PUBLISHING: set TestMode to false. ***
    // While TestMode is true you only see TEST ads and earn NO money.
    //
    // Legal/store note: coins are virtual only (no cash-out, no real-money gambling).
    // Rewarded ad = the player chooses to watch and gets +200 coins (handled by caller).
    // Interstitial shows after a game. Banner shows at the bottom.
    // If the player bought "Remove Ads", interstitial and banner never show
    // (rewarded stays available because the player taps for it on purpose).
    //
    // Editor fallback: in the Unity Editor the calls are simulated (rewarded = success)
    // so the game can be tested without waiting for real ads. Real ads run on
    // Android / iOS device builds.
    public class AdManager : MonoBehaviour,
        IUnityAdsInitializationListener,
        IUnityAdsLoadListener,
        IUnityAdsShowListener
    {
        public static AdManager Instance;

        // --- Neang's Unity Ads Game IDs (Unity Cloud > Tien Len > Monetization) ---
        public const string AndroidGameId = "800456027";
        public const string IosGameId = "800456028";

        // --- Placements (exact IDs from the dashboard, BP_ prefix included) ---
        public const string RewardedPlacement = "BP_Rewarded_Android";
        public const string InterstitialPlacement = "BP_Interstitial_Android";
        public const string BannerPlacement = "BP_Banner_Android";
        public const string RewardedPlacementIos = "BP_Rewarded_iOS";
        public const string InterstitialPlacementIos = "BP_Interstitial_iOS";
        public const string BannerPlacementIos = "BP_Banner_iOS";

        // TODO BEFORE PUBLISHING: set this to false so real (paid) ads are served.
        public bool TestMode = true;

        // --- v18 consent + age gate (Play Store compliance) ---
        // Ads must not initialise before the player chooses. First
        // launch: UIManager shows the age + personalised-ads dialog;
        // until then Initialize() defers ("waiting-consent"). Choice
        // is stored locally and changeable in Settings. Under-18
        // players always get non-personalised (contextual) ads.
        public static bool ConsentDecided { get { return PlayerPrefs.GetInt("tienlen_consent_set", 0) == 1; } }
        public static bool Age18 { get { return PlayerPrefs.GetInt("tienlen_age18", 0) == 1; } }
        public static bool PersonalisedAds
        {
            get { return Age18 && PlayerPrefs.GetInt("tienlen_consent_personalised", 0) == 1; }
        }
        public static void SetConsent(bool personalised, bool age18)
        {
            PlayerPrefs.SetInt("tienlen_consent_set", 1);
            PlayerPrefs.SetInt("tienlen_age18", age18 ? 1 : 0);
            PlayerPrefs.SetInt("tienlen_consent_personalised", (age18 && personalised) ? 1 : 0);
            PlayerPrefs.Save();
            if (Instance != null)
            {
                Instance.ApplyConsentMetadata();
                if (!Instance.AdsInitialized) Instance.Initialize();
            }
        }
        // Pass the choice to Unity Ads before (and after) init:
        // gdpr/privacy consent for personalised ads, nonbehavioral
        // for contextual / under-18.
        public void ApplyConsentMetadata()
        {
            try
            {
                bool personalised = PersonalisedAds;
                var gdpr = new MetaData("gdpr"); gdpr.Set("consent", personalised);
                Advertisement.SetMetaData(gdpr);
                var privacy = new MetaData("privacy"); privacy.Set("consent", personalised);
                Advertisement.SetMetaData(privacy);
                var user = new MetaData("user"); user.Set("nonbehavioral", !personalised);
                Advertisement.SetMetaData(user);
            }
            catch (System.Exception e) { Debug.LogWarning("[Ads] consent metadata failed: " + e.Message); }
        }

        public bool AdsInitialized = false; // true after Advertisement.Initialize succeeds

        // --- Diagnostics (v13): read by the Settings panel + lobby banner
        // strip so Neang can screenshot exactly where ads are stuck.
        // Plain ASCII strings only (runtime font blanks fancy punctuation).
        public string InitState = "not started";   // not started / initializing / initialized / failed / simulated
        public string LastInitError = "";
        public string BannerState = "idle";        // idle / waiting-init / loading / loaded / shown / hidden / error / simulated
        public string LastBannerError = "";
        public string LastRewardedError = "";
        public bool RewardedLoaded { get { return _rewardedLoaded; } }
        public bool BannerShown { get { return BannerState == "shown"; } }

        private bool _initializing = false;
        private bool _rewardedLoaded = false;
        private bool _interstitialLoaded = false;
        // Slow-network retries: one failed init/load at boot must not
        // leave ads dead for the whole session (Neang 2026-12-13:
        // Watch Ad never popped up on his phone).
        private int _rewardedLoadRetries = 0;
        private int _interstitialLoadRetries = 0;
        private int _bannerLoadRetries = 0;
        // Init watchdog (v15): with SDK 4.17.0 on Neang's phone,
        // NEITHER init callback ever fires (v14 screenshots: stuck
        // "initializing" forever), so the failure-retry never
        // triggers and ads stay dead for the whole session. If no
        // callback arrives within InitWatchdogSeconds, reset and
        // retry with backoff; after the fast retries keep retrying
        // every 60s so a slow/blocked network can still recover
        // mid-session without an app restart.
        private const float InitWatchdogSeconds = 15f;
        private int _initAttempts = 0;
        private float _initAttemptStartTime = 0f;
        public int InitAttempts { get { return _initAttempts; } }
        // Native SDK version as reported by the SDK itself; shown in
        // Settings so a screenshot proves which native library the
        // APK actually contains (v14 shipped with NO native ads
        // library at all after the 4.17.0 package upgrade).
        public string SdkVersion { get { return Advertisement.version; } }
        // Init state with attempt/elapsed for the diagnostics UI,
        // e.g. "initializing (try 3, 7s)".
        public string InitStateDisplay
        {
            get
            {
                if (InitState == "initializing")
                {
                    int secs = Mathf.Max(0, (int)(Time.realtimeSinceStartup - _initAttemptStartTime));
                    return "initializing (try " + _initAttempts + ", " + secs + "s)";
                }
                if (InitState == "failed" && _initAttempts > 0)
                    return "failed (try " + _initAttempts + ")";
                return InitState;
            }
        }

        // A rewarded request made before the ad finished loading is remembered
        // and shown as soon as the load completes.
        private Action<bool> _pendingRewardedCallback = null;
        private bool _wantRewardedShow = false;
        private bool _wantInterstitialShow = false;
        private bool _wantBannerShow = false;
        // v16 single banner gate: UIManager owns the current-screen
        // decision and calls SetBannerAllowed. Every banner load,
        // show, callback and retry checks this gate, so a load that
        // finishes after entering Ouk / an info panel / Settings can
        // never pop up over that screen.
        private bool _bannerAllowed = false;
        public bool BannerAllowed { get { return _bannerAllowed; } }
        private bool _rewardedShowing = false;
        // v17 fullscreen-ad freeze defence (Neang's v16 phone test:
        // rewarded video played ~3s then froze). Nothing in our code
        // busy-waits during playback, but the game kept rendering /
        // animating behind the ad and the banner kept its 30s refresh
        // + retry timers running - all competing with video decode on
        // a low-end phone. While a fullscreen ad shows we now: destroy
        // the banner and suppress its reload, pause game time and
        // audio, and guarantee resume + pending-state reset on every
        // exit path (complete / skipped / failed / frozen-then-closed /
        // callback never arrives).
        private bool _fullscreenShowing = false;
        private float _fullscreenStartRealtime = 0f;
        private Coroutine _fullscreenWatchdog = null;
        // Banner lifecycle guards (v14): the native banner is a single
        // instance. Calling Banner.Load again while one exists (loading,
        // loaded, shown, or failed with no-fill) makes the SDK answer
        // "A Banner is already in use, please call destroy before
        // loading another banner!" (Neang's v13 screenshots). So Load
        // is only ever called from a clean state, and every error /
        // hide destroys the native banner before any reload.
        private bool _bannerLoadInFlight = false;
        private bool _bannerLoaded = false;
        private bool _bannerShowing = false;
        private bool _bannerExists = false; // a native banner was created and not yet destroyed
        private bool _bannerRetryScheduled = false;
        private int _bannerGeneration = 0; // bumped on destroy/load so stale callbacks are ignored

        // Game ID for the current platform. Editor falls back to the Android ID.
        public static string CurrentGameId
        {
            get
            {
#if UNITY_IOS
                return IosGameId;
#else
                return AndroidGameId; // UNITY_ANDROID and Editor fallback
#endif
            }
        }

        // Placement IDs for the current platform. Editor falls back to Android.
        public static string CurrentRewardedPlacement
        {
            get
            {
#if UNITY_IOS
                return RewardedPlacementIos;
#else
                return RewardedPlacement;
#endif
            }
        }

        public static string CurrentInterstitialPlacement
        {
            get
            {
#if UNITY_IOS
                return InterstitialPlacementIos;
#else
                return InterstitialPlacement;
#endif
            }
        }

        public static string CurrentBannerPlacement
        {
            get
            {
#if UNITY_IOS
                return BannerPlacementIos;
#else
                return BannerPlacement;
#endif
            }
        }

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
                return;
            }
            Initialize();
        }

        private float _bannerWatchdogAt = 0f;
        void Update()
        {
            // Banner watchdog: if the current screen allows the banner
            // but it is hidden/errored with no retry pending (e.g.
            // after exiting the Online room), reload it. Guarantees
            // the lobby banner comes back without an app restart.
            if (!_bannerAllowed || !_wantBannerShow || CoinWallet.RemoveAds) return;
            if (_fullscreenShowing || _bannerShowing || _bannerLoadInFlight || _bannerRetryScheduled) return;
            if (BannerState == "shown" || BannerState == "loading" || BannerState == "simulated") return;
            if (Time.realtimeSinceStartup < _bannerWatchdogAt) return;
            _bannerWatchdogAt = Time.realtimeSinceStartup + 5f;
            _bannerLoadRetries = 0;
            ShowBanner();
        }

        public void Initialize()
        {
            if (AdsInitialized || _initializing) return;
            if (!ConsentDecided) { InitState = "waiting-consent"; return; } // v18: no ads before the consent choice
            ApplyConsentMetadata();

#if UNITY_EDITOR || UNITY_WEBGL
            // Editor/WebGL fallback (Unity Ads serves Android/iOS only): pretend ads are ready so Play testing works instantly.
            AdsInitialized = true;
            InitState = "simulated";
            BannerState = "simulated";
            _rewardedLoaded = true;
            Debug.Log("[Ads] Editor mode: ads simulated (real ads run on Android/iOS builds). TestMode=" + TestMode);
#else
            CancelInvoke(nameof(Initialize)); // a manual call supersedes any scheduled retry
            _initializing = true;
            _initAttempts++;
            _initAttemptStartTime = Time.realtimeSinceStartup;
            InitState = "initializing";
            string gameId = CurrentGameId;
            Debug.Log("[Ads] Initializing Unity Ads, Game ID " + gameId + ", TestMode=" + TestMode + ", attempt " + _initAttempts);
            CancelInvoke(nameof(InitWatchdog));
            Invoke(nameof(InitWatchdog), InitWatchdogSeconds);
            Advertisement.Initialize(gameId, TestMode, this);
#endif
        }

        // No init callback within InitWatchdogSeconds: the SDK is
        // hung (seen with 4.17.0 on Neang's phone). Reset so a retry
        // is possible instead of staying "initializing" forever.
        private void InitWatchdog()
        {
#if UNITY_EDITOR || UNITY_WEBGL
            return;
#else
            if (AdsInitialized || !_initializing) return;
            // The callback may have been lost even though the SDK
            // finished: trust the SDK's own flag before declaring
            // a hang and retrying on top of a live SDK.
            if (Advertisement.isInitialized)
            {
                Debug.LogWarning("[Ads] Init watchdog: SDK reports initialized but callback never arrived; recovering.");
                OnInitializationComplete();
                return;
            }
            _initializing = false;
            AdsInitialized = false;
            InitState = "failed";
            LastInitError = "no init callback after " + (int)InitWatchdogSeconds + "s (try " + _initAttempts + ")";
            Debug.LogWarning("[Ads] Init watchdog: " + LastInitError + "; scheduling retry.");
            ScheduleInitRetry();
#endif
        }

        private void ScheduleInitRetry()
        {
            // Fast retries first (5,10,20,30,30,30), then every 60s
            // for the rest of the session: a network that comes back
            // (or a config endpoint that starts answering) must
            // revive ads without an app restart.
            float delay = _initAttempts <= 6
                ? Mathf.Min(5f * (1 << Mathf.Max(0, _initAttempts - 1)), 30f)
                : 60f;
            CancelInvoke(nameof(Initialize));
            Invoke(nameof(Initialize), delay);
        }

        // ---------------------------------------------------------------
        // IUnityAdsInitializationListener
        // ---------------------------------------------------------------
        public void OnInitializationComplete()
        {
            CancelInvoke(nameof(InitWatchdog));
            CancelInvoke(nameof(Initialize)); // kill any scheduled retry
            _initializing = false;
            AdsInitialized = true;
            InitState = "initialized";
            LastInitError = "";
            Debug.Log("[Ads] Unity Ads initialized.");
            LoadRewarded();
            LoadInterstitial();
            if (_bannerAllowed && _wantBannerShow) ShowBanner();
        }

        public void OnInitializationFailed(UnityAdsInitializationError error, string message)
        {
            CancelInvoke(nameof(InitWatchdog));
            _initializing = false;
            AdsInitialized = false;
            InitState = "failed";
            LastInitError = error + " - " + message;
            Debug.LogWarning("[Ads] Initialization failed: " + error + " - " + message);
            FailPendingRewarded();
            // Retry in the background (slow connection at boot is the
            // usual cause) so the next Watch Ad tap can succeed.
            // Never give up entirely: after the fast retries,
            // ScheduleInitRetry keeps trying every 60s.
            ScheduleInitRetry();
        }

        // ---------------------------------------------------------------
        // Loading
        // ---------------------------------------------------------------
        private void LoadRewarded()
        {
            if (!AdsInitialized) return;
            Advertisement.Load(CurrentRewardedPlacement, this);
        }

        private void LoadInterstitial()
        {
            if (!AdsInitialized) return;
            Advertisement.Load(CurrentInterstitialPlacement, this);
        }

        // IUnityAdsLoadListener
        public void OnUnityAdsAdLoaded(string adUnitId)
        {
            Debug.Log("[Ads] Loaded: " + adUnitId);
            if (adUnitId == CurrentRewardedPlacement)
            {
                _rewardedLoaded = true;
                LastRewardedError = "";
                _rewardedLoadRetries = 0;
                if (_wantRewardedShow) ShowRewardedAdNow();
            }
            else if (adUnitId == CurrentInterstitialPlacement)
            {
                _interstitialLoaded = true;
                _interstitialLoadRetries = 0;
                if (_wantInterstitialShow)
                {
                    _wantInterstitialShow = false;
                    ShowInterstitialAdNow();
                }
            }
        }

        public void OnUnityAdsFailedToLoad(string adUnitId, UnityAdsLoadError error, string message)
        {
            Debug.LogWarning("[Ads] Failed to load " + adUnitId + ": " + error + " - " + message);
            if (adUnitId == CurrentRewardedPlacement)
            {
                _rewardedLoaded = false;
                LastRewardedError = error + " - " + message;
                FailPendingRewarded();
                if (_rewardedLoadRetries < 6) { _rewardedLoadRetries++; Invoke(nameof(LoadRewarded), 5f); }
            }
            else if (adUnitId == CurrentInterstitialPlacement)
            {
                _interstitialLoaded = false;
                _wantInterstitialShow = false;
                if (_interstitialLoadRetries < 6) { _interstitialLoadRetries++; Invoke(nameof(LoadInterstitial), 5f); }
            }
        }

        // ---------------------------------------------------------------
        // Rewarded (player taps "Free Coins (Ad)" -> +200 coins on COMPLETED)
        // ---------------------------------------------------------------
        public void ShowRewarded(Action<bool> onDone)
        {
#if UNITY_EDITOR || UNITY_WEBGL
            Debug.Log("[Ads] Simulated rewarded ad (Editor) -> success");
            if (onDone != null) onDone(true);
            return;
#else
            if (_pendingRewardedCallback != null) return; // already in flight (double-tap)
            // Watchdog: the callback must ALWAYS fire, even if init/load
            // never answers on a bad connection (UI must not hang).
            CancelInvoke(nameof(RewardedWatchdog));
            Invoke(nameof(RewardedWatchdog), 20f);
            if (!AdsInitialized)
            {
                // Not ready yet: remember the request, start init/load, show when ready.
                _pendingRewardedCallback = onDone;
                _wantRewardedShow = true;
                Initialize();
                return;
            }

            _pendingRewardedCallback = onDone;
            if (_rewardedLoaded)
            {
                ShowRewardedAdNow();
            }
            else
            {
                _wantRewardedShow = true;
                LoadRewarded();
            }
#endif
        }

        private void ShowRewardedAdNow()
        {
            _wantRewardedShow = false;
            _rewardedLoaded = false; // consumed; reloaded after the show finishes
            BeginFullscreenAd();
            Advertisement.Show(CurrentRewardedPlacement, this);
        }

        // Pause the game cleanly while a fullscreen ad plays. Idempotent.
        private void BeginFullscreenAd()
        {
            if (_fullscreenShowing) return;
            _fullscreenShowing = true;
            _fullscreenStartRealtime = Time.realtimeSinceStartup;
            // Banner must not refresh/reload behind the video.
            CancelInvoke(nameof(RetryBanner));
            _bannerRetryScheduled = false;
            DestroyBanner();
            BannerState = _bannerAllowed ? "idle" : "hidden";
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (_fullscreenWatchdog != null) StopCoroutine(_fullscreenWatchdog);
            _fullscreenWatchdog = StartCoroutine(FullscreenWatchdog());
        }

        // Resume on EVERY exit path. Idempotent; safe to call twice.
        private void EndFullscreenAd()
        {
            if (!_fullscreenShowing) return;
            _fullscreenShowing = false;
            if (_fullscreenWatchdog != null) { StopCoroutine(_fullscreenWatchdog); _fullscreenWatchdog = null; }
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (_bannerAllowed && _wantBannerShow && !CoinWallet.RemoveAds) ShowBanner();
        }

        // Last-resort recovery: if the SDK never calls back (frozen ad
        // force-closed, activity killed), fail the rewarded request and
        // resume the game instead of leaving it paused forever. Uses
        // realtime because game time is paused during the ad.
        private System.Collections.IEnumerator FullscreenWatchdog()
        {
            yield return new WaitForSecondsRealtime(90f);
            if (!_fullscreenShowing) yield break;
            Debug.LogWarning("[Ads] Fullscreen watchdog: no show callback after 90s, recovering.");
            _rewardedShowing = false;
            EndFullscreenAd();
            if (_pendingRewardedCallback != null) FailPendingRewarded();
        }

        // If the app returns to the foreground while we still think a
        // fullscreen ad is showing, the ad activity is gone: give the
        // SDK a short grace period to deliver its callback, then
        // recover (no reward - completion was never confirmed).
        void OnApplicationPause(bool paused)
        {
            if (paused || !_fullscreenShowing) return;
            if (Time.realtimeSinceStartup - _fullscreenStartRealtime < 3f) return;
            StartCoroutine(ForegroundRecoveryCheck());
        }

        private System.Collections.IEnumerator ForegroundRecoveryCheck()
        {
            yield return new WaitForSecondsRealtime(2f);
            if (!_fullscreenShowing) yield break; // callback arrived normally
            Debug.LogWarning("[Ads] App resumed but ad still marked showing; recovering without reward.");
            _rewardedShowing = false;
            EndFullscreenAd();
            if (_pendingRewardedCallback != null) FailPendingRewarded();
        }

        private void RewardedWatchdog()
        {
            if (_pendingRewardedCallback != null && !_rewardedShowing)
            {
                Debug.LogWarning("[Ads] Rewarded watchdog: no ad after 20s, failing request.");
                FailPendingRewarded();
            }
        }

        private void FailPendingRewarded()
        {
            EndFullscreenAd();
            CancelInvoke(nameof(RewardedWatchdog));
            _rewardedShowing = false;
            _wantRewardedShow = false;
            Action<bool> cb = _pendingRewardedCallback;
            _pendingRewardedCallback = null;
            if (cb != null) cb(false);
        }

        private void CompletePendingRewarded(bool success)
        {
            EndFullscreenAd();
            CancelInvoke(nameof(RewardedWatchdog));
            _rewardedShowing = false;
            Action<bool> cb = _pendingRewardedCallback;
            _pendingRewardedCallback = null;
            LoadRewarded(); // preload the next one
            if (cb != null) cb(success);
        }

        // ---------------------------------------------------------------
        // Interstitial (after a game ends)
        // ---------------------------------------------------------------
        public void ShowInterstitial()
        {
            if (CoinWallet.RemoveAds) return; // player bought Remove Ads

#if UNITY_EDITOR || UNITY_WEBGL
            Debug.Log("[Ads] Simulated interstitial (Editor) -> no-op");
            return;
#else
            if (!AdsInitialized)
            {
                // Do not delay the game for an ad that is not ready: just start
                // initializing/loading so the NEXT game end can show one.
                Initialize();
                LoadInterstitial();
                return;
            }

            if (_interstitialLoaded)
            {
                ShowInterstitialAdNow();
            }
            else
            {
                // Not loaded yet: load for next time, do not show late.
                LoadInterstitial();
            }
#endif
        }

        private void ShowInterstitialAdNow()
        {
            _interstitialLoaded = false; // consumed; reloaded after the show finishes
            BeginFullscreenAd();
            Advertisement.Show(CurrentInterstitialPlacement, this);
        }

        // ---------------------------------------------------------------
        // IUnityAdsShowListener (shared by rewarded + interstitial)
        // ---------------------------------------------------------------
        public void OnUnityAdsShowComplete(string adUnitId, UnityAdsShowCompletionState showCompletionState)
        {
            Debug.Log("[Ads] Show complete: " + adUnitId + " (" + showCompletionState + ")");
            EndFullscreenAd();
            if (adUnitId == CurrentRewardedPlacement)
            {
                // Reward only when the player watched to the end.
                CompletePendingRewarded(showCompletionState == UnityAdsShowCompletionState.COMPLETED);
            }
            else if (adUnitId == CurrentInterstitialPlacement)
            {
                LoadInterstitial(); // preload the next one
            }
        }

        public void OnUnityAdsShowFailure(string adUnitId, UnityAdsShowError error, string message)
        {
            Debug.LogWarning("[Ads] Show failed " + adUnitId + ": " + error + " - " + message);
            EndFullscreenAd();
            if (adUnitId == CurrentRewardedPlacement)
            {
                CompletePendingRewarded(false);
            }
            else if (adUnitId == CurrentInterstitialPlacement)
            {
                LoadInterstitial();
            }
        }

        public void OnUnityAdsShowStart(string adUnitId)
        {
            Debug.Log("[Ads] Show start: " + adUnitId);
            if (adUnitId == CurrentRewardedPlacement)
            {
                _rewardedShowing = true; // watchdog no longer applies
                CancelInvoke(nameof(RewardedWatchdog));
            }
        }

        public void OnUnityAdsShowClick(string adUnitId)
        {
            Debug.Log("[Ads] Show click: " + adUnitId);
        }

        // ---------------------------------------------------------------
        // Banner (bottom of the screen)
        // Banner ads in SDK 4.x use load/show callbacks, not a listener interface.
        // ---------------------------------------------------------------
        public void SetBannerAllowed(bool allowed)
        {
            if (CoinWallet.RemoveAds) allowed = false;
            bool changed = _bannerAllowed != allowed;
            _bannerAllowed = allowed;
            if (!allowed)
            {
                // Idempotent: the gate calls this every frame while a
                // blocked screen (Online room) is open. Destroying the
                // native banner 60x/sec corrupted its state so the
                // reload after exiting to the lobby never showed.
                if (changed || BannerState == "shown" || BannerState == "loading")
                    HideBannerInternal();
                return;
            }
            _wantBannerShow = true;
            if (changed || BannerState == "hidden" || BannerState == "idle") ShowBanner();
        }

        public void ShowBanner()
        {
            if (CoinWallet.RemoveAds) { _bannerAllowed = false; HideBannerInternal(); return; }
            if (!_bannerAllowed)
            {
                _wantBannerShow = false;
                BannerState = "hidden";
                return;
            }

#if UNITY_EDITOR || UNITY_WEBGL
            BannerState = "simulated";
            Debug.Log("[Ads] Simulated banner (Editor/WebGL) -> no-op");
            return;
#else
            _wantBannerShow = true;
            if (_fullscreenShowing) { BannerState = "idle"; return; } // restored by EndFullscreenAd
            if (!AdsInitialized)
            {
                BannerState = "waiting-init";
                Initialize(); // OnInitializationComplete calls ShowBanner again
                return;
            }

            // Double-load guards: never call Banner.Load while a banner
            // is already showing, loading, or waiting out a retry backoff.
            if (_bannerShowing || BannerState == "shown") return;
            if (_bannerLoadInFlight) { BannerState = "loading"; return; }
            if (_bannerRetryScheduled) return;

            Advertisement.Banner.SetPosition(BannerPosition.BOTTOM_CENTER);
            if (_bannerLoaded || Advertisement.Banner.isLoaded)
            {
                _bannerLoaded = true;
                ShowBannerNow();
                return;
            }

            // Clean slate before every Load: if a previous banner object
            // still exists natively (e.g. it failed with no-fill), destroy
            // it first or the SDK refuses with "already in use".
            if (_bannerExists) DestroyBanner();

            _bannerGeneration++;
            int gen = _bannerGeneration;
            _bannerExists = true;
            _bannerLoadInFlight = true;
            BannerState = "loading";
            BannerLoadOptions options = new BannerLoadOptions
            {
                loadCallback = () => OnBannerLoaded(gen),
                errorCallback = message => OnBannerError(gen, message)
            };
            Advertisement.Banner.Load(CurrentBannerPlacement, options);
#endif
        }

        private void ShowBannerNow()
        {
            if (!_bannerAllowed || CoinWallet.RemoveAds)
            {
                DestroyBanner();
                BannerState = "hidden";
                return;
            }
            int gen = _bannerGeneration;
            BannerOptions options = new BannerOptions
            {
                showCallback = () => OnBannerShown(gen),
                hideCallback = () => OnBannerHidden(gen),
                clickCallback = OnBannerClicked
            };
            Advertisement.Banner.Show(CurrentBannerPlacement, options);
        }

        private void OnBannerLoaded(int gen)
        {
            if (gen != _bannerGeneration) return; // stale callback after destroy/reload
            _bannerLoadInFlight = false;
            _bannerLoaded = true;
            BannerState = "loaded";
            LastBannerError = "";
            Debug.Log("[Ads] Banner loaded.");
            _bannerLoadRetries = 0;
            if (_fullscreenShowing) { DestroyBanner(); BannerState = "idle"; }
            else if (_bannerAllowed && _wantBannerShow && !CoinWallet.RemoveAds) ShowBannerNow();
            else { DestroyBanner(); BannerState = "hidden"; }
        }

        private void OnBannerError(int gen, string message)
        {
            if (gen != _bannerGeneration) return; // stale callback after destroy/reload
            _bannerLoadInFlight = false;
            _bannerLoaded = false;
            _bannerShowing = false;
            BannerState = "error";
            LastBannerError = message;
            Debug.LogWarning("[Ads] Banner error: " + message);
            // The failed banner still exists natively: destroy it now so
            // the retry Load starts clean (this was the v13 bug: retrying
            // Load on top of it gave "already in use" forever).
            DestroyBanner();
            BannerState = _bannerAllowed ? "error" : "hidden"; // keep the error visible during backoff
            if (_bannerAllowed && _wantBannerShow && _bannerLoadRetries < 6)
            {
                _bannerLoadRetries++;
                float delay = Mathf.Min(5f * (1 << (_bannerLoadRetries - 1)), 30f); // 5,10,20,30,30,30
                _bannerRetryScheduled = true;
                Invoke(nameof(RetryBanner), delay);
            }
        }

        private void RetryBanner()
        {
            _bannerRetryScheduled = false;
            if (_fullscreenShowing) return; // EndFullscreenAd reloads it
            if (_bannerAllowed && _wantBannerShow && !CoinWallet.RemoveAds) ShowBanner();
        }

        // Destroy the native banner so the next Load is legal.
        // The C# facade has no Banner.Destroy();
        // the destroy path is Banner.Hide(destroy: true). BUT the Android
        // implementation only forwards that to the native SDK when a
        // loaded banner view exists - after a no-fill error there is no
        // view, so Hide(true) is a no-op and the native banner stays
        // "in use". Call the native UnityBanners.destroy() directly too.
        private void DestroyBanner()
        {
            _bannerGeneration++; // invalidate any in-flight callbacks
            _bannerLoadInFlight = false;
            _bannerLoaded = false;
            _bannerShowing = false;
            _bannerExists = false;
#if UNITY_EDITOR || UNITY_WEBGL
            return;
#else
            if (!AdsInitialized) return;
            try { Advertisement.Banner.Hide(true); }
            catch (Exception e) { Debug.LogWarning("[Ads] Banner Hide(destroy) failed: " + e.Message); }
#if UNITY_ANDROID
            try
            {
                using (var bannersClass = new AndroidJavaClass("com.unity3d.services.banners.UnityBanners"))
                {
                    bannersClass.CallStatic("destroy");
                }
            }
            catch (Exception e) { Debug.LogWarning("[Ads] Native banner destroy failed: " + e.Message); }
#endif
#endif
        }

        private void OnBannerShown(int gen)
        {
            if (gen != _bannerGeneration) return;
            if (!_bannerAllowed || CoinWallet.RemoveAds)
            {
                DestroyBanner();
                BannerState = "hidden";
                return;
            }
            _bannerShowing = true;
            BannerState = "shown";
            LastBannerError = "";
            Debug.Log("[Ads] Banner shown.");
        }

        private void OnBannerHidden(int gen)
        {
            if (gen != _bannerGeneration) return;
            _bannerShowing = false;
            if (BannerState == "shown") BannerState = "hidden";
            Debug.Log("[Ads] Banner hidden.");
        }

        private void OnBannerClicked() { Debug.Log("[Ads] Banner clicked."); }

        public void HideBanner()
        {
            _bannerAllowed = false;
            HideBannerInternal();
        }

        private void HideBannerInternal()
        {
            _wantBannerShow = false;
            _bannerLoadRetries = 0; // fresh retry budget next time it shows
            CancelInvoke(nameof(RetryBanner)); // kill any pending retry
            _bannerRetryScheduled = false;
#if UNITY_EDITOR || UNITY_WEBGL
            if (BannerState != "simulated") BannerState = "hidden";
            Debug.Log("[Ads] Simulated banner hide (Editor) -> no-op");
#else
            // Destroy (not just hide) so returning to the lobby reloads
            // cleanly and can never hit "already in use".
            DestroyBanner();
            BannerState = "hidden";
#endif
        }
    }
}
