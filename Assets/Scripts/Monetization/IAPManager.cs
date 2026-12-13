using System; using UnityEngine; using TienLen.Game;
namespace TienLen.Monetization
{
    // Unity Purchasing wrapper with PLACEHOLDER product IDs.
    // Create these exact IDs in Google Play Console / App Store Connect, then in
    // Unity: Window > General > Services > In-App Purchasing, and import the package.
    // If Purchasing is not configured, BuyProduct is a graceful stub (Editor: grants for testing).
    public class IAPManager : MonoBehaviour
    {
        public static IAPManager Instance;
        public const string CoinsSmall = "coins_1000";
        public const string CoinsBig = "coins_5500";
        public const string RemoveAds = "remove_ads";
        public bool PurchasingInitialized = false; // set true after real UnityPurchasing.Initialize succeeds

        void Awake() { if (Instance == null) { Instance = this; DontDestroyOnLoad(gameObject); } else Destroy(gameObject); }
        public void BuyProduct(string productId)
        {
            if (!PurchasingInitialized)
            {
#if UNITY_EDITOR
                Debug.Log("[IAP] Simulated purchase (Editor): " + productId); Grant(productId);
#else
                Debug.Log("[IAP] Not configured yet: " + productId);
#endif
                return;
            }
            // TODO: use UnityEngine.Purchasing IStoreController.InitiatePurchase(productId),
            // then call Grant(productId) from ProcessPurchase.
        }
        public void Grant(string productId)
        {
            if (productId == CoinsSmall) CoinWallet.Add(1000);
            else if (productId == CoinsBig) CoinWallet.Add(5500);
            else if (productId == RemoveAds) { CoinWallet.RemoveAds = true; if (AdManager.Instance != null) AdManager.Instance.HideBanner(); }
        }
    }
}
