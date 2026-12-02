using System.Collections.Generic;
using DonkaPhiPisa.Networking;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Voice
{
    /// <summary>
    /// Players you've muted (from the Tab player list). Only affects your own speakers: they can still hear
    /// everyone else, and everyone else can still hear them. Kept by connection, so it lasts across levels for the
    /// rest of the game, and is forgotten when you leave.
    /// </summary>
    public static class VoiceMutes
    {
        private static readonly HashSet<int> Muted = new HashSet<int>();

        public static bool IsMuted(int connectionId) => Muted.Contains(connectionId);

        /// <summary>Whether whoever owns this player object is muted.</summary>
        public static bool IsMuted(NetworkIdentity player)
        {
            if (player == null || Muted.Count == 0) return false;
            return PlayerRoster.TryGet(player.netId, out RosterEntry entry) && Muted.Contains(entry.connectionId);
        }

        public static void Toggle(int connectionId)
        {
            if (!Muted.Remove(connectionId)) Muted.Add(connectionId);
        }

/// <summary>Starts each run with nobody muted, and forgets the mutes once the roster empties (you left the game).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            Muted.Clear();
            PlayerRoster.Changed += () =>
            {
                if (PlayerRoster.Entries.Count == 0) Muted.Clear(); // left the game
            };
        }
    }
}
