using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using UnityEngine;

namespace DonkaPhiPisa.Voice
{
    /// <summary>
    /// Walkie-talkies (a pair from the van shop): two living players who each carry one hear each other anywhere on the
    /// map, beyond proximity voice. Close by you just hear them as usual; out of earshot their voice comes through the
    /// radio instead (in your head, thin and crackly). PlayerVoice asks this when relaying and when playing a voice.
    /// </summary>
    public static class WalkieTalkie
    {
        public const string ItemId = "walkie_talkie";

        /// <summary>This player is alive and has a walkie-talkie on them.</summary>
        public static bool Carries(Component player)
        {
            if (player == null) return false;
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health != null && health.isDead) return false;
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            return inventory != null && inventory.Has(ItemId);
        }

        /// <summary>Both have one: they can hear each other anywhere.</summary>
        public static bool Linked(Component a, Component b) => a != null && b != null && a != b && Carries(a) && Carries(b);
    }
}
