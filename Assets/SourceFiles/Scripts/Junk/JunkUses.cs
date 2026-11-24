using DonkaPhiPisa.Health;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// What party junk does if you use it instead of bringing it back for rep (hold F to drink, G to throw).
    /// PlayerConsumer calls these when a player finishes drinking something.
    ///  - Gatorade: heals a bit of paddle health.
    ///  - Energy drink: a sprint boost (full stamina that doesn't drain for a while).
    ///  - Beer can (thrown): its clatter pulls listeners toward it (ClatterOnLanding).
    /// </summary>
    public static class JunkUses
    {
        public const int GatoradeHeal = 25;
        public const float EnergyBoostSeconds = 10f;

        /// <summary>Server: someone finished drinking <paramref name="itemId"/>.</summary>
        public static void ServerConsumed(GameObject player, string itemId)
        {
            if (player == null) return;
            if (itemId == "gatorade" && Root(player).GetComponentInChildren<PlayerHealth>() is PlayerHealth health) health.Heal(GatoradeHeal);
        }

        /// <summary>The drinker's own game: someone (them) finished drinking <paramref name="itemId"/>.</summary>
        public static void ClientConsumed(GameObject player, string itemId)
        {
            if (player == null) return;
            if (itemId == "energy_drink" && Root(player).GetComponentInChildren<PlayerStamina>() is PlayerStamina stamina) stamina.Boost(EnergyBoostSeconds);
        }

        // the player's whole object (health and stamina may sit on different parts of it)
        private static Transform Root(GameObject part)
        {
            Mirror.NetworkIdentity id = part.GetComponentInParent<Mirror.NetworkIdentity>();
            return id != null ? id.transform : part.transform;
        }
    }
}
