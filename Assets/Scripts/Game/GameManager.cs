using System; using System.Collections; using System.Collections.Generic; using System.Linq;
using UnityEngine; using TienLen.Core; using TienLen.UI; using TienLen.Monetization;
namespace TienLen.Game
{
    public class GameManager : MonoBehaviour
    {
        // Room stakes, chosen in the menu (UIManager calls SetRoom):
        //   Fun 1,000/3,000  Pro 10,000/30,000  VIP 50,000/150,000
        //   ELITE 200,000/600,000  LEGEND 1,000,000/3,000,000 (win = 3x entry)
        public static int EntryFee = 1000;
        public static int WinReward = 3000;
        public static string RoomName = "Fun";
        public static void SetRoom(string roomName, int fee, int reward) { RoomName = roomName; EntryFee = fee; WinReward = reward; }
        public List<Player> Players = new List<Player>();
        public readonly HashSet<int> SeenCards = new HashSet<int>(); // Strength of every card played this game (public info)
        public int CurrentPlayerIndex;
        public Combo TableCombo;                 // combo to beat, null = free lead
        public int LastPlayerWhoPlayed = -1;
        public int PassCount;
        public bool IsFirstTurnOfFirstGame = true;
        public bool GameOver;
        public UIManager UI;
        private readonly System.Random rng = new System.Random();
        private bool waitingForHuman;

        public Player Human { get { return Players.Count > 0 ? Players[0] : null; } }
        public Player Current { get { return Players[CurrentPlayerIndex]; } }
        public bool WaitingForHuman { get { return waitingForHuman; } }
        public bool MustPlayThreeNow() { return MustPlayThree(); }

        public void StartNewGame()
        {
            Players.Clear();
            string savedName = PlayerPrefs.GetString("tienlen_name", "").Trim();
            Players.Add(new HumanPlayer(savedName == "" ? "You" : savedName));
            Players.Add(new AIPlayer("Bot 1")); Players.Add(new AIPlayer("Bot 2")); Players.Add(new AIPlayer("Bot 3"));
            var hands = Deck.Deal(rng);
            for (int i = 0; i < 4; i++) Players[i].Hand = hands[i];
            TableCombo = null; PassCount = 0; GameOver = false; waitingForHuman = false; SeenCards.Clear();

            // Instant win check
            for (int i = 0; i < 4; i++)
                if (HandEvaluator.HasInstantWin(Players[i].Hand)) { FinishGame(i, instant: true); return; }

            // Player holding 3 of Spades starts. On the first turn of the first game, 3 of Spades MUST be played.
            CurrentPlayerIndex = Players.FindIndex(p => p.Hand.Any(c => c.IsThreeOfSpades));
            LastPlayerWhoPlayed = CurrentPlayerIndex;
            SoundManager.Deal();
            UI.ShowMessage(Players[CurrentPlayerIndex].Name + " starts (has the 3 of Spades)");
            UI.RefreshAll();
            AdvanceTurn();
        }

        bool MustPlayThree() { return IsFirstTurnOfFirstGame && TableCombo == null && PassCount == 0 && LastPlayerWhoPlayed == CurrentPlayerIndex; }

        void AdvanceTurn()
        {
            if (GameOver) return;
            UI.RefreshAll();
            if (Current.IsHuman) { waitingForHuman = true; UI.SetHumanTurn(true, MustPlayThree()); }
            else StartCoroutine(AITurn());
        }

        IEnumerator AITurn()
        {
            yield return new WaitForSeconds(0.8f);
            if (GameOver) yield break;
            var ai = Current as AIPlayer;
            if (ai == null) yield break; // stale turn left over from an abandoned game
            var counts = Players.Select(p => p.Hand.Count).ToArray();
            var play = ai.ChoosePlayPro(TableCombo, MustPlayThree(), SeenCards, counts, CurrentPlayerIndex, TableCombo == null ? -1 : LastPlayerWhoPlayed, rng);
            if (play == null) DoPass(); else DoPlay(play.Cards);
        }

        // Called by UIManager when the human taps Play.
        public void HumanPlay(List<Card> selected)
        {
            if (!waitingForHuman || GameOver) return;
            if (selected == null) selected = new List<Card>();
            if (selected.Count == 0)
            {
                // V6 fix: tapping Play with no card selected used to do nothing
                // visible at all ("tap Play but the game stays still").
                // First turn of the first game the 3 of Spades MUST be played,
                // so if the human holds it, play it for them.
                if (MustPlayThree())
                {
                    var three = Human.Hand.FirstOrDefault(c => c.IsThreeOfSpades);
                    if (three != null) selected = new List<Card> { three };
                }
                if (selected.Count == 0) { UI.ShowMessage("Tap a card first, then tap Play"); return; }
            }
            var combo = HandEvaluator.Evaluate(selected);
            if (!combo.IsValid) { UI.ShowMessage("Not a valid combo"); return; }
            if (MustPlayThree() && !selected.Any(c => c.IsThreeOfSpades)) { UI.ShowMessage("First turn: you must play the 3 of Spades"); return; }
            if (!HandEvaluator.CanBeat(combo, TableCombo)) { UI.ShowMessage("Too weak - cannot beat the table"); return; }
            waitingForHuman = false; UI.SetHumanTurn(false, false); DoPlay(selected);
        }
        public void HumanPass()
        {
            if (!waitingForHuman || GameOver) return;
            if (TableCombo == null) { UI.ShowMessage("You are leading - you cannot pass"); return; }
            waitingForHuman = false; UI.SetHumanTurn(false, false); DoPass();
        }

        void DoPlay(List<Card> cards)
        {
            SoundManager.Played();
            foreach (var c in cards) { Current.Hand.Remove(c); SeenCards.Add(c.Strength); }
            TableCombo = HandEvaluator.Evaluate(cards);
            LastPlayerWhoPlayed = CurrentPlayerIndex; PassCount = 0;
            if (IsFirstTurnOfFirstGame) IsFirstTurnOfFirstGame = false;
            UI.ShowPlayed(Current, cards);
            if (Current.HasFinished) { FinishGame(CurrentPlayerIndex, instant: false); return; }
            CurrentPlayerIndex = (CurrentPlayerIndex + 1) % 4;
            AdvanceTurn();
        }

        void DoPass()
        {
            SoundManager.Pass();
            UI.ShowMessage(Current.Name + " passes");
            PassCount++;
            if (PassCount >= 3)
            {
                // New round: everyone else passed, last player who played leads freely.
                TableCombo = null; PassCount = 0; CurrentPlayerIndex = LastPlayerWhoPlayed;
                UI.ClearTable(); UI.ShowMessage("New round - " + Current.Name + " leads");
            }
            else CurrentPlayerIndex = (CurrentPlayerIndex + 1) % 4;
            AdvanceTurn();
        }

        void FinishGame(int winnerIndex, bool instant)
        {
            GameOver = true;
            bool humanWon = winnerIndex == 0;
            if (humanWon) CoinWallet.Add(WinReward); else CoinWallet.Add(-EntryFee);
            if (humanWon) SoundManager.Win(); else SoundManager.Lose();
            UI.ShowGameOver(winnerIndex, Players[winnerIndex].Name, humanWon, instant);
            AdManager.Instance.ShowInterstitial();
        }
    }
}
