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
    // Progression overlay: rank (by lifetime tienlen_wins), daily
    // missions, weekly tournament leaderboard. Self-contained: builds
    // its own canvas, no scene setup. English only (legacy Text breaks
    // Khmer subscripts, so no Khmer strings here).
    //
    // Coordinator hooks (call exactly once per finished game / rewarded
    // ad actually watched):
    //   Progression.Open();                 // lobby button
    //   Progression.OnGameFinished(won);    // NOT for draws/practice
    //   Progression.OnGameFinished(false, true); // draw: played only
    //   Progression.OnAdWatched();          // rewarded ad completed
    //   Progression.RankName();             // "Bronze"/"Silver"/...
    //   Progression.RankProgressText();     // "Silver - 12 wins, 18 to Gold"
    //
    // NOTE: this class never increments tienlen_wins (UIManager.
    // ShowGameOver already does that for Tien Len); rank only reads it.
    // Weekly wins live in Firestore tournament/{uid} (NOT users/{uid},
    // which is own-doc only and cannot be queried for a leaderboard).
    // Rules needed: tournament read if signed in, write only own uid.
    public class Progression : MonoBehaviour
    {
        const string ProjectId = "tien-len-5d6eb";
        const string DocsBase = "https://firestore.googleapis.com/v1/projects/" + ProjectId
            + "/databases/(default)/documents/";

        // Daily missions: target / reward.
        const int PlayTarget = 3, PlayReward = 2500;
        const int WinTarget = 1, WinReward = 2500;
        const int AdTarget = 3, AdReward = 5000; // Win 3 games
        // Weekly: honest fixed prize, NOT "top 1 gets 50,000" (that
        // cannot be verified/paid safely from the client).
        static readonly int[] WeekPrizes = { 100000, 50000, 25000 }; // Mon-Sun top 3
        int myWeekPos = 0; // 1..3 from leaderboard, 0 = not top 3 / unknown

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
            p.Refresh();
            p.StartCoroutine(p.SyncTournament());
            p.StartCoroutine(p.FetchLeaderboard());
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

        public static void OnGameFinished(bool won) { OnGameFinished(won, false); }

        public static void OnGameFinished(bool won, bool isDraw)
        {
            EnsureDay(); EnsureWeek();
            PlayerPrefs.SetInt("tl_prog_play", PlayerPrefs.GetInt("tl_prog_play", 0) + 1);
            if (!isDraw) PlayerPrefs.SetInt("tl_rank_points",
                Mathf.Max(0, PlayerPrefs.GetInt("tl_rank_points", 0) + (won ? 10 : -5)));
            if (won && !isDraw)
            {
                PlayerPrefs.SetInt("tl_prog_win", PlayerPrefs.GetInt("tl_prog_win", 0) + 1);
                PlayerPrefs.SetInt("tl_prog_weekWins", PlayerPrefs.GetInt("tl_prog_weekWins", 0) + 1);
                PlayerPrefs.SetInt("tl_prog_weekDirty", 1);
            }
            PlayerPrefs.Save();
            var p = Ensure();
            if (IsOpen) p.Refresh();
            if (won && !isDraw) p.StartCoroutine(p.SyncTournament());
        }

        public static void OnAdWatched()
        {
            EnsureDay();
            PlayerPrefs.SetInt("tl_prog_ad", PlayerPrefs.GetInt("tl_prog_ad", 0) + 1);
            PlayerPrefs.Save();
            if (IsOpen) instance.Refresh();
        }

        // ---------------- daily / weekly state ----------------
        static string TodayId() { return DateTime.Now.ToString("yyyy-MM-dd"); }

        // ISO-8601 week id, e.g. 2026-W51 (local date).
        public static string WeekId() { return WeekIdOf(DateTime.Now); }
        static string WeekIdOf(DateTime d)
        {
            d = d.Date;
            int dow = ((int)d.DayOfWeek + 6) % 7;          // Mon=0 .. Sun=6
            DateTime thu = d.AddDays(3 - dow);              // Thursday of this week
            int week = (thu.DayOfYear - 1) / 7 + 1;
            return thu.Year + "-W" + week.ToString("00");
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
            if (PlayerPrefs.GetString("tl_prog_weekId", "") == wk) return;
            PlayerPrefs.SetString("tl_prog_weekId", wk);
            PlayerPrefs.SetInt("tl_prog_weekWins", 0);
            PlayerPrefs.SetInt("tl_prog_weekDirty", 1); // publish the reset
            PlayerPrefs.Save();
        }

        static int WeekWins { get { return PlayerPrefs.GetInt("tl_prog_weekWins", 0); } }

        // ---------------- claims ----------------
        void ClaimMission(int i)
        {
            EnsureDay();
            string[] countKeys = { "tl_prog_play", "tl_prog_win", "tl_prog_win" };
            string[] claimKeys = { "tl_prog_claim_play", "tl_prog_claim_win", "tl_prog_claim_ad" };
            int[] targets = { PlayTarget, WinTarget, AdTarget };
            int[] rewards = { PlayReward, WinReward, AdReward };
            if (PlayerPrefs.GetInt(claimKeys[i], 0) == 1) return;
            if (PlayerPrefs.GetInt(countKeys[i], 0) < targets[i]) return;
            PlayerPrefs.SetInt(claimKeys[i], 1);
            PlayerPrefs.Save();
            CoinWallet.Add(rewards[i]); // floors at 0, fires OnCoinsChanged
            SetStatus("+" + rewards[i].ToString("N0") + " coins!");
            Refresh();
        }

        void ClaimWeek()
        {
            EnsureWeek();
            if (myWeekPos < 1 || myWeekPos > 3) return;
            if (PlayerPrefs.GetString("tl_prog_weekClaimed", "") == WeekId()) return;
            int prize = WeekPrizes[myWeekPos - 1];
            PlayerPrefs.SetString("tl_prog_weekClaimed", WeekId());
            PlayerPrefs.Save();
            CoinWallet.Add(prize);
            SetStatus("+" + prize.ToString("N0") + " coins!");
            Refresh();
        }

        // ---------------- Firestore tournament/{uid} ----------------
        // Pull-then-push: take max(local, remote) for the same week so a
        // reinstall / second phone does not overwrite a higher count.
        IEnumerator SyncTournament()
        {
            if (syncing) { syncQueued = true; yield break; }
            if (!FirebaseServer.CanSync || string.IsNullOrEmpty(FirebaseServer.Uid)
                || string.IsNullOrEmpty(FirebaseServer.IdToken)) yield break;
            if (Application.internetReachability == NetworkReachability.NotReachable) yield break;
            syncing = true;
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
                        {
                            PlayerPrefs.SetInt("tl_prog_weekWins", (int)remote);
                            PlayerPrefs.Save();
                        }
                    }
                }
                // 404 = first time: fall through and create with PATCH.
            }
            string name = PlayerPrefs.GetString("tienlen_name", "");
            if (string.IsNullOrEmpty(name)) name = EmailPrefix(FirebaseServer.Email);
            string mask = "updateMask.fieldPaths=name&updateMask.fieldPaths=email"
                + "&updateMask.fieldPaths=weekId&updateMask.fieldPaths=weekWins"
                + "&updateMask.fieldPaths=updatedAt";
            string body = "{\"fields\":{"
                + "\"name\":{\"stringValue\":\"" + JsonEsc(name) + "\"},"
                + "\"email\":{\"stringValue\":\"" + JsonEsc(FirebaseServer.Email) + "\"},"
                + "\"weekId\":{\"stringValue\":\"" + WeekId() + "\"},"
                + "\"weekWins\":{\"integerValue\":\"" + WeekWins + "\"},"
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

        // Top players this week. Query orders by weekWins only (a
        // weekId== filter + orderBy would need a composite index);
        // fetch 50 and filter to the current week on the client.
        IEnumerator FetchLeaderboard()
        {
            if (fetching || boardText == null) yield break;
            if (!FirebaseServer.CanSync || string.IsNullOrEmpty(FirebaseServer.IdToken))
            {
                boardText.text = "Login with a verified account\nto see the leaderboard.";
                yield break;
            }
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                boardText.text = "No internet.\nYour wins are saved on this phone.";
                yield break;
            }
            fetching = true;
            boardText.text = "Loading...";
            string body = "{\"structuredQuery\":{\"from\":[{\"collectionId\":\"tournament\"}],"
                + "\"orderBy\":[{\"field\":{\"fieldPath\":\"weekWins\"},\"direction\":\"DESCENDING\"}],"
                + "\"limit\":50}}";
            using (var req = Post(DocsBase + ":runQuery", body, FirebaseServer.IdToken, "POST"))
            {
                yield return req.SendWebRequest();
                fetching = false;
                if (boardText == null) yield break;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    boardText.text = req.responseCode == 403
                        ? "Leaderboard not available yet."
                        : "Could not load leaderboard.\nTap REFRESH to try again.";
                    yield break;
                }
                boardText.text = ParseBoard(req.downloadHandler.text);
                Refresh();
            }
        }

        string ParseBoard(string j)
        {
            var rows = new List<string>();
            myWeekPos = 0;
            string wk = WeekId();
            int pos = 0;
            while (rows.Count < 10)
            {
                int i = j.IndexOf("\"document\"", pos);
                if (i < 0) break;
                int next = j.IndexOf("\"document\"", i + 10);
                string chunk = next < 0 ? j.Substring(i) : j.Substring(i, next - i);
                pos = i + 10;
                if (JsonStrField(chunk, "weekId") != wk) continue; // stale week
                string name = JsonStrField(chunk, "name");
                if (string.IsNullOrEmpty(name)) name = EmailPrefix(JsonStrField(chunk, "email"));
                if (string.IsNullOrEmpty(name)) name = "Player";
                if (name.Length > 18) name = name.Substring(0, 18);
                long wins = JsonIntField(chunk, "weekWins", 0);
                if (JsonStrField(chunk, "email") == FirebaseServer.Email && wins > 0)
                    myWeekPos = rows.Count + 1;
                rows.Add((rows.Count + 1) + ".  " + name + "  -  " + wins + " wins");
            }
            if (rows.Count == 0) return "No wins yet this week.\nWin a game to be first!";
            return string.Join("\n", rows.ToArray());
        }

        static string EmailPrefix(string email)
        {
            if (string.IsNullOrEmpty(email)) return "";
            int at = email.IndexOf('@');
            return at > 0 ? email.Substring(0, at) : email;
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
            int[] rewards = { PlayReward, WinReward, AdReward };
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
                StartCoroutine(SyncTournament());
                StartCoroutine(FetchLeaderboard());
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
            int[] targets = { PlayTarget, WinTarget, AdTarget };
            int[] rewards = { PlayReward, WinReward, AdReward };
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

            weekText.text = "Week " + WeekId() + "  -  Your wins: " + WeekWins;
            bool weekClaimed = PlayerPrefs.GetString("tl_prog_weekClaimed", "") == WeekId();
            bool weekReady = myWeekPos >= 1 && myWeekPos <= 3 && !weekClaimed;
            weekClaimBtn.interactable = weekReady;
            weekClaimText.text = weekClaimed
                ? "WEEKLY PRIZE CLAIMED"
                : (weekReady ? "You are #" + myWeekPos + ": CLAIM +" + WeekPrizes[myWeekPos - 1].ToString("N0")
                    : "Top 3 Mon-Sun: 100K / 50K / 25K");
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
            var rt = (RectTransform)t;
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
        static string JsonStrField(string j, string field)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return "";
            return JsonGet(j.Substring(i), "stringValue");
        }
        static long JsonIntField(string j, string field, long def)
        {
            int i = j.IndexOf("\"" + field + "\""); if (i < 0) return def;
            string v = JsonGet(j.Substring(i), "integerValue");
            long n; return long.TryParse(v, out n) ? n : def;
        }
    }
}
