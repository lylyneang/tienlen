using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using TienLen.Game;

namespace TienLen.Core
{
    // Progression overlay: rank points, daily missions, weekly
    // tournament leaderboard. Self-contained: builds
    // its own canvas, no scene setup. English only (legacy Text breaks
    // Khmer subscripts, so no Khmer strings here).
    //
    // Coordinator hooks (call exactly once per finished game / rewarded
    // ad actually watched):
    //   Progression.Open();                 // lobby button
    //   Progression.OnGameFinished(won);    // NOT for draws/practice
    //   Progression.OnGameFinished(false, true); // draw: played only
    //   Progression.OnGameFinished(won, false, false); // mini-game:
    //        rank + missions count, tournament win does NOT
    //   Progression.OnAdWatched();          // rewarded ad completed
    //   Progression.RankName();             // "Bronze"/"Silver"/...
    //   Progression.RankProgressText();     // "Silver - 12 wins, 18 to Gold"
    //
    // NOTE: this class never increments tienlen_wins (UIManager.
    // ShowGameOver already does that for Tien Len).
    // Rank: win +10, lose -5 (floor 0), draw 0. Bronze <50,
    // Silver 50, Gold 150, Diamond 400 points.
    // Daily missions (Phnom Penh date): play 3 = 2,500,
    // win 1 = 2,500, win 3 = 5,000 coins.
    // Weekly tournament: a cycle ends every Saturday 20:00
    // Asia/Phnom_Penh (UTC+7, no DST). Tien Len wins in the cycle
    // count; at 20:00 the cycle closes and the top 3 claim
    // 100K / 50K / 25K during the following week (claim needs the
    // Firestore leaderboard, so it needs internet + verified login).
    // Weekly wins live in Firestore tournament/{uid} (NOT users/{uid},
    // which is own-doc only and cannot be queried for a leaderboard):
    //   name, uid, weekId (ending Saturday yyyy-MM-dd), weekWins,
    //   (no email in tournament docs; self is matched by uid)
    //   prevWeekId, prevWeekWins (just-ended cycle, kept for claims),
    //   updatedAt.
    // Rules needed: tournament read if signed in, write only own uid.
    public class Progression : MonoBehaviour
    {
        const string ProjectId = "tien-len-5d6eb";
        const string DocsBase = "https://firestore.googleapis.com/v1/projects/" + ProjectId
            + "/databases/(default)/documents/";

        // Daily missions: target / reward.
        const int PlayTarget = 3, PlayReward = 2500;
        const int WinTarget = 1, WinReward = 2500;
        const int Win3Target = 3, Win3Reward = 5000; // Win 3 games
        // Weekly tournament prizes for the top 3 of the ended cycle.
        static readonly int[] WeekPrizes = { 100000, 50000, 25000 };
        int myPrevPos = 0; // 1..3 in last cycle, 0 = not top 3 / unknown
        string lastCycleSeen = "";
        float tickAt = 0f;

        static Progression instance;

        GameObject root;
        Text rankText, coinsText, boardText, weekText, statusText;
        RectTransform rankFill;
        readonly Text[] missionTexts = new Text[3];
        readonly Button[] missionBtns = new Button[3];
        readonly Text[] missionBtnTexts = new Text[3];
        Button weekClaimBtn; Text weekClaimText;
        bool syncing, syncQueued, fetching;

        // ---------------- public API ----------------
        public static void Open()
        {
            var p = Ensure();
            EnsureDay(); EnsureWeek();
            if (p.root == null) p.BuildUI();
            p.root.SetActive(true);
            p.lastCycleSeen = WeekId();
            p.myPrevPos = 0; // claim position is re-read from the board
            p.Refresh();
            p.StartCoroutine(p.SyncThenFetch());
        }

        public static void Close()
        {
            if (instance != null && instance.root != null) instance.root.SetActive(false);
        }

        public static bool IsOpen
        {
            get { return instance != null && instance.root != null && instance.root.activeSelf; }
        }

        public static int LifetimeWins { get { return PlayerPrefs.GetInt("tienlen_wins", 0); } }

        public static int RankPoints { get { return PlayerPrefs.GetInt("tl_rank_points", 0); } }
        public static string RankName()
        {
            int w = RankPoints;
            if (w >= 400) return "Diamond";
            if (w >= 150) return "Gold";
            if (w >= 50) return "Silver";
            return "Bronze";
        }

