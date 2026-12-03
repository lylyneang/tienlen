using System.Collections.Generic; using TienLen.Core;
namespace TienLen.Game
{
    public class Player
    {
        public string Name; public bool IsHuman; public List<Card> Hand = new List<Card>();
        public bool HasFinished { get { return Hand.Count == 0; } }
        public Player(string name, bool isHuman) { Name = name; IsHuman = isHuman; }
    }
    public class HumanPlayer : Player { public HumanPlayer(string name) : base(name, true) { } }
    public class AIPlayer : Player
    {
        public AIPlayer(string name) : base(name, false) { }
        // Simple but effective AI:
        //  - Lead / reply with the LOWEST valid combo that beats the table.
        //  - Pass if it has nothing.
        //  - Use a bomb only sparingly: only to chop a 2, or to play its last cards.
        public Combo ChoosePlay(Combo table, bool mustPlayThreeOfSpades)
        {
            bool facingTwo = table != null && table.IsValid && table.HighCard != null && table.HighCard.Rank == 15 && !table.IsBomb;
            bool allowBomb = facingTwo || Hand.Count <= 4;
            return HandEvaluator.FindLowestBeating(Hand, table, mustPlayThreeOfSpades, allowBomb);
        }
    }
}
