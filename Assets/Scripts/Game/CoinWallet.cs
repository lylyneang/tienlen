using UnityEngine;
using TienLen.Core;

namespace TienLen.Game
{
    // Coin balance, stored encrypted via SecureStore (v17 anti-hacker):
    // editing the PlayerPrefs file by hand no longer changes the balance -
    // a tampered entry resets to StartCoins. Existing players are migrated
    // automatically from the old plain keys on first read.
    // Coins are VIRTUAL only: no cash-out, no real-money gambling.
    public static class CoinWallet
    {
        public static event System.Action OnCoinsChanged;
        public const int StartCoins = 100000;

        // Opaque logical ids (hashed into storage key names by SecureStore).
        // Never change these or stored values will reset.
        const string IdCoins = "w7k2";
        const string IdRemoveAds = "w9q4";

        // Old plain PlayerPrefs keys, built from fragments so the readable
        // names are not plain literals in the binary. Used ONLY for the
        // one-time migration in SecureStore.GetInt.
        static readonly string LegacyCoinsKey = string.Concat("tien", "len_", "co", "ins");
        static readonly string LegacyRemoveAdsKey = string.Concat("tien", "len_", "rem", "ove_", "ads");

        public static int Balance
        {
            get { return Mathf.Max(0, SecureStore.GetInt(IdCoins, StartCoins, LegacyCoinsKey)); }
        }

        public static void Add(int amount)
        {
            long next = (long)Balance + amount;
            if (next < 0) next = 0;
            if (next > int.MaxValue) next = int.MaxValue;
            SecureStore.SetInt(IdCoins, (int)next);
            if (OnCoinsChanged != null) OnCoinsChanged();
        }

        public static void Set(int amount)
        {
            SecureStore.SetInt(IdCoins, Mathf.Max(0, amount));
            if (OnCoinsChanged != null) OnCoinsChanged();
        }

        public static bool RemoveAds
        {
            get { return SecureStore.GetInt(IdRemoveAds, 0, LegacyRemoveAdsKey) == 1; }
            set { SecureStore.SetInt(IdRemoveAds, value ? 1 : 0); }
        }
    }
}
