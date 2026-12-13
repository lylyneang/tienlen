using System;
using UnityEngine;
using UnityEngine.Advertisements;
using TienLen.Game;

namespace TienLen.Monetization
{
    // REAL Unity Ads integration (com.unity.ads 4.4.2, Advertisement Legacy API).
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
        private int _initRetries = 0;
        private int _rewardedLoadRetries = 0;
        private int _interstitialLoadRetries = 0;
        private int _bannerLoadRetries = 0;

        // A rewarded request made before the ad finished loading is remembered
        // and shown as soon as the load completes.
        private Action<bool> _pendingRewardedCallback = null;
        private bool _wantRewardedShow = false;
        private bool _wantInterstitialShow = false;
        private bool _wantBannerShow = false;
        private bool _rewardedShowing = false;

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

        public void Initialize()
        {
            if (AdsInitialized || _initializing) return;

#if UNITY_EDITOR || UNITY_WEBGL
            // Editor/WebGL fallback (Unity Ads serves Android/iOS only): pretend ads are ready so Play testing works instantly.
            AdsInitialized = true;
            InitState = "simulated";
            BannerState = "simulated";
            _rewardedLoaded = true;
            Debug.Log("[Ads] Editor mode: ads simulated (real ads run on Android/iOS builds). TestMode=" + TestMode);
#else
            _initializing = true;
            InitState = "initializing";
            string gameId = CurrentGameId;
            Debug.Log("[Ads] Initializing Unity Ads, Game ID " + gameId + ", TestMode=" + TestMode);
            Advertisement.Initialize(gameId, TestMode, this);
#endif
        }

        // ---------------------------------------------------------------
        // IUnityAdsInitializationListener
        // ---------------------------------------------------------------
        public void OnInitializationComplete()
        {
            _initializing = false;
            _initRetries = 0;
            AdsInitialized = true;
            InitState = "initialized";
            LastInitError = "";
            Debug.Log("[Ads] Unity Ads initialized.");
            LoadRewarded();
            LoadInterstitial();
            if (_wantBannerShow) ShowBanner();
        }

        public void OnInitializationFailed(UnityAdsInitializationError error, string message)
        {
            _initializing = false;
            AdsInitialized = false;
            InitState = "failed";
            LastInitError = error + " - " + message;
            Debug.LogWarning("[Ads] Initialization failed: " + error + " - " + message);
            FailPendingRewarded();
            // Retry in the background (slow connection at boot is the
            // usual cause) so the next Watch Ad tap can succeed.
            if (_initRetries < 6) { _initRetries++; Invoke(nameof(Initialize), 5f); }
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
            Advertisement.Show(CurrentRewardedPlacement, this);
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
            CancelInvoke(nameof(RewardedWatchdog));
            _rewardedShowing = false;
            _wantRewardedShow = false;
            Action<bool> cb = _pendingRewardedCallback;
            _pendingRewardedCallback = null;
            if (cb != null) cb(false);
        }

        private void CompletePendingRewarded(bool success)
        {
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
            Advertisement.Show(CurrentInterstitialPlacement, this);
        }

        // ---------------------------------------------------------------
        // IUnityAdsShowListener (shared by rewarded + interstitial)
        // ---------------------------------------------------------------
        public void OnUnityAdsShowComplete(string adUnitId, UnityAdsShowCompletionState showCompletionState)
        {
            Debug.Log("[Ads] Show complete: " + adUnitId + " (" + showCompletionState + ")");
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
        public void ShowBanner()
        {
            if (CoinWallet.RemoveAds) return; // player bought Remove Ads

#if UNITY_EDITOR || UNITY_WEBGL
            BannerState = "simulated";
            Debug.Log("[Ads] Simulated banner (Editor/WebGL) -> no-op");
            return;
#else
            _wantBannerShow = true;
            if (!AdsInitialized)
            {
                BannerState = "waiting-init";
                Initialize(); // OnInitializationComplete calls ShowBanner again
                return;
            }

            Advertisement.Banner.SetPosition(BannerPosition.BOTTOM_CENTER);
            BannerState = "loading";
            if (Advertisement.Banner.isLoaded)
            {
                ShowBannerNow();
            }
            else
            {
                BannerLoadOptions options = new BannerLoadOptions
                {
                    loadCallback = OnBannerLoaded,
                    errorCallback = OnBannerError
                };
                Advertisement.Banner.Load(CurrentBannerPlacement, options);
            }
#endif
        }

        private void ShowBannerNow()
        {
            BannerOptions options = new BannerOptions
            {
                showCallback = OnBannerShown,
                hideCallback = OnBannerHidden,
                clickCallback = OnBannerClicked
            };
            Advertisement.Banner.Show(CurrentBannerPlacement, options);
        }

        private void OnBannerLoaded()
        {
            BannerState = "loaded";
            LastBannerError = "";
            Debug.Log("[Ads] Banner loaded.");
            _bannerLoadRetries = 0;
            if (_wantBannerShow && !CoinWallet.RemoveAds) ShowBannerNow();
        }

        private void OnBannerError(string message)
        {
            BannerState = "error";
            LastBannerError = message;
            Debug.LogWarning("[Ads] Banner error: " + message);
            if (_wantBannerShow && _bannerLoadRetries < 6) { _bannerLoadRetries++; Invoke(nameof(ShowBanner), 5f); }
        }

        private void OnBannerShown() { BannerState = "shown"; LastBannerError = ""; Debug.Log("[Ads] Banner shown."); }
        private void OnBannerHidden() { if (BannerState == "shown") BannerState = "hidden"; Debug.Log("[Ads] Banner hidden."); }
        private void OnBannerClicked() { Debug.Log("[Ads] Banner clicked."); }

        public void HideBanner()
        {
            _wantBannerShow = false;
            if (BannerState != "simulated") BannerState = "hidden";
            CancelInvoke(nameof(ShowBanner)); // kill any pending retry
#if UNITY_EDITOR || UNITY_WEBGL
            Debug.Log("[Ads] Simulated banner hide (Editor) -> no-op");
#else
            if (AdsInitialized) Advertisement.Banner.Hide();
#endif
        }
    }
}
