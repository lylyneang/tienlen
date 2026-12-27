using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif
using TienLen.Game;

namespace TienLen.Core
{
    // Online play (turn-based) over Firestore REST, no SDK.
    // One document per room: rooms/{code}
    //   host    string  uid of the host
    //   status  string  waiting / playing / finished
    //   players string  "uid:name;uid:name;..."  (the 1 bot: uid "bot_1")
    //   turn    int     seat index whose turn it is
    //   version int     bumped on every write; clients re-check it before
    //                   writing so a stale client does not overwrite a move
    //   state   string  hands/table/passes/finished, see EncodeState
    //   updatedAt timestamp
    // Clients poll the room every 2 seconds. The host client also plays
    // the bot seats (Pro Plus AI, same ChoosePlayPro as offline).
    // ONE BOT ONLY (Neang 2026-12-22): a table seats at most 1 bot.
    // On entering a waiting table the host waits 5 seconds for real
    // humans, then adds that single bot and STARTS - no need for a
    // full 4 (Neang 2026-12-25): 1 human + 1 bot is enough, and
    // 2-3 humans + 1 bot or 4 humans (no bot) also start. Each
    // seated player gets 13 cards; undealt cards stay out, and the
    // 3 of Spades is always dealt to a seated player. A human who
    // joins while a game is playing SPECTATES until it ends, then
    // takes an empty seat next game (or the bot seat if the table
    // is already 4, so the bot leaves then, not mid-game);
    // only if every bot already finished are they queued for the
    // next game, which the host starts automatically a few seconds
    // after the previous one ends. If the host leaves, host duty
    // passes to the next human and a bot takes the host's seat, so
    // the game continues. If the host vanishes (disconnect / panel
    // closed) while a bot turn, the 5s start, or the next-game
    // restart is overdue by 30s+, another seated human claims host
    // duty the same way. TURN TIMER (Neang 2026-12-25): every human
    // turn lasts 10 seconds, counted from the room's updatedAt (the
    // last move write) with a visible countdown. On timeout the
    // seat auto-PASSes, or auto-plays its lowest card when leading
    // (3 of Spades on the first turn), so a disconnected / idle
    // human can no longer stall the table. The host (or the player
    // themself) enforces at 10s; any other seated/queued human
    // enforces at 13s if the host failed to. Bot turns are exempt
    // (host plays them in ~1s; dead host is claimed after 15s).
    // Matchmaking: deterministic public rooms MM0001, MM0002, ...
    // Tap Online -> join the first room with a free human slot (seat
    // while waiting, otherwise queue to replace a bot next game); if
    // every existing room is full of humans, the next room is created
    // automatically and waits for real players (1 bot max).
    // Friend rooms by code still work.
    // 10K room economy: entry 10,000. Human winner +30,000, human
    // loser -10,000 (floor 0), applied once locally via CoinWallet.
    // Every bot starts with its own 50,000 coins shown on its seat
    // profile (5th profile field, kept across games in the room):
    // a losing bot -10,000, a winning bot +10,000 x number of
    // humans at the table. Bot settlement is written into the room
    // profiles by the client that plays the finishing move.
    // Boom chop: a bomb that chops a single 2 / pair of 2s pays the
    // chopper at once from the 2 owner's coins: single black 2
    // +2,000, single red 2 +4,000; pair 2,2 black+black +3,000,
    // black+red +4,000, red+red +5,000 (floor 0 for the
    // owner, chopper gains only what was actually paid). Seat
    // profile coins are adjusted in the same room write, so every
    // seat card updates immediately; a human chopper/owner also
    // Instant win at the deal: 6 pairs or four 2s (2222) wins at
    // once, no play. Winner gains 15,000 x number of humans at
    // the table (total, not per loser); the 3 losers fund it in
    // equal shares (5,000 x humans each, floor 0 - winner gains
    // only what was actually paid). This replaces the normal
    // +30,000/-10,000 settlement. All seat profile coins move in
    // the same room write, so profiles update immediately; human
    // wallets follow exactly once via the stored instant event.
    // gets the CoinWallet delta exactly once when their client
    // sees the boom event stored in the game state. Bots included.
    // A finished online game
    // also counts once for rank / daily missions / weekly tournament
    // (Progression.OnGameFinished) for every human seat.
    // Seat flag country: IP geolocation first (free APIs, cached
    // 24h), GPS only if location permission was already granted
    // (never prompted here), device/game language last. Privacy:
    // only the 2-letter country code (+ source/time) is stored;
    // exact coordinates are never saved or put in the room.
    // Writes use Firestore preconditions: create only if the code is
    // free, later writes only if updateTime still matches the snapshot
    // that was read, so two clients cannot silently overwrite a move.
    // Integration: call OnlineRoom.Open() from a lobby button. That is all.
    public class OnlineRoom : MonoBehaviour
    {
        static OnlineRoom instance;

        public static void Open()
        {
            if (instance == null)
            {
                var go = new GameObject("OnlineRoom");
                instance = go.AddComponent<OnlineRoom>();
                DontDestroyOnLoad(go);
            }
            // Offline: do not enter the Online room at all - just
            // show «ហ្គេមនេះត្រូវការ Internet» in the current language.
            if (Application.internetReachability == NetworkReachability.NotReachable)
            { instance.ShowNoInternet(); return; }
            instance.EnsureCountryResolved();
            instance.Show();
        }

        GameObject toast;
        void ShowNoInternet()
        {
            string[] codes = { "en", "kh", "vi", "th", "lo" };
            string code = codes[Mathf.Clamp(Lang.Current, 0, codes.Length - 1)];
            if (toast == null)
            {
                var canvasGo = new GameObject("NoInternetCanvas");
                canvasGo.transform.SetParent(transform, false);
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 90; // above lobby + online panel
                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 0.5f;
                toast = new GameObject("NoInternetToast");
                toast.transform.SetParent(canvasGo.transform, false);
                var bg = toast.AddComponent<Image>();
                bg.color = new Color(0.05f, 0.05f, 0.10f, 0.92f);
                bg.raycastTarget = false;
                Place(toast.transform, new Vector2(0.27f, 0.44f), new Vector2(0.73f, 0.56f));
                var label = new GameObject("NoInternetLabel");
                label.transform.SetParent(toast.transform, false);
                label.AddComponent<Image>().raycastTarget = false;
                Place(label.transform, new Vector2(0.04f, 0.12f), new Vector2(0.96f, 0.88f));
            }
            var img = toast.transform.GetChild(0).GetComponent<Image>();
            var tex = Resources.Load<Texture2D>("Art/no_internet_" + code);
            img.sprite = tex == null ? null : Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            img.preserveAspect = true;
            toast.SetActive(true);
            StopCoroutine("HideToastCo");
            StartCoroutine("HideToastCo");
        }
        IEnumerator HideToastCo()
        {
            yield return new WaitForSeconds(2.5f);
            if (toast != null) toast.SetActive(false);
        }

        public static bool IsOpen
        {
            get { return instance != null && instance.panel != null && instance.panel.activeSelf; }
        }

        // ---------------- room model ----------------
        class Room
        {
            public string Code = "", Host = "", Status = "waiting", PlayersRaw = "";
            public int Turn = 0, Version = 0;
            public string UpdatedAt = "";
            public string UpdateTime = ""; // Firestore doc updateTime (write precondition)
            public List<string> Uids = new List<string>();
            public List<string> Names = new List<string>();
            // Seat profiles parallel to Uids: "avatar,wins,losses,CC,coins"
            // (avatar = Resources/Avatars name, CC = ISO country).
            public string ProfilesRaw = "";
            public List<string> Profiles = new List<string>();
            // Humans waiting to replace a bot seat next game.
            public string QueueRaw = "";
            public List<string> QueueUids = new List<string>();
            public List<string> QueueNames = new List<string>();
            public string QueueProfilesRaw = "";
            public List<string> QueueProfiles = new List<string>();
            // game state
            public List<List<Card>> Hands = new List<List<Card>>();
            public List<Card> Table = new List<Card>();
            public int LastPlayer = -1;
            public List<int> Passed = new List<int>();   // seats passed this round
            public List<int> Finished = new List<int>(); // seats in finish order
            public bool FirstTurn = true;                // must include 3 of Spades
            // Last boom chop event (coins already moved in Profiles):
            // chopper seat, 2-owner seat, amount paid, unique event id.
            public int BoomChopper = -1, BoomOwner = -1, BoomAmount = 0, BoomId = 0;
            // Instant win at deal: kind 0 none, 1 = 6 pairs,
            // 2 = four 2s; total prize + per-loser share actually
            // charged (winner seat is Finished[0]).
            public int InstantKind = 0, InstantAmount = 0, InstantShare = 0;

            public void ParsePlayers()
            {
                Uids.Clear(); Names.Clear();
                if (string.IsNullOrEmpty(PlayersRaw)) return;
                foreach (var part in PlayersRaw.Split(';'))
                {
                    if (part.Length == 0) continue;
                    int i = part.IndexOf(':');
                    Uids.Add(i < 0 ? part : part.Substring(0, i));
                    Names.Add(i < 0 ? "Player" : part.Substring(i + 1));
                }
            }
            public void ParseProfiles()
            {
                Profiles = SplitProfiles(ProfilesRaw, Uids.Count);
                QueueProfiles = SplitProfiles(QueueProfilesRaw, QueueUids.Count);
            }
            static List<string> SplitProfiles(string raw, int count)
            {
                var list = new List<string>();
                if (!string.IsNullOrEmpty(raw))
                    foreach (var part in raw.Split(';')) list.Add(part);
                while (list.Count < count) list.Add("");
                if (list.Count > count) list.RemoveRange(count, list.Count - count);
                return list;
            }
            public void BuildProfilesRaw()
            {
                while (Profiles.Count < Uids.Count) Profiles.Add("");
                ProfilesRaw = string.Join(";", Profiles.Take(Uids.Count).ToArray());
                while (QueueProfiles.Count < QueueUids.Count) QueueProfiles.Add("");
                QueueProfilesRaw = string.Join(";", QueueProfiles.Take(QueueUids.Count).ToArray());
            }
            public void BuildPlayersRaw()
            {
                var sb = new StringBuilder();
                for (int i = 0; i < Uids.Count; i++)
                {
                    if (i > 0) sb.Append(';');
                    sb.Append(Uids[i]).Append(':').Append(Names[i]);
                }
                PlayersRaw = sb.ToString();
            }
            public void ParseQueue()
            {
                QueueUids.Clear(); QueueNames.Clear();
                if (string.IsNullOrEmpty(QueueRaw)) return;
                foreach (var part in QueueRaw.Split(';'))
                {
                    if (part.Length == 0) continue;
                    int i = part.IndexOf(':');
                    QueueUids.Add(i < 0 ? part : part.Substring(0, i));
                    QueueNames.Add(i < 0 ? "Player" : part.Substring(i + 1));
                }
            }
            public void BuildQueueRaw()
            {
                var sb = new StringBuilder();
                for (int i = 0; i < QueueUids.Count; i++)
                {
                    if (i > 0) sb.Append(';');
                    sb.Append(QueueUids[i]).Append(':').Append(QueueNames[i]);
                }
                QueueRaw = sb.ToString();
            }
            public int BotSeats()
            {
                int n = 0;
                for (int i = 0; i < Uids.Count; i++) if (IsBot(i)) n++;
                return n;
            }
            public bool IsBot(int seat)
            {
                return seat >= 0 && seat < Uids.Count && Uids[seat].StartsWith("bot_");
            }
            // A human who left mid-game while the 1 bot seat was
            // already taken: seat is skipped (never a 2nd bot) and
            // a joining human may take it over.
            public bool IsLeft(int seat)
            {
                return seat >= 0 && seat < Uids.Count && Uids[seat].StartsWith("left_");
            }
            public int HumanSeats()
            {
                int n = 0;
                for (int i = 0; i < Uids.Count; i++)
                    if (!IsBot(i) && !IsLeft(i)) n++;
                return n;
            }
            public int ReplaceableSeats()
            {
                int n = 0;
                for (int i = 0; i < Uids.Count; i++)
                    if ((IsBot(i) || IsLeft(i)) && !Finished.Contains(i)) n++;
                return n;
            }
            // state = hand0|hand1|hand2|hand3 # table # last # passed # finished # first
            //         # boomChopper,boomOwner,boomAmount,boomId
            // a card id is Card.Strength (0..51); lists are comma separated.
            public string EncodeState()
            {
                var sb = new StringBuilder();
                for (int s = 0; s < 4; s++)
                {
                    if (s > 0) sb.Append('|');
                    if (s < Hands.Count) sb.Append(Ids(Hands[s]));
                }
                sb.Append('#').Append(Ids(Table));
                sb.Append('#').Append(LastPlayer);
                sb.Append('#').Append(string.Join(",", Passed.Select(x => x.ToString()).ToArray()));
                sb.Append('#').Append(string.Join(",", Finished.Select(x => x.ToString()).ToArray()));
                sb.Append('#').Append(FirstTurn ? "1" : "0");
                sb.Append('#').Append(BoomChopper).Append(',').Append(BoomOwner)
                  .Append(',').Append(BoomAmount).Append(',').Append(BoomId);
                sb.Append('#').Append(InstantKind).Append(',')
                  .Append(InstantAmount).Append(',').Append(InstantShare);
                return sb.ToString();
            }
            public void ParseState(string state)
            {
                Hands.Clear(); Table = new List<Card>(); LastPlayer = -1;
                Passed.Clear(); Finished.Clear(); FirstTurn = true;
                BoomChopper = -1; BoomOwner = -1; BoomAmount = 0; BoomId = 0;
                InstantKind = 0; InstantAmount = 0; InstantShare = 0;
                if (string.IsNullOrEmpty(state)) return;
                var parts = state.Split('#');
                var handParts = parts[0].Split('|');
                for (int s = 0; s < handParts.Length && s < 4; s++)
                    Hands.Add(ParseIds(handParts[s]));
                if (parts.Length > 1) Table = ParseIds(parts[1]);
                if (parts.Length > 2) int.TryParse(parts[2], out LastPlayer);
                if (parts.Length > 3) Passed = ParseInts(parts[3]);
                if (parts.Length > 4) Finished = ParseInts(parts[4]);
                if (parts.Length > 5) FirstTurn = parts[5] == "1";
                if (parts.Length > 6)
                {
                    var b = ParseInts(parts[6]); // old rooms have no boom part
                    if (b.Count >= 4)
                    { BoomChopper = b[0]; BoomOwner = b[1]; BoomAmount = b[2]; BoomId = b[3]; }
                }
                if (parts.Length > 7)
                {
                    var b = ParseInts(parts[7]); // old rooms: no instant part
                    if (b.Count >= 3)
                    { InstantKind = b[0]; InstantAmount = b[1]; InstantShare = b[2]; }
                }
            }
            static string Ids(List<Card> cards)
            {
                if (cards == null || cards.Count == 0) return "";
                return string.Join(",", cards.Select(c => c.Strength.ToString()).ToArray());
            }
            static List<Card> ParseIds(string s)
            {
                var list = new List<Card>();
                if (string.IsNullOrEmpty(s)) return list;
                foreach (var t in s.Split(','))
                {
                    int id;
                    if (int.TryParse(t, out id) && id >= 0 && id < 52)
                        list.Add(new Card((Suit)(id % 4), id / 4 + 3));
                }
                list.Sort();
                return list;
            }
            static List<int> ParseInts(string s)
            {
                var list = new List<int>();
                if (string.IsNullOrEmpty(s)) return list;
                foreach (var t in s.Split(','))
                {
                    int n;
                    if (int.TryParse(t, out n)) list.Add(n);
                }
                return list;
            }
        }

        Room room;                 // last known room snapshot (null = not in a room)
        readonly HashSet<int> selected = new HashSet<int>(); // card ids in my hand
        bool busy = false;         // a request is in flight
        bool botScheduled = false;
        bool driveScheduled = false; // auto-start / next-game restart pending
        string handSig = "";
        string message = "";

