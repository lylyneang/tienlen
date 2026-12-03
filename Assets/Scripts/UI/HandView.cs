using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TienLen.Core;
namespace TienLen.UI
{
    // Horizontal row of CardViews for a hand.
    // Optional helper: UIManager builds the human hand directly, this class is
    // provided so a hand can also be shown from a prefab / other UI code.
    public class HandView : MonoBehaviour
    {
        private readonly List<CardView> views = new List<CardView>();
        public System.Action OnSelectionChanged;

        public void Setup()
        {
            if (GetComponent<HorizontalLayoutGroup>() == null)
            {
                var layout = gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 4;
                layout.childAlignment = TextAnchor.MiddleCenter;
            }
        }

        public void Show(List<Card> hand)
        {
            Setup();
            foreach (Transform child in transform) Destroy(child.gameObject);
            views.Clear();
            foreach (var card in hand)
            {
                var v = CardView.Create(transform, card, clickable: true);
                v.OnClicked = _ => { if (OnSelectionChanged != null) OnSelectionChanged(); };
                views.Add(v);
            }
        }

        public List<Card> SelectedCards()
        {
            var list = new List<Card>();
            foreach (var v in views) if (v.Selected) list.Add(v.Card);
            return list;
        }
    }
}
