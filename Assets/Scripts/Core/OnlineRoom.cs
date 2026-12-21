using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TienLen.Game;

namespace TienLen.Core
{
    // Online play (turn-based) over Firestore REST, no SDK.
    // One document per room: rooms/{code}
    //   host    string  uid of the host
    //   status  string  waiting / playing / finished
    //   players string  "uid:name;uid:name;..."  (bots: uid "bot_1".."bot_3")
    //   turn    int     seat index whose turn it is
    //   version int     bumped on every write; clients re-check it before
    //                   writing so a stale client does not overwrite a move
    //   state   string  hands/table/passes/finished, see EncodeState
    //   updatedAt timestamp
    // Clients poll the room every 2 seconds. The host client also plays
    // the bot seats. On entering a waiting table the host waits
    // 5 seconds for real humans first; only then do bots fill the
    // empty seats (4 humans seated starts at once). A human who
    // joins mid-game is
    // queued and replaces a bot seat at the next game, which the host
    // starts automatically a few seconds after the previous one ends.
    // Matchmaking: deterministic public rooms MM0001, MM0002, ...
    // Tap Online -> join the first room with a free human slot (seat
    // while waiting, otherwise queue to replace a bot next game); if
    // every existing room is full of humans, the next room is created
    // automatically and bots fill it. Friend rooms by code still work.
    // Winner (first
    // empty hand) gets +3,000 coins locally via CoinWallet (which then
    // syncs through FirebaseServer as usual). A finished online game
    // also counts once for rank / daily missions / weekly tournament
    // (Progression.OnGameFinished) for every human seat.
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
            // Seat profiles parallel to Uids: "avatar,wins,losses,CC"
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
            // state = hand0|hand1|hand2|hand3 # table # last # passed # finished # first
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
                return sb.ToString();
            }
            public void ParseState(string state)
            {
                Hands.Clear(); Table = new List<Card>(); LastPlayer = -1;
                Passed.Clear(); Finished.Clear(); FirstTurn = true;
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

        GameObject panel, handRow;
        Text titleText, statusText, playersText, tableText;
        // Seat profile cards (avatar + flag + name + W-L), one per seat.
        readonly GameObject[] seatCards = new GameObject[4];
        readonly Image[] seatAvatar = new Image[4], seatFlag = new Image[4], seatBg = new Image[4];
        readonly Text[] seatName = new Text[4], seatRecord = new Text[4];
        InputField codeInput;
        Button createBtn, joinBtn, startBtn, leaveBtn, playBtn, passBtn, matchBtn;
        bool suppressAutoMatch = false; // after LEAVE, let user pick code/matchmake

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
        string MyProfile()
        {
            int av = Mathf.Clamp(PlayerPrefs.GetInt("tienlen_avatar", 0), 0, 8);
            return AvatarNames[av] + "," + PlayerPrefs.GetInt("tienlen_wins", 0)
                + "," + PlayerPrefs.GetInt("tienlen_losses", 0) + "," + MyCountry();
        }
        static string MyCountry()
        {
            string cc = PlayerPrefs.GetString("tienlen_country", "").Trim().ToUpperInvariant();
            if (cc.Length == 2) return cc;
            try
            {
                string culture = System.Globalization.CultureInfo.CurrentCulture.Name; // e.g. km-KH
                int dash = culture.LastIndexOf('-');
                if (dash >= 0 && culture.Length - dash - 1 == 2)
                    return culture.Substring(dash + 1).ToUpperInvariant();
            }
            catch { }
            string[] byLang = { "US", "KH", "VN", "TH", "LA" };
            return byLang[Mathf.Clamp(Lang.Current, 0, byLang.Length - 1)];
        }
        // Bots get assigned countries + a fixed record so their
        // profile card looks like a real player's.
        static string BotProfile(int botNo)
        {
            string[] countries = { "KH", "VN", "TH", "LA", "ID", "MY", "SG", "PH" };
            int n = Mathf.Abs(botNo);
            return "bot" + (n % 3 + 1) + "," + (90 + n * 47 % 400)
                + "," + (60 + n * 31 % 300) + "," + countries[n % countries.Length];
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
        // Poll only while the panel is open (finished too, so queued
        // humans and the host's next game are picked up). Note: the
        // host client plays the bots, so a host
        // closing the panel pauses bot turns until it is reopened.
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
        public void OnLeave() { if (!busy) StartCoroutine(LeaveCo()); }
        public void OnPlay() { if (!busy) StartCoroutine(PlayCo(MySeat, SelectedCards(), true)); }
        public void OnPass() { if (!busy) StartCoroutine(PassCo(MySeat, true)); }
        public void OnClose() { panel.SetActive(false); suppressAutoMatch = false; }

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
                    SetMessage("Room " + code + " created. Waiting 5 seconds for real players... Share the code: " + code);
                    busy = false; RefreshUI();
                    MaybeDriveRoom(); // 5s human wait, then bots fill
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
                        // No room yet: create the next room, bots fill it.
                        var r2 = new Room { Code = code, Host = MyUid, Status = "waiting", Turn = 0, Version = 1 };
                        r2.Uids.Add(MyUid); r2.Names.Add(MyName()); r2.Profiles.Add(MyProfile()); r2.BuildPlayersRaw();
                        bool created = false;
                        yield return Patch(r2, s2 => created = s2, true);
                        if (!created) continue; // someone created it first: re-read
                        room = r2; selected.Clear();
                        SetMessage("New room " + code + " created. Waiting 5 seconds for real players...");
                        busy = false; RefreshUI();
                        MaybeDriveRoom(); // 5s human wait, then bots fill
                        yield break;
                    }
                    if (r.Uids.Contains(MyUid) || r.QueueUids.Contains(MyUid))
                    {
                        room = r; selected.Clear(); ApplyRoom(r);
                        busy = false; RefreshUI(); MaybeScheduleBot(); MaybeDriveRoom();
                        yield break;
                    }
                    bool hostGone = IsStale(r) || (r.Status == "finished" && r.Finished.Count == 0);
                    if (hostGone) break; // abandoned room: roll to next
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
                    if (r.Status != "waiting" && r.BotSeats() > 0)
                    {
                        // Bot leaves its seat for this human now.
                        if (ReplaceBotSeat(r) < 0) break; // bots all finished: next room
                        bool saved = false;
                        yield return Patch(r, s2 => saved = s2);
                        if (!saved) continue; // raced: re-read same room
                        room = r; selected.Clear(); ApplyRoom(r);
                        SetMessage("Joined room " + code + " - a bot left its seat for you. Your turn when it comes.");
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
                SetMessage("You are in the queue for room " + code + " - you replace a bot at the next game.");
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
                // Bot leaves its seat for this human at once (up to
                // 4 humans, each replaces one bot). Only if every
                // bot already finished do we queue for next game.
                if (r.BotSeats() == 0)
                { SetMessage("Room is full of human players (4)."); busy = false; RefreshUI(); yield break; }
                bool tookSeat = ReplaceBotSeat(r) >= 0;
                if (!tookSeat)
                {
                    if (r.QueueUids.Count >= r.BotSeats())
                    { SetMessage("Room is full of human players (4)."); busy = false; RefreshUI(); yield break; }
                    r.QueueUids.Add(MyUid); r.QueueNames.Add(MyName()); r.QueueProfiles.Add(MyProfile());
                    r.BuildQueueRaw(); r.Version++;
                }
                bool qSaved = false;
                yield return Patch(r, s => qSaved = s);
                if (qSaved)
                {
                    room = r; selected.Clear(); ApplyRoom(r);
                    SetMessage(tookSeat
                        ? "Joined room " + code + " - a bot left its seat for you."
                        : "Joined room " + code + " - next game starts in a few seconds, you replace a bot.");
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

        // A real human joining a running game takes a bot's seat at
        // once (bot leaves, human keeps that seat's hand). Up to
        // 4 humans total: each new human replaces one more bot.
        // Returns seat taken, or -1 if no replaceable bot (all
        // humans, or every bot already finished this game).
        int ReplaceBotSeat(Room r)
        {
            for (int seat = 0; seat < r.Uids.Count; seat++)
            {
                if (!r.IsBot(seat) || r.Finished.Contains(seat)) continue;
                r.Uids[seat] = MyUid; r.Names[seat] = MyName();
                while (r.Profiles.Count <= seat) r.Profiles.Add("");
                r.Profiles[seat] = MyProfile();
                r.BuildPlayersRaw(); r.Version++;
                return seat;
            }
            return -1;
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
            // Bots fill the empty seats up to 4.
            int botNo = 1;
            while (r.Uids.Count < 4)
            {
                r.Uids.Add("bot_" + botNo); r.Names.Add("Bot " + botNo); r.Profiles.Add(BotProfile(botNo)); botNo++;
            }
            r.BuildPlayersRaw();
            r.Hands = Deck.Deal(new System.Random());
            r.Table = new List<Card>(); r.Passed.Clear(); r.Finished.Clear();
            r.FirstTurn = true; r.Status = "playing";
            r.Turn = r.Hands.FindIndex(h => h.Any(c => c.IsThreeOfSpades));
            if (r.Turn < 0) r.Turn = 0;
            r.LastPlayer = r.Turn;
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved) { ApplyRoom(r); SetMessage("Game started - bots fill the empty seats. " + r.Names[r.Turn] + " starts (3 of Spades)."); }
            else SetMessage("Could not start. Try again.");
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        IEnumerator LeaveCo()
        {
            if (room == null) { panel.SetActive(false); yield break; }
            busy = true;
            string code = room.Code;
            yield return FirebaseServer.EnsureFreshToken();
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
                    // Host leaving ends the room for everyone.
                    r.Status = "finished"; r.Version++;
                    bool s1 = false; yield return Patch(r, s => s1 = s);
                }
                else if (seat >= 0 && r.Status == "waiting")
                {
                    r.Uids.RemoveAt(seat); r.Names.RemoveAt(seat);
                    if (seat < r.Profiles.Count) r.Profiles.RemoveAt(seat);
                    r.BuildPlayersRaw(); r.Version++;
                    bool s2 = false; yield return Patch(r, s => s2 = s);
                }
                else if (seat >= 0 && r.Status == "playing")
                {
                    // A bot takes over my seat so the game can continue.
                    r.Uids[seat] = "bot_seat" + seat; // unique, never clashes with bot_1..3
                    r.Names[seat] = Sanitize(r.Names[seat]) + " (Bot)";
                    while (r.Profiles.Count <= seat) r.Profiles.Add("");
                    r.Profiles[seat] = BotProfile(seat + 4);
                    r.BuildPlayersRaw(); r.Version++;
                    bool s3 = false; yield return Patch(r, s => s3 = s);
                }
            }
            room = null; selected.Clear(); suppressAutoMatch = true;
            SetMessage("You left the room. Tap PLAY NOW, create a room, or join with a code.");
            busy = false; RefreshUI();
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
                busy = false; RefreshUI(); MaybeScheduleBot(); yield break;
            }
            foreach (var c in cards)
                r.Hands[seat].RemoveAll(h => h.Strength == c.Strength);
            r.Table = new List<Card>(freshCombo.Cards);
            r.LastPlayer = seat;
            r.FirstTurn = false;
            if (r.Hands[seat].Count == 0)
            {
                r.Finished.Add(seat);
                r.Status = "finished";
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
                if (r.Status == "finished" && seat != MySeat)
                    SetMessage(r.Names[seat] + " wins the game!");
                // if I won, ApplyRoom already showed the +3,000 coins line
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
                if (!r.Passed.Contains(s) && !r.Finished.Contains(s)) return s;
            }
            return -1;
        }

        // Host drives the room so nobody ever waits on an empty table:
        // waiting -> 5s for real humans, then bots fill; finished -> next
        // few seconds with queued humans replacing bot seats.
        void MaybeDriveRoom()
        {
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
                // Wait 5 seconds for real humans to join the table.
                // PollLoop keeps `room` fresh, so 4 humans seated
                // starts immediately; otherwise bots fill the rest.
                float left = delay;
                while (left > 0f)
                {
                    if (room == null || !IsHost || room.Status != "waiting") break;
                    if (room.Uids.Count >= 4) break;
                    SetMessage("Waiting for real players... " +
                        Mathf.CeilToInt(left) + "s (" + room.Uids.Count + "/4)");
                    float step = Mathf.Min(0.5f, left);
                    yield return new WaitForSeconds(step);
                    left -= step;
                }
            }
            else yield return new WaitForSeconds(delay);
            driveScheduled = false;
            if (room == null || busy || !IsHost) yield break;
            if (panel == null || !panel.activeSelf) yield break;
            if (room.Status == "waiting") yield return StartCo();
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
            // Queued humans replace bot seats, in queue order.
            int replaced = 0;
            for (int s = 0; s < r.Uids.Count && r.QueueUids.Count > 0; s++)
            {
                if (!r.IsBot(s)) continue;
                r.Uids[s] = r.QueueUids[0]; r.Names[s] = r.QueueNames[0];
                while (r.Profiles.Count <= s) r.Profiles.Add("");
                r.Profiles[s] = r.QueueProfiles.Count > 0 ? r.QueueProfiles[0] : "";
                r.QueueUids.RemoveAt(0); r.QueueNames.RemoveAt(0);
                if (r.QueueProfiles.Count > 0) r.QueueProfiles.RemoveAt(0);
                replaced++;
            }
            // Any seat still empty (should not happen) gets a bot.
            int botNo = 1;
            while (r.Uids.Count < 4)
            { r.Uids.Add("bot_" + botNo); r.Names.Add("Bot " + botNo); r.Profiles.Add(BotProfile(botNo)); botNo++; }
            r.BuildPlayersRaw(); r.BuildQueueRaw();
            r.Hands = Deck.Deal(new System.Random());
            r.Table = new List<Card>(); r.Passed.Clear(); r.Finished.Clear();
            r.FirstTurn = true; r.Status = "playing";
            r.Turn = r.Hands.FindIndex(h => h.Any(c => c.IsThreeOfSpades));
            if (r.Turn < 0) r.Turn = 0;
            r.LastPlayer = r.Turn;
            r.Version++;
            bool saved = false;
            yield return Patch(r, s => saved = s);
            if (saved)
            {
                selected.Clear(); ApplyRoom(r);
                SetMessage(replaced > 0
                    ? "Next game - " + replaced + " human(s) replaced bot seat(s). " + r.Names[r.Turn] + " starts."
                    : "Next game - bots keep playing until a human joins. " + r.Names[r.Turn] + " starts.");
            }
            busy = false; RefreshUI(); MaybeScheduleBot();
        }

        // ---------------- bots (host client only) ----------------
        void MaybeScheduleBot()
        {
            if (botScheduled || room == null) return;
            if (!IsHost || room.Status != "playing") return;
            if (!room.IsBot(room.Turn)) return;
            botScheduled = true;
            StartCoroutine(BotCo(room.Version));
        }
        IEnumerator BotCo(int versionAtSchedule)
        {
            yield return new WaitForSeconds(1.0f);
            botScheduled = false;
            if (room == null || busy || !IsHost || room.Status != "playing") yield break;
            if (room.Version != versionAtSchedule || !room.IsBot(room.Turn))
            { MaybeScheduleBot(); yield break; }
            int seat = room.Turn;
            if (seat >= room.Hands.Count) yield break;
            Combo target = room.Table.Count > 0 ? HandEvaluator.Evaluate(room.Table) : null;
            Combo play = HandEvaluator.FindLowestBeating(
                room.Hands[seat], target, room.FirstTurn, true);
            if (play != null && play.IsValid)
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
            MaybeScheduleBot(); MaybeDriveRoom();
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

            if (r.Status == "finished")
            {
                if (r.Finished.Count > 0)
                {
                    int winner = r.Finished[0];
                    SetMessage(r.Names[winner] + " wins the game!" +
                               (winner == seat ? "  +3,000 coins" : "") +
                               (r.QueueUids.Count > 0
                                   ? "  Next game in a few seconds - queued human(s) replace bot(s)."
                                   : "  Next game in a few seconds - bots keep playing."));
                    if (seat >= 0) RecordOnce(r, winner == seat);
                    if (winner == seat) AwardOnce(r);
                }
                else SetMessage("Host left - room closed. Tap LEAVE, then create or join a new room.");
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
                SetMessage("Bots are playing - you replace a bot at the next game. Please wait for this game to finish.");
            }
            else if (r.Status == "waiting")
            {
                SetMessage(IsHost
                    ? "Room " + r.Code + " - starting now, bots fill empty seats. Share the code."
                    : "Room " + r.Code + " - game starting, bots fill empty seats.");
            }
            if (IsStale(r) && r.Status != "finished")
                message += "\nRoom looks stale (no move for 10+ min). Host may be offline - LEAVE and make a new room if stuck.";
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

        void AwardOnce(Room r)
        {
            // Guard per room + finishing version so polling never pays twice.
            string key = "tl_online_award_" + r.Code + "_" + StableHash(r.EncodeState());
            if (PlayerPrefs.GetInt(key, 0) == 1) return;
            PlayerPrefs.SetInt(key, 1);
            PlayerPrefs.Save();
            CoinWallet.Add(3000); // FirebaseServer syncs the new balance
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
            leaveBtn.gameObject.SetActive(inRoom);
            playBtn.gameObject.SetActive(playing);
            passBtn.gameObject.SetActive(playing);
            playBtn.interactable = myTurn && !busy;
            passBtn.interactable = myTurn && !busy && room.Table.Count > 0;

            RefreshSeatCards();
            if (!inRoom)
            {
                playersText.text = "";
                tableText.text = "Win a game: +3,000 coins. Bots fill empty seats and play immediately - no waiting.";
            }
            else
            {
                var sb = new StringBuilder();
                if (room.QueueUids.Count > 0)
                    sb.Append("Next game (replace bot): ").Append(string.Join(", ", room.QueueNames.ToArray()));
                if (room.Status == "waiting")
                    sb.Append(sb.Length > 0 ? "   " : "").Append("Players: ")
                      .Append(room.Uids.Count).Append(" / 4");
                playersText.text = sb.ToString();

                if (room.Status == "waiting") tableText.text = "Starting - bots fill the empty seats...";
                else if (room.Status == "finished")
                    tableText.text = room.Finished.Count > 0
                        ? room.Names[room.Finished[0]] + " wins!  Next game starts automatically."
                        : "Room closed.";
                else
                    tableText.text = room.Table.Count == 0
                        ? "Table: empty - " + room.Names[room.Turn] + " leads"
                        : "Table (" + room.Names[room.LastPlayer] + "): " + CardsText(room.Table);
            }
            RebuildHand();
        }

        static Sprite LoadSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex == null ? null : Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        // Every seat shows its profile on the table: avatar picture,
        // name, win/loss history and a small country flag.
        void RefreshSeatCards()
        {
            for (int seat = 0; seat < 4; seat++)
            {
                if (seatCards[seat] == null) continue;
                bool seated = room != null && seat < room.Uids.Count;
                seatCards[seat].SetActive(room != null);
                if (!seated)
                {
                    seatAvatar[seat].sprite = null; seatFlag[seat].sprite = null;
                    seatName[seat].text = "Waiting..."; seatRecord[seat].text = "";
                    seatBg[seat].color = new Color(0.05f, 0.08f, 0.12f, 0.55f);
                    continue;
                }
                string prof = seat < room.Profiles.Count ? room.Profiles[seat] : "";
                if (string.IsNullOrEmpty(prof))
                    prof = room.IsBot(seat) ? BotProfile(seat + 1)
                        : (seat == MySeat ? MyProfile() : "you,0,0,KH");
                var f = prof.Split(',');
                string avatar = f.Length > 0 && f[0] != "" ? f[0] : "you";
                string wins = f.Length > 1 ? f[1] : "0";
                string losses = f.Length > 2 ? f[2] : "0";
                string cc = f.Length > 3 && f[3].Length == 2 ? f[3].ToUpperInvariant() : "KH";
                seatAvatar[seat].sprite = LoadSprite("Avatars/" + avatar);
                seatFlag[seat].sprite = LoadSprite("Flags/flag_" + cc)
                    ?? LoadSprite("Flags/flag_KH");
                string nm = room.Names[seat];
                if (room.Uids[seat] == room.Host) nm += " (Host)";
                if (seat == MySeat) nm += " (You)";
                seatName[seat].text = nm;
                string rec = "W " + wins + " - L " + losses + "  " + cc;
                if (room.Status == "playing" && seat < room.Hands.Count)
                    rec += "  [" + room.Hands[seat].Count + "]";
                if (room.Passed.Contains(seat)) rec += "  PASS";
                if (room.Finished.Contains(seat)) rec += "  WINNER";
                seatRecord[seat].text = rec;
                bool turn = room.Status == "playing" && room.Turn == seat;
                seatBg[seat].color = turn
                    ? new Color(0.45f, 0.32f, 0.04f, 0.95f)   // gold: their turn
                    : new Color(0.05f, 0.08f, 0.12f, 0.88f);
            }
        }

        static string CardsText(List<Card> cards)
        {
            return string.Join("  ", cards.OrderBy(c => c.Strength)
                .Select(c => c.RankText + c.SuitText).ToArray());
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
            float w = 0.068f, gap = 0.004f;
            float total = hand.Count * w + (hand.Count - 1) * gap;
            float x = 0.5f - total / 2f;
            int fanIdx = 0;
            foreach (var card in hand)
            {
                var c = card;
                bool sel = selected.Contains(c.Strength);
                var btn = MakeButton(handRow.transform, c.RankText + "\n" + c.SuitText,
                    new Vector2(x, sel ? 0.18f : 0f), new Vector2(x + w, sel ? 1.18f : 1f),
                    sel ? new Color(0.95f, 0.76f, 0.22f) : Color.white,
                    c.IsRed ? new Color(0.80f, 0.10f, 0.10f) : new Color(0.08f, 0.08f, 0.12f), 40);
                btn.transform.localRotation = Quaternion.Euler(0, 0, (fanIdx - (hand.Count - 1) / 2f) * 2.2f); fanIdx++;
                btn.interactable = myTurn && !busy;
                btn.onClick.AddListener(() =>
                {
                    if (selected.Contains(c.Strength)) selected.Remove(c.Strength);
                    else selected.Add(c.Strength);
                    RefreshUI();
                });
                x += w + gap;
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
            // Premium VIP layers ONLY in this Online room: background
            // RawImage (casino room), green felt table, gold trim, HUD.
            var bg = panel.AddComponent<RawImage>();
            bg.texture = Resources.Load<Texture2D>("Art/login_bg");
            bg.color = Color.white; bg.raycastTarget = true;
            var feltTex = Resources.Load<Texture2D>("Art/login_rounded");
            var felt = new GameObject("PremiumTable"); felt.transform.SetParent(panel.transform, false);
            var feltImg = felt.AddComponent<Image>();
            feltImg.sprite = feltTex == null ? null : Sprite.Create(feltTex, new Rect(0,0,feltTex.width,feltTex.height), new Vector2(0.5f,0.5f), 100f);
            feltImg.type = Image.Type.Sliced;
            feltImg.color = new Color(0.02f, 0.38f, 0.20f, 0.96f); feltImg.raycastTarget = false;
            Place(felt.transform, new Vector2(0.06f, 0.34f), new Vector2(0.94f, 0.86f));
            var trim = MakeImage(panel.transform, new Color(0.95f, 0.76f, 0.22f, 0.9f),
                new Vector2(0.02f, 0.965f), new Vector2(0.98f, 0.982f));
            trim.raycastTarget = false;

            titleText = MakeText(panel.transform, "ONLINE PLAY", 54,
                new Vector2(0.05f, 0.875f), new Vector2(0.85f, 0.96f),
                new Color(0.95f, 0.76f, 0.22f));
            titleText.alignment = TextAnchor.MiddleLeft;
            var closeBtn = MakeButton(panel.transform, "CLOSE",
                new Vector2(0.87f, 0.88f), new Vector2(0.98f, 0.96f),
                new Color(0.32f, 0.34f, 0.42f), Color.white, 34);
            closeBtn.onClick.AddListener(OnClose);

            statusText = MakeText(panel.transform, "", 32,
                new Vector2(0.05f, 0.815f), new Vector2(0.95f, 0.875f),
                new Color(1f, 0.85f, 0.4f));
            // Seat profile cards row across the top of the table.
            for (int seat = 0; seat < 4; seat++)
            {
                float x0 = 0.04f + seat * 0.235f;
                var card = new GameObject("SeatCard" + seat);
                card.transform.SetParent(panel.transform, false);
                seatBg[seat] = card.AddComponent<Image>();
                seatBg[seat].color = new Color(0.05f, 0.08f, 0.12f, 0.88f);
                seatBg[seat].raycastTarget = false;
                Place(card.transform, new Vector2(x0, 0.665f), new Vector2(x0 + 0.225f, 0.81f));
                var avGo = new GameObject("Avatar"); avGo.transform.SetParent(card.transform, false);
                seatAvatar[seat] = avGo.AddComponent<Image>();
                seatAvatar[seat].preserveAspect = true; seatAvatar[seat].raycastTarget = false;
                Place(avGo.transform, new Vector2(0.02f, 0.06f), new Vector2(0.34f, 0.94f));
                var flGo = new GameObject("Flag"); flGo.transform.SetParent(card.transform, false);
                seatFlag[seat] = flGo.AddComponent<Image>();
                seatFlag[seat].preserveAspect = true; seatFlag[seat].raycastTarget = false;
                Place(flGo.transform, new Vector2(0.82f, 0.68f), new Vector2(0.98f, 0.95f));
                seatName[seat] = MakeText(card.transform, "", 30,
                    new Vector2(0.36f, 0.52f), new Vector2(0.82f, 0.97f),
                    new Color(0.95f, 0.85f, 0.45f));
                seatName[seat].alignment = TextAnchor.MiddleLeft;
                seatRecord[seat] = MakeText(card.transform, "", 26,
                    new Vector2(0.36f, 0.05f), new Vector2(0.98f, 0.52f), Color.white);
                seatRecord[seat].alignment = TextAnchor.MiddleLeft;
                seatCards[seat] = card;
            }
            playersText = MakeText(panel.transform, "", 28,
                new Vector2(0.05f, 0.62f), new Vector2(0.95f, 0.665f),
                new Color(0.90f, 0.93f, 1f));
            tableText = MakeText(panel.transform, "", 38,
                new Vector2(0.05f, 0.53f), new Vector2(0.95f, 0.62f), Color.white);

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

            // Room row: START (host) / LEAVE
            startBtn = MakeButton(panel.transform, "START",
                new Vector2(0.30f, 0.38f), new Vector2(0.52f, 0.50f),
                new Color(0.04f, 0.65f, 0.55f), Color.white, 40);
            startBtn.onClick.AddListener(OnStart);
            leaveBtn = MakeButton(panel.transform, "LEAVE",
                new Vector2(0.56f, 0.38f), new Vector2(0.78f, 0.50f),
                new Color(0.75f, 0.22f, 0.18f), Color.white, 40);
            leaveBtn.onClick.AddListener(OnLeave);

            // Hand row + PLAY / PASS
            handRow = new GameObject("HandRow");
            handRow.transform.SetParent(panel.transform, false);
            Place(handRow.transform, new Vector2(0.02f, 0.16f), new Vector2(0.98f, 0.34f));
            playBtn = MakeButton(panel.transform, "PLAY",
                new Vector2(0.34f, 0.03f), new Vector2(0.52f, 0.14f),
                new Color(0.04f, 0.65f, 0.55f), Color.white, 42);
            playBtn.onClick.AddListener(OnPlay);
            passBtn = MakeButton(panel.transform, "PASS",
                new Vector2(0.56f, 0.03f), new Vector2(0.74f, 0.14f),
                new Color(0.55f, 0.30f, 0.85f), Color.white, 42);
            passBtn.onClick.AddListener(OnPass);

            panel.SetActive(false);
            RefreshUI();
        }

        static void Place(Transform t, Vector2 min, Vector2 max)
        {
            var rt = (RectTransform)t;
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
