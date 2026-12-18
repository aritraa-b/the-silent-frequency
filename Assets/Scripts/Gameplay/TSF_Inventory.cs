using System;
using System.Collections.Generic;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>What the player is carrying: a set of item ids (one of each).</summary>
    public sealed class TSF_Inventory : MonoBehaviour
    {
        private readonly HashSet<string> _items = new HashSet<string>();

        public event Action Changed;

        public int Count => _items.Count;

        public bool Has(string id)
        {
            return !string.IsNullOrEmpty(id) && _items.Contains(id);
        }

        /// <summary>Returns true if the item was new.</summary>
        public bool Add(string id)
        {
            if (string.IsNullOrEmpty(id) || !_items.Add(id)) return false;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Returns true if the item was carried and has been removed.</summary>
        public bool Remove(string id)
        {
            if (string.IsNullOrEmpty(id) || !_items.Remove(id)) return false;
            Changed?.Invoke();
            return true;
        }
    }
}
