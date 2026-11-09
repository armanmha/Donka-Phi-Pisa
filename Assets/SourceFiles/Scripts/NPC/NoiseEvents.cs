using System;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Noises that NPCs can hear, other than players moving and talking (FratBrotherNPC already hears those itself).
    /// Anything that makes a sound worth investigating (a TP roll landing, a bottle smashing...) calls
    /// <see cref="ServerMake"/>; NPCs that care subscribe to <see cref="ServerHeard"/>. Server only.
    ///   NoiseEvents.ServerMake(landingPoint, 12f, thrower);
    /// </summary>
    public static class NoiseEvents
    {
        /// <summary>A noise happened: where, how far away it can be heard (m), and who made it (can be null).</summary>
        public static event Action<Vector3, float, GameObject> ServerHeard;

        public static void ServerMake(Vector3 position, float range, GameObject maker = null)
        {
            if (range <= 0f) return;
            ServerHeard?.Invoke(position, range, maker);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => ServerHeard = null; // play mode without domain reload keeps statics
    }
}
