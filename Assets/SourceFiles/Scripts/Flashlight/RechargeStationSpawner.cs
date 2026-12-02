using System.Collections.Generic;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// Server: puts a few flashlight recharge stations out in the woods on every forest map, somewhere new each match.
    /// One fairly near the spawn, the others further out, spread apart and away from the van, so wherever you are a
    /// charge isn't too far. Each one is a lamp post with a light beam going up into the sky (RechargeBeacon), so
    /// they can be found from a distance.
    /// The prefab is made by Tools > Donka Phi Pisa > Flashlight > 4. Build Forest Recharge Station (or on its own
    /// when the editor opens, if it's missing). Called by PaddlePieceSpawner with the rest of the map's things.
    /// </summary>
    public static class RechargeStationSpawner
    {
        public const string PrefabResource = "Flashlight/Recharge Station";

        // (nearest, furthest) from the spawn, one station per band
        private static readonly (float min, float max)[] Bands = { (30f, 60f), (70f, 120f), (110f, 170f) };
        private const float MinBetween = 50f, MinFromVan = 20f, MinFromTree = 15f, Room = 2f;

        private static readonly List<GameObject> Spawned = new List<GameObject>();

        /// <summary>
        /// Server: removes the last map's stations, then puts one out in each distance band from the spawn, away from the
        /// van, the Paddle Tree, the altar and each other, with the panel facing back toward the spawn.
        /// </summary>
        [Server]
        public static void ServerSpawn()
        {
            foreach (GameObject old in Spawned) if (old != null) NetworkServer.Destroy(old);
            Spawned.Clear();

            GameObject prefab = Resources.Load<GameObject>(PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[Flashlight] No forest recharge station yet. Run Tools > Donka Phi Pisa > Flashlight > 4. Build Forest Recharge Station.");
                return;
            }

            var keepAway = new List<(Vector3 point, float minDistance)>();
            foreach (DonkaPhiPisa.Props.PledgeVan van in Object.FindObjectsByType<DonkaPhiPisa.Props.PledgeVan>(FindObjectsSortMode.None))
            {
                keepAway.Add((van.transform.position, MinFromVan));
                if (van.exitPosition != Vector3.zero) keepAway.Add((van.exitPosition, MinFromVan));
            }
            foreach (DonkaPhiPisa.Revive.PaddleTree tree in Object.FindObjectsByType<DonkaPhiPisa.Revive.PaddleTree>(FindObjectsSortMode.None))
                keepAway.Add((tree.transform.position, MinFromTree));
            foreach (StoneAltar altar in Object.FindObjectsByType<StoneAltar>(FindObjectsSortMode.None))
                keepAway.Add((altar.transform.position, MinFromTree));

            var rng = new System.Random(Random.Range(0, int.MaxValue));
            var placed = new List<string>();
            foreach ((float min, float max) in Bands)
            {
                if (!AltarPlacement.FindOpenSpot(out Vector3 spot, rng, min, max, Room, keepAway) &&
                    !AltarPlacement.FindOpenSpot(out spot, rng, min * 0.5f, max + 40f, Room, keepAway))
                    continue;
                // facing back toward the spawn, so the glowing panel's the side you walk up to
                Vector3 toSpawn = AltarPlacement.SpawnPosition(spot) - spot;
                toSpawn.y = 0f;
                Quaternion facing = toSpawn.sqrMagnitude > 0.01f ? Quaternion.LookRotation(-toSpawn) : Quaternion.identity;
                GameObject station = Object.Instantiate(prefab, spot, facing);
                NetworkServer.Spawn(station);
                Spawned.Add(station);
                keepAway.Add((spot, MinBetween));
                placed.Add($"{spot} ({AltarPlacement.FlatDistance(spot, AltarPlacement.SpawnPosition(spot)):F0} m out)");
            }
            Debug.Log($"[Flashlight] {placed.Count} recharge station(s): {string.Join(", ", placed)}.");
        }
    }
}
