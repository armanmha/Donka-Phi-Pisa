using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Server: keeps the frat brothers fair as a group, so four of them don't gang up on one pledge.
    ///   - Breather: once a pledge has been jump scared / hazed, no brother may start on them again for a while
    ///     (Frat Brother Spawning > Personal Breather, counted from when they're let go). They can still be stalked
    ///     and whispered at, just not grabbed. Walking right into a brother during it makes him back off instead.
    ///   - Team gap: brothers don't fire scares back to back across the team (Team Gap seconds between any two).
    ///   - One at a time: a pledge another brother is already rushing, scaring, hazing or watching is left alone, and
    ///     only one brother rushes at anyone at a time.
    ///   - Spreading out: brothers prefer a pledge fewer other brothers are after, and one who hasn't been got lately
    ///     (FratBrotherNPC's target choice and tracking hints ask <see cref="TargetPenalty"/>).
    /// Scripted brothers (the tutorial's, the camp's) skip these rules: their moments are timed by hand.
    /// </summary>
    public static class FratBrotherDirector
    {
        private static readonly Dictionary<PlayerHazing, float> BreatherUntil = new Dictionary<PlayerHazing, float>();
        private static float _teamFreeAt;
        private static FratBrotherSpawning _settings;
        private static readonly List<PlayerHazing> Gone = new List<PlayerHazing>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            BreatherUntil.Clear();
            _teamFreeAt = 0f;
            _settings = null;
        }

        private static FratBrotherSpawning Settings
        {
            get
            {
                if (_settings == null) _settings = FratBrotherSpawner.Settings;
                return _settings;
            }
        }

        private static Vector2 BreatherRange => Settings != null ? Settings.personalBreather : new Vector2(45f, 70f);
        private static float TeamGap => Settings != null ? Settings.teamGap : 12f;

        /// <summary>Server: a brother just started a jump scare on this pledge (any brother, scripted or not).</summary>
        public static void ServerEncounterStarted(PlayerHazing p)
        {
            if (p == null) return;
            StartBreather(p);
            _teamFreeAt = Time.time + TeamGap;
        }

        /// <summary>Server: this pledge was let go (scare over, minigame done, timed out). Their breather counts from now.</summary>
        public static void ServerEncounterEnded(PlayerHazing p)
        {
            if (p != null) StartBreather(p);
        }

        private static void StartBreather(PlayerHazing p)
        {
            Vector2 r = BreatherRange;
            float until = Time.time + Random.Range(Mathf.Min(r.x, r.y), Mathf.Max(r.x, r.y));
            if (!BreatherUntil.TryGetValue(p, out float had) || until > had) BreatherUntil[p] = until;
            Prune();
        }

        /// <summary>Is this pledge still getting their breather after their last scare?</summary>
        public static bool InBreather(PlayerHazing p) => p != null && BreatherUntil.TryGetValue(p, out float until) && Time.time < until;

        /// <summary>How many brothers other than <paramref name="except"/> are after this pledge right now.</summary>
        public static int Hunters(PlayerHazing p, FratBrotherNPC except)
        {
            int n = 0;
            foreach (FratBrotherNPC b in FratBrotherNPC.Active)
                if (b != null && b != except && !b.scriptedOnly && b.ServerTarget == p) n++;
            return n;
        }

        /// <summary>Is another brother already rushing, scaring, hazing or watching this pledge?</summary>
        public static bool HeldByAnother(PlayerHazing p, FratBrotherNPC except)
        {
            foreach (FratBrotherNPC b in FratBrotherNPC.Active)
                if (b != null && b != except && b.ServerTarget == p && b.ServerEngaged) return true;
            return false;
        }

        /// <summary>
        /// May <paramref name="by"/> go for <paramref name="p"/> now (team-wise; his own cooldown is checked by him)?
        /// False, with the reason for his debug label, during their breather, right after a scare anywhere on the team,
        /// or while another brother has them.
        /// </summary>
        public static bool MayStrike(PlayerHazing p, FratBrotherNPC by, out string whyNot)
        {
            whyNot = "";
            if (p == null) { whyNot = "no target"; return false; }
            if (by != null && (by.scriptedOnly || by.testMode)) return true; // scripted moments and Test Mode skip the rules
            if (BreatherUntil.TryGetValue(p, out float until) && Time.time < until)
            {
                whyNot = $"their breather ({until - Time.time:0}s)";
                return false;
            }
            if (Time.time < _teamFreeAt)
            {
                whyNot = $"team gap ({_teamFreeAt - Time.time:0}s)";
                return false;
            }
            if (HeldByAnother(p, by)) { whyNot = "another brother has them"; return false; }
            foreach (FratBrotherNPC b in FratBrotherNPC.Active)
                if (b != null && b != by && !b.scriptedOnly && b.state == FratBrotherNPC.State.Ambushing)
                {
                    whyNot = "another brother is mid-rush"; // one rush at a time, so two scares don't land at once
                    return false;
                }
            return true;
        }

        /// <summary>
        /// How much less attractive this pledge is as a target for <paramref name="by"/>, in "seconds since he last sensed
        /// them" (FratBrotherNPC scores targets by how recently he sensed them): more for each other brother already after
        /// them, and a lot while they're getting their breather.
        /// </summary>
        public static float TargetPenalty(PlayerHazing p, FratBrotherNPC by)
        {
            if (p == null || (by != null && by.scriptedOnly)) return 0f;
            float penalty = 12f * Hunters(p, by);
            if (InBreather(p)) penalty += 25f;
            return penalty;
        }

        /// <summary>A weight (0-1) for picking this pledge at random (tracking hints): lower when others are after them or they're on a breather.</summary>
        public static float PickWeight(PlayerHazing p, FratBrotherNPC by)
        {
            if (p == null) return 0f;
            float w = 1f / (1f + Hunters(p, by));
            if (InBreather(p)) w *= 0.25f;
            return w;
        }

        private static void Prune()
        {
            Gone.Clear();
            foreach (PlayerHazing p in BreatherUntil.Keys) if (p == null) Gone.Add(p);
            foreach (PlayerHazing p in Gone) BreatherUntil.Remove(p);
        }
    }
}
