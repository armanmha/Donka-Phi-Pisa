using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// A door that needs a key: a player carrying the key looks at the door and presses E to unlock it (the key is
    /// used up). Unlocked is synced, so the door opens for the whole team. Put it on the same object as the door's
    /// TutorialGate (which does the swinging): the gate opens as soon as this is unlocked.
    /// Reports ObjectiveEvents.DoorUnlocked(doorId), e.g. the tutorial's "Unlock the basement door".
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    [AddComponentMenu("Donka Phi Pisa/Key Lock")]
    public class KeyLock : NetworkBehaviour, IInteractable
    {
        [Tooltip("Item id of the key that opens it.")]
        public string keyItemId = "basement_key";

        [Tooltip("Id for the objective event, e.g. \"basement\" -> \"door:unlocked:basement\".")]
        public string doorId = "basement";

        [Tooltip("Take the key away when it's used.")]
        public bool consumeKey = true;

        [SyncVar] public bool unlocked;

        public string GetPrompt(PlayerInteractor player)
        {
            ItemData key = ItemDatabase.Get(keyItemId);
            return $"Unlock with the {(key != null ? key.displayName : "key")}";
        }

        /// <summary>Only shows the [E] prompt to someone who has the key (the door's locked message covers the rest).</summary>
        public bool CanInteract(PlayerInteractor player)
        {
            if (unlocked || player == null) return false;
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            return inventory != null && inventory.Has(keyItemId);
        }

        /// <summary>Server: unlocks the door if the player has the key (using it up if consumeKey), and reports it to the objectives.</summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            if (unlocked) return;
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null || !inventory.Has(keyItemId)) return;
            if (consumeKey) inventory.TryRemove(keyItemId);

            unlocked = true;
            ObjectiveTracker.ServerReport(ObjectiveEvents.DoorUnlocked(doorId));
        }
    }
}
