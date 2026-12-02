using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// An item lying in the world that a player can pick up with E.
    /// Put it on any object with a Collider. A NetworkIdentity is added automatically.
    /// Items placed in the scene need no extra setup: Mirror spawns scene objects on its own.
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public class WorldItem : NetworkBehaviour, IInteractable
    {
        [Tooltip("Which item this is (Flashlight, Battery, Flare...).")]
        public ItemData item;

        [Tooltip("How many you get when picking this up (e.g. a pack of 2 batteries).")]
        [SyncVar, Min(1)] public int amount = 1;

        /// <summary>
        /// The exact item id, when it differs from <see cref="item"/>'s (e.g. whose paddle this is: "revive_paddle:12:Paolo").
        /// Synced, so every game shows the right name. Empty = just <see cref="item"/>.
        /// </summary>
        [SyncVar] public string itemIdOverride;

        /// <summary>
        /// Whether players can pick it up. Off for things that stay in the world as props once used, e.g. a thrown TP roll
        /// after it stops: it can still be pushed and kicked around, just not taken. Synced.
        /// </summary>
        [SyncVar] public bool pickable = true;

        /// <summary>The item this really is (the override's, if set).</summary>
        public ItemData Item
        {
            get
            {
                if (string.IsNullOrEmpty(itemIdOverride) || (item != null && item.itemId == itemIdOverride)) return item;
                ItemData exact = ItemDatabase.Get(itemIdOverride);
                return exact != null ? exact : item;
            }
        }

        private bool _taken; // server only: stops two players grabbing the same item in the same frame

        // batteries (and any other PickupGlow item) glow on the ground so they can be found in the dark
        public override void OnStartClient() => PickupGlow.AddIfGlows(this);

        public string GetPrompt(PlayerInteractor player)
        {
            ItemData it = Item;
            if (it == null) return "Pick up ???";
            return amount > 1 ? $"Pick up {it.displayName} x{amount}" : $"Pick up {it.displayName}";
        }

        public bool CanInteract(PlayerInteractor player) => Item != null && pickable;

        /// <summary>
        /// Server: puts as much as fits into the player's inventory and reports the pickup to the objectives. Says "Inventory full"
        /// if some or all of it didn't fit (the rest stays on the ground); destroys the item once it's all taken.
        /// </summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            ItemData item = Item;
            if (_taken || item == null || !pickable) return;

            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null) return;

            int leftover = inventory.TryAdd(item, amount);
            if (leftover < amount) ObjectiveTracker.ServerReport(ObjectiveEvents.PickUp(item.itemId), amount - leftover); // e.g. "find the key"
            if (leftover < amount && TryGetComponent(out DonkaPhiPisa.Objectives.OldPaddle.PaddlePiece piece))
                DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner.ServerPiecePickedUp(piece); // "find the pieces of the old paddle"

            if (leftover == amount)
            {
                inventory.TargetShowMessage("Inventory full");
                return;
            }

            if (leftover > 0)
            {
                // picked up part of the stack; the rest stays on the ground
                amount = leftover;
                inventory.TargetShowMessage("Inventory full");
                return;
            }

            _taken = true;
            NetworkServer.Destroy(gameObject);
        }
    }
}
