using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Revive;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// What party junk and the van shop's goods do when you use them (hold F). PlayerConsumer asks
    /// <see cref="ServerCanConsume"/> first, then calls these when a player finishes.
    ///  - Gatorade: heals a bit of paddle health. Paddle tape: patches it up some more.
    ///  - Energy drink: a sprint boost (full stamina that doesn't drain for a while).
    ///  - Founder's Paddle: slammed into the ground, every dead teammate rises around you and everyone's fired up for
    ///    30 s (faster, tireless: WarCry). One use; only when nothing's had a go at you for a few seconds.
    ///  - Beer can and firework (thrown): ClatterOnLanding, FireworkFuse.
    /// </summary>
    public static class JunkUses
    {
        public const int GatoradeHeal = 25, PaddleTapeHeal = 35;
        public const float EnergyBoostSeconds = 10f;
        public const float FoundersReviveHealth = 0.5f;  // like the Paddle Tree
        public const float FoundersQuietSeconds = 10f;    // no hits for this long before it works
        public const float WarCrySeconds = 30f;

        /// <summary>Server: whether this player can use <paramref name="itemId"/> right now (and why not).</summary>
        public static bool ServerCanConsume(GameObject player, string itemId, out string why)
        {
            why = null;
            if (itemId != JunkCatalog.FoundersPaddleId || player == null) return true;
            PlayerHealth health = Root(player).GetComponentInChildren<PlayerHealth>();
            if (health == null || health.isDead) { why = "Dead pledges can't swing it."; return false; }
            if (Time.time - health.LastHitTime < FoundersQuietSeconds) { why = "Not with something on you: get clear of it first."; return false; }
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
                if (p != null && p != health && p.isDead) return true;
            why = "Nobody to bring back. Save it.";
            return false;
        }

        /// <summary>Server: someone finished using <paramref name="itemId"/>.</summary>
        public static void ServerConsumed(GameObject player, string itemId)
        {
            if (player == null) return;
            PlayerHealth health = Root(player).GetComponentInChildren<PlayerHealth>();
            if (health == null) return;
            if (itemId == "gatorade") health.Heal(GatoradeHeal);
            else if (itemId == JunkCatalog.PaddleTapeId) health.Heal(PaddleTapeHeal);
            else if (itemId == JunkCatalog.FoundersPaddleId) ServerFoundersSlam(health);
        }

        /// <summary>The user's own game: they finished using <paramref name="itemId"/>.</summary>
        public static void ClientConsumed(GameObject player, string itemId)
        {
            if (player == null) return;
            if (itemId == "energy_drink" && Root(player).GetComponentInChildren<PlayerStamina>() is PlayerStamina stamina) stamina.Boost(EnergyBoostSeconds);
        }

        /// <summary>
        /// Server: the Founder's Paddle comes down. Every dead teammate rises in a ring around whoever swung it (at half
        /// health, like the Paddle Tree), their dropped paddles are gone, and the whole team gets the war cry.
        /// </summary>
        private static void ServerFoundersSlam(PlayerHealth by)
        {
            var dead = new List<PlayerHealth>();
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers) if (p != null && p != by && p.isDead) dead.Add(p);
            Vector3 centre = by.transform.position;
            for (int i = 0; i < dead.Count; i++)
            {
                float angle = (i + 0.5f) / dead.Count * Mathf.PI * 2f;
                Vector3 at = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.8f;
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit ground, 8f, ~0, QueryTriggerInteraction.Ignore))
                    at = ground.point;
                Vector3 face = centre - at;
                face.y = 0f;
                NetworkIdentity who = dead[i].netIdentity;
                RevivePaddle.ServerDestroyPaddlesOwnedBy(who);   // their paddle, wherever it was, isn't needed now
                RevivePaddleItem.ServerRemoveAllOf(who);
                dead[i].ServerRevive(at + Vector3.up * 0.1f, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward), FoundersReviveHealth);
            }
            NetworkServer.SendToAll(new WarCryMessage { at = centre, revived = dead.Count, seconds = WarCrySeconds });
            Debug.Log($"[Shop] The Founder's Paddle came down: {dead.Count} teammate(s) back up.");
        }

        // the player's whole object (health and stamina may sit on different parts of it)
        private static Transform Root(GameObject part)
        {
            NetworkIdentity id = part.GetComponentInParent<NetworkIdentity>();
            return id != null ? id.transform : part.transform;
        }
    }
}
