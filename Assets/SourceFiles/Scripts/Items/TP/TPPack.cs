using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// A bulk pack of toilet paper on the kitchen counter that never runs out: E tops you up to
    /// <see cref="fillTo"/> rolls. So missing a throw costs nothing, just walk back and grab more.
    /// Reports ObjectiveEvents.TPGrabbed (the tutorial's "grab the TP" order).
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    [AddComponentMenu("Donka Phi Pisa/TP Pack")]
    public class TPPack : NetworkBehaviour, IInteractable
    {
        [Tooltip("Item id of the rolls it hands out.")]
        public string itemId = "tp_roll";

        [Tooltip("Grabbing tops you up to this many rolls.")]
        [Min(1)] public int fillTo = 3;

        public string GetPrompt(PlayerInteractor player)
        {
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            int have = inventory != null ? inventory.CountOf(itemId) : 0;
            return have >= fillTo ? $"TP ({have}/{fillTo}, you're full)" : $"Grab TP rolls ({have}/{fillTo})";
        }

        public bool CanInteract(PlayerInteractor player) => true;

        /// <summary>Server: tops the player up to <see cref="fillTo"/> rolls (or says they're full) and reports the "grab the TP" objective.</summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            ItemData item = ItemDatabase.Get(itemId);
            if (inventory == null || item == null) return;

            int need = fillTo - inventory.CountOf(itemId);
            if (need <= 0)
            {
                inventory.TargetShowMessage("You've got enough TP");
                return;
            }

            int leftover = inventory.TryAdd(item, need);
            if (leftover == need)
            {
                inventory.TargetShowMessage("Inventory full");
                return;
            }

            ObjectiveTracker.ServerReport(ObjectiveEvents.TPGrabbed);
        }
    }
}
