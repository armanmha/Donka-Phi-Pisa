using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Looks up ItemData by id. The network only sends ids (strings), so every client
    /// turns an id back into its ItemData (name, icon, stack size) here.
    /// Loads every ItemData found in any "Resources/Items" folder.
    /// </summary>
    public static class ItemDatabase
    {
        private static Dictionary<string, ItemData> _items;

        /// <summary>
        /// For item ids that aren't assets (e.g. a dead player's paddle, "revive_paddle:12:Paolo"): a system returns the
        /// ItemData for ids it owns, or null.
        /// </summary>
        public static event System.Func<string, ItemData> Resolve;

        /// <summary>Like Get, but quiet when there's no such item (for optional items, e.g. party junk not built yet).</summary>
        public static ItemData Find(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            if (_items == null) Load();
            return _items.TryGetValue(itemId, out ItemData item) ? item : null;
        }

        /// <summary>
        /// The ItemData for an id: from the loaded assets, else from a <see cref="Resolve"/> handler (e.g. paddles).
        /// Logs a warning and returns null if nothing knows it.
        /// </summary>
        public static ItemData Get(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            if (_items == null) Load();
            _items.TryGetValue(itemId, out ItemData item);
            if (item == null && Resolve != null)
                foreach (System.Func<string, ItemData> resolve in Resolve.GetInvocationList())
                {
                    item = resolve(itemId);
                    if (item != null) return item;
                }
            if (item == null) Debug.LogWarning($"[ItemDatabase] No ItemData with id '{itemId}'. Is it inside a Resources/Items folder?");
            return item;
        }

        /// <summary>Loads every ItemData under Resources/Items into the lookup, skipping ones with no id and warning about duplicates.</summary>
        private static void Load()
        {
            _items = new Dictionary<string, ItemData>();
            foreach (ItemData item in Resources.LoadAll<ItemData>("Items"))
            {
                if (string.IsNullOrEmpty(item.itemId)) continue;
                if (_items.ContainsKey(item.itemId))
                {
                    Debug.LogWarning($"[ItemDatabase] Duplicate item id '{item.itemId}' ({item.name}). Ids must be unique.");
                    continue;
                }
                _items.Add(item.itemId, item);
            }
        }

#if UNITY_EDITOR
        // Re-scan when entering Play Mode so newly created items are picked up
        // even with "Enter Play Mode Options" (domain reload off).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() => _items = null;
#endif
    }
}