        GameObject panel, handRow, tableRow;
        string tableSig = "";
        Text titleText, statusText, playersText, tableText, timerText;
        GameObject timerPill;
        // Seat profile cards (avatar + flag + name + W-L), one per seat.
        readonly GameObject[] seatCards = new GameObject[4];
        readonly GameObject[] seatTrims = new GameObject[4];
        readonly Image[] seatAvatar = new Image[4], seatFlag = new Image[4], seatBg = new Image[4];
        readonly Image[] seatTrimImg = new Image[4];
        readonly Text[] seatName = new Text[4], seatRecord = new Text[4];
        InputField codeInput;
        Button createBtn, joinBtn, startBtn, settingsBtn, exitBtn, playBtn, passBtn, matchBtn;
        GameObject playTrim, passTrim, exitPanel;
        // Spectator strip (Neang 2026-12-27 "ដាក់អោយឃើញមក"):
        // queued humans must be VISIBLE on the table to seated
        // players, not just a centre text line. Up to 4 chips
        // (avatar + flag + name) top-right under Settings/Exit.
        GameObject spectatorPanel;
        Text spectatorHeader;
        readonly GameObject[] spectatorChips = new GameObject[4];
        readonly Image[] spectatorAvatar = new Image[4], spectatorFlag = new Image[4];
        readonly Text[] spectatorName = new Text[4];
        bool exitAfterLeave = false;
        bool exitRequested = false; // Exit tapped mid-game: leave when it ends
        bool exitLeaving = false;
        bool suppressAutoMatch = false; // after Exit, next Online tap matchmakes again

        string MyUid { get { return FirebaseServer.Uid; } }
        int MySeat
        {
            get { return room == null ? -1 : room.Uids.IndexOf(MyUid); }
        }
        bool IsHost { get { return room != null && room.Host == MyUid && MyUid != ""; } }
        string FsUrl(string code)
        {
            return "https://firestore.googleapis.com/v1/projects/" + FirebaseServer.ProjectIdPublic +
                   "/databases/(default)/documents/rooms/" + code;
        }
        string MyName()
        {
            string n = PlayerPrefs.GetString("tienlen_name", "").Trim();
            if (n == "")
            {
                string em = FirebaseServer.Email;
                int at = em.IndexOf('@');
                n = at > 0 ? em.Substring(0, at) : "Player";
            }
            return Sanitize(n);
        }
        static string Sanitize(string s)
        {
            // Names live inside "uid:name;..." so strip the separators.
            var sb = new StringBuilder();
            foreach (char c in (s ?? ""))
                if (c != ';' && c != ':' && c != '|' && c != '#' && c != '"' && c != '\\') sb.Append(c);
            string r = sb.ToString().Trim();
            if (r.Length > 16) r = r.Substring(0, 16);
            return r == "" ? "Player" : r;
        }

        // Seat profile shown on the table for every player:
        // avatar picture, name, win/loss history, country flag.
        static readonly string[] AvatarNames =
            { "you", "av1", "av2", "av3", "av4", "av5", "av6", "av7", "av8" };
        public const int EntryCoins = 10000;
        public const int MaxBots = 1; // Neang 2026-12-22: Bot មានតែ 1 នាក់
        public const float TurnSeconds = 10f; // Neang 2026-12-25: 10s per human turn
        public const int BotStartCoins = 50000;
        public const int HumanStartCoins = 100000; // starting balance; old profiles without coins
        public const int BoomBlack2Coins = 2000; // boom chops a single black 2
        public const int BoomRed2Coins = 4000;   // boom chops a single red 2
        public const int BoomPairBlackBlackCoins = 3000; // pair 2,2 both black
        public const int BoomPairMixedCoins = 4000;      // pair 2,2 black+red
        public const int BoomPairRedRedCoins = 5000;     // pair 2,2 both red
        public const int InstantWinCoinsPerHuman = 15000; // x humans at table
        string MyProfile()
        {
            int av = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_avatar", 0), 0, 8);
            return AvatarNames[av] + "," + PlayerPrefs.GetInt("tienlen_wins", 0)
                + "," + PlayerPrefs.GetInt("tienlen_losses", 0) + "," + MyCountry()
                + "," + CoinWallet.Balance;
        }
        // ---- seat flag country: IP -> GPS (granted only) -> language ----
        // Only the country code is stored (tienlen_country), plus
        // where it came from and when, so it can be refreshed.
        // Exact GPS coordinates live in memory for a moment, are
        // turned into a country code on-device, and are discarded.
        const string CountryKey = "tienlen_country";
        const string CountrySrcKey = "tienlen_country_src"; // ip / gps
        const string CountryAtKey = "tienlen_country_at";   // unix seconds
        const int CountryCacheSeconds = 24 * 3600;           // refresh daily
        bool countryResolving = false;

        static bool ValidCountry(string cc)
        {
            return cc != null && cc.Length == 2
                && cc[0] >= 'A' && cc[0] <= 'Z' && cc[1] >= 'A' && cc[1] <= 'Z'
                && cc != "XX" && cc != "ZZ";
        }
        static string CachedCountry()
        {
            string cc = PlayerPrefs.GetString(CountryKey, "").Trim().ToUpperInvariant();
            return ValidCountry(cc) ? cc : "";
        }
        static bool CountryCacheFresh()
        {
            int at = PlayerPrefs.GetInt(CountryAtKey, 0);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return at > 0 && now - at >= 0 && now - at < CountryCacheSeconds;
        }
        static void StoreCountry(string cc, string src)
        {
            if (!ValidCountry(cc)) return;
            PlayerPrefs.SetString(CountryKey, cc);
            PlayerPrefs.SetString(CountrySrcKey, src);
            PlayerPrefs.SetInt(CountryAtKey, (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            PlayerPrefs.Save();
        }
        static string LanguageCountry()
        {
            try
            {
                string culture = System.Globalization.CultureInfo.CurrentCulture.Name; // e.g. km-KH
                int dash = culture.LastIndexOf('-');
                if (dash >= 0 && culture.Length - dash - 1 == 2)
                {
                    string cc = culture.Substring(dash + 1).ToUpperInvariant();
                    if (ValidCountry(cc)) return cc;
                }
            }
            catch { }
            string[] byLang = { "US", "KH", "VN", "TH", "LA" };
            return byLang[Mathf.Clamp(Lang.Current, 0, byLang.Length - 1)];
        }
        static string MyCountry()
        {
            string cc = CachedCountry(); // IP/GPS result (may be stale
            return cc != "" ? cc : LanguageCountry(); // while refreshing)
        }
        void EnsureCountryResolved()
        {
            if (countryResolving) return;
            if (CachedCountry() != "" && CountryCacheFresh()) return;
            StartCoroutine(ResolveCountryCo());
        }
        IEnumerator ResolveCountryCo()
        {
            countryResolving = true;
            string cc = null;
            // 1) IP geolocation, free APIs (no key). The service
            //    sees the public IP like any web request; we keep
            //    only the country code it returns.
            yield return FetchCountry(
                "https://ipwho.is/?fields=success,country_code",
                s => cc = ParseJsonCountry(s));
            if (!ValidCountry(cc))
                yield return FetchCountry("https://api.country.is/",
                    s => cc = ParseJsonCountry(s));
            if (!ValidCountry(cc))
                yield return FetchCountry("https://ipapi.co/country/",
                    s => cc = (s ?? "").Trim().ToUpperInvariant());
            if (ValidCountry(cc))
            {
                StoreCountry(cc, "ip");
                countryResolving = false;
                RefreshUI();
                yield break;
            }
            // 2) GPS, only when permission is already granted.
            cc = null;
            yield return GpsCountryCo(s => cc = s);
            if (ValidCountry(cc))
            {
                StoreCountry(cc, "gps");
                RefreshUI();
            }
            // 3) Language is the last fallback (MyCountry computes
            //    it live; it is not stored, so IP is retried on the
            //    next open). A stale IP/GPS cache still wins over it.
            countryResolving = false;
        }
        IEnumerator FetchCountry(string url, Action<string> done)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                done(req.result == UnityWebRequest.Result.Success
                    ? req.downloadHandler.text : null);
            }
        }
        // Pull "country_code":"KH" / "country":"KH" out of a small
        // JSON reply without a JSON library. Anything else (error
        // JSON, rate-limit text) yields null.
        static string ParseJsonCountry(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            foreach (string key in new[] { "\"country_code\"", "\"country\"" })
            {
                int i = json.IndexOf(key, StringComparison.Ordinal);
                if (i < 0) continue;
                int colon = json.IndexOf(':', i + key.Length);
                if (colon < 0) continue;
                int q1 = json.IndexOf('"', colon);
                if (q1 < 0) continue;
                int q2 = json.IndexOf('"', q1 + 1);
                if (q2 < 0) continue;
                string cc = json.Substring(q1 + 1, q2 - q1 - 1)
                    .Trim().ToUpperInvariant();
                if (ValidCountry(cc)) return cc;
            }
            return null;
        }
        IEnumerator GpsCountryCo(Action<string> done)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // Never prompt: GPS is used only if the user already
            // granted location permission (coarse is enough).
            bool granted =
                Permission.HasUserAuthorizedPermission(Permission.CoarseLocation)
                || Permission.HasUserAuthorizedPermission(Permission.FineLocation);
            if (!granted || !Input.location.isEnabledByUser)
            { done(null); yield break; }
            Input.location.Start(1000f, 1000f); // ~1 km is plenty
            float waited = 0f;
            while (Input.location.status == LocationServiceStatus.Initializing
                   && waited < 8f)
            {
                yield return new WaitForSeconds(0.5f);
                waited += 0.5f;
            }
            string cc = null;
            if (Input.location.status == LocationServiceStatus.Running)
            {
                // Coordinates stay in memory only long enough to
                // ask Android's Geocoder for the country code.
                float lat = Input.location.lastData.latitude;
                float lon = Input.location.lastData.longitude;
                cc = GeocoderCountry(lat, lon);
            }
            Input.location.Stop();
            done(cc);
#else
            done(null);
            yield break;
#endif
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        static string GeocoderCountry(float lat, float lon)
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var geocoder = new AndroidJavaObject("android.location.Geocoder", activity))
                using (var list = geocoder.Call<AndroidJavaObject>(
                           "getFromLocation", (double)lat, (double)lon, 1))
                {
                    if (list != null && list.Call<int>("size") > 0)
                        using (var addr = list.Call<AndroidJavaObject>("get", 0))
                        {
                            string cc = (addr.Call<string>("getCountryCode") ?? "")
                                .Trim().ToUpperInvariant();
                            return ValidCountry(cc) ? cc : null;
                        }
                }
            }
            catch { }
            return null;
        }
