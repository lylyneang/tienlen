using UnityEngine;
namespace TienLen.Game
{
    // Coin balance persisted with PlayerPrefs. Coins are VIRTUAL only: no cash-out, no real-money gambling.
    public static class CoinWallet
    {
        public const string Key = "tienlen_coins";
        public const int StartCoins = 100000;
        public static int Balance { get { return PlayerPrefs.GetInt(Key, StartCoins); } }
        public static void Add(int amount) { PlayerPrefs.SetInt(Key, Mathf.Max(0, Balance + amount)); PlayerPrefs.Save(); }
        public static void Set(int amount) { PlayerPrefs.SetInt(Key, Mathf.Max(0, amount)); PlayerPrefs.Save(); }
        public static bool RemoveAds { get { return PlayerPrefs.GetInt("tienlen_remove_ads", 0) == 1; } set { PlayerPrefs.SetInt("tienlen_remove_ads", value ? 1 : 0); PlayerPrefs.Save(); } }
    }
}
