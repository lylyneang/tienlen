using UnityEngine; using TienLen.Game; using TienLen.UI; using TienLen.Monetization;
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
            var uiGo = new GameObject("UIManager"); var ui = uiGo.AddComponent<UIManager>();
            var gmGo = new GameObject("GameManager"); var gm = gmGo.AddComponent<GameManager>();
            gm.UI = ui; ui.Game = gm;
            ui.BuildUI();
            Debug.Log("Tien Len ready. Coins: " + CoinWallet.Balance + " (virtual coins, no cash-out)");
        }
    }
}