        public static string RankProgressText()
        {
            int w = RankPoints;
            if (w >= 400) return "Diamond - " + w + " pts (top rank)";
            if (w >= 150) return "Gold - " + w + " pts, " + (400 - w) + " to Diamond";
            if (w >= 50) return "Silver - " + w + " pts, " + (150 - w) + " to Gold";
            return "Bronze - " + w + " pts, " + (50 - w) + " to Silver";
        }

        // 0..1 progress inside the current rank band (for a bar).
        public static float RankProgress01()
        {
            int w = RankPoints;
            if (w >= 400) return 1f;
            if (w >= 150) return (w - 150) / 250f;
            if (w >= 50) return (w - 50) / 100f;
            return w / 50f;
        }

        public static void OnGameFinished(bool won) { OnGameFinished(won, false, true); }
        public static void OnGameFinished(bool won, bool isDraw) { OnGameFinished(won, isDraw, true); }

        // countForTournament: true only for Tien Len (offline + online);
        // mini-game wins still count for rank + daily missions.
        public static void OnGameFinished(bool won, bool isDraw, bool countForTournament)
        {
            EnsureDay(); EnsureWeek();
            PlayerPrefs.SetInt("tl_prog_play", PlayerPrefs.GetInt("tl_prog_play", 0) + 1);
            if (!isDraw) PlayerPrefs.SetInt("tl_rank_points",
                Mathf.Max(0, PlayerPrefs.GetInt("tl_rank_points", 0) + (won ? 10 : -5)));
            if (won && !isDraw)
            {
                PlayerPrefs.SetInt("tl_prog_win", PlayerPrefs.GetInt("tl_prog_win", 0) + 1);
                if (countForTournament)
                {
                    PlayerPrefs.SetInt("tl_prog_weekWins", PlayerPrefs.GetInt("tl_prog_weekWins", 0) + 1);
                    PlayerPrefs.SetInt("tl_prog_weekDirty", 1);
                }
            }
            PlayerPrefs.Save();
            var p = Ensure();
            if (IsOpen) p.Refresh();
            if (won && !isDraw && countForTournament) p.StartCoroutine(p.SyncTournament());
        }

        public static void OnAdWatched()
        {
            EnsureDay();
            PlayerPrefs.SetInt("tl_prog_ad", PlayerPrefs.GetInt("tl_prog_ad", 0) + 1);
            PlayerPrefs.Save();
            if (IsOpen) instance.Refresh();
        }

        // ---------------- daily / weekly state ----------------
        // Asia/Phnom_Penh is UTC+7 all year (no daylight saving), so a
        // fixed offset is exact wherever the phone is.
        static DateTime PhnomPenhNow() { return DateTime.UtcNow.AddHours(7); }
        static string TodayId() { return PhnomPenhNow().ToString("yyyy-MM-dd"); }

        // Tournament cycle id = date (yyyy-MM-dd) of the Saturday whose
        // 20:00 Phnom Penh ends the cycle. Before Sat 20:00 the cycle
        // ends today; from Sat 20:00 a new cycle ends next Saturday.
        public static DateTime NextEventPhnomPenh()
        {
            DateTime now = PhnomPenhNow();
            int add = ((int)DayOfWeek.Saturday - (int)now.DayOfWeek + 7) % 7;
            DateTime sat = now.Date.AddDays(add).AddHours(20);
            if (now >= sat) sat = sat.AddDays(7);
            return sat;
        }
        public static string WeekId() { return NextEventPhnomPenh().ToString("yyyy-MM-dd"); }
        public static string PrevWeekId()
        {
            return NextEventPhnomPenh().AddDays(-7).ToString("yyyy-MM-dd");
        }
        public static string CountdownText()
        {
            TimeSpan left = NextEventPhnomPenh() - PhnomPenhNow();
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            return left.Days + "d " + left.Hours + "h " + left.Minutes + "m";
        }

        static void EnsureDay()
        {
            if (PlayerPrefs.GetString("tl_prog_day", "") == TodayId()) return;
            PlayerPrefs.SetString("tl_prog_day", TodayId());
            PlayerPrefs.SetInt("tl_prog_play", 0);
            PlayerPrefs.SetInt("tl_prog_win", 0);
            PlayerPrefs.SetInt("tl_prog_ad", 0);
            PlayerPrefs.SetInt("tl_prog_claim_play", 0);
            PlayerPrefs.SetInt("tl_prog_claim_win", 0);
            PlayerPrefs.SetInt("tl_prog_claim_ad", 0);
            PlayerPrefs.Save();
        }

