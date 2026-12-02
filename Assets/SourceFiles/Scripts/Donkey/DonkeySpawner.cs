using System.Collections.Generic;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// Server: puts the donkeys out on every forest map, somewhere new each time. Called by PaddlePieceSpawner with the
    /// rest of the map's things.
    ///   - How many: 2 per player (2-8), counted when the map loads.
    ///   - In herds of 2-3 (4 players: 3 + 3 + 2), each in its own ring around the spawn (50-90 m, 90-140 m, 130-190 m,
    ///     in random order), at least 60 m apart, away from the van, the altar, the Paddle Tree and the recharge
    ///     stations. Never near the spawn: you have to go looking.
    ///   - Finding them: most are lying in the grass; they bray every so often, and you can follow that
    ///     (RidableDonkey.Herd.cs). Sprinting at them makes them bolt.
    ///   - Plus one sleeping donkey (the easter egg) somewhere out there. It does nothing. It's just there.
    /// Donkeys placed in a forest scene by hand are taken away, so every forest map works the same way.
    /// </summary>
    public static class DonkeySpawner
    {
        public const string SettingsResource = "Donkey/DonkeySpawning";
        public const int DonkeysPerPlayer = 2, MaxDonkeys = 8;

        private static readonly (float min, float max)[] Rings = { (50f, 90f), (90f, 140f), (130f, 190f) };
        private const float MinBetweenHerds = 60f, MinFromVan = 30f, MinFromLandmark = 20f, HerdRoom = 3f;
        private const float SleeperMin = 60f, SleeperMax = 190f, SleeperFromHerds = 35f;

        private static readonly List<GameObject> Spawned = new List<GameObject>();

        /// <summary>Where this map's herds are (for the test menus).</summary>
        public static readonly List<Vector3> HerdCentres = new List<Vector3>();
        /// <summary>Where this map's sleeping donkey is, if any (for the test menus).</summary>
        public static Vector3? SleeperSpot;

        private static DonkeySpawning _settings;
        public static DonkeySpawning Settings => _settings != null ? _settings : (_settings = Resources.Load<DonkeySpawning>(SettingsResource));
        public static GameObject Prefab => Settings != null ? Settings.donkeyPrefab : null;
        /// <summary>The sleeping donkey, or null if it's missing or not networked yet (Set Up Donkey Spawning fixes that).</summary>
        public static GameObject SleeperPrefab =>
            Settings != null && Settings.sleepingDonkeyPrefab != null && Settings.sleepingDonkeyPrefab.GetComponent<NetworkIdentity>() != null
                ? Settings.sleepingDonkeyPrefab : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Spawned.Clear();
            HerdCentres.Clear();
            SleeperSpot = null;
            _settings = null;
        }

        /// <summary>
        /// Server: clears the last map's donkeys and any hand-placed riderless ones, then puts out this map's herds (one per ring,
        /// away from landmarks and each other) and the sleeping donkey. Also run by the "Respawn Donkeys" test menu.
        /// </summary>
        [Server]
        public static void ServerSpawn()
        {
            foreach (GameObject old in Spawned) if (old != null) NetworkServer.Destroy(old);
            Spawned.Clear();
            HerdCentres.Clear();
            SleeperSpot = null;

            GameObject prefab = Prefab;
            if (prefab == null)
            {
                Debug.LogWarning("[Donkey] No donkey spawning settings. Run Tools > Donka Phi Pisa > Donkey > Set Up Donkey Spawning.");
                return;
            }

            // the hand-placed ones (Forest1 had a few by the spawn): gone, so every forest map is the same hunt
            foreach (RidableDonkey placed in Object.FindObjectsByType<RidableDonkey>(FindObjectsSortMode.None))
                if (placed != null && placed.netIdentity.sceneId != 0 && placed.rider == null)
                    NetworkServer.Destroy(placed.gameObject);

            int players = PlayerCount();
            int total = Mathf.Clamp(players * DonkeysPerPlayer, DonkeysPerPlayer, MaxDonkeys);
            List<int> herds = HerdSizes(total);

            var keepAway = new List<(Vector3 point, float minDistance)>();
            foreach (DonkaPhiPisa.Props.PledgeVan van in Object.FindObjectsByType<DonkaPhiPisa.Props.PledgeVan>(FindObjectsSortMode.None))
            {
                keepAway.Add((van.transform.position, MinFromVan));
                if (van.exitPosition != Vector3.zero) keepAway.Add((van.exitPosition, MinFromVan));
            }
            foreach (DonkaPhiPisa.Revive.PaddleTree tree in Object.FindObjectsByType<DonkaPhiPisa.Revive.PaddleTree>(FindObjectsSortMode.None))
                keepAway.Add((tree.transform.position, MinFromLandmark));
            foreach (StoneAltar altar in Object.FindObjectsByType<StoneAltar>(FindObjectsSortMode.None))
                keepAway.Add((altar.transform.position, MinFromLandmark));
            foreach (DonkaPhiPisa.Flashlight.RechargeStation station in Object.FindObjectsByType<DonkaPhiPisa.Flashlight.RechargeStation>(FindObjectsSortMode.None))
                keepAway.Add((station.transform.position, MinFromLandmark));

            var rng = new System.Random(Random.Range(0, int.MaxValue));
            var rings = new List<(float min, float max)>(Rings);
            for (int i = rings.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (rings[i], rings[j]) = (rings[j], rings[i]); }

            int made = 0;
            var log = new List<string>();
            for (int h = 0; h < herds.Count; h++)
            {
                (float min, float max) = rings[h % rings.Count];
                if (!AltarPlacement.FindOpenSpot(out Vector3 centre, rng, min, max, HerdRoom, keepAway) &&
                    !AltarPlacement.FindOpenSpot(out centre, rng, 45f, 200f, HerdRoom, keepAway))
                    continue;
                keepAway.Add((centre, MinBetweenHerds));
                HerdCentres.Add(centre);

                int count = 0;
                float startAngle = (float)rng.NextDouble() * 360f;
                for (int m = 0; m < herds[h]; m++)
                {
                    if (!TryMemberSpot(centre, startAngle + m * 360f / herds[h], rng, out Vector3 at)) continue;
                    Quaternion facing = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    GameObject donkey = Object.Instantiate(prefab, at, facing);
                    NetworkServer.Spawn(donkey);
                    Spawned.Add(donkey);
                    count++;
                }
                made += count;
                log.Add($"{count} at {centre} ({AltarPlacement.FlatDistance(centre, AltarPlacement.SpawnPosition(centre)):F0} m out)");
            }
            Debug.Log($"[Donkey] {players} player(s): {made} donkey(s) in {log.Count} herd(s): {string.Join(", ", log)}.");

            ServerSpawnSleeper(rng, keepAway);
        }

        /// <summary>The easter egg: one sleeping donkey, somewhere out there, on its own. It does nothing.</summary>
        private static void ServerSpawnSleeper(System.Random rng, List<(Vector3 point, float minDistance)> keepAway)
        {
            GameObject prefab = SleeperPrefab;
            if (prefab == null || !prefab.GetComponent<NetworkIdentity>()) return;

            var away = new List<(Vector3 point, float minDistance)>();
            foreach ((Vector3 point, float minDistance) k in keepAway)
                away.Add(HerdCentres.Contains(k.point) ? (k.point, SleeperFromHerds) : k);
            if (!AltarPlacement.FindOpenSpot(out Vector3 spot, rng, SleeperMin, SleeperMax, 2f, away)) return;

            spot.y = GroundAt(spot);
            GameObject sleeper = Object.Instantiate(prefab, spot, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            NetworkServer.Spawn(sleeper);
            Spawned.Add(sleeper);
            SleeperSpot = spot;
            Debug.Log($"[Donkey] A donkey is asleep at {spot} ({AltarPlacement.FlatDistance(spot, AltarPlacement.SpawnPosition(spot)):F0} m out).");
        }

        /// <summary>A spot for one of a herd: 2-5 m from its middle, on the ground, not inside a tree or a rock.</summary>
        private static bool TryMemberSpot(Vector3 centre, float angle, System.Random rng, out Vector3 spot)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float a = (angle + (attempt == 0 ? 0f : (float)rng.NextDouble() * 360f)) * Mathf.Deg2Rad;
                float r = 2f + (float)rng.NextDouble() * 3f;
                Vector3 p = centre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                p.y = GroundAt(p);

                bool blocked = false;
                foreach (Collider c in Physics.OverlapSphere(p + Vector3.up * 1f, 0.7f, ~0, QueryTriggerInteraction.Ignore))
                    if (!(c is TerrainCollider) && c.GetComponentInParent<RidableDonkey>() == null) { blocked = true; break; }
                if (blocked) continue;
                foreach (GameObject other in Spawned)
                    if (other != null && AltarPlacement.FlatDistance(other.transform.position, p) < 2.2f) { blocked = true; break; }
                if (blocked) continue;

                spot = p + Vector3.up * 0.05f;
                return true;
            }
            spot = default;
            return false;
        }

        /// <summary>2 per player, as herds of 2-3: 2 = [2], 4 = [2, 2], 6 = [3, 3], 8 = [3, 3, 2].</summary>
        private static List<int> HerdSizes(int total)
        {
            int herds = Mathf.Max(1, Mathf.CeilToInt(total / 3f));
            var sizes = new List<int>();
            for (int i = 0; i < herds; i++) sizes.Add(total / herds + (i < total % herds ? 1 : 0));
            return sizes;
        }

        /// <summary>How many players are in the game (connected, alive or not; at least 1).</summary>
        private static int PlayerCount()
        {
            int connected = 0;
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null) connected++;
            return Mathf.Max(1, Mathf.Max(connected, PlayerHazing.ServerPlayers.Count));
        }

        private static float GroundAt(Vector3 p)
        {
            float h = WaterAreas.TerrainHeight(p);
            return float.IsNaN(h) ? p.y : h;
        }
    }
}
