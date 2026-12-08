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
        private int lastWinner = -1; // winner of the previous game: leads the next one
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

            // The 3 of Spades MUST be played on the first turn of the FIRST
            // game only: reset the flag here (before the instant-win check)
            // so a first game that ended on an instant win cannot leak the
            // forced 3 of Spades into the next game.
            IsFirstTurnOfFirstGame = lastWinner < 0;

            // Instant win check
            for (int i = 0; i < 4; i++)
                if (HandEvaluator.HasInstantWin(Players[i].Hand)) { FinishGame(i, instant: true); return; }

            // Leader: game 1 starts with the 3 of Spades holder; later
            // games are led by the previous game's winner.
            if (lastWinner >= 0)
            {
                CurrentPlayerIndex = lastWinner;
                LastPlayerWhoPlayed = CurrentPlayerIndex;
                SoundManager.Deal();
                UI.ShowMessage(Players[CurrentPlayerIndex].Name + " leads (won the last game)");
            }
            else
            {
                CurrentPlayerIndex = Players.FindIndex(p => p.Hand.Any(c => c.IsThreeOfSpades));
                LastPlayerWhoPlayed = CurrentPlayerIndex;
                SoundManager.Deal();
                UI.ShowMessage(Players[CurrentPlayerIndex].Name + " starts (has the 3 of Spades)");
            }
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
            // Forced first turn: if the player selected a valid combo
            // containing the 3 of Spades (a pair, a straight, ...), play
            // THAT combo — do not shrink it to the single 3 of Spades.
            if (MustPlayThree() && selected.Count > 0 && selected.Any(c => c.IsThreeOfSpades))
            {
                var selCombo = HandEvaluator.Evaluate(selected);
                if (selCombo.IsValid && HandEvaluator.CanBeat(selCombo, TableCombo))
                {
                    waitingForHuman = false; UI.SetHumanTurn(false, false); DoPlay(selected); return;
                }
                // else fall through to the normal validation messages below.
            }
            if (selected.Count == 0)
            {
                // V6 fix: tapping Play with no card selected used to do nothing
                // visible at all ("tap Play but the game stays still").
                // First turn of the first game the 3 of Spades MUST be played,
                // so if the human holds it, play it for them — but ONLY when
                // nothing is selected (see the combo check above).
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

        // Called when the player exits the table mid-game: stop the pending
        // AI turn so the abandoned game cannot keep playing behind the lobby.
        public void StopGame()
        {
            GameOver = true;
            waitingForHuman = false;
            StopAllCoroutines();
        }

        void FinishGame(int winnerIndex, bool instant)
        {
            GameOver = true;
            lastWinner = winnerIndex; // the winner leads the next game
            bool humanWon = winnerIndex == 0;
            if (humanWon) CoinWallet.Add(WinReward); else CoinWallet.Add(-EntryFee);
            if (humanWon) SoundManager.Win(); else SoundManager.Lose();
            UI.ShowGameOver(winnerIndex, Players[winnerIndex].Name, humanWon, instant);
            AdManager.Instance.ShowInterstitial();
        }
    }
}
