using System;
using System.Collections.Generic;

namespace MenuViewer.Food
{
    // Staging area for AR placement: the user collects up to MaxItems dishes from the menu,
    // then places them from the cart chip bar. Plain class (no MonoBehaviour) so EditMode
    // tests can cover the rules directly.
    public sealed class ShoppingCart
    {
        public const int MaxItems = 3;

        private readonly List<string> itemIds = new List<string>();

        public event Action Changed;

        public IReadOnlyList<string> ItemIds => itemIds;
        public int Count => itemIds.Count;
        public bool IsFull => itemIds.Count >= MaxItems;

        public bool Contains(string itemId)
        {
            return !string.IsNullOrEmpty(itemId) && itemIds.Contains(itemId);
        }

        public bool TryAdd(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || IsFull || itemIds.Contains(itemId))
            {
                return false;
            }

            itemIds.Add(itemId);
            Changed?.Invoke();
            return true;
        }

        public bool Remove(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || !itemIds.Remove(itemId))
            {
                return false;
            }

            Changed?.Invoke();
            return true;
        }

        public void Clear()
        {
            if (itemIds.Count == 0)
            {
                return;
            }

            itemIds.Clear();
            Changed?.Invoke();
        }
    }
}