#endif
        // Bots get assigned countries + a fixed record so their
        // profile card looks like a real player's.
        static string BotProfile(int botNo) { return BotProfile(botNo, BotStartCoins); }
        static string BotProfile(int botNo, int coins)
        {
            string[] countries = { "KH", "VN", "TH", "LA", "ID", "MY", "SG", "PH" };
            int n = Mathf.Abs(botNo);
            return "bot" + (n % 3 + 1) + "," + (90 + n * 47 % 400)
                + "," + (60 + n * 31 % 300) + "," + countries[n % countries.Length]
                + "," + Mathf.Max(0, coins);
        }
        // Coins in a seat profile; old profiles without the field
        // (rooms/scripts written before coins were added) default
        // to the starting balance instead of showing "- coins".
        static int ProfileCoins(string prof, bool isBot)
        {
            var f = (prof ?? "").Split(',');
            int coins;
            if (f.Length > 4 && int.TryParse(f[4], out coins)) return Mathf.Max(0, coins);
            return isBot ? BotStartCoins : HumanStartCoins;
        }
        static string WithProfileCoins(string prof, int coins, bool won)
        {
            var f = new List<string>((prof ?? "").Split(','));
            while (f.Count < 5) f.Add(f.Count == 0 ? "you" : f.Count == 3 ? "KH" : "0");
            int w, l;
            int.TryParse(f[1], out w); int.TryParse(f[2], out l);
            if (won) w++; else l++;
            f[1] = w.ToString(); f[2] = l.ToString();
            f[4] = Mathf.Max(0, coins).ToString();
            return string.Join(",", f.Take(5).ToArray());
        }
        // Settle bot coins + W/L in the room profiles at game end.
        // Winning bot: +entry x humans. Losing bot: -entry (floor 0).
        static void SettleBots(Room r, int winner)
        {
            int humans = 0;
            for (int i = 0; i < r.Uids.Count; i++) if (!r.IsBot(i) && !r.IsLeft(i)) humans++;
            while (r.Profiles.Count < r.Uids.Count) r.Profiles.Add("");
            for (int i = 0; i < r.Uids.Count; i++)
            {
                if (!r.IsBot(i)) continue;
                string prof = string.IsNullOrEmpty(r.Profiles[i])
                    ? BotProfile(i + 1) : r.Profiles[i];
                int coins = ProfileCoins(prof, true);
                coins += i == winner ? EntryCoins * humans : -EntryCoins;
                r.Profiles[i] = WithProfileCoins(prof, coins, i == winner);
            }
        }

        // Instant-win hand at the deal: four 2s (2222) or 6 pairs.
        // Pair count = sum of floor(count/2) per rank, so a triple
        // counts one pair and a four-of-a-kind counts two.
        // Returns kind: 0 none, 1 = 6 pairs, 2 = four 2s.
        static int InstantWinKind(List<Card> hand)
        {
            if (hand == null || hand.Count != 13) return 0;
            if (hand.Count(c => c.Rank == 15) == 4) return 2;
            int pairs = hand.GroupBy(c => c.Rank).Sum(g => g.Count() / 2);
            return pairs >= 6 ? 1 : 0;
        }
        static string InstantWinLabel(int kind)
        {
            return kind == 2 ? "2222" : "6 PAIRS";
        }
        // Check a fresh deal; if a seat has an instant-win hand the
        // game finishes at once (no play). Four 2s beats 6 pairs if
        // two seats qualify, then lowest seat. Prize = 15,000 x
        // humans (total); the 3 losers fund it in equal shares of
        // 5,000 x humans (floor 0, winner gains only what was
        // paid). Every seat profile (coins + W/L) is adjusted here
        // so profile cards update immediately in the same write.
        // Returns winner seat or -1. mySeat/myWallet cover the
        // writing client's own profile if its coin field is absent.
        static int ApplyInstantWin(Room r, int mySeat, int myWallet)
        {
            r.InstantKind = 0; r.InstantAmount = 0; r.InstantShare = 0;
            int winner = -1, kind = 0;
            for (int i = 0; i < r.Hands.Count && i < 4; i++)
            {
                int k = InstantWinKind(r.Hands[i]);
                if (k > kind) { kind = k; winner = i; }
            }
            if (winner < 0) return -1;
            int humans = 0;
            for (int i = 0; i < r.Uids.Count; i++) if (!r.IsBot(i) && !r.IsLeft(i)) humans++;
            int losers = Mathf.Max(1, r.Uids.Count - 1);
            int share = InstantWinCoinsPerHuman * humans / losers;
            while (r.Profiles.Count < r.Uids.Count) r.Profiles.Add("");
            int paidTotal = 0;
            for (int i = 0; i < r.Uids.Count; i++)
            {
                if (i == winner) continue;
                string prof = string.IsNullOrEmpty(r.Profiles[i]) && r.IsBot(i)
                    ? BotProfile(i + 1) : r.Profiles[i];
                int coins = ProfileCoins(prof, r.IsBot(i));
                if (coins < 0 && i == mySeat) coins = myWallet;
                int paid = coins < 0 ? share : Mathf.Min(share, coins);
                paidTotal += paid;
                if (coins >= 0)
                    r.Profiles[i] = WithProfileCoins(prof, coins - paid, false);
            }
            string winProf = string.IsNullOrEmpty(r.Profiles[winner]) && r.IsBot(winner)
                ? BotProfile(winner + 1) : r.Profiles[winner];
            int winCoins = ProfileCoins(winProf, r.IsBot(winner));
            if (winCoins < 0 && winner == mySeat) winCoins = myWallet;
            if (winCoins >= 0)
                r.Profiles[winner] = WithProfileCoins(winProf, winCoins + paidTotal, true);
            r.InstantKind = kind; r.InstantAmount = paidTotal; r.InstantShare = share;
            r.Finished.Clear(); r.Finished.Add(winner);
            r.Status = "finished"; r.Turn = winner; r.LastPlayer = winner;
            r.Table = new List<Card>(); r.Passed.Clear(); r.FirstTurn = false;
            return winner;
        }

        // Who leads the next game after a redeal (Hands already dealt):
        // - normal win: the winner leads, any combo (FirstTurn=false,
        //   no 3 of Spades requirement);
        // - instant win (6 pairs / 2222): nobody played, so the holder
        //   of the 3 of Spades leads and must include it
        //   (FirstTurn=true, enforced in PlayCo/BotCo);
        // - winner no longer seated (left / seat taken): fall back to
        //   the 3 of Spades holder with FirstTurn=true.
        // Returns FirstTurn for the new game.
        static bool SetNextGameLeader(Room r, string prevWinnerUid, bool prevInstant)
        {
            int winnerSeat = (!prevInstant && !string.IsNullOrEmpty(prevWinnerUid))
                ? r.Uids.IndexOf(prevWinnerUid) : -1;
            if (winnerSeat >= 0 && winnerSeat < r.Uids.Count)
            {
                r.Turn = winnerSeat;
                r.FirstTurn = false;
            }
            else
            {
                r.Turn = r.Hands.FindIndex(h => h.Any(c => c.IsThreeOfSpades));
                if (r.Turn < 0) r.Turn = 0;
                r.FirstTurn = true;
            }
            r.LastPlayer = r.Turn;
            return r.FirstTurn;
        }

        // Profile with new coin field, W/L untouched (boom transfer).
        static string SetProfileCoins(string prof, int coins)
        {
            var f = new List<string>((prof ?? "").Split(','));
            while (f.Count < 5) f.Add(f.Count == 0 ? "you" : f.Count == 3 ? "KH" : "0");
            f[4] = Mathf.Max(0, coins).ToString();
            return string.Join(",", f.Take(5).ToArray());
        }

        // Coins owed when `play` is a bomb chopping the 2(s) on the
        // table: single black 2 = 2,000, single red 2 = 4,000;
        // pair 2,2 black+black = 3,000, black+red = 4,000,
        // red+red = 5,000. Anything else (bomb over a bomb, bomb
        // led, non-bomb over a 2) owes nothing.
        static int BoomChopAmount(List<Card> table, Combo play)
        {
            if (play == null || !play.IsBomb) return 0;
            if (table == null || table.Count < 1 || table.Count > 2) return 0;
            int reds = 0;
            foreach (var c in table)
            {
                if (c.Rank != 15) return 0;
                if (c.IsRed) reds++;
            }
            if (table.Count == 1)
                return reds == 1 ? BoomRed2Coins : BoomBlack2Coins;
            if (reds == 0) return BoomPairBlackBlackCoins;
            if (reds == 2) return BoomPairRedRedCoins;
            return BoomPairMixedCoins;
        }

        // Move boom coins owner -> chopper inside the room profiles
        // (same write as the move, so seat cards update at once for
        // humans and bots) and record the event for human wallets.
        // Owner pays only what they have (floor 0); chopper gains
        // exactly what was paid. Returns amount paid (0 = no boom).
        // mySeat/myWallet: the writing client's own seat + balance,
        // used when that seat's profile has no coin field yet.
        static int ApplyBoomChop(Room r, int chopper, List<Card> prevTable,
            Combo play, int mySeat, int myWallet)
        {
            int owed = BoomChopAmount(prevTable, play);
            int owner = r.LastPlayer;
            if (owed <= 0 || owner < 0 || owner == chopper) return 0;
            if (owner >= r.Uids.Count || chopper >= r.Uids.Count) return 0;
            while (r.Profiles.Count < r.Uids.Count) r.Profiles.Add("");
            string ownerProf = string.IsNullOrEmpty(r.Profiles[owner]) && r.IsBot(owner)
                ? BotProfile(owner + 1) : r.Profiles[owner];
            string chopProf = string.IsNullOrEmpty(r.Profiles[chopper]) && r.IsBot(chopper)
                ? BotProfile(chopper + 1) : r.Profiles[chopper];
            int ownerCoins = ProfileCoins(ownerProf, r.IsBot(owner));
            if (ownerCoins < 0 && owner == mySeat) ownerCoins = myWallet;
            int paid = ownerCoins < 0 ? owed : Mathf.Min(owed, ownerCoins);
            if (paid <= 0) return 0;
            if (ownerCoins >= 0)
                r.Profiles[owner] = SetProfileCoins(ownerProf, ownerCoins - paid);
            int chopCoins = ProfileCoins(chopProf, r.IsBot(chopper));
            if (chopCoins < 0 && chopper == mySeat) chopCoins = myWallet;
            if (chopCoins >= 0)
                r.Profiles[chopper] = SetProfileCoins(chopProf, chopCoins + paid);
            r.BoomChopper = chopper; r.BoomOwner = owner;
            r.BoomAmount = paid;
            r.BoomId = Guid.NewGuid().GetHashCode() & int.MaxValue;
            if (r.BoomId == 0) r.BoomId = 1;
            return paid;
        }

        // Human wallet side of a boom event, exactly once per client
        // (polling must not pay/charge twice). Bots have no wallet:
        // their coins live only in the room profile, already moved.
        // The guard is set even when I am not chopper/owner (queued
        // or spectating), so taking over that seat later in the same
        // game never replays an old boom into my wallet.
        void ApplyBoomWalletOnce(Room r, int seat)
        {
            if (r.BoomId == 0 || r.BoomAmount <= 0) return;
            string key = "tl_online_boom_" + r.Code + "_" + r.Host + "_" + r.BoomId;
            if (PlayerPrefs.GetInt(key, 0) == 1) return;
            PlayerPrefs.SetInt(key, 1);
            PlayerPrefs.Save();
            if (seat == r.BoomChopper) CoinWallet.Add(r.BoomAmount);
            else if (seat == r.BoomOwner) CoinWallet.Add(-r.BoomAmount);
        }

        // ---------------- lifecycle / polling ----------------
        void Awake() { BuildUI(); }
        void Show()
        {
            FirebaseServer.ApplyOrientation(false); // landscape, like the game
            panel.SetActive(true);
            if (room != null && room.Status == "finished")
            { ApplyRoom(room); MaybeDriveRoom(); } // award once + host restarts
            else if (room != null)
                StartCoroutine(FetchAndApply(room.Code, false)); // poll was stopped while closed
            if (room == null && !suppressAutoMatch && FirebaseServer.CanEnter && !busy)
            {
                RefreshUI();
                StartCoroutine(MatchmakeCo()); // tap Online = play now
                return;
            }
            if (room == null)
                SetMessage(FirebaseServer.CanEnter
                    ? "Tap PLAY NOW to matchmake, create a room and share the code, or join with a code."
                    : "Login first, then play online.");
            RefreshUI();
        }
        void Start() { StartCoroutine(PollLoop()); }

        // 10-second turn timer: countdown pill + timeout enforcement.
        // Runs every frame while the panel is open; cheap checks only,
        // the actual auto-move goes through TimeoutCo (3s cooldown
        // between attempts so a dead network is not hammered).
        bool timeoutScheduled = false;
        float lastTimeoutTry = -99f;
        void Update()
        {
            bool show = panel != null && panel.activeSelf && room != null
                && room.Status == "playing"
                && room.Turn >= 0 && room.Turn < room.Uids.Count
                && !room.IsBot(room.Turn) && !room.IsLeft(room.Turn);
            if (timerText != null)
            {
                if (timerPill != null) timerPill.SetActive(show);
                timerText.gameObject.SetActive(show);
                if (show)
                {
                    double left = TurnSeconds - SecondsSinceUpdate(room);
                    int secs = Mathf.Clamp(Mathf.CeilToInt((float)left),
                        0, (int)TurnSeconds);
                    timerText.text = secs + "s";
                    timerText.color = secs <= 3
                        ? new Color(1f, 0.35f, 0.30f)
                        : new Color(0.95f, 0.76f, 0.22f);
                }
            }
            if (show) MaybeTurnTimeout();
        }
        void MaybeTurnTimeout()
        {
            if (timeoutScheduled || busy || room == null
                || room.Status != "playing") return;
            int seat = room.Turn;
            if (seat < 0 || seat >= room.Uids.Count
                || room.IsBot(seat) || room.IsLeft(seat)) return;
            if (MySeat < 0 && !room.QueueUids.Contains(MyUid)) return;
            // Host / the player themself enforces at 10s; anyone else
            // waits 3s more so two clients do not race the same move
            // (the write precondition still lets only one win).
            double limit = (IsHost || seat == MySeat)
                ? TurnSeconds : TurnSeconds + 3;
            if (SecondsSinceUpdate(room) < limit) return;
            if (Time.time - lastTimeoutTry < 3f) return;
            lastTimeoutTry = Time.time;
            timeoutScheduled = true;
            StartCoroutine(TimeoutCo(room.Code, room.Version, seat));
        }
        IEnumerator TimeoutCo(string code, int version, int seat)
        {
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(code, (x, s) => { r = x; ok = s; });
            timeoutScheduled = false;
            busy = false;
            if (!ok || r == null) yield break;
            // Someone moved (or the turn changed) while we fetched:
            // take the fresh snapshot and do nothing.
            if (r.Version != version || r.Status != "playing"
                || r.Turn != seat || r.IsBot(seat) || r.IsLeft(seat)
                || SecondsSinceUpdate(r) < TurnSeconds)
            { ApplyRoom(r); RefreshUI(); MaybeScheduleBot(); yield break; }
            ApplyRoom(r); // sync snapshot for PassCo/PlayCo version check
            string who = seat < r.Names.Count ? r.Names[seat] : "Player";
            if (r.Table.Count > 0)
            {
                yield return PassCo(seat, false);
                SetMessage(who + " ran out of time (10s) - auto PASS.");
            }
            else if (seat < r.Hands.Count && r.Hands[seat].Count > 0)
            {
                // Leading: must play. Lowest card, except the first
                // turn must include the 3 of Spades.
                Card pick = r.FirstTurn
                    ? r.Hands[seat].FirstOrDefault(c => c.IsThreeOfSpades)
                    : r.Hands[seat].OrderBy(c => c.Strength).First();
                if (pick == null) yield break; // corrupt state, do not loop
                yield return PlayCo(seat, new List<Card> { pick }, false);
                SetMessage(who + " ran out of time (10s) - auto played lowest card.");
            }
            RefreshUI();
        }
        // Poll only while the panel is open (finished too, so queued
        // humans and the host's next game are picked up). Note: the
        // host client plays the bots; if the host closes the panel
        // for 30s+ on a bot turn, another seated human claims host.
        IEnumerator PollLoop()
        {
            while (true)
            {
                yield return new WaitForSeconds(2f);
                if (panel != null && panel.activeSelf && room != null && !busy)
                {
                    yield return FirebaseServer.EnsureFreshToken();
                    if (room != null && !busy)
                        yield return FetchAndApply(room.Code, false);
                }
            }
        }

        // ---------------- actions (buttons) ----------------
        public void OnCreate() { if (!busy) StartCoroutine(CreateCo()); }
        public void OnMatchmake() { if (!busy) StartCoroutine(MatchmakeCo()); }
        public void OnJoin() { if (!busy) StartCoroutine(JoinCo()); }
        public void OnStart() { if (!busy) StartCoroutine(StartCo()); }
        public void OnSettings()
        {
            var ui = FindObjectOfType<TienLen.UI.UIManager>();
            if (ui != null) ui.OpenSettings();
        }
        // The single way out of the online screen (top-right Exit):
        // leave the room first (bot takes the seat / host passes),
        // then close the panel back to the lobby. No separate
        // CLOSE / LEAVE buttons (Neang 2026-12-21).
        public void OnExit()
        {
            // Mid-game SEATED player: cannot leave at once (Neang
            // 2026-12-21). Show the small "បានស្នើចាកចេញ" panel
            // and leave automatically when this game ends. Tap
            // Exit again to cancel. A SPECTATOR (queued, not
            // seated) exits immediately (Neang 2026-12-27:
            // spectators can enter/exit immediately).
            if (room != null && room.Status == "playing" && MySeat >= 0)
            {
                exitRequested = !exitRequested;
                RefreshUI();
                return;
            }
            if (busy) return;
            if (room == null)
            {
                panel.SetActive(false);
                suppressAutoMatch = false;
                return;
            }
            exitAfterLeave = true;
            StartCoroutine(LeaveCo());
        }
        public void OnPlay() { if (!busy) StartCoroutine(PlayCo(MySeat, SelectedCards(), true)); }
        public void OnPass() { if (!busy) StartCoroutine(PassCo(MySeat, true)); }

        IEnumerator ExitAfterGameCo()
        {
            exitLeaving = true;
            yield return new WaitForSeconds(1.5f); // see the result first
            // Wait out any in-flight request instead of closing the
            // panel with our seat still on the server (audit
            // 2026-12-22: busy here left a ghost seat).
            float waited = 0f;
            while (busy && waited < 30f)
            {
                yield return new WaitForSeconds(0.25f);
                waited += 0.25f;
            }
            exitLeaving = false;
            if (!exitRequested || room == null || room.Status != "finished")
                yield break;
            exitRequested = false;
            exitAfterLeave = true;
            StartCoroutine(LeaveCo());
        }
        bool ReadyToPlayOnline()
        {
            if (!FirebaseServer.CanEnter)
            { SetMessage("Login first, then play online."); return false; }
            if (Application.internetReachability == NetworkReachability.NotReachable)
            { SetMessage("No internet. Online play needs internet."); return false; }
            // IdToken may be empty/stale after an offline start; every
            // action calls EnsureFreshToken before its first request.
            return true;
        }

        IEnumerator CreateCo()
        {
            if (!ReadyToPlayOnline()) yield break;
            busy = true; SetMessage("Creating room...");
            yield return FirebaseServer.EnsureFreshToken();
            const string chars = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // no 0/O/1/I/L
            var rng = new System.Random();
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < 6; i++) sb.Append(chars[rng.Next(chars.Length)]);
                string code = sb.ToString();
                Room existing = null; bool ok = false;
                yield return Fetch(code, (r, success) => { existing = r; ok = success; });
                if (!ok) { SetMessage("Could not create room. Check internet and try again."); busy = false; RefreshUI(); yield break; }
                if (existing != null) continue; // code taken, try another
                var r2 = new Room { Code = code, Host = MyUid, Status = "waiting", Turn = 0, Version = 1 };
                r2.Uids.Add(MyUid); r2.Names.Add(MyName()); r2.Profiles.Add(MyProfile()); r2.BuildPlayersRaw();
                bool saved = false;
                yield return Patch(r2, s => saved = s, true); // create only if code free
                if (saved)
                {
                    room = r2; selected.Clear();
                    SetMessage("Room " + code + " created. Waiting for real players (1 bot only)... Share the code: " + code);
                    busy = false; RefreshUI();
                    MaybeDriveRoom(); // 5s human wait, then 1 bot max
                    yield break;
                }
                else SetMessage("Could not create room. Check internet and try again.");
                busy = false; RefreshUI(); yield break;
            }
            SetMessage("Could not create room. Try again.");
            busy = false; RefreshUI();
        }

        // Public matchmaking queue over Firestore: scan MM0001.. in
        // order, take the first free human slot; a full room (4 humans
        // seated/queued, no bot left to replace) rolls to the next
        // room, creating it automatically when none exists yet.
        IEnumerator MatchmakeCo()
        {
            if (!ReadyToPlayOnline()) { RefreshUI(); yield break; }
            busy = true; SetMessage("Finding a room..."); RefreshUI();
            yield return FirebaseServer.EnsureFreshToken();
            for (int n = 1; n <= 500; n++)
            {
                string code = "MM" + n.ToString("0000");
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    Room r = null; bool ok = false;
                    yield return Fetch(code, (x, success) => { r = x; ok = success; });
                    if (!ok)
                    { SetMessage("Could not matchmake. Check internet and try again."); busy = false; RefreshUI(); yield break; }
                    if (r == null)
                    {
                        // No room yet: create the next room, wait for humans.
                        var r2 = new Room { Code = code, Host = MyUid, Status = "waiting", Turn = 0, Version = 1 };
                        r2.Uids.Add(MyUid); r2.Names.Add(MyName()); r2.Profiles.Add(MyProfile()); r2.BuildPlayersRaw();
                        bool created = false;
                        yield return Patch(r2, s2 => created = s2, true);
                        if (!created) continue; // someone created it first: re-read
                        room = r2; selected.Clear();
                        SetMessage("New room " + code + " created. Waiting for real players (1 bot only)...");
                        busy = false; RefreshUI();
                        MaybeDriveRoom(); // 5s human wait, then 1 bot max
                        yield break;
                    }
                    bool roomClosed = r.Status == "finished" && r.Finished.Count == 0;
                    bool hostGone = IsStale(r) || roomClosed;
                    if (hostGone) break; // abandoned room: roll to next (even if we hold an old seat)
                    if (r.Uids.Contains(MyUid) || r.QueueUids.Contains(MyUid))
                    {
                        room = r; selected.Clear(); ApplyRoom(r);
                        busy = false; RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom();
                        yield break;
                    }
                    if (r.Status == "waiting" && r.Uids.Count < 4)
                    {
                        r.Uids.Add(MyUid); r.Names.Add(MyName()); r.Profiles.Add(MyProfile());
                        r.BuildPlayersRaw(); r.Version++;
                        bool saved = false;
                        yield return Patch(r, s2 => saved = s2);
                        if (!saved) continue; // raced: re-read same room
                        room = r; selected.Clear();
                        SetMessage("Joined room " + code + ". Waiting for real players...");
                        busy = false; RefreshUI(); MaybeDriveRoom();
                        yield break;
                    }
                    if (r.Status != "waiting" && r.BotSeats() > MaxBots)
                        break; // legacy 3-bot room: roll to next room
                    if (r.Status != "waiting" && r.BotSeats() > 0
                        && r.QueueUids.Count == 0)
                    {
                        // Enter immediately (Neang 2026-12-27):
                        // replace the bot seat right now and play
                        // its hand; no spectating wait.
                        int seat = ReplaceBotSeat(r);
                        if (seat < 0) break;
                        bool saved = false;
                        yield return Patch(r, s2 => saved = s2);
                        if (!saved) continue; // raced: re-read same room
                        room = r; selected.Clear(); ApplyRoom(r);
                        busy = false; RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom();
                        yield break;
                    }
                    if (r.Status == "playing")
                    {
                        // No bot seat free: enter at once as a
                        // visible spectator (panel on the table),
                        // seated next game; Exit leaves at once.
                        r.QueueUids.Add(MyUid); r.QueueNames.Add(MyName());
                        r.QueueProfiles.Add(MyProfile());
                        r.BuildQueueRaw(); r.Version++;
                        bool saved = false;
                        yield return Patch(r, s2 => saved = s2);
                        if (!saved) continue;
                        room = r; selected.Clear(); ApplyRoom(r);
                        busy = false; RefreshUI(); MaybeScheduleBot();
                        yield break;
                    }
                    break; // room full of humans: next room
                }
            }
            SetMessage("All rooms are full. Try again in a moment.");
            busy = false; RefreshUI();
        }

        IEnumerator JoinCo()
        {
            if (!ReadyToPlayOnline()) yield break;
            string code = (codeInput.text ?? "").Trim().ToUpperInvariant();
            if (code.Length != 6) { SetMessage("Enter the 6-letter room code."); yield break; }
            busy = true; SetMessage("Joining room " + code + "...");
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(code, (x, success) => { r = x; ok = success; });
            if (!ok) { SetMessage("Could not join. Check internet and try again."); busy = false; RefreshUI(); yield break; }
            if (r == null) { SetMessage("Room " + code + " not found."); busy = false; RefreshUI(); yield break; }
            if (r.QueueUids.Contains(MyUid))
            {
                room = r; selected.Clear();
                SetMessage("Spectating room " + code + " - you join the next game. Exit leaves at once.");
                busy = false; RefreshUI(); yield break;
            }
            if (r.Uids.Contains(MyUid))
            {
                room = r; selected.Clear();
                // ApplyRoom also awards/records a finished game on
                // rejoin (guarded once per room + final state).
                ApplyRoom(r);
                if (r.Status != "finished") SetMessage("Back in room " + code + ".");
                busy = false; RefreshUI(); MaybeScheduleBot(); yield break;
            }
            if (r.Status != "waiting")
            {
                // Enter immediately (Neang 2026-12-27): replace
                // the bot seat now if free; otherwise enter at
                // once as a visible spectator, seated next game,
                // and Exit leaves immediately.
                if (r.BotSeats() > 0 && r.QueueUids.Count == 0
                    && ReplaceBotSeat(r) >= 0)
                {
                    bool rSaved = false;
                    yield return Patch(r, s => rSaved = s);
                    if (rSaved)
                    {
                        room = r; selected.Clear(); ApplyRoom(r);
                        busy = false; RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom();
                    }
                    else { SetMessage("Could not join. Try again."); busy = false; RefreshUI(); }
                    yield break;
                }
                r.QueueUids.Add(MyUid); r.QueueNames.Add(MyName()); r.QueueProfiles.Add(MyProfile());
                r.BuildQueueRaw(); r.Version++;
                bool qSaved = false;
                yield return Patch(r, s => qSaved = s);
                if (qSaved)
                {
                    room = r; selected.Clear(); ApplyRoom(r);
                    SetMessage("Spectating room " + code + " - you join the next game. Exit leaves at once.");
                }
                else SetMessage("Could not join. Try again.");
                busy = false; RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom(); yield break;
            }
            if (r.Uids.Count >= 4) { SetMessage("Room is full (4 players)."); busy = false; RefreshUI(); yield break; }
            r.Uids.Add(MyUid); r.Names.Add(MyName()); r.Profiles.Add(MyProfile()); r.BuildPlayersRaw(); r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved) { room = r; selected.Clear(); SetMessage("Joined room " + code + ". Waiting for real players..."); MaybeDriveRoom(); }
            else SetMessage("Could not join. Try again.");
            busy = false; RefreshUI();
        }

        // Legacy helper, no longer used mid-game: a joining human
        // spectates and RestartCo gives them the bot seat at the
        // next game. Kept for reference; returns seat or -1.
        int ReplaceBotSeat(Room r)
        {
            for (int pass = 0; pass < 2; pass++)
            for (int seat = 0; seat < r.Uids.Count; seat++)
            {
                bool wanted = pass == 0 ? r.IsBot(seat) : r.IsLeft(seat);
                if (!wanted || r.Finished.Contains(seat)) continue;
                ApplyBoomWalletOnce(r, -1); // old boom was the bot's, not mine
                r.Uids[seat] = MyUid; r.Names[seat] = MyName();
                while (r.Profiles.Count <= seat) r.Profiles.Add("");
                r.Profiles[seat] = MyProfile();
                r.BuildPlayersRaw(); r.Version++;
                return seat;
            }
            return -1;
        }

        // Deal 13 cards to each SEATED player only (2-4 seats; the
        // game no longer waits for a full 4). Undealt cards stay
        // out, but the 3 of Spades must be in a seated hand or the
        // first turn could never be played - swap it in if needed.
        static List<List<Card>> DealForSeats(int seats)
        {
            var rng = new System.Random();
            var all = Deck.Deal(rng); // 4 hands x 13
            var hands = all.Take(Mathf.Clamp(seats, 2, 4)).ToList();
            if (!hands.Any(h => h.Any(c => c.IsThreeOfSpades)))
            {
                Card three = all.SelectMany(h => h)
                    .First(c => c.IsThreeOfSpades);
                int seat = rng.Next(hands.Count);
                int idx = rng.Next(hands[seat].Count);
                hands[seat][idx] = three;
                hands[seat].Sort();
            }
            return hands;
        }

        IEnumerator StartCo()
        {
            if (room == null || !IsHost) { SetMessage("Only the host can START."); yield break; }
            if (room.Status != "waiting") { SetMessage("Game already started."); yield break; }
            busy = true; SetMessage("Starting...");
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(room.Code, (x, success) => { r = x; ok = success; });
            if (!ok || r == null || r.Status != "waiting")
            { SetMessage("Could not start. Try again."); busy = false; RefreshUI(); yield break; }
            // ONE BOT ONLY: trim any legacy extra bots, add the
            // single bot if there is room, then START - no need
            // for a full 4 (1 human + 1 bot is enough).
            for (int i = r.Uids.Count - 1; i >= 0 && r.BotSeats() > MaxBots; i--)
                if (r.IsBot(i)) RemoveSeat(r, i);
            if (r.BotSeats() < MaxBots && r.Uids.Count < 4)
            {
                r.Uids.Add("bot_1"); r.Names.Add("Bot 1");
                r.Profiles.Add(BotProfile(1));
            }
            r.BuildPlayersRaw();
            if (r.Uids.Count < 2)
            {
                // Nobody to play against (host alone, bot could not
                // be added): stay waiting, DriveCo retries.
                r.Version++;
                bool wSaved = false;
                yield return Patch(r, s2 => wSaved = s2);
                if (wSaved) room = r;
                SetMessage("Waiting for real players... Share the code: " + r.Code);
                busy = false; RefreshUI();
                yield break;
            }
            r.Hands = DealForSeats(r.Uids.Count);
            r.Table = new List<Card>(); r.Passed.Clear(); r.Finished.Clear();
            r.BoomChopper = -1; r.BoomOwner = -1; r.BoomAmount = 0; r.BoomId = 0;
            r.FirstTurn = true; r.Status = "playing";
            r.Turn = r.Hands.FindIndex(h => h.Any(c => c.IsThreeOfSpades));
            if (r.Turn < 0) r.Turn = 0;
            r.LastPlayer = r.Turn;
            // 6 pairs / 2222 at the deal wins immediately, no play.
            int instantWinner = ApplyInstantWin(r, r.Uids.IndexOf(MyUid), CoinWallet.Balance);
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved) { ApplyRoom(r); if (instantWinner < 0) SetMessage("Game started - " + r.HumanSeats() + " human(s) + " + r.BotSeats() + " bot. " + r.Names[r.Turn] + " starts (3 of Spades)."); }
            else SetMessage("Could not start. Try again.");
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        IEnumerator LeaveCo()
        {
            if (room == null) { panel.SetActive(false); yield break; }
            busy = true;
            string code = room.Code;
            yield return FirebaseServer.EnsureFreshToken();
            // Retry until the server confirms our seat is gone, so a
            // failed patch cannot leave a ghost seat (audit 2026-12-22).
            for (int attempt = 0; attempt < 3; attempt++)
            {
            Room r = null; bool ok = false;
            yield return Fetch(code, (x, success) => { r = x; ok = success; });
            if (ok && r != null)
            {
                int seat = r.Uids.IndexOf(MyUid);
                int qSeat = r.QueueUids.IndexOf(MyUid);
                if (qSeat >= 0 && seat < 0)
                {
                    r.QueueUids.RemoveAt(qSeat); r.QueueNames.RemoveAt(qSeat);
                    if (qSeat < r.QueueProfiles.Count) r.QueueProfiles.RemoveAt(qSeat);
                    r.BuildQueueRaw(); r.Version++;
                    bool s0 = false; yield return Patch(r, s => s0 = s);
                }
                else if (r.Host == MyUid)
                {
                    // Host leaving passes host duty to the next human
                    // (a bot takes the host's seat mid-game) so the
                    // table keeps playing. Only when no human remains
                    // does the room close.
                    int newHostSeat = -1;
                    for (int i = 0; i < r.Uids.Count; i++)
                        if (i != seat && !r.IsBot(i) && !r.IsLeft(i)) { newHostSeat = i; break; }
                    if (newHostSeat < 0 && r.QueueUids.Count > 0)
                    {
                        // A queued human becomes host + takes a bot seat
                        // at the restart; keep the room alive for them.
                        r.Host = r.QueueUids[0];
                        if (seat >= 0 && r.Status == "playing") BotTakeoverSeat(r, seat);
                        else if (seat >= 0) RemoveSeat(r, seat);
                        r.Version++;
                        bool s1b = false; yield return Patch(r, s => s1b = s);
                    }
                    else if (newHostSeat < 0)
                    {
                        r.Status = "finished"; r.Version++;
                        bool s1 = false; yield return Patch(r, s => s1 = s);
                    }
                    else
                    {
                        r.Host = r.Uids[newHostSeat];
                        if (seat >= 0 && r.Status == "waiting") RemoveSeat(r, seat);
                        else if (seat >= 0) BotTakeoverSeat(r, seat);
                        r.Version++;
                        bool s1c = false; yield return Patch(r, s => s1c = s);
                    }
                }
                else if (seat >= 0 && r.Status == "waiting")
                {
                    r.Uids.RemoveAt(seat); r.Names.RemoveAt(seat);
                    if (seat < r.Profiles.Count) r.Profiles.RemoveAt(seat);
                    r.BuildPlayersRaw(); r.Version++;
                    bool s2 = false; yield return Patch(r, s => s2 = s);
                }
                else if (seat >= 0 && (r.Status == "playing" || r.Status == "finished"))
                {
                    // A bot takes over my seat so the game can continue.
                    // "finished" too (audit 2026-12-22): auto-exit after
                    // game end left a non-host seat on the server and
                    // the next game stalled on the departed human.
                    BotTakeoverSeat(r, seat);
                    r.Version++;
                    bool s3 = false; yield return Patch(r, s => s3 = s);
                }
            }
            // Read back: only stop retrying when our UID is off the
            // server, or the room closed with us alone as host.
            Room chk = null; bool chkOk = false;
            yield return Fetch(code, (x, success) => { chk = x; chkOk = success; });
            if (chkOk && chk != null)
            {
                bool stillSeated = chk.Uids.Contains(MyUid) || chk.QueueUids.Contains(MyUid);
                bool closedAlone = chk.Status == "finished" && chk.Host == MyUid
                    && chk.QueueUids.Count == 0
                    && !chk.Uids.Exists(u => u != MyUid && !u.StartsWith("bot") && !u.StartsWith("left_"));
                if (!stillSeated || closedAlone) break;
            }
            else if (attempt == 2) break;
            yield return new WaitForSeconds(1f);
            }
            room = null; selected.Clear(); suppressAutoMatch = true;
            SetMessage("You left the room. Tap PLAY NOW, create a room, or join with a code.");
            busy = false; RefreshUI();
            exitRequested = false;
            if (exitAfterLeave)
            {
                exitAfterLeave = false;
                suppressAutoMatch = false; // next Online tap matchmakes
                panel.SetActive(false);
            }
        }

        // A leaver / dead host seat: the single bot takes it over
        // only if no bot is seated yet; otherwise the seat is
        // marked left and skipped - never a 2nd bot.
        static void BotTakeoverSeat(Room r, int seat)
        {
            if (r.BotSeats() >= MaxBots)
            {
                r.Uids[seat] = "left_seat" + seat;
                r.Names[seat] = Sanitize(r.Names[seat]) + " (Left)";
                r.BuildPlayersRaw();
                return;
            }
            r.Uids[seat] = "bot_seat" + seat; // unique, never clashes with bot_1
            r.Names[seat] = Sanitize(r.Names[seat]) + " (Bot)";
            while (r.Profiles.Count <= seat) r.Profiles.Add("");
            r.Profiles[seat] = BotProfile(seat + 4);
            r.BuildPlayersRaw();
        }
        static void RemoveSeat(Room r, int seat)
        {
            r.Uids.RemoveAt(seat); r.Names.RemoveAt(seat);
            if (seat < r.Profiles.Count) r.Profiles.RemoveAt(seat);
            r.BuildPlayersRaw();
        }

        // ---------------- moves ----------------
        List<Card> SelectedCards()
        {
            var list = new List<Card>();
            int seat = MySeat;
            if (room == null || seat < 0 || seat >= room.Hands.Count) return list;
            foreach (var c in room.Hands[seat])
                if (selected.Contains(c.Strength)) list.Add(c);
            return list;
        }

        // seat plays cards. human=true shows messages; bots call with false.
        IEnumerator PlayCo(int seat, List<Card> cards, bool human)
        {
            if (room == null || seat < 0) yield break;
            if (human)
            {
                if (room.Status != "playing") { SetMessage("Game is not playing."); yield break; }
                if (room.Turn != seat) { SetMessage("Not your turn yet."); yield break; }
                if (cards.Count == 0) { SetMessage("Tap cards to select them, then PLAY."); yield break; }
                var combo = HandEvaluator.Evaluate(cards);
                if (!combo.IsValid) { SetMessage("Those cards are not a valid combo."); yield break; }
                if (room.FirstTurn && !cards.Any(c => c.IsThreeOfSpades))
                { SetMessage("First turn: you must play the 3 of Spades."); yield break; }
                if (room.Table.Count > 0 && !HandEvaluator.CanBeat(combo, HandEvaluator.Evaluate(room.Table)))
                { SetMessage("Must beat the table cards (same type, higher)."); yield break; }
            }
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            // Re-read first: only write if nobody moved since our snapshot.
            Room r = null; bool ok = false;
            yield return Fetch(room.Code, (x, success) => { r = x; ok = success; });
            if (!ok || r == null) { if (human) SetMessage("No connection. Try again."); busy = false; RefreshUI(); yield break; }
            if (r.Version != room.Version || r.Status != "playing" || r.Turn != seat)
            {
                ApplyRoom(r);
                if (human) SetMessage("Room updated. Check the table and try again.");
                busy = false; RefreshUI(); MaybeScheduleBot(); yield break;
            }
            // Re-validate against the fresh state (also covers bot moves).
            var freshCombo = HandEvaluator.Evaluate(cards);
            bool cardsInHand = seat < r.Hands.Count &&
                cards.All(c => r.Hands[seat].Any(h => h.Strength == c.Strength));
            if (!freshCombo.IsValid || !cardsInHand ||
                (r.FirstTurn && !cards.Any(c => c.IsThreeOfSpades)) ||
                (r.Table.Count > 0 && !HandEvaluator.CanBeat(freshCombo, HandEvaluator.Evaluate(r.Table))))
            {
                ApplyRoom(r);
                if (human) SetMessage("That play is not allowed now.");
                busy = false; RefreshUI();
                // Bot play rejected: pass instead of retrying the same
                // play forever (that was a table stall).
                if (!human && r.Status == "playing" && r.Turn == seat && r.Table.Count > 0)
                    yield return PassCo(seat, false);
                else MaybeScheduleBot();
                yield break;
            }
            // Boom chop pays at once, before the table is replaced
            // (and before end-of-game settlement if this move wins).
            int boomPaid = ApplyBoomChop(r, seat, r.Table, freshCombo,
                MySeat, CoinWallet.Balance);
            foreach (var c in cards)
                r.Hands[seat].RemoveAll(h => h.Strength == c.Strength);
            r.Table = new List<Card>(freshCombo.Cards);
            r.LastPlayer = seat;
            r.FirstTurn = false;
            if (r.Hands[seat].Count == 0)
            {
                r.Finished.Add(seat);
                r.Status = "finished";
                SettleBots(r, seat); // bot coins/W-L into room profiles
            }
            else
            {
                int nxt = NextSeat(r, seat);
                if (nxt < 0 || nxt == seat)
                { r.Table = new List<Card>(); r.Passed.Clear(); r.Turn = seat; }
                else r.Turn = nxt;
            }
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved)
            {
                selected.Clear();
                ApplyRoom(r);
                if (boomPaid > 0)
                    SetMessage("BOOM! " + r.Names[seat] + " chops the 2: +"
                        + boomPaid.ToString("N0") + " coins"
                        + (r.Status == "finished" ? " and wins the game!" : "."));
                else if (r.Status == "finished" && seat != MySeat)
                    SetMessage(r.Names[seat] + " wins the game!");
                // if I won, ApplyRoom already showed the +30,000 coins line
                else if (human) SetMessage("Played. Waiting for " + r.Names[r.Turn] + "...");
            }
            else if (human) SetMessage("Could not send your play. Try again.");
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        IEnumerator PassCo(int seat, bool human)
        {
            if (room == null || seat < 0) yield break;
            if (human)
            {
                if (room.Status != "playing") { SetMessage("Game is not playing."); yield break; }
                if (room.Turn != seat) { SetMessage("Not your turn yet."); yield break; }
                if (room.Table.Count == 0) { SetMessage("You lead this round - you must PLAY."); yield break; }
            }
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(room.Code, (x, success) => { r = x; ok = success; });
            if (!ok || r == null) { if (human) SetMessage("No connection. Try again."); busy = false; RefreshUI(); yield break; }
            if (r.Version != room.Version || r.Status != "playing" || r.Turn != seat || r.Table.Count == 0)
            {
                ApplyRoom(r);
                if (human) SetMessage("Room updated. Check the table and try again.");
                busy = false; RefreshUI(); MaybeScheduleBot(); yield break;
            }
            if (!r.Passed.Contains(seat)) r.Passed.Add(seat);
            int next = NextSeat(r, seat);
            if (next == r.LastPlayer || next < 0)
            {
                // Everyone else passed: last player leads a new round.
                r.Table = new List<Card>();
                r.Passed.Clear();
                r.Turn = r.LastPlayer;
            }
            else r.Turn = next;
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved)
            {
                selected.Clear();
                ApplyRoom(r);
                if (human) SetMessage("Passed. Waiting for " + r.Names[r.Turn] + "...");
            }
            else if (human) SetMessage("Could not send your pass. Try again.");
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        // Next seat that has not passed this round and not finished.
        static int NextSeat(Room r, int from)
        {
            for (int i = 1; i <= 4; i++)
            {
                int s = (from + i) % 4;
                if (s >= r.Uids.Count) continue; // empty seat (2-3 player game)
                if (r.IsLeft(s)) continue;
                if (!r.Passed.Contains(s) && !r.Finished.Contains(s)) return s;
            }
            return -1;
        }

        // Host drives the room: waiting -> 5s for real humans, then
        // the single bot sits and the game starts (no full 4 needed);
        // finished -> queued humans take empty seats / replace the
        // bot, extra legacy bots are trimmed, next game starts.
        void MaybeDriveRoom()
        {
            if (exitRequested) return; // leaving after this game, no restart
            if (driveScheduled || busy || room == null || !IsHost) return;
            if (room.Status != "waiting" && room.Status != "finished") return;
            if (room.Status == "finished" && room.Finished.Count == 0) return; // host-closed room
            driveScheduled = true;
            StartCoroutine(DriveCo(room.Status == "finished" ? 4f : 5f));
        }
        IEnumerator DriveCo(float delay)
        {
            if (room != null && room.Status == "waiting")
            {
                // Wait 5 seconds for real humans, add the ONE bot,
                // then START with whoever is seated - no need for
                // a full 4 (1 human + 1 bot is enough). A full
                // table of 4 humans starts at once, no bot.
                float left = delay;
                bool startStepDone = false; // always start after the 5s wait,
                // even if the bot was already seated (rejoined room)
                while (room != null && IsHost && room.Status == "waiting"
                       && room.Uids.Count < 4)
                {
                    if (exitRequested) break;
                    if (panel == null || !panel.activeSelf) break;
                    SetMessage("Waiting for real players... "
                        + (left > 0f && !startStepDone
                            ? Mathf.CeilToInt(left) + "s, then start. " : "")
                        + room.HumanSeats() + " human(s) + "
                        + room.BotSeats() + " bot (" + room.Uids.Count
                        + "/4). Share the code: " + room.Code);
                    if (left <= 0f && !startStepDone && !busy)
                    {
                        startStepDone = true;
                        yield return StartCo(); // adds the 1 bot and starts
                        continue;
                    }
                    yield return new WaitForSeconds(0.5f);
                    left -= 0.5f;
                }
            }
            else yield return new WaitForSeconds(delay);
            driveScheduled = false;
            if (exitRequested) yield break;
            if (room == null || busy || !IsHost) yield break;
            if (panel == null || !panel.activeSelf) yield break;
            if (room.Status == "waiting" && room.Uids.Count >= 4)
                yield return StartCo();
            else if (room.Status == "finished" && room.Finished.Count > 0)
                yield return RestartCo();
        }
        IEnumerator RestartCo()
        {
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(room.Code, (x, success) => { r = x; ok = success; });
            if (!ok || r == null || r.Status != "finished" || r.Finished.Count == 0)
            { busy = false; if (r != null) { ApplyRoom(r); RefreshUI(); MaybeScheduleBot(); } yield break; }
            ApplyRoom(r); // record/award the finished game before redeal
            // Remember how the game ended before seats/hands change:
            // normal winner leads next game; after an instant win
            // (6 pairs / 2222) the 3 of Spades holder leads instead.
            int prevWinnerSeat = r.Finished[0];
            string prevWinnerUid = prevWinnerSeat >= 0 && prevWinnerSeat < r.Uids.Count
                ? r.Uids[prevWinnerSeat] : "";
            bool prevInstant = r.InstantKind > 0;
            // Queued humans take empty seats first (table may be
            // 2-3 seats now); only a full table makes them replace
            // the bot (bot leaves then), in order.
            int replaced = 0;
            while (r.QueueUids.Count > 0 && r.Uids.Count < 4)
            {
                r.Uids.Add(r.QueueUids[0]); r.Names.Add(r.QueueNames[0]);
                r.Profiles.Add(r.QueueProfiles.Count > 0 ? r.QueueProfiles[0] : "");
                r.QueueUids.RemoveAt(0); r.QueueNames.RemoveAt(0);
                if (r.QueueProfiles.Count > 0) r.QueueProfiles.RemoveAt(0);
                replaced++;
            }
            for (int s = 0; s < r.Uids.Count && r.QueueUids.Count > 0; s++)
            {
                if (!r.IsBot(s) && !r.IsLeft(s)) continue;
                r.Uids[s] = r.QueueUids[0]; r.Names[s] = r.QueueNames[0];
                while (r.Profiles.Count <= s) r.Profiles.Add("");
                r.Profiles[s] = r.QueueProfiles.Count > 0 ? r.QueueProfiles[0] : "";
                r.QueueUids.RemoveAt(0); r.QueueNames.RemoveAt(0);
                if (r.QueueProfiles.Count > 0) r.QueueProfiles.RemoveAt(0);
                replaced++;
            }
            // ONE BOT ONLY: drop left seats and legacy extra bots.
            // Next game starts with whoever is seated (>= 2) - no
            // need for a full 4.
            for (int i = r.Uids.Count - 1; i >= 0; i--)
                if (r.IsLeft(i)) RemoveSeat(r, i);
            for (int i = r.Uids.Count - 1; i >= 0 && r.BotSeats() > MaxBots; i--)
                if (r.IsBot(i)) RemoveSeat(r, i);
            if (r.BotSeats() < MaxBots && r.Uids.Count < 4 && r.HumanSeats() > 0)
            {
                r.Uids.Add("bot_1"); r.Names.Add("Bot 1");
                r.Profiles.Add(BotProfile(1));
            }
            r.BuildPlayersRaw(); r.BuildQueueRaw();
            if (r.Uids.Count < 2)
            {
                r.Status = "waiting";
                r.Hands = new List<List<Card>>();
                r.Table = new List<Card>(); r.Passed.Clear(); r.Finished.Clear();
                r.BoomChopper = -1; r.BoomOwner = -1; r.BoomAmount = 0; r.BoomId = 0;
                r.InstantKind = 0; r.InstantAmount = 0; r.InstantShare = 0;
                r.FirstTurn = true; r.Turn = 0; r.LastPlayer = 0;
                r.Version++;
                bool wSaved = false;
                yield return Patch(r, s2 => wSaved = s2);
                busy = false;
                if (wSaved)
                {
                    selected.Clear(); ApplyRoom(r);
                    SetMessage("Waiting for real players... " + r.HumanSeats()
                        + " human(s) + " + r.BotSeats() + " bot ("
                        + r.Uids.Count + "/4). Share the code: " + r.Code);
                }
                RefreshUI(); MaybeDriveRoom();
                yield break;
            }
            r.Hands = DealForSeats(r.Uids.Count);
            r.Table = new List<Card>(); r.Passed.Clear(); r.Finished.Clear();
            r.BoomChopper = -1; r.BoomOwner = -1; r.BoomAmount = 0; r.BoomId = 0;
            r.Status = "playing";
            // Normal win: winner leads. Instant win: 3 of Spades
            // holder leads and must include it (FirstTurn).
            bool mustPlayThree = SetNextGameLeader(r, prevWinnerUid, prevInstant);
            // 6 pairs / 2222 at the deal wins immediately, no play.
            int instantWinner = ApplyInstantWin(r, r.Uids.IndexOf(MyUid), CoinWallet.Balance);
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved)
            {
                selected.Clear(); ApplyRoom(r);
                if (instantWinner < 0) SetMessage("Next game - "
                    + (replaced > 0
                        ? replaced + " human(s) replaced the bot. "
                        : "1 bot plays until a human joins. ")
                    + r.Names[r.Turn]
                    + (mustPlayThree ? " starts (3 of Spades)." : " won and leads."));
            }
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        // ---------------- bots (host client only) ----------------
        void MaybeScheduleBot()
        {
            if (botScheduled || room == null) return;
            if (!IsHost || room.Status != "playing") return;
            if (!room.IsBot(room.Turn) && !room.IsLeft(room.Turn)) return;
            botScheduled = true;
            StartCoroutine(BotCo(room.Version));
        }
        IEnumerator BotCo(int versionAtSchedule)
        {
            yield return new WaitForSeconds(1.0f);
            botScheduled = false;
            if (room == null || !IsHost || room.Status != "playing") yield break;
            if (busy) { MaybeScheduleBot(); yield break; } // retry, never drop the bot turn
            if (room.Version != versionAtSchedule
                || (!room.IsBot(room.Turn) && !room.IsLeft(room.Turn)))
            { MaybeScheduleBot(); yield break; }
            int seat = room.Turn;
            if (room.IsLeft(seat))
            {
                // Left seat is skipped, never played by a 2nd bot.
                if (room.Table.Count > 0) yield return PassCo(seat, false);
                else yield return SkipLeftCo(seat);
                yield break;
            }
            if (seat >= room.Hands.Count || room.Hands[seat].Count == 0)
            {
                // Corrupt/empty bot hand: pass if possible so the
                // table cannot stall on this seat forever.
                if (room.Table.Count > 0) yield return PassCo(seat, false);
                yield break;
            }
            // Pro Plus bot: same strongest AI as offline. Public info
            // only - seen = every card no longer in any hand (already
            // played), counts = public hand sizes. It does not peek
            // at which opponent holds which card.
            var ai = new AIPlayer(room.Names[seat]);
            ai.Hand = new List<Card>(room.Hands[seat]);
            var inHands = new HashSet<int>();
            foreach (var h in room.Hands) foreach (var c in h) inHands.Add(c.Strength);
            var seen = new HashSet<int>();
            for (int s = 0; s < 52; s++) if (!inHands.Contains(s)) seen.Add(s);
            int[] counts = new int[4];
            for (int i = 0; i < 4; i++)
                counts[i] = i < room.Hands.Count ? room.Hands[i].Count : 0;
            Combo target = room.Table.Count > 0 ? HandEvaluator.Evaluate(room.Table) : null;
            Combo play = ai.ChoosePlayPro(target, room.FirstTurn, seen, counts,
                seat, room.LastPlayer, new System.Random(room.Version * 31 + seat));
            bool playable = play != null && play.IsValid &&
                play.Cards.All(c => room.Hands[seat].Any(h => h.Strength == c.Strength)) &&
                (!room.FirstTurn || play.Cards.Any(c => c.IsThreeOfSpades)) &&
                (target == null || HandEvaluator.CanBeat(play, target));
            if (playable)
                yield return PlayCo(seat, new List<Card>(play.Cards), false);
            else if (room.Table.Count > 0)
                yield return PassCo(seat, false);
            else
            {
                // Leading but no combo found should not happen; play lowest card.
                var lowest = room.Hands[seat].OrderBy(c => c.Strength).FirstOrDefault();
                if (lowest != null) yield return PlayCo(seat, new List<Card> { lowest }, false);
            }
        }

        IEnumerator SkipLeftCo(int seat)
        {
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(room.Code, (x, success) => { r = x; ok = success; });
            if (ok && r != null && r.Status == "playing" && r.Turn == seat
                && r.IsLeft(seat))
            {
                r.Table = new List<Card>(); r.Passed.Clear();
                int nxt = NextSeat(r, seat);
                if (nxt >= 0) { r.Turn = nxt; r.LastPlayer = nxt; }
                r.Version++;
                bool saved = false;
                yield return Patch(r, s2 => saved = s2);
                if (saved) ApplyRoom(r);
            }
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        // Legacy room from before the 1-bot rule, host seated and
        // game running: extra bots become left (skipped) seats so
        // the table never shows more than 1 bot.
        bool trimScheduled = false;
        void MaybeTrimLegacyBots()
        {
            if (trimScheduled || busy || room == null || !IsHost) return;
            if (room.Status != "playing" || room.BotSeats() <= MaxBots) return;
            trimScheduled = true;
            StartCoroutine(TrimLegacyBotsCo());
        }
        IEnumerator TrimLegacyBotsCo()
        {
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(room.Code, (x, success) => { r = x; ok = success; });
            trimScheduled = false;
            if (ok && r != null && r.Status == "playing" && r.BotSeats() > MaxBots)
            {
                int kept = 0;
                for (int i = 0; i < r.Uids.Count; i++)
                {
                    if (!r.IsBot(i)) continue;
                    if (kept < MaxBots) { kept++; continue; }
                    r.Uids[i] = "left_seat" + i;
                    r.Names[i] = Sanitize(r.Names[i]) + " (Left)";
                }
                r.BuildPlayersRaw(); r.Version++;
                bool saved = false;
                yield return Patch(r, s2 => saved = s2);
                if (saved) ApplyRoom(r);
            }
            busy = false; RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom();
        }

        // ---------------- applying snapshots ----------------
        IEnumerator FetchAndApply(string code, bool loud)
        {
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(code, (x, success) => { r = x; ok = success; });
            if (!ok) { if (loud) SetMessage("No connection."); yield break; }
            if (r == null)
            {
                room = null; selected.Clear();
                SetMessage("Room closed.");
                RefreshUI(); yield break;
            }
            if (room == null || r.Version != room.Version) ApplyRoom(r);
            RefreshUI();
            MaybeTrimLegacyBots();
            MaybeScheduleBot(); MaybeDriveRoom();
            MaybeClaimHost();
        }

        static double SecondsSinceUpdate(Room r)
        {
            DateTime t;
            if (!DateTime.TryParse(r.UpdatedAt, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out t)) return 0;
            return (DateTime.UtcNow - t.ToUniversalTime()).TotalSeconds;
        }

        // Host vanished (disconnect / app closed / panel closed) while
        // work only the host does is overdue: bot turn, 5s start, or
        // next-game restart, with no room write for 30s+. A seated
        // human claims host duty; a bot takes the old host's seat.
        // A human on their own turn is never claimed/taken over
        // here - the 10s turn timer auto-passes/plays them instead.
        // Bot/left turns claim after 15s (host normally plays them
        // in ~1s, and turn-timer writes must not reset this clock);
        // waiting/finished host work claims after 30s.
        bool claimScheduled = false;
        void MaybeClaimHost()
        {
            if (claimScheduled || busy || room == null || IsHost) return;
            if (MySeat < 0) return; // seated humans only
            bool hostWorkOverdue =
                room.Status == "waiting" ||
                (room.Status == "finished" && room.Finished.Count > 0) ||
                (room.Status == "playing" && (room.IsBot(room.Turn) || room.IsLeft(room.Turn)));
            if (!hostWorkOverdue) return;
            if (SecondsSinceUpdate(room) < (room.Status == "playing" ? 15 : 30)) return;
            claimScheduled = true;
            StartCoroutine(ClaimHostCo(room.Code));
        }
        IEnumerator ClaimHostCo(string code)
        {
            busy = true;
            yield return FirebaseServer.EnsureFreshToken();
            Room r = null; bool ok = false;
            yield return Fetch(code, (x, success) => { r = x; ok = success; });
            claimScheduled = false;
            if (!ok || r == null || r.Host == MyUid || !r.Uids.Contains(MyUid) ||
                SecondsSinceUpdate(r) < (r.Status == "playing" ? 15 : 30))
            { busy = false; if (r != null) { ApplyRoom(r); RefreshUI(); } yield break; }
            bool stillOverdue =
                r.Status == "waiting" ||
                (r.Status == "finished" && r.Finished.Count > 0) ||
                (r.Status == "playing" && (r.IsBot(r.Turn) || r.IsLeft(r.Turn)));
            if (!stillOverdue)
            { busy = false; ApplyRoom(r); RefreshUI(); yield break; }
            int oldHostSeat = r.Uids.IndexOf(r.Host);
            r.Host = MyUid;
            if (oldHostSeat >= 0 && oldHostSeat != r.Uids.IndexOf(MyUid))
            {
                if (r.Status == "waiting") RemoveSeat(r, oldHostSeat);
                else BotTakeoverSeat(r, oldHostSeat);
            }
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s); // precondition: one claimer wins
            busy = false;
            if (saved)
            {
                ApplyRoom(r);
                SetMessage("Host disconnected - you are the new host.");
                RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom();
            }
            else if (room != null)
                yield return FetchAndApply(room.Code, false);
        }

        void ApplyRoom(Room r)
        {
            room = r;
            // Drop selections that are no longer in my hand.
            int seat = MySeat;
            if (seat >= 0 && seat < r.Hands.Count)
            {
                var mine = new HashSet<int>(r.Hands[seat].Select(c => c.Strength));
                selected.RemoveWhere(id => !mine.Contains(id));
            }
            else selected.Clear();
            ApplyBoomWalletOnce(r, seat); // boom coins into my wallet once

            if (r.Status == "finished")
            {
                if (r.Finished.Count > 0)
                {
                    int winner = r.Finished[0];
                    bool instant = r.InstantKind > 0;
                    SetMessage(instant
                               ? "INSTANT WIN! " + r.Names[winner] + " has " +
                                 InstantWinLabel(r.InstantKind) + " - wins at once!  +" +
                                 r.InstantAmount.ToString("N0") + " coins" +
                                 (seat >= 0 && winner != seat
                                     ? "  (you -" + r.InstantShare.ToString("N0") + ")" : "")
                               : r.Names[winner] + " wins the game!" +
                               (seat >= 0 ? (winner == seat ? "  +30,000 coins" : "  -10,000 coins") : "") +
                               (r.QueueUids.Count > 0
                                   ? "  Next game in a few seconds - queued human replaces the bot."
                                   : "  Next game soon - 1 bot only, waiting for real players if needed."));
                    if (seat >= 0) RecordOnce(r, winner == seat);
                    if (seat >= 0) AwardOnce(r, winner == seat, instant);
                    if (exitRequested && !exitLeaving) StartCoroutine(ExitAfterGameCo());
                }
                else SetMessage("Host left - room closed. Tap Exit, then create or join a new room.");
            }
            else if (r.Status == "playing" && seat >= 0)
            {
                if (r.Turn == seat)
                    SetMessage(r.Table.Count == 0
                        ? (r.FirstTurn ? "Your turn - play the 3 of Spades." : "Your turn - you lead. Select cards and PLAY.")
                        : "Your turn - beat the table cards or PASS.");
                else SetMessage("Waiting for " + r.Names[r.Turn] + "...");
            }
            else if (seat < 0 && r.QueueUids.Contains(MyUid))
            {
                SetMessage("Spectating - you join the next game. Exit leaves at once.");
            }
            else if (r.Status == "waiting")
            {
                SetMessage("Room " + r.Code + " - waiting for real players: "
                    + r.HumanSeats() + " human(s) + " + r.BotSeats()
                    + " bot (" + r.Uids.Count + "/4). Share the code.");
            }
            if (IsStale(r) && r.Status != "finished")
                message += "\nRoom looks stale (no move for 10+ min). Host may be offline - Exit and make a new room if stuck.";
        }

        void RecordOnce(Room r, bool won)
        {
            // Rank + daily missions + weekly tournament, exactly once
            // per finished online game (polling must not recount).
            string key = "tl_online_record_" + r.Code + "_" + StableHash(r.EncodeState());
            if (PlayerPrefs.GetInt(key, 0) == 1) return;
            PlayerPrefs.SetInt(key, 1);
            PlayerPrefs.Save();
            Progression.OnGameFinished(won, false, true);
        }

        void AwardOnce(Room r, bool won, bool instant)
        {
            // Guard per room + finishing state so polling never
            // pays/charges twice. Normal: win +30,000 (3x entry),
            // lose -10,000. Instant win replaces that: winner
            // +InstantAmount (15,000 x humans, as paid), each
            // loser -InstantShare. Floor 0 in CoinWallet. Profile
            // coins were already moved in the deal write itself.
            string key = "tl_online_award_" + r.Code + "_" + StableHash(r.EncodeState());
            if (PlayerPrefs.GetInt(key, 0) == 1) return;
            PlayerPrefs.SetInt(key, 1);
            PlayerPrefs.Save();
            if (instant) CoinWallet.Add(won ? r.InstantAmount : -r.InstantShare);
            else CoinWallet.Add(won ? EntryCoins * 3 : -EntryCoins);
        }

        static int StableHash(string s)
        {
            int h = 17;
            foreach (char c in (s ?? "")) h = h * 31 + c;
            return h;
        }

        static bool IsStale(Room r)
        {
            DateTime t;
            if (!DateTime.TryParse(r.UpdatedAt, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out t)) return false;
            return (DateTime.UtcNow - t.ToUniversalTime()).TotalMinutes > 10;
        }

        // ---------------- Firestore REST ----------------
        // Fetch: callback(roomOrNull, requestOk). roomOrNull null + ok true
        // means the document does not exist (404).
        IEnumerator Fetch(string code, Action<Room, bool> done)
        {
            using (var req = UnityWebRequest.Get(FsUrl(code)))
            {
                req.SetRequestHeader("Authorization", "Bearer " + FirebaseServer.IdToken);
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.responseCode == 404) { done(null, true); yield break; }
                if (req.result != UnityWebRequest.Result.Success) { done(null, false); yield break; }
                string j = req.downloadHandler.text;
                var r = new Room
                {
                    Code = code,
                    Host = JsonStrField(j, "host"),
                    Status = JsonStrField(j, "status"),
                    PlayersRaw = JsonStrField(j, "players"),
                    ProfilesRaw = JsonStrField(j, "profiles"),
                    QueueProfilesRaw = JsonStrField(j, "qprofiles"),
                    QueueRaw = JsonStrField(j, "queue"),
                    Turn = (int)JsonIntField(j, "turn", 0),
                    Version = (int)JsonIntField(j, "version", 0),
                    UpdatedAt = JsonTsField(j, "updatedAt"),
                    UpdateTime = JsonGet(j, "updateTime")
                };
                if (r.Status == "") r.Status = "waiting";
                r.ParsePlayers(); r.ParseQueue(); r.ParseProfiles();
                r.ParseState(JsonStrField(j, "state"));
                done(r, true);
            }
        }

        IEnumerator Patch(Room r, Action<bool> done, bool createOnly = false)
        {
            r.BuildPlayersRaw(); r.BuildQueueRaw(); r.BuildProfilesRaw();
            string mask = "updateMask.fieldPaths=host&updateMask.fieldPaths=status" +
                "&updateMask.fieldPaths=players&updateMask.fieldPaths=queue&updateMask.fieldPaths=profiles" +
                "&updateMask.fieldPaths=qprofiles&updateMask.fieldPaths=turn" +
                "&updateMask.fieldPaths=version&updateMask.fieldPaths=state" +
                "&updateMask.fieldPaths=updatedAt";
            if (createOnly) mask += "&currentDocument.exists=false";
            else if (!string.IsNullOrEmpty(r.UpdateTime))
                mask += "&currentDocument.updateTime=" + UnityWebRequest.EscapeURL(r.UpdateTime);
            string body = "{\"fields\":{" +
                "\"host\":{\"stringValue\":\"" + JsonEsc(r.Host) + "\"}," +
                "\"status\":{\"stringValue\":\"" + JsonEsc(r.Status) + "\"}," +
                "\"players\":{\"stringValue\":\"" + JsonEsc(r.PlayersRaw) + "\"}," +
                "\"queue\":{\"stringValue\":\"" + JsonEsc(r.QueueRaw) + "\"}," +
                "\"profiles\":{\"stringValue\":\"" + JsonEsc(r.ProfilesRaw) + "\"}," +
                "\"qprofiles\":{\"stringValue\":\"" + JsonEsc(r.QueueProfilesRaw) + "\"}," +
                "\"turn\":{\"integerValue\":\"" + r.Turn + "\"}," +
                "\"version\":{\"integerValue\":\"" + r.Version + "\"}," +
                "\"state\":{\"stringValue\":\"" + JsonEsc(r.EncodeState()) + "\"}," +
                "\"updatedAt\":{\"timestampValue\":\"" +
                    DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + "\"}}}";
            using (var req = new UnityWebRequest(FsUrl(r.Code) + "?" + mask, "PATCH"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + FirebaseServer.IdToken);
                req.timeout = 15;
                yield return req.SendWebRequest();
                bool ok = req.result == UnityWebRequest.Result.Success;
                if (!ok) Debug.Log("[Online] PATCH failed " + req.responseCode + " " + req.downloadHandler.text);
                done(ok);
            }
        }

        static string JsonEsc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
        static string JsonGet(string j, string key)
        {
            string pat = "\"" + key + "\""; int i = j.IndexOf(pat); if (i < 0) return "";
            i = j.IndexOf(':', i + pat.Length); if (i < 0) return "";
            i = j.IndexOf('"', i); if (i < 0) return "";
            int e = j.IndexOf('"', i + 1); if (e < 0) return "";
            return j.Substring(i + 1, e - i - 1);
        }
        static string JsonStrField(string j, string field)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return "";
            return JsonGet(j.Substring(i), "stringValue");
        }
        static string JsonTsField(string j, string field)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return "";
            return JsonGet(j.Substring(i), "timestampValue");
        }
        static long JsonIntField(string j, string field, long def)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return def;
            string v = JsonGet(j.Substring(i), "integerValue");
            long n; return long.TryParse(v, out n) ? n : def;
        }

        // ---------------- UI (own overlay, landscape, navy + gold) ----------------
        void SetMessage(string s) { message = s; if (statusText != null) statusText.text = s; }

        void RefreshUI()
        {
            if (panel == null) return;
            bool inRoom = room != null;
            bool playing = inRoom && room.Status == "playing";
            bool myTurn = playing && room.Turn == MySeat && MySeat >= 0;

            titleText.text = inRoom ? "ONLINE PLAY  -  Room " + room.Code : "ONLINE PLAY";
            if (statusText.text != message) statusText.text = message;

            matchBtn.gameObject.SetActive(!inRoom);
            createBtn.gameObject.SetActive(!inRoom);
            joinBtn.gameObject.SetActive(!inRoom);
            codeInput.gameObject.SetActive(!inRoom);
            startBtn.gameObject.SetActive(inRoom && room.Status == "waiting" && IsHost);
            // Top bar: Settings + Exit only, always visible.
            settingsBtn.gameObject.SetActive(true);
            exitBtn.gameObject.SetActive(true);
            playBtn.gameObject.SetActive(playing && MySeat >= 0);
            passBtn.gameObject.SetActive(playing && MySeat >= 0);
            if (exitPanel != null)
            {
                exitPanel.SetActive(exitRequested && playing && MySeat >= 0);
                if (exitRequested && playing && MySeat >= 0)
                    exitPanel.transform.SetAsLastSibling(); // above seat cards
            }
            if (playTrim != null) playTrim.SetActive(playing);
            if (passTrim != null) passTrim.SetActive(playing);
            playBtn.interactable = myTurn && !busy;
            passBtn.interactable = myTurn && !busy && room.Table.Count > 0;

            RefreshSeatCards();
            RefreshSpectators();
            if (!inRoom)
            {
                playersText.text = "";
                tableText.text = "10K room: win +30,000, lose -10,000. Instant win at deal (6 pairs or 2222): +15,000 x humans. Boom chops a 2: black +2,000, red +4,000; pair 2,2: black+black +3,000, mixed +4,000, red+red +5,000. Only 1 bot at the table (50,000 coins); other seats wait for real players. Joining mid-game: enter at once replacing the bot; if no bot seat, spectate visibly and exit any time.";
            }
            else
            {
                var sb = new StringBuilder();
                if (room.QueueUids.Count > 0)
                    sb.Append("Spectating, next game: ").Append(string.Join(", ", room.QueueNames.ToArray()));
                if (room.Status == "waiting")
                    sb.Append(sb.Length > 0 ? "   " : "").Append("Players: ")
                      .Append(room.Uids.Count).Append(" / 4");
                playersText.text = sb.ToString();

                if (room.Status == "waiting") tableText.text = "Starting soon - 1 bot only, no need for a full 4.";
                else if (room.Status == "finished")
                    tableText.text = room.Finished.Count > 0
                        ? (room.InstantKind > 0
                            ? "INSTANT WIN - " + InstantWinLabel(room.InstantKind) + "! " +
                              room.Names[room.Finished[0]] + " +" +
                              room.InstantAmount.ToString("N0") + " coins. Next game starts automatically."
                            : room.Names[room.Finished[0]] + " wins!  Next game starts automatically.")
                        : "Room closed.";
                else
                    tableText.text = room.Table.Count == 0
                        ? "Table: empty - " + room.Names[room.Turn] + " leads"
                        : room.Names[room.LastPlayer] + " played:";
            }
            RebuildTableCards();
            RebuildHand();
        }

        static Sprite LoadSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex == null ? null : Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        void RefreshSpectators()
        {
            if (spectatorPanel == null) return;
            int n = room == null ? 0 : room.QueueUids.Count;
            spectatorPanel.SetActive(n > 0);
            if (n == 0) return;
            spectatorPanel.transform.SetAsLastSibling();
            spectatorHeader.text = "Spectators (" + n + ") - next game";
            // Panel hugs the spectator count (no big empty box).
            int shown = Mathf.Min(n, spectatorChips.Length);
            float totalH = 0.040f + shown * 0.050f;
            Place(spectatorPanel.transform, new Vector2(0.688f, 0.875f - totalH),
                new Vector2(0.988f, 0.875f));
            float headerFrac = 0.040f / totalH, chipFrac = 0.050f / totalH;
            Place(spectatorHeader.transform, new Vector2(0.03f, 1f - headerFrac),
                new Vector2(0.97f, 1f));
            for (int i = 0; i < spectatorChips.Length; i++)
            {
                spectatorChips[i].SetActive(i < n);
                if (i < shown)
                {
                    float top = 1f - headerFrac - i * chipFrac;
                    Place(spectatorChips[i].transform, new Vector2(0.03f, top - chipFrac),
                        new Vector2(0.97f, top));
                }
                if (i >= n) continue;
                string prof = i < room.QueueProfiles.Count ? room.QueueProfiles[i] : "";
                var f = prof.Split(',');
                string avatar = f.Length > 0 && f[0] != "" ? f[0] : "you";
                string cc = f.Length > 3 && f[3].Length == 2 ? f[3].ToUpperInvariant() : "KH";
                spectatorAvatar[i].sprite = LoadSprite("Avatars/" + avatar);
                spectatorFlag[i].sprite = LoadSprite("Flags/flag_" + cc)
                    ?? LoadSprite("Flags/flag_KH");
                string nm = i < room.QueueNames.Count ? room.QueueNames[i] : "Player";
                if (room.QueueUids[i] == MyUid) nm += " (You)";
                spectatorName[i].text = nm;
            }
        }

        // Every seat shows its profile on the table: avatar picture,
        // name, win/loss history and a small country flag.
        void RefreshSeatCards()
        {
            for (int seat = 0; seat < 4; seat++)
            {
                if (seatCards[seat] == null) continue;
                bool seated = room != null && seat < room.Uids.Count;
                // Reference layout (1000002285): me bottom-left,
                // opponents left / top / right around the oval table.
                int rel = MySeat >= 0 ? (seat - MySeat + 4) % 4 : seat;
                Vector2 sMin, sMax;
                SeatRect(rel, out sMin, out sMax);
                Place(seatCards[seat].transform, sMin, sMax);
                if (seatTrims[seat] != null)
                {
                    Place(seatTrims[seat].transform,
                        sMin - new Vector2(0.0025f, 0.004f),
                        sMax + new Vector2(0.0025f, 0.004f));
                    // Trim must hide with its card (it used to stay
                    // behind as a gold row when no room was open).
                    seatTrims[seat].SetActive(room != null
                        && (seated || room.Status == "waiting"));
                }
                LayoutSeatCard(seat, rel);
                // Empty seats show "Waiting..." only while waiting;
                // in a 2-3 player game they stay off the table.
                seatCards[seat].SetActive(room != null
                    && (seated || room.Status == "waiting"));
                if (!seated)
                {
                    seatAvatar[seat].sprite = null; seatFlag[seat].sprite = null;
                    seatAvatar[seat].enabled = false; seatFlag[seat].enabled = false;
                    seatName[seat].text = "Waiting..."; seatRecord[seat].text = "";
                    seatBg[seat].color = new Color(0.05f, 0.08f, 0.12f, 0.55f);
                    if (seatTrimImg[seat] != null)
                        seatTrimImg[seat].color = new Color(0.72f, 0.55f, 0.18f, 0.35f);
                    continue;
                }
                string prof = seat < room.Profiles.Count ? room.Profiles[seat] : "";
                if (string.IsNullOrEmpty(prof))
                    prof = room.IsBot(seat) ? BotProfile(seat + 1)
                        : (seat == MySeat ? MyProfile() : "you,0,0,KH," + HumanStartCoins);
                var f = prof.Split(',');
                string avatar = f.Length > 0 && f[0] != "" ? f[0] : "you";
                string wins = f.Length > 1 ? f[1] : "0";
                string losses = f.Length > 2 ? f[2] : "0";
                string cc = f.Length > 3 && f[3].Length == 2 ? f[3].ToUpperInvariant() : "KH";
                // Own seat always shows the freshly resolved
                // IP/GPS country, even if the room profile was
                // written before resolution finished.
                if (seat == MySeat) cc = MyCountry();
                seatAvatar[seat].enabled = true; seatFlag[seat].enabled = true;
                seatAvatar[seat].sprite = LoadSprite("Avatars/" + avatar);
                seatFlag[seat].sprite = LoadSprite("Flags/flag_" + cc)
                    ?? LoadSprite("Flags/flag_KH");
                string nm = room.Names[seat];
                if (room.Uids[seat] == room.Host) nm += " (Host)";
                if (seat == MySeat) nm += " (You)";
                seatName[seat].text = nm;
                int seatCoins = ProfileCoins(prof, room.IsBot(seat));
                if (seat == MySeat) seatCoins = CoinWallet.Balance; // freshest own balance
                string coins = seatCoins.ToString("N0");
                string cards = room.Status == "playing" && seat < room.Hands.Count
                    ? room.Hands[seat].Count.ToString() : "-";
                string extra = room.Finished.Contains(seat) ? "WINNER"
                    : room.Passed.Contains(seat) ? "PASS" : "";
                // Premium card lines (reference): coins, card count,
                // then W-L + country. Rebuilt on every RefreshUI, so
                // boom/instant-win coin moves show immediately.
                string rec = rel == 0
                    ? coins + " coins  Cards " + cards
                      + "\nW " + wins + " - L " + losses + "  " + cc
                      + (extra != "" ? "  " + extra : "")
                    : coins + " coins\nCards " + cards
                      + "\nW " + wins + " - L " + losses + "  " + cc
                      + (extra != "" ? "\n" + extra : "");
                seatRecord[seat].text = rec;
                bool turn = room.Status == "playing" && room.Turn == seat;
                seatBg[seat].color = turn
                    ? new Color(0.45f, 0.32f, 0.04f, 0.95f)   // gold: their turn
                    : new Color(0.05f, 0.08f, 0.12f, 0.92f);
                if (seatTrimImg[seat] != null)
                    seatTrimImg[seat].color = turn
                        ? new Color(1f, 0.85f, 0.30f, 1f)
                        : new Color(0.72f, 0.55f, 0.18f, 0.95f);
            }
        }

        // Seat positions around the centred oval table (the table
        // felt in login_bg, shifted up in BuildUI, spans roughly
        // x 0.09-0.91, y 0.33-0.68): opponents straddle the left,
        // top and right rim; the local player sits bottom-left,
        // clear of the hand fan and the PLAY/PASS corner.
        static void SeatRect(int rel, out Vector2 min, out Vector2 max)
        {
            if (rel == 0)      { min = new Vector2(0.012f, 0.020f); max = new Vector2(0.182f, 0.170f); }
            else if (rel == 1) { min = new Vector2(0.012f, 0.380f); max = new Vector2(0.142f, 0.640f); }
            else if (rel == 2) { min = new Vector2(0.435f, 0.660f); max = new Vector2(0.565f, 0.880f); }
            else               { min = new Vector2(0.858f, 0.380f); max = new Vector2(0.988f, 0.640f); }
        }
        // Inside of a seat card. Opponents get the tall premium
        // card from the reference (big avatar on top, flag at its
        // corner, name, then coins/cards/W-L centred below); the
        // local player gets a wide, short card (avatar left,
        // name + record right). The old layout was built for a
        // wide top-row card and squeezed badly in a tall seat.
        void LayoutSeatCard(int seat, int rel)
        {
            if (rel == 0)
            {
                Place(seatAvatar[seat].transform, new Vector2(0.02f, 0.05f), new Vector2(0.32f, 0.95f));
                Place(seatFlag[seat].transform, new Vector2(0.85f, 0.62f), new Vector2(0.98f, 0.95f));
                Place(seatName[seat].transform, new Vector2(0.34f, 0.52f), new Vector2(0.84f, 0.97f));
                Place(seatRecord[seat].transform, new Vector2(0.34f, 0.04f), new Vector2(0.98f, 0.52f));
                seatName[seat].alignment = TextAnchor.MiddleLeft;
                seatRecord[seat].alignment = TextAnchor.MiddleLeft;
                seatName[seat].fontSize = 30; seatRecord[seat].fontSize = 26;
            }
            else
            {
                Place(seatAvatar[seat].transform, new Vector2(0.08f, 0.58f), new Vector2(0.92f, 0.98f));
                Place(seatFlag[seat].transform, new Vector2(0.72f, 0.84f), new Vector2(0.97f, 0.98f));
                Place(seatName[seat].transform, new Vector2(0.04f, 0.40f), new Vector2(0.96f, 0.58f));
                Place(seatRecord[seat].transform, new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.40f));
                seatName[seat].alignment = TextAnchor.MiddleCenter;
                seatRecord[seat].alignment = TextAnchor.MiddleCenter;
                seatName[seat].fontSize = 27; seatRecord[seat].fontSize = 24;
            }
        }

        static string CardsText(List<Card> cards)
        {
            return string.Join("  ", cards.OrderBy(c => c.Strength)
                .Select(c => c.RankText + c.SuitText).ToArray());
        }

        // Real card-face images in the middle of the felt (Neang
        // 2026-12-22: table showed only text "J", no card picture).
        void RebuildTableCards()
        {
            if (tableRow == null) return;
            var cards = (room != null && room.Status == "playing")
                ? room.Table.OrderBy(c => c.Strength).ToList()
                : new List<Card>();
            string sig = string.Join(",", cards.Select(c => c.Strength.ToString()).ToArray());
            if (sig == tableSig && (cards.Count == 0 || tableRow.transform.childCount > 0)) return;
            tableSig = sig;
            for (int i = tableRow.transform.childCount - 1; i >= 0; i--)
                Destroy(tableRow.transform.GetChild(i).gameObject);
            int n = cards.Count; if (n == 0) return;
            // tableRow spans x 0.20-0.80, y 0.30-0.50 of screen.
            const float cardW = 0.115f, cardH = 0.82f; // local units
            float step = n > 1 ? Mathf.Min(cardW + 0.012f, (1f - cardW) / (n - 1)) : 0f;
            float x = (1f - (cardW + (n - 1) * step)) / 2f;
            foreach (var c in cards)
            {
                var go = new GameObject("TableCard");
                go.transform.SetParent(tableRow.transform, false);
                var img = go.AddComponent<Image>();
                var face = TienLen.UI.CardView.FaceSprite(c);
                img.sprite = face; img.preserveAspect = true;
                img.color = Color.white; img.raycastTarget = false;
                Place(go.transform, new Vector2(x, 0.09f), new Vector2(x + cardW, 0.09f + cardH));
                if (face == null)
                {
                    var t = MakeText(go.transform, c.RankText + c.SuitText, 44,
                        Vector2.zero, Vector2.one,
                        c.IsRed ? new Color(0.8f,0.1f,0.1f) : Color.black);
                    t.raycastTarget = false;
                }
                x += step;
            }
        }

        void RebuildHand()
        {
            if (handRow == null) return;
            int seat = MySeat;
            if (room == null || room.Status != "playing" || seat < 0 || seat >= room.Hands.Count)
            {
                if (handSig != "")
                {
                    handSig = "";
                    for (int i = handRow.transform.childCount - 1; i >= 0; i--)
                        Destroy(handRow.transform.GetChild(i).gameObject);
                }
                return;
            }
            string sig = seat + "|" + room.Turn + "|" + busy + "|" +
                string.Join(",", room.Hands[seat].Select(c => c.Strength.ToString()).ToArray()) +
                "|" + string.Join(",", selected.OrderBy(x => x).Select(x => x.ToString()).ToArray());
            if (sig == handSig && handRow.transform.childCount > 0) return;
            handSig = sig;
            for (int i = handRow.transform.childCount - 1; i >= 0; i--)
                Destroy(handRow.transform.GetChild(i).gameObject);
            var hand = room.Hands[seat].OrderBy(c => c.Strength).ToList();
            bool myTurn = room.Turn == seat;
            // Reference fan: large cards bottom-centre, overlapping.
            // Reserved zones it must never enter: my seat card at
            // x ..0.175 and the PLAY/PASS column at x 0.845..0.985,
            // so the fan is hard-clamped to x 0.200..0.825. Even the
            // rotated outer corners reach only ~0.192 / ~0.833, so
            // no card can slide under a button or the seat card.
            // handRow spans (0,0)-(1,0.27): local x = screen x and
            // local y = screen y / 0.27 (1920x1080 reference).
            const float zoneMinX = 0.200f, zoneMaxX = 0.825f;
            const float cardW = 0.082f;         // 157 px; face art is 280x392
            const float cardH = 0.205f / 0.27f; // 221 px tall on screen
            const float baseY = 0.008f / 0.27f;
            int n = hand.Count;
            if (n == 0) return;
            // 13 cards: step 0.0453 (87 px visible strip per card,
            // rank corner + tap target). Fewer cards spread out to
            // a small gap, always centred in the zone.
            float step = n > 1
                ? Mathf.Min(cardW + 0.004f, (zoneMaxX - zoneMinX - cardW) / (n - 1))
                : 0f;
            float x = (zoneMinX + zoneMaxX - (cardW + (n - 1) * step)) / 2f;
            float mid = (n - 1) / 2f;
            float maxAngle = Mathf.Min(9f, (n - 1) * 0.75f);
            for (int i = 0; i < n; i++)
            {
                var c = hand[i];
                bool sel = selected.Contains(c.Strength);
                float t = mid > 0f ? (i - mid) / mid : 0f; // -1 left .. +1 right
                float arcY = (1f - t * t) * 0.010f / 0.27f; // centre rides higher
                float liftY = sel ? 0.038f / 0.27f : 0f;    // selected pops up 41 px
                float y = baseY + arcY + liftY;
                // Real card face (same deck art as offline); rank text
                // only as a fallback if the sprite is ever missing.
                var face = TienLen.UI.CardView.FaceSprite(c);
                var btn = MakeButton(handRow.transform,
                    face == null ? c.RankText : "",
                    new Vector2(x, y), new Vector2(x + cardW, y + cardH),
                    Color.white,
                    c.IsRed ? new Color(0.80f, 0.10f, 0.10f) : new Color(0.08f, 0.08f, 0.12f), 44);
                var img = btn.GetComponent<Image>();
                if (face != null) { img.sprite = face; img.preserveAspect = true; }
                // State tint: gold wash when selected; only slightly
                // dim when it is not my turn, face stays readable.
                var cols = btn.colors;
                cols.normalColor = sel ? new Color(1f, 0.82f, 0.38f) : Color.white;
                cols.highlightedColor = sel ? new Color(1f, 0.88f, 0.50f) : new Color(1f, 0.97f, 0.88f);
                cols.pressedColor = new Color(0.92f, 0.78f, 0.45f);
                cols.disabledColor = sel ? new Color(0.92f, 0.74f, 0.36f) : new Color(0.86f, 0.86f, 0.86f);
                cols.fadeDuration = 0.05f;
                btn.colors = cols;
                btn.transform.localRotation = Quaternion.Euler(0, 0, -t * maxAngle);
                btn.interactable = myTurn && !busy;
                btn.onClick.AddListener(() =>
                {
                    if (selected.Contains(c.Strength)) selected.Remove(c.Strength);
                    else selected.Add(c.Strength);
                    RefreshUI();
                });
                x += step;
            }
        }

        void BuildUI()
        {
            var canvasGo = new GameObject("OnlineCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 70; // above lobby + account button (60)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); // landscape
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            panel = new GameObject("OnlinePanel");
            panel.transform.SetParent(canvasGo.transform, false);
            Place(panel.transform, Vector2.zero, Vector2.one);
            // Online-room table background (Neang 2026-12-21,
            // 1000002305): full-bleed oval green/gold table artwork,
            // Online ONLY -- offline/lobby/login keep their own bg.
            // No extra felt layer (the old translucent green
            // rounded-rect sat on the artwork as a big green box).
            // Artwork is 1344x756 = 16:9 like the 1920x1080 canvas,
            // so full-screen place with no shift/shade; seats, hand
            // fan and PLAY/PASS draw over it as before.
            var panelBg = panel.AddComponent<Image>();
            panelBg.color = new Color(0.08f, 0.05f, 0.03f, 1f);
            panelBg.raycastTarget = true;
            var bgGo = new GameObject("TableBg");
            bgGo.transform.SetParent(panel.transform, false);
            var bg = bgGo.AddComponent<RawImage>();
            bg.texture = Resources.Load<Texture2D>("Art/online_table_bg")
                ?? Resources.Load<Texture2D>("Art/login_bg");
            bg.color = Color.white; bg.raycastTarget = false;
            Place(bgGo.transform, Vector2.zero, Vector2.one);
            var trim = MakeImage(panel.transform, new Color(0.95f, 0.76f, 0.22f, 0.9f),
                new Vector2(0.02f, 0.965f), new Vector2(0.98f, 0.982f));
            trim.raycastTarget = false;

            var roundedTex = Resources.Load<Texture2D>("Art/login_rounded");
            var rounded = roundedTex == null ? null : Sprite.Create(roundedTex,
                new Rect(0, 0, roundedTex.width, roundedTex.height),
                new Vector2(0.5f, 0.5f), 100f);
            titleText = MakeText(panel.transform, "ONLINE PLAY", 50,
                new Vector2(0.03f, 0.89f), new Vector2(0.73f, 0.965f),
                new Color(0.95f, 0.76f, 0.22f));
            titleText.alignment = TextAnchor.MiddleLeft;
            // Top bar (Neang 2026-12-21): Settings + Exit only.
            // No CLOSE, no LEAVE -- Exit leaves the room and closes.
            settingsBtn = MakePremiumButton(panel.transform, "Settings",
                new Vector2(0.745f, 0.885f), new Vector2(0.862f, 0.962f),
                new Color(0.07f, 0.10f, 0.16f, 0.96f),
                new Color(0.95f, 0.76f, 0.22f), rounded, 32);
            settingsBtn.onClick.AddListener(OnSettings);
            exitBtn = MakePremiumButton(panel.transform, "Exit",
                new Vector2(0.872f, 0.885f), new Vector2(0.985f, 0.962f),
                new Color(0.55f, 0.10f, 0.08f, 0.97f),
                Color.white, rounded, 34);
            exitBtn.onClick.AddListener(OnExit);
            // Small exit-request panel (mid-game Exit): dark pill,
            // gold trim, Khmer "បានស្នើចាកចេញ" label image.
            exitPanel = new GameObject("ExitRequestPanel");
            exitPanel.transform.SetParent(panel.transform, false);
            var exitTrim = exitPanel.AddComponent<Image>();
            exitTrim.sprite = rounded; exitTrim.type = Image.Type.Sliced;
            exitTrim.color = new Color(0.72f, 0.55f, 0.18f, 0.98f);
            exitTrim.raycastTarget = false;
            Place(exitPanel.transform, new Vector2(0.030f, 0.785f), new Vector2(0.330f, 0.872f));
            var exitInner = new GameObject("Inner");
            exitInner.transform.SetParent(exitPanel.transform, false);
            var exitBg = exitInner.AddComponent<Image>();
            exitBg.sprite = rounded; exitBg.type = Image.Type.Sliced;
            exitBg.color = new Color(0.05f, 0.08f, 0.12f, 0.96f);
            exitBg.raycastTarget = false;
            Place(exitInner.transform, new Vector2(0.012f, 0.06f), new Vector2(0.988f, 0.94f));
            var exitLabel = new GameObject("KhLabel");
            exitLabel.transform.SetParent(exitPanel.transform, false);
            var exitImg = exitLabel.AddComponent<RawImage>();
            exitImg.texture = Resources.Load<Texture2D>("Art/exit_request_kh");
            exitImg.raycastTarget = false;
            Place(exitLabel.transform, new Vector2(0.08f, 0.10f), new Vector2(0.92f, 0.90f));
            exitPanel.SetActive(false);

            // Status sits inside the top of the felt, below the top
            // seat card, instead of across the whole top of screen.
            statusText = MakeText(panel.transform, "", 32,
                new Vector2(0.24f, 0.605f), new Vector2(0.76f, 0.655f),
                new Color(1f, 0.85f, 0.4f));
            // 10s turn-timer countdown pill, right of the top seat
            // card (x 0.435..0.565), clear of Settings (x 0.745+).
            // Update() shows/hides it and ticks the seconds down.
            timerPill = MakeImage(panel.transform,
                new Color(0.05f, 0.08f, 0.12f, 0.92f),
                new Vector2(0.585f, 0.785f), new Vector2(0.665f, 0.875f))
                .gameObject;
            timerPill.GetComponent<Image>().raycastTarget = false;
            timerText = MakeText(panel.transform, "10s", 44,
                new Vector2(0.585f, 0.785f), new Vector2(0.665f, 0.875f),
                new Color(0.95f, 0.76f, 0.22f));
            timerPill.SetActive(false);
            timerText.gameObject.SetActive(false);
            // Seat profile cards around the oval table (left / top /
            // right opponents, local player bottom-left). Created at
            // their seat positions; RefreshSeatCards re-seats them
            // relative to the local player on every refresh.
            for (int seat = 0; seat < 4; seat++)
            {
                Vector2 sMin, sMax;
                SeatRect(seat, out sMin, out sMax);
                // Premium gold trim behind the seat profile card.
                var trimGo = new GameObject("SeatTrim" + seat);
                trimGo.transform.SetParent(panel.transform, false);
                seatTrimImg[seat] = trimGo.AddComponent<Image>();
                seatTrimImg[seat].sprite = rounded;
                seatTrimImg[seat].type = Image.Type.Sliced;
                seatTrimImg[seat].color = new Color(0.72f, 0.55f, 0.18f, 0.95f);
                seatTrimImg[seat].raycastTarget = false;
                seatTrims[seat] = trimGo;
                Place(trimGo.transform, sMin - new Vector2(0.0025f, 0.004f),
                    sMax + new Vector2(0.0025f, 0.004f));
                var card = new GameObject("SeatCard" + seat);
                card.transform.SetParent(panel.transform, false);
                seatBg[seat] = card.AddComponent<Image>();
                seatBg[seat].sprite = rounded;
                seatBg[seat].type = Image.Type.Sliced;
                seatBg[seat].color = new Color(0.05f, 0.08f, 0.12f, 0.92f);
                seatBg[seat].raycastTarget = false;
                Place(card.transform, sMin, sMax);
                var avGo = new GameObject("Avatar"); avGo.transform.SetParent(card.transform, false);
                seatAvatar[seat] = avGo.AddComponent<Image>();
                seatAvatar[seat].preserveAspect = true; seatAvatar[seat].raycastTarget = false;
                var flGo = new GameObject("Flag"); flGo.transform.SetParent(card.transform, false);
                seatFlag[seat] = flGo.AddComponent<Image>();
                seatFlag[seat].preserveAspect = true; seatFlag[seat].raycastTarget = false;
                seatName[seat] = MakeText(card.transform, "", 27,
                    Vector2.zero, Vector2.one, new Color(0.95f, 0.85f, 0.45f));
                seatRecord[seat] = MakeText(card.transform, "", 24,
                    Vector2.zero, Vector2.one, Color.white);
                seatCards[seat] = card;
                LayoutSeatCard(seat, seat);
                card.SetActive(false); trimGo.SetActive(false);
            }
            // Spectator panel: top-right under Settings/Exit, clear
            // of the right seat (y 0.38..0.64) and timer pill.
            spectatorPanel = new GameObject("SpectatorPanel");
            spectatorPanel.transform.SetParent(panel.transform, false);
            var specTrim = spectatorPanel.AddComponent<Image>();
            specTrim.sprite = rounded; specTrim.type = Image.Type.Sliced;
            specTrim.color = new Color(0.72f, 0.55f, 0.18f, 0.98f);
            specTrim.raycastTarget = false;
            Place(spectatorPanel.transform, new Vector2(0.688f, 0.668f), new Vector2(0.988f, 0.875f));
            var specInner = new GameObject("Inner");
            specInner.transform.SetParent(spectatorPanel.transform, false);
            var specBg = specInner.AddComponent<Image>();
            specBg.sprite = rounded; specBg.type = Image.Type.Sliced;
            specBg.color = new Color(0.05f, 0.08f, 0.12f, 0.94f);
            specBg.raycastTarget = false;
            Place(specInner.transform, new Vector2(0.008f, 0.03f), new Vector2(0.992f, 0.97f));
            spectatorHeader = MakeText(spectatorPanel.transform, "Spectators", 26,
                new Vector2(0.03f, 0.82f), new Vector2(0.97f, 0.98f),
                new Color(0.95f, 0.76f, 0.22f));
            spectatorHeader.alignment = TextAnchor.MiddleLeft;
            for (int i = 0; i < spectatorChips.Length; i++)
            {
                float top = 0.80f - i * 0.20f;
                var chip = new GameObject("Spectator" + i);
                chip.transform.SetParent(spectatorPanel.transform, false);
                Place(chip.transform, new Vector2(0.03f, top - 0.19f), new Vector2(0.97f, top));
                var avGo = new GameObject("Avatar"); avGo.transform.SetParent(chip.transform, false);
                spectatorAvatar[i] = avGo.AddComponent<Image>();
                spectatorAvatar[i].preserveAspect = true; spectatorAvatar[i].raycastTarget = false;
                Place(avGo.transform, new Vector2(0f, 0.05f), new Vector2(0.16f, 0.95f));
                var flGo = new GameObject("Flag"); flGo.transform.SetParent(chip.transform, false);
                spectatorFlag[i] = flGo.AddComponent<Image>();
                spectatorFlag[i].preserveAspect = true; spectatorFlag[i].raycastTarget = false;
                Place(flGo.transform, new Vector2(0.17f, 0.28f), new Vector2(0.27f, 0.72f));
                spectatorName[i] = MakeText(chip.transform, "", 28,
                    new Vector2(0.29f, 0f), new Vector2(1f, 1f), Color.white);
                spectatorName[i].alignment = TextAnchor.MiddleLeft;
                spectatorChips[i] = chip;
            }
            spectatorPanel.SetActive(false);
            playersText = MakeText(panel.transform, "", 28,
                new Vector2(0.20f, 0.560f), new Vector2(0.80f, 0.605f),
                new Color(0.90f, 0.93f, 1f));
            // Played-cards / turn text in the middle of the felt.
            tableText = MakeText(panel.transform, "", 34,
                new Vector2(0.20f, 0.505f), new Vector2(0.80f, 0.560f), Color.white);
            tableRow = new GameObject("TableRow");
            tableRow.transform.SetParent(panel.transform, false);
            Place(tableRow.transform, new Vector2(0.20f, 0.300f), new Vector2(0.80f, 0.505f));

            // Lobby rows: PLAY NOW (matchmake) over CREATE / code / JOIN
            matchBtn = MakeButton(panel.transform, "PLAY NOW",
                new Vector2(0.30f, 0.40f), new Vector2(0.70f, 0.52f),
                new Color(0.85f, 0.55f, 0.05f), Color.white, 42);
            matchBtn.onClick.AddListener(OnMatchmake);
            createBtn = MakeButton(panel.transform, "CREATE ROOM",
                new Vector2(0.08f, 0.27f), new Vector2(0.34f, 0.37f),
                new Color(0.04f, 0.65f, 0.55f), Color.white, 38);
            createBtn.onClick.AddListener(OnCreate);
            codeInput = MakeInput(panel.transform, "ROOM CODE",
                new Vector2(0.38f, 0.27f), new Vector2(0.60f, 0.37f));
            codeInput.characterLimit = 6;
            joinBtn = MakeButton(panel.transform, "JOIN",
                new Vector2(0.64f, 0.27f), new Vector2(0.92f, 0.37f),
                new Color(0.95f, 0.76f, 0.22f), new Color(0.15f, 0.10f, 0.02f), 38);
            joinBtn.onClick.AddListener(OnJoin);

            // Room row: START (host) only; Exit is top-right.
            startBtn = MakeButton(panel.transform, "START",
                new Vector2(0.39f, 0.38f), new Vector2(0.61f, 0.50f),
                new Color(0.04f, 0.65f, 0.55f), Color.white, 40);
            startBtn.onClick.AddListener(OnStart);

            // Hand fan + PLAY / PASS (reference layout): fan clamped
            // to x 0.200..0.825 in RebuildHand; PLAY (gold) stacked
            // over PASS (dark) bottom-right at x 0.845..0.985,
            // clear of the fan and of the right seat (y 0.42..0.68).
            // handRow is a full-width bottom strip so card anchors
            // read as screen x, y / 0.27 (see RebuildHand).
            handRow = new GameObject("HandRow");
            handRow.transform.SetParent(panel.transform, false);
            Place(handRow.transform, new Vector2(0f, 0f), new Vector2(1f, 0.27f));
            // Beautiful PLAY / PASS (Neang 2026-12-21): glossy gold
            // PLAY with dark Khmer label, dark navy PASS with white
            // Khmer label, both rounded with a gold trim behind.
            playTrim = MakeBtnTrim(panel.transform, rounded,
                new Vector2(0.832f, 0.112f), new Vector2(0.992f, 0.212f),
                new Color(1f, 0.84f, 0.30f, 1f));
            playBtn = MakeButton(panel.transform, "",
                new Vector2(0.838f, 0.118f), new Vector2(0.986f, 0.206f),
                new Color(0.98f, 0.72f, 0.12f), Color.white, 42);
            StyleActionButton(playBtn, new Color(0.98f, 0.72f, 0.12f),
                new Color(0.62f, 0.47f, 0.16f), rounded);
            if (!AddBtnLabel(playBtn, "Art/btn_play_kh"))
                playBtn.GetComponentInChildren<Text>().text = "PLAY";
            playBtn.onClick.AddListener(OnPlay);
            passTrim = MakeBtnTrim(panel.transform, rounded,
                new Vector2(0.832f, 0.010f), new Vector2(0.992f, 0.110f),
                new Color(0.72f, 0.55f, 0.18f, 0.95f));
            passBtn = MakeButton(panel.transform, "",
                new Vector2(0.838f, 0.016f), new Vector2(0.986f, 0.104f),
                new Color(0.08f, 0.13f, 0.22f), Color.white, 42);
            StyleActionButton(passBtn, new Color(0.08f, 0.13f, 0.22f),
                new Color(0.06f, 0.09f, 0.14f), rounded);
            if (!AddBtnLabel(passBtn, "Art/btn_pass_kh"))
                passBtn.GetComponentInChildren<Text>().text = "PASS";
            passBtn.onClick.AddListener(OnPass);

            panel.SetActive(false);
            RefreshUI();
        }

        static bool AddBtnLabel(Button btn, string art)
        {
            var tex = Resources.Load<Texture2D>(art); if (tex == null) return false;
            var go = new GameObject("KhLabel"); go.transform.SetParent(btn.transform, false);
            var img = go.AddComponent<RawImage>(); img.texture = tex; img.raycastTarget = false;
            Place(go.transform, new Vector2(0.10f, 0.05f), new Vector2(0.90f, 0.95f));
            return true;
        }
        // Keep an action button's colour through Button state tints:
        // without this the default ColorBlock greys PLAY gold / PASS
        // dark out whenever the button is disabled.
        static GameObject MakeBtnTrim(Transform parent, Sprite rounded,
            Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject("BtnTrim"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = rounded; img.type = Image.Type.Sliced;
            img.color = c; img.raycastTarget = false;
            Place(go.transform, min, max);
            return go;
        }
        // Dark/red pill with gold trim for the top bar.
        static Button MakePremiumButton(Transform parent, string label,
            Vector2 min, Vector2 max, Color bg, Color textColor,
            Sprite rounded, int fontSize)
        {
            MakeBtnTrim(parent, rounded,
                min - new Vector2(0.0025f, 0.004f),
                max + new Vector2(0.0025f, 0.004f),
                new Color(0.72f, 0.55f, 0.18f, 0.95f));
            var btn = MakeButton(parent, label, min, max, bg, textColor, fontSize);
            StyleActionButton(btn, bg, bg, rounded);
            return btn;
        }
        static void StyleActionButton(Button btn, Color normal, Color disabled,
            Sprite rounded = null)
        {
            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = normal;
                if (rounded != null) { img.sprite = rounded; img.type = Image.Type.Sliced; }
            }
            var cols = btn.colors;
            cols.normalColor = normal;
            cols.highlightedColor = Color.Lerp(normal, Color.white, 0.18f);
            cols.pressedColor = Color.Lerp(normal, Color.black, 0.18f);
            cols.disabledColor = disabled;
            cols.fadeDuration = 0.05f;
            btn.colors = cols;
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
        static Image MakeImage(Transform parent, Color c, Vector2 min, Vector2 max)
        {
            var go = new GameObject("Img"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = c;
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
        static Button MakeButton(Transform parent, string label, Vector2 min, Vector2 max,
            Color c, Color textColor, int fontSize)
        {
            var go = new GameObject("Btn"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = c;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            Place(go.transform, min, max);
            MakeText(go.transform, label, fontSize, Vector2.zero, Vector2.one, textColor);
            return b;
        }
        static InputField MakeInput(Transform parent, string placeholder, Vector2 min, Vector2 max)
        {
            var go = new GameObject("Input_Code"); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = Color.white;
            Place(go.transform, min, max);
            var text = MakeText(go.transform, "", 40, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), Color.black);
            text.alignment = TextAnchor.MiddleCenter; text.fontStyle = FontStyle.Normal;
            var ph = MakeText(go.transform, placeholder, 36, new Vector2(0.04f, 0f), new Vector2(0.96f, 1f),
                new Color(0.5f, 0.5f, 0.5f));
            ph.alignment = TextAnchor.MiddleCenter; ph.fontStyle = FontStyle.Normal;
            var input = go.AddComponent<InputField>();
            input.textComponent = text; input.placeholder = ph;
            input.contentType = InputField.ContentType.Standard;
            input.keyboardType = TouchScreenKeyboardType.Default;
            return input;
        }
    }
}