        static void EnsureWeek()
        {
            string wk = WeekId();
            string stored = PlayerPrefs.GetString("tl_prog_weekId", "");
            if (stored == wk) return;
            // Cycle rolled (Saturday 20:00 passed). Keep the just-ended
            // cycle's wins for the prize claim; older cycles expire.
            if (stored == PrevWeekId())
            {
                PlayerPrefs.SetString("tl_prog_prevWeekId", stored);
                PlayerPrefs.SetInt("tl_prog_prevWeekWins",
                    PlayerPrefs.GetInt("tl_prog_weekWins", 0));
            }
            else if (stored != "")
            {
                PlayerPrefs.SetString("tl_prog_prevWeekId", PrevWeekId());
                PlayerPrefs.SetInt("tl_prog_prevWeekWins", 0);
            }
            PlayerPrefs.SetString("tl_prog_weekId", wk);
            PlayerPrefs.SetInt("tl_prog_weekWins", 0);
            PlayerPrefs.SetInt("tl_prog_weekDirty", 1); // publish the reset
            PlayerPrefs.Save();
            if (instance != null) instance.myPrevPos = 0; // re-check board
        }

        static int WeekWins { get { return PlayerPrefs.GetInt("tl_prog_weekWins", 0); } }
        static string PrevIdStored { get { return PlayerPrefs.GetString("tl_prog_prevWeekId", ""); } }
        static int PrevWins { get { return PlayerPrefs.GetInt("tl_prog_prevWeekWins", 0); } }

        // ---------------- claims ----------------
        void ClaimMission(int i)
        {
            EnsureDay();
            string[] countKeys = { "tl_prog_play", "tl_prog_win", "tl_prog_win" };
            string[] claimKeys = { "tl_prog_claim_play", "tl_prog_claim_win", "tl_prog_claim_ad" };
            int[] targets = { PlayTarget, WinTarget, Win3Target };
            int[] rewards = { PlayReward, WinReward, Win3Reward };
            if (PlayerPrefs.GetInt(claimKeys[i], 0) == 1) return;
            if (PlayerPrefs.GetInt(countKeys[i], 0) < targets[i]) return;
            PlayerPrefs.SetInt(claimKeys[i], 1);
            PlayerPrefs.Save();
            CoinWallet.Add(rewards[i]); // floors at 0, fires OnCoinsChanged
            SetStatus("+" + rewards[i].ToString("N0") + " coins!");
            Refresh();
        }

        // Prize for the cycle that ended last Saturday 20:00. Position
        // comes from the Firestore leaderboard (FetchLeaderboard sets
        // myPrevPos); claimable all week, once per cycle.
        void ClaimWeek()
        {
            EnsureWeek();
            if (myPrevPos < 1 || myPrevPos > 3) return;
            if (PlayerPrefs.GetString("tl_prog_weekClaimed", "") == PrevWeekId()) return;
            int prize = WeekPrizes[myPrevPos - 1];
            PlayerPrefs.SetString("tl_prog_weekClaimed", PrevWeekId());
            PlayerPrefs.Save();
            CoinWallet.Add(prize);
            SetStatus("+" + prize.ToString("N0") + " coins!");
            Refresh();
        }

        // Sync first (publishes uid + prev-cycle fields, purges any old
        // email field), then read the leaderboard, so the claim
        // position match by uid sees this player's own doc.
        IEnumerator SyncThenFetch()
        {
            yield return SyncTournament();
            yield return FetchLeaderboard();
        }

