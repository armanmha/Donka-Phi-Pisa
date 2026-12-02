using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// A dead player's paddle as a real item: it falls where they died (a physical object), a teammate picks it up
    /// with E into an inventory slot, can drop (G) or carry it, and hangs it on the Paddle Tree to bring them back.
    ///
    /// Each paddle is its own item id, "revive_paddle:&lt;owner netId&gt;:&lt;owner name&gt;", so the inventory knows whose it
    /// is. Those ids aren't assets: ItemDatabase asks <see cref="Resolve"/>, which makes a copy of the "revive_paddle"
    /// item (Resources/Items, built by Tools > Donka Phi Pisa > Revive > Build Paddle Tree) named after the owner.
    /// </summary>
    public static class RevivePaddleItem
    {
        public const string BaseId = "revive_paddle";
        private const string Prefix = BaseId + ":";

        private static readonly Dictionary<string, ItemData> Made = new Dictionary<string, ItemData>();
        private static Sprite _icon;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Made.Clear();
            ItemDatabase.Resolve -= Resolve;
            ItemDatabase.Resolve += Resolve;
        }

        public static bool IsRevivePaddle(string itemId) => itemId != null && itemId.StartsWith(Prefix);

        /// <summary>The item id for this player's paddle.</summary>
        public static string IdFor(NetworkIdentity owner) =>
            $"{Prefix}{owner.netId}:{Networking.PlayerRoster.NameOf(owner).Replace(':', ' ')}";

        /// <summary>Whose paddle this is (the name part of the id).</summary>
        public static string OwnerName(string itemId)
        {
            if (!IsRevivePaddle(itemId)) return "Teammate";
            string[] parts = itemId.Split(new[] { ':' }, 3);
            return parts.Length > 2 && parts[2].Length > 0 ? parts[2] : "Teammate";
        }

        /// <summary>Server: the dead player this paddle belongs to (null if they left).</summary>
        public static PlayerHealth OwnerOf(string itemId)
        {
            if (!IsRevivePaddle(itemId)) return null;
            string[] parts = itemId.Split(new[] { ':' }, 3);
            if (parts.Length < 2 || !uint.TryParse(parts[1], out uint netId)) return null;
            return NetworkServer.spawned.TryGetValue(netId, out NetworkIdentity who) && who != null
                ? who.GetComponentInChildren<PlayerHealth>()
                : null;
        }

        /// <summary>ItemDatabase hook: an owner's paddle = a copy of the "revive_paddle" item, named after them.</summary>
        private static ItemData Resolve(string itemId)
        {
            if (!IsRevivePaddle(itemId)) return null;
            if (Made.TryGetValue(itemId, out ItemData made) && made != null) return made;
            ItemData template = ItemDatabase.Get(BaseId);
            if (template == null) return null;
            made = Object.Instantiate(template);
            made.name = itemId;
            made.itemId = itemId;
            made.displayName = $"{OwnerName(itemId)}'s Paddle";
            made.description = $"{OwnerName(itemId)} is dead. Hang this on the Paddle Tree to bring them back.";
            if (made.icon == null) made.icon = Icon();
            Made[itemId] = made;
            return made;
        }

        private static Sprite Icon()
        {
            if (_icon != null) return _icon;
            Texture2D tex = Resources.Load<Texture2D>("HUD/Paddle_Stage0_Full_Clean");
            if (tex != null) _icon = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            return _icon;
        }

        // ---------------- server ----------------

        /// <summary>Server: the paddle falls out where its owner died. False if the item isn't set up.</summary>
        [Server]
        public static bool ServerDrop(NetworkIdentity owner, Vector3 at, float yaw)
        {
            if (owner == null) return false;
            ItemData item = ItemDatabase.Get(IdFor(owner));
            if (item == null || item.worldPrefab == null) return false;
            ServerSpawnWorld(item, at, yaw);
            return true;
        }

        /// <summary>Server: spawns the paddle item lying flat on the ground at a spot, as one networked pickup.</summary>
        [Server]
        private static void ServerSpawnWorld(ItemData item, Vector3 at, float yaw)
        {
            GameObject go = Object.Instantiate(item.worldPrefab, at + Vector3.up * 0.05f, Quaternion.Euler(90f, yaw, 0f));
            if (go.TryGetComponent(out WorldItem worldItem))
            {
                worldItem.item = item;
                worldItem.amount = 1;
                worldItem.itemIdOverride = item.itemId;
            }
            float ground = at.y;
            if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore)) ground = hit.point.y;
            ItemPhysics.PlaceResting(go, ground);
            NetworkServer.Spawn(go);
        }

        /// <summary>Server: a player died: any teammates' paddles in their inventory fall out (so nobody's stuck dead).</summary>
        [Server]
        public static void ServerSpillFrom(PlayerInventory inventory, Vector3 at)
        {
            if (inventory == null) return;
            for (int i = 0; i < inventory.slots.Count; i++)
            {
                InventorySlot slot = inventory.slots[i];
                if (slot.IsEmpty || !IsRevivePaddle(slot.itemId)) continue;
                ItemData item = ItemDatabase.Get(slot.itemId);
                if (!inventory.TryRemoveFromSlot(i, slot.count)) continue;
                if (item != null && item.worldPrefab != null)
                    ServerSpawnWorld(item, at + Random.insideUnitSphere.Flat() * 0.6f, Random.Range(0f, 360f));
            }
        }

        /// <summary>Server: a player left the game: their paddle has nobody to bring back, so it's gone.</summary>
        [Server]
        public static void ServerRemoveAllOf(NetworkIdentity owner)
        {
            if (owner == null) return;
            string prefix = $"{Prefix}{owner.netId}:";
            foreach (WorldItem w in Object.FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                if (w != null && w.isServer && w.itemIdOverride != null && w.itemIdOverride.StartsWith(prefix)) NetworkServer.Destroy(w.gameObject);
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                if (p == null || !p.TryGetComponent(out PlayerInventory inv)) continue;
                for (int i = 0; i < inv.slots.Count; i++)
                    if (!inv.slots[i].IsEmpty && inv.slots[i].itemId.StartsWith(prefix)) inv.TryRemoveFromSlot(i, inv.slots[i].count);
            }
        }

        /// <summary>
        /// Server: true if this player is dead and their paddle is lost: nobody has it in their pockets and it isn't lying
        /// anywhere on this map (nobody carried it out of the forest). The Camp shop sells these back. Not someone who
        /// just rejoined: they never had one.
        /// </summary>
        [Server]
        public static bool ServerPaddleIsLost(PlayerHealth p)
        {
            if (p == null || !p.isDead || p.rejoinedSpectator) return false;
            NetworkIdentity owner = p.GetComponentInParent<NetworkIdentity>();
            return owner != null && !ServerPaddleExists(owner);
        }

        /// <summary>Server: true if this player's paddle is in someone's pockets, on the ground, or carried the old way.</summary>
        [Server]
        private static bool ServerPaddleExists(NetworkIdentity owner)
        {
            string prefix = $"{Prefix}{owner.netId}:";
            foreach (WorldItem w in Object.FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
                if (w != null && w.itemIdOverride != null && w.itemIdOverride.StartsWith(prefix)) return true;
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                if (p == null || !p.TryGetComponent(out PlayerInventory inv)) continue;
                foreach (InventorySlot slot in inv.slots)
                    if (!slot.IsEmpty && slot.itemId.StartsWith(prefix)) return true;
            }
            foreach (RevivePaddle paddle in RevivePaddle.ServerPaddles)
                if (paddle != null && paddle.owner == owner) return true;
            return false;
        }

        /// <summary>Server: the first slot holding a teammate's paddle (the held one first), or -1.</summary>
        public static int SlotWithPaddle(PlayerInventory inventory)
        {
            if (inventory == null) return -1;
            if (IsRevivePaddle(inventory.SelectedSlotData.itemId) && !inventory.SelectedSlotData.IsEmpty) return inventory.selectedSlot;
            for (int i = 0; i < inventory.slots.Count; i++)
                if (!inventory.slots[i].IsEmpty && IsRevivePaddle(inventory.slots[i].itemId)) return i;
            return -1;
        }

        private static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
