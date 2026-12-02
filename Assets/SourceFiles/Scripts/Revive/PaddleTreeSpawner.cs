using System.Collections.Generic;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// Server: plants the Paddle Tree somewhere new on every forest map, every match. Not at the spawn: the team has
    /// to find it. It goes in an open, flat, dry spot inside the map (away from the edge), 60-140 m from where the
    /// team started, and well away from the Stone Altar and the Pledge Van so it's its own place to find.
    /// Called by PaddlePieceSpawner after the altar and the van are placed.
    /// </summary>
    public static class PaddleTreeSpawner
    {
        public const string PrefabResource = "Revive/Paddle Tree";
        private const float MinFromSpawn = 60f, MaxFromSpawn = 140f, Room = 2.5f;
        private const float MinFromAltar = 50f, MinFromVan = 50f;

        private static GameObject _tree;

        /// <summary>Server: removes last match's tree and plants a fresh one at a random open spot, turned a random way.</summary>
        [Server]
        public static void ServerSpawn()
        {
            if (_tree != null) NetworkServer.Destroy(_tree);
            _tree = null;

            GameObject prefab = Resources.Load<GameObject>(PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[PaddleTree] No Paddle Tree to plant. Run Tools > Donka Phi Pisa > Revive > Build Paddle Tree.");
                return;
            }

            // keep it its own landmark: away from the altar and the van
            var keepAway = new List<(Vector3 point, float minDistance)>();
            foreach (StoneAltar altar in Object.FindObjectsByType<StoneAltar>(FindObjectsSortMode.None))
                keepAway.Add((altar.transform.position, MinFromAltar));
            foreach (DonkaPhiPisa.Props.PledgeVan van in Object.FindObjectsByType<DonkaPhiPisa.Props.PledgeVan>(FindObjectsSortMode.None))
                keepAway.Add((van.exitPosition != Vector3.zero ? van.exitPosition : van.transform.position, MinFromVan)); // where it waits

            var rng = new System.Random(Random.Range(0, int.MaxValue));
            if (!AltarPlacement.FindOpenSpot(out Vector3 spot, rng, MinFromSpawn, MaxFromSpawn, Room, keepAway) &&
                !AltarPlacement.FindOpenSpot(out spot, rng, MinFromSpawn, MaxFromSpawn, Room, null))
            {
                Debug.LogWarning("[PaddleTree] Couldn't find an open spot for the Paddle Tree on this map.");
                return;
            }

            // sink it to the lowest ground right around the trunk, so no roots hang in the air on a slope
            float lowest = spot.y;
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                float h = PaddleTree.GroundHeight(spot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.6f);
                if (!float.IsNaN(h)) lowest = Mathf.Min(lowest, h);
            }
            spot.y = lowest - 0.05f;

            _tree = Object.Instantiate(prefab, spot, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            NetworkServer.Spawn(_tree);

            Vector3 start = AltarPlacement.SpawnPosition(spot);
            Debug.Log($"[PaddleTree] The Paddle Tree is at {spot} ({AltarPlacement.FlatDistance(spot, start):F0} m from the spawn).");
        }
    }
}