        // ---------------- Firestore tournament/{uid} ----------------
        // Pull-then-push: take max(local, remote) for the same week so a
        // reinstall / second phone does not overwrite a higher count.
        IEnumerator SyncTournament()
        {
            if (syncing) { syncQueued = true; yield break; }
            if (Application.internetReachability == NetworkReachability.NotReachable) yield break;
            syncing = true; // before any yield, so calls cannot race
            yield return FirebaseServer.EnsureFreshToken();
            if (!FirebaseServer.CanSync || string.IsNullOrEmpty(FirebaseServer.Uid)
                || string.IsNullOrEmpty(FirebaseServer.IdToken))
            { syncing = false; yield break; }
            EnsureWeek();
            string uid = FirebaseServer.Uid, token = FirebaseServer.IdToken;
            using (var req = UnityWebRequest.Get(DocsBase + "tournament/" + uid))
            {
                req.SetRequestHeader("Authorization", "Bearer " + token);
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    string j = req.downloadHandler.text;
                    if (JsonStrField(j, "weekId") == WeekId())
                    {
                        long remote = JsonIntField(j, "weekWins", 0);
                        if (remote > WeekWins)
                            PlayerPrefs.SetInt("tl_prog_weekWins", (int)remote);
                    }
                    // Just-ended cycle, from a doc not yet rolled over
                    // (weekId == prev) or already rolled (prevWeekId).
                    long prevRemote = -1;
                    if (JsonStrField(j, "weekId") == PrevWeekId())
                        prevRemote = JsonIntField(j, "weekWins", 0);
                    if (JsonStrField(j, "prevWeekId") == PrevWeekId())
                        prevRemote = Math.Max(prevRemote, JsonIntField(j, "prevWeekWins", 0));
                    if (prevRemote >= 0)
                    {
                        PlayerPrefs.SetString("tl_prog_prevWeekId", PrevWeekId());
                        if (prevRemote > PrevWins)
                            PlayerPrefs.SetInt("tl_prog_prevWeekWins", (int)prevRemote);
                    }
                    PlayerPrefs.Save();
                }
                // 404 = first time: fall through and create with PATCH.
            }
            string name = PlayerPrefs.GetString("tienlen_name", "").Trim();
            if (string.IsNullOrEmpty(name)) name = "Player";
            // email is in the mask but not the body: PATCH deletes the
            // field from docs written by older builds.
            string mask = "updateMask.fieldPaths=name&updateMask.fieldPaths=uid&updateMask.fieldPaths=email"
                + "&updateMask.fieldPaths=weekId&updateMask.fieldPaths=weekWins"
                + "&updateMask.fieldPaths=prevWeekId&updateMask.fieldPaths=prevWeekWins"
                + "&updateMask.fieldPaths=updatedAt";
            string body = "{\"fields\":{"
                + "\"name\":{\"stringValue\":\"" + JsonEsc(name) + "\"},"
                + "\"uid\":{\"stringValue\":\"" + JsonEsc(uid) + "\"},"
                + "\"weekId\":{\"stringValue\":\"" + WeekId() + "\"},"
                + "\"weekWins\":{\"integerValue\":\"" + WeekWins + "\"},"
                + "\"prevWeekId\":{\"stringValue\":\"" + JsonEsc(PrevIdStored) + "\"},"
                + "\"prevWeekWins\":{\"integerValue\":\"" + PrevWins + "\"},"
                + "\"updatedAt\":{\"timestampValue\":\""
                + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + "\"}}}";
            using (var req = Post(DocsBase + "tournament/" + uid + "?" + mask, body, token, "PATCH"))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    PlayerPrefs.SetInt("tl_prog_weekDirty", 0);
                    PlayerPrefs.Save();
                }
                // On failure weekDirty stays 1; retried on next win/Open.
            }
            syncing = false;
            if (IsOpen) Refresh();
            if (syncQueued) { syncQueued = false; yield return SyncTournament(); }
        }

        // Leaderboard (current cycle) + my position in the just-ended
        // cycle (for the prize claim). Queries order by one field only
        // (a weekId== filter + orderBy would need a composite index);
        // fetch 50 and filter to the cycle on the client.
        class BoardRow { public string Uid = "", Name = ""; public long Wins; }

        IEnumerator FetchLeaderboard()
        {
            if (fetching || boardText == null) yield break;
            if (!FirebaseServer.CanSync || string.IsNullOrEmpty(FirebaseServer.IdToken))
            {
                myPrevPos = 0;
                boardText.text = "Login to see the leaderboard.";
                Refresh();
                yield break;
            }
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                myPrevPos = 0;
                boardText.text = "No internet.\nYour wins are saved on this phone.";
                Refresh();
                yield break;
            }
            fetching = true;
            boardText.text = "Loading...";
            yield return FirebaseServer.EnsureFreshToken();
            if (boardText == null) { fetching = false; yield break; }
            if (string.IsNullOrEmpty(FirebaseServer.IdToken))
            {
                fetching = false; myPrevPos = 0;
                boardText.text = "Login to see the leaderboard.";
                Refresh();
                yield break;
            }
            string json = null; long code = 0;
            yield return RunQuery("weekWins", (j, c) => { json = j; code = c; });
            if (boardText == null) { fetching = false; yield break; }
            if (json == null)
            {
                fetching = false; myPrevPos = 0;
                boardText.text = code == 403
                    ? "Leaderboard not available yet."
                    : "Could not load leaderboard.\nTap REFRESH to try again.";
                Refresh();
                yield break;
            }
            boardText.text = FormatBoard(CurrentRows(json));
            // Ended cycle: players who already rolled over carry it in
            // prevWeekWins; players who have not opened the game since
            // Saturday 20:00 still carry it in weekWins/weekId. Merge
            // both queries, de-duplicated by uid (keep the higher).
            string prevJson = null; long prevCode = 0;
            yield return RunQuery("prevWeekWins", (j, c) => { prevJson = j; prevCode = c; });
            fetching = false;
            if (boardText == null) yield break;
            myPrevPos = PrevPosition(json, prevJson);
            Refresh();
        }

        IEnumerator RunQuery(string orderField, Action<string, long> done)
        {
            string body = "{\"structuredQuery\":{\"from\":[{\"collectionId\":\"tournament\"}],"
                + "\"orderBy\":[{\"field\":{\"fieldPath\":\"" + orderField + "\"},\"direction\":\"DESCENDING\"}],"
                + "\"limit\":50}}";
            using (var req = Post(DocsBase + ":runQuery", body, FirebaseServer.IdToken, "POST"))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    done(req.downloadHandler.text, req.responseCode);
                else done(null, req.responseCode);
            }
        }

        // Split a runQuery response into per-document chunks.
        static List<string> DocChunks(string j)
        {
            var chunks = new List<string>();
            if (string.IsNullOrEmpty(j)) return chunks;
            int pos = 0;
            while (true)
            {
                int i = j.IndexOf("\"document\"", pos);
                if (i < 0) break;
                int next = j.IndexOf("\"document\"", i + 10);
                chunks.Add(next < 0 ? j.Substring(i) : j.Substring(i, next - i));
                pos = i + 10;
            }
            return chunks;
        }

        static BoardRow RowOf(string chunk, long wins)
        {
            // fields.name (JsonStrField reads inside "fields", so the
            // document resource name is never shown). No email fallback.
            string name = JsonStrField(chunk, "name");
            if (string.IsNullOrEmpty(name)) name = "Player";
            if (name.Length > 18) name = name.Substring(0, 18);
            return new BoardRow { Uid = JsonStrField(chunk, "uid"), Name = name, Wins = wins };
        }

        List<BoardRow> CurrentRows(string j)
        {
            var rows = new List<BoardRow>();
            foreach (string chunk in DocChunks(j))
            {
                if (JsonStrField(chunk, "weekId") != WeekId()) continue;
                rows.Add(RowOf(chunk, JsonIntField(chunk, "weekWins", 0)));
            }
            rows.Sort((a, b) => b.Wins.CompareTo(a.Wins));
            return rows;
        }

        string FormatBoard(List<BoardRow> rows)
        {
            if (rows.Count == 0) return "No wins yet this week.\nWin a Tien Len game to be first!";
            var lines = new List<string>();
            for (int i = 0; i < rows.Count && i < 10; i++)
                lines.Add((i + 1) + ".  " + rows[i].Name + "  -  " + rows[i].Wins + " wins");
            return string.Join("\n", lines.ToArray());
        }

        int PrevPosition(string weekJson, string prevJson)
        {
            string prev = PrevWeekId();
            var byUid = new Dictionary<string, BoardRow>();
            foreach (string chunk in DocChunks(weekJson))
            {
                if (JsonStrField(chunk, "weekId") != prev) continue;
                MergeRow(byUid, RowOf(chunk, JsonIntField(chunk, "weekWins", 0)));
            }
            foreach (string chunk in DocChunks(prevJson))
            {
                if (JsonStrField(chunk, "prevWeekId") != prev) continue;
                MergeRow(byUid, RowOf(chunk, JsonIntField(chunk, "prevWeekWins", 0)));
            }
            var rows = new List<BoardRow>(byUid.Values);
            rows.RemoveAll(r => r.Wins <= 0);
            rows.Sort((a, b) => b.Wins != a.Wins
                ? b.Wins.CompareTo(a.Wins) : string.Compare(a.Uid, b.Uid));
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Uid != "" && rows[i].Uid == FirebaseServer.Uid)
                    return i < 3 ? i + 1 : 0;
            return 0;
        }

        static void MergeRow(Dictionary<string, BoardRow> byUid, BoardRow row)
        {
            // Legacy docs without uid cannot be matched safely; they are
            // left out of the claim ranking (see client limits note).
            if (string.IsNullOrEmpty(row.Uid)) return;
            BoardRow old;
            if (!byUid.TryGetValue(row.Uid, out old) || row.Wins > old.Wins)
                byUid[row.Uid] = row;
        }

        // ---------------- UI (landscape 1920x1080, navy + gold) ----------------
        static Progression Ensure()
        {
            if (instance != null) return instance;
            var go = new GameObject("Progression");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Progression>();
            return instance;
        }

        void BuildUI()
        {
            var canvasGo = new GameObject("ProgressionCanvas");
            DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 70; // above account canvas (60)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                DontDestroyOnLoad(es);
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }
            var rounded = Art("login_rounded");
            Color navy = new Color(0.07f, 0.10f, 0.20f, 0.98f);
            Color gold = new Color(0.95f, 0.76f, 0.22f);
            Color light = new Color(0.88f, 0.90f, 0.96f);

            root = new GameObject("ProgressionPanel");
            root.transform.SetParent(canvasGo.transform, false);
            var dim = root.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.65f); dim.raycastTarget = true;
            Place(root.transform, Vector2.zero, Vector2.one);

            var panel = MakeImage(root.transform, rounded, navy,
                new Vector2(0.13f, 0.06f), new Vector2(0.87f, 0.94f));
            panel.raycastTarget = true;
            Transform P = panel.transform;
            var trim = MakeImage(P, rounded, gold, new Vector2(0.02f, 0.975f), new Vector2(0.98f, 0.99f));
            trim.raycastTarget = false;

            MakeText(P, "PROGRESSION", 44, new Vector2(0.03f, 0.90f), new Vector2(0.80f, 0.97f), gold)
                .alignment = TextAnchor.MiddleLeft;
            var close = MakeButton(P, "X", new Vector2(0.915f, 0.895f), new Vector2(0.975f, 0.97f),
                new Color(0.75f, 0.22f, 0.18f), rounded, Color.white);
            close.onClick.AddListener(Close);

            rankText = MakeText(P, "", 34, new Vector2(0.03f, 0.835f), new Vector2(0.62f, 0.90f), light);
            rankText.alignment = TextAnchor.MiddleLeft;
            coinsText = MakeText(P, "", 34, new Vector2(0.62f, 0.835f), new Vector2(0.97f, 0.90f), gold);
            coinsText.alignment = TextAnchor.MiddleRight;
            var barBg = MakeImage(P, rounded, new Color(0.16f, 0.20f, 0.34f),
                new Vector2(0.03f, 0.805f), new Vector2(0.97f, 0.83f));
            barBg.raycastTarget = false;
            var fill = MakeImage(barBg.transform, rounded, gold, Vector2.zero, new Vector2(0f, 1f));
            fill.raycastTarget = false;
            rankFill = (RectTransform)fill.transform;

            // Left: daily missions.
            MakeText(P, "DAILY MISSIONS", 32, new Vector2(0.03f, 0.725f), new Vector2(0.48f, 0.79f), gold)
                .alignment = TextAnchor.MiddleLeft;
            string[] labels = { "Play 3 games", "Win 1 game", "Win 3 games" };
            int[] rewards = { PlayReward, WinReward, Win3Reward };
            for (int i = 0; i < 3; i++)
            {
                float top = 0.715f - i * 0.155f;
                var row = MakeImage(P, rounded, new Color(0.11f, 0.15f, 0.28f),
                    new Vector2(0.03f, top - 0.135f), new Vector2(0.48f, top));
                row.raycastTarget = false;
                missionTexts[i] = MakeText(row.transform,
                    labels[i] + "   +" + rewards[i].ToString("N0"),
                    30, new Vector2(0.04f, 0.08f), new Vector2(0.66f, 0.92f), light);
                missionTexts[i].alignment = TextAnchor.MiddleLeft;
                int idx = i;
                missionBtns[i] = MakeButton(row.transform, "CLAIM",
                    new Vector2(0.68f, 0.14f), new Vector2(0.96f, 0.86f),
                    gold, rounded, new Color(0.15f, 0.10f, 0.02f));
                missionBtnTexts[i] = missionBtns[i].GetComponentInChildren<Text>();
                missionBtns[i].onClick.AddListener(() => ClaimMission(idx));
            }
            MakeText(P, "Missions reset every day.", 24,
                new Vector2(0.03f, 0.16f), new Vector2(0.48f, 0.22f),
                new Color(0.70f, 0.75f, 0.88f)).alignment = TextAnchor.MiddleLeft;

            // Right: weekly tournament.
            MakeText(P, "WEEKLY TOURNAMENT", 32, new Vector2(0.52f, 0.725f), new Vector2(0.84f, 0.79f), gold)
                .alignment = TextAnchor.MiddleLeft;
            var refreshBtn = MakeButton(P, "REFRESH", new Vector2(0.85f, 0.72f), new Vector2(0.97f, 0.79f),
                new Color(0.10f, 0.35f, 0.55f), rounded, Color.white);
            refreshBtn.GetComponentInChildren<Text>().fontSize = 24;
            refreshBtn.onClick.AddListener(() =>
            {
                myPrevPos = 0;
                StartCoroutine(SyncThenFetch());
            });
            weekText = MakeText(P, "", 28, new Vector2(0.52f, 0.645f), new Vector2(0.97f, 0.72f), light);
            weekText.alignment = TextAnchor.MiddleLeft;
            var boardBg = MakeImage(P, rounded, new Color(0.11f, 0.15f, 0.28f),
                new Vector2(0.52f, 0.255f), new Vector2(0.97f, 0.64f));
            boardBg.raycastTarget = false;
            boardText = MakeText(boardBg.transform, "", 28,
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.96f), light);
            boardText.alignment = TextAnchor.UpperLeft;
            weekClaimBtn = MakeButton(P, "CLAIM", new Vector2(0.52f, 0.16f), new Vector2(0.97f, 0.24f),
                gold, rounded, new Color(0.15f, 0.10f, 0.02f));
            weekClaimText = weekClaimBtn.GetComponentInChildren<Text>();
            weekClaimText.fontSize = 27;
            weekClaimBtn.onClick.AddListener(ClaimWeek);

            statusText = MakeText(P, "", 28, new Vector2(0.03f, 0.045f), new Vector2(0.97f, 0.13f),
                new Color(1f, 0.85f, 0.4f));
            var close2 = MakeButton(P, "CLOSE", new Vector2(0.40f, 0.045f), new Vector2(0.60f, 0.125f),
                new Color(0.32f, 0.34f, 0.42f), rounded, Color.white);
            // Status sits behind the CLOSE button area; keep text clear of it.
            statusText.alignment = TextAnchor.MiddleLeft;
            Place(statusText.transform, new Vector2(0.03f, 0.045f), new Vector2(0.39f, 0.125f));
            close2.onClick.AddListener(Close);
        }

        void Update()
        {
            if (!IsOpen || Time.time < tickAt) return;
            tickAt = Time.time + 1f;
            if (lastCycleSeen != WeekId())
            {
                // Saturday 20:00 passed while looking at the panel.
                lastCycleSeen = WeekId();
                EnsureWeek();
                myPrevPos = 0;
                StartCoroutine(SyncThenFetch());
            }
            Refresh(); // countdown + mission states stay live
        }

        void Refresh()
        {
            if (root == null) return;
            EnsureDay(); EnsureWeek();
            rankText.text = "Rank: " + RankProgressText();
            coinsText.text = "Coins: " + CoinWallet.Balance.ToString("N0");
            rankFill.anchorMax = new Vector2(Mathf.Clamp01(RankProgress01()), 1f);
            rankFill.offsetMin = Vector2.zero; rankFill.offsetMax = Vector2.zero;

            string[] labels = { "Play 3 games", "Win 1 game", "Win 3 games" };
            string[] countKeys = { "tl_prog_play", "tl_prog_win", "tl_prog_win" };
            string[] claimKeys = { "tl_prog_claim_play", "tl_prog_claim_win", "tl_prog_claim_ad" };
            int[] targets = { PlayTarget, WinTarget, Win3Target };
            int[] rewards = { PlayReward, WinReward, Win3Reward };
            for (int i = 0; i < 3; i++)
            {
                int done = Mathf.Min(PlayerPrefs.GetInt(countKeys[i], 0), targets[i]);
                bool claimed = PlayerPrefs.GetInt(claimKeys[i], 0) == 1;
                bool ready = done >= targets[i] && !claimed;
                missionTexts[i].text = labels[i] + "  " + done + "/" + targets[i]
                    + "\n+" + rewards[i].ToString("N0") + " coins";
                missionBtns[i].interactable = ready;
                missionBtnTexts[i].text = claimed ? "DONE" : (ready ? "CLAIM" : done + "/" + targets[i]);
                missionBtns[i].GetComponent<Image>().color = claimed
                    ? new Color(0.20f, 0.55f, 0.30f)
                    : (ready ? new Color(0.95f, 0.76f, 0.22f) : new Color(0.32f, 0.34f, 0.42f));
                missionBtnTexts[i].color = ready
                    ? new Color(0.15f, 0.10f, 0.02f) : Color.white;
            }

            weekText.text = "Ends Saturday 20:00 (Phnom Penh) in " + CountdownText()
                + "\nYour wins this week: " + WeekWins;
            bool weekClaimed = PlayerPrefs.GetString("tl_prog_weekClaimed", "") == PrevWeekId();
            bool weekReady = myPrevPos >= 1 && myPrevPos <= 3 && !weekClaimed;
            weekClaimBtn.interactable = weekReady;
            weekClaimText.text = weekClaimed
                ? "LAST WEEK PRIZE CLAIMED"
                : (weekReady ? "Last week #" + myPrevPos + ": CLAIM +" + WeekPrizes[myPrevPos - 1].ToString("N0")
                    : "Top 3: 100K / 50K / 25K - claim after Sat 20:00");
            weekClaimBtn.GetComponent<Image>().color = weekClaimed
                ? new Color(0.20f, 0.55f, 0.30f)
                : (weekReady ? new Color(0.95f, 0.76f, 0.22f) : new Color(0.32f, 0.34f, 0.42f));
            weekClaimText.color = weekReady ? new Color(0.15f, 0.10f, 0.02f) : Color.white;
        }

        void SetStatus(string s) { if (statusText != null) statusText.text = s; }

        // ---------------- helpers (same style as FirebaseServer) ----------------
        static Sprite Art(string name)
        {
            var tex = Resources.Load<Texture2D>("Art/" + name);
            return tex == null ? null : Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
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
            t.text = s; t.fontSize = size; t.color = c;
            t.alignment = TextAnchor.MiddleCenter;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false; Place(go.transform, min, max);
            return t;
        }
        static Button MakeButton(Transform parent, string label, Vector2 min, Vector2 max,
            Color c, Sprite rounded, Color textColor)
        {
            var go = new GameObject("Btn_" + label); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = rounded; img.color = c;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            Place(go.transform, min, max);
            MakeText(go.transform, label, 32, Vector2.zero, Vector2.one, textColor);
            return b;
        }
        static UnityWebRequest Post(string url, string body, string bearer, string method)
        {
            var req = new UnityWebRequest(url, method);
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrEmpty(bearer))
                req.SetRequestHeader("Authorization", "Bearer " + bearer);
            req.timeout = 15;
            return req;
        }
        static string JsonEsc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\n", "\\n").Replace("\r", "\\r");
        }
        static string JsonGet(string j, string key)
        {
            string pat = "\"" + key + "\""; int i = j.IndexOf(pat); if (i < 0) return "";
            i = j.IndexOf(':', i + pat.Length); if (i < 0) return "";
            i = j.IndexOf('"', i); if (i < 0) return "";
            // Walk to the closing quote, honouring \" escapes.
            var sb = new StringBuilder();
            for (int k = i + 1; k < j.Length; k++)
            {
                char ch = j[k];
                if (ch == '\\' && k + 1 < j.Length) { sb.Append(j[k + 1]); k++; continue; }
                if (ch == '"') break;
                sb.Append(ch);
            }
            return sb.ToString();
        }
        // Field reads start inside "fields": the document resource
        // name ("name": "projects/.../documents/tournament/<uid>")
        // comes first and must not be mistaken for fields.name
        // (that bug showed the first string field - the email).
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
    }
}
