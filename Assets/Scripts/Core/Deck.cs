using System; using System.Collections.Generic;
namespace TienLen.Core
{
    public static class Deck
    {
        public static List<Card> Create()
        {
            var list = new List<Card>(52);
            for (int r = 3; r <= 15; r++)
                for (int s = 0; s < 4; s++)
                    list.Add(new Card((Suit)s, r));
            return list;
        }
        public static void Shuffle(List<Card> cards, Random rng)
        {
            for (int i = cards.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = cards[i]; cards[i] = cards[j]; cards[j] = t; }
        }
        // Deals 13 cards to each of 4 players. Returns hands sorted ascending.
        public static List<List<Card>> Deal(Random rng)
        {
            var deck = Create(); Shuffle(deck, rng);
            var hands = new List<List<Card>>();
            for (int p = 0; p < 4; p++) hands.Add(new List<Card>());
            for (int i = 0; i < deck.Count; i++) hands[i % 4].Add(deck[i]);
            foreach (var h in hands) h.Sort();
            return hands;
        }
    }
}
