using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Put on a world-item prefab that should react to being thrown (the TP roll unrolls where it lands).
    /// PlayerInventory.CmdThrowSelected calls it on the server right after the item is launched.
    /// Items that are only dropped or placed in the scene never get this call.
    /// </summary>
    public interface IThrownItem
    {
        /// <summary>Server: this item was just thrown by <paramref name="thrower"/> (the player's PlayerInventory object).</summary>
        void ServerOnThrown(GameObject thrower);
    }
}
