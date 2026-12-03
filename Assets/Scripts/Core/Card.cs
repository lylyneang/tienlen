using System;
namespace TienLen.Core
{
    // Suit order in Tien Len: Spades < Clubs < Diamonds < Hearts
    public enum Suit { Spades = 0, Clubs = 1, Diamonds = 2, Hearts = 3 }

    // Rank is stored as 3..15  (11=J, 12=Q, 13=K, 14=A, 15=2)
    // Tien Len order: 3 is lowest, 2 is highest.
    [Serializable]
    public class Card : IComparable<Card>
    {
        public Suit Suit;
        public int Rank; // 3..15
        public Card(Suit suit, int rank) { Suit = suit; Rank = rank; }
        // Single-card strength: rank first, then suit.
        public int Strength { get { return (Rank - 3) * 4 + (int)Suit; } }
        public bool IsRed { get { return Suit == Suit.Diamonds || Suit == Suit.Hearts; } }
        public bool IsThreeOfSpades { get { return Rank == 3 && Suit == Suit.Spades; } }
        public string RankText
        {
            get {
                switch (Rank) {
                    case 11: return "J"; case 12: return "Q"; case 13: return "K";
                    case 14: return "A"; case 15: return "2"; default: return Rank.ToString();
                }
            }
        }
        public string SuitText
        {
            get {
                switch (Suit) {
                    case Suit.Spades: return "\u2660"; case Suit.Clubs: return "\u2663";
                    case Suit.Diamonds: return "\u2666"; default: return "\u2665";
                }
            }
        }
        public override string ToString() { return RankText + SuitText; }
        public int CompareTo(Card other) { return Strength.CompareTo(other.Strength); }
        public override bool Equals(object obj) { var c = obj as Card; return c != null && c.Suit == Suit && c.Rank == Rank; }
        public override int GetHashCode() { return Rank * 4 + (int)Suit; }
    }
}
