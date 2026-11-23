using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Levels;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// Server: puts the frat cooler in front of the team's spawn area and sets the night's items on its lid:
    /// the tools the rolled objectives need (e.g. the lighter), plus 1-2 random party leftovers.
    /// Called by the objective spawner once the map's objectives are rolled (forest maps).
    /// </summary>
    public static class FratCoolerSpawner
    {
        /// <summary>Party leftovers: 1-2 of these end up on the lid each map.</summary>
        public static readonly string[] Leftovers = { "tp_roll", "ping_pong_ball", "basketball", "fermented_donkey_juice" };

        // where to try putting it, relative to the spawn area: (sideways, forward) in metres. In view, off to one side.
        private static readonly Vector2[] Offsets =
        {
            new Vector2(1.8f, 3.5f), new Vector2(-1.8f, 3.5f), new Vector2(2.6f, 2.4f), new Vector2(-2.6f, 2.4f),
            new Vector2(0.6f, 4.8f), new Vector2(3.4f, 4.2f), new Vector2(-3.4f, 4.2f), new Vector2(0f, 6f),
        };

        private static readonly List<GameObject> Spawned = new List<GameObject>();

        [Server]
        public static void ServerSpawn(IList<string> tools)
        {
            ServerRemove();
            GameObject prefab = Resources.Load<GameObject>(FratCooler.PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[Cooler] No Frat Cooler to place. Run Tools > Donka Phi Pisa > Props > Build Frat Cooler.");
                return;
            }

            // where the team starts and which way it faces
            Vector3 origin, forward;
            if (SpawnAreaPicker.Current != null)
            {
                origin = SpawnAreaPicker.Current.transform.position;
                forward = SpawnAreaPicker.Current.transform.forward;
            }
            else
            {
                NetworkStartPosition start = Object.FindAnyObjectByType<NetworkStartPosition>();
                if (start == null) return;
                origin = start.transform.position;
                forward = start.transform.forward;
            }
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            // the first spot that's clear ground
            Vector3 spot = origin + forward * 3.5f;
            foreach (Vector2 o in Offsets)
            {
                Vector3 p = origin + right * o.x + forward * o.y;
                if (Ground(p, out Vector3 g) && Clear(g, forward)) { spot = g; break; }
            }

            // front facing the team, turned a little at random, tilted with the ground
            Quaternion rot = Quaternion.LookRotation(forward) * Quaternion.Euler(0f, Random.Range(-18f, 18f), 0f);
            rot = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, Normal(spot)), 8f) * rot;
            GameObject cooler = Object.Instantiate(prefab, spot, rot);
            NetworkServer.Spawn(cooler);
            Spawned.Add(cooler);

            // the night's items on the lid: tools first, then 1-2 leftovers
            var ids = new List<string>(tools ?? new string[0]);
            var pool = new List<string>(Leftovers);
            int extra = Random.Range(1, 3);
            for (int i = 0; i < extra && pool.Count > 0; i++)
            {
                int k = Random.Range(0, pool.Count);
                ids.Add(pool[k]);
                pool.RemoveAt(k);
            }
            Transform[] slots = cooler.TryGetComponent(out FratCooler fc) ? fc.lidSlots : new Transform[0];
            for (int i = 0; i < ids.Count && i < slots.Length; i++)
            {
                ItemData item = ItemDatabase.Get(ids[i]);
                if (item == null || item.worldPrefab == null || slots[i] == null) continue;
                GameObject go = Object.Instantiate(item.worldPrefab, slots[i].position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                if (go.TryGetComponent(out WorldItem w))
                {
                    w.item = item;
                    w.amount = 1;
                }
                NetworkServer.Spawn(go);
                Spawned.Add(go);
            }
            Debug.Log($"[Cooler] Frat cooler at {spot} with: {string.Join(", ", ids)}.");
        }

        /// <summary>Server: takes away the cooler and whatever of its items is still lying around.</summary>
        [Server]
        public static void ServerRemove()
        {
            foreach (GameObject go in Spawned)
                if (go != null && go.TryGetComponent(out NetworkIdentity id) && id.isServer) NetworkServer.Destroy(go);
            Spawned.Clear();
        }

        private static bool Ground(Vector3 p, out Vector3 ground)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z)
                {
                    ground = new Vector3(p.x, t.SampleHeight(p) + o.y, p.z);
                    return true;
                }
            }
            if (Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point;
                return true;
            }
            ground = p;
            return false;
        }

        private static Vector3 Normal(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z)
                    return t.terrainData.GetInterpolatedNormal((p.x - o.x) / s.x, (p.z - o.z) / s.z);
            }
            return Vector3.up;
        }

        /// <summary>Room for the cooler and its lantern: no tree, rock or prop in the way.</summary>
        private static bool Clear(Vector3 g, Vector3 forward)
        {
            foreach (Collider c in Physics.OverlapBox(g + Vector3.up * 0.35f, new Vector3(0.75f, 0.3f, 0.5f), Quaternion.LookRotation(forward),
                         ~0, QueryTriggerInteraction.Ignore))
            {
                if (c is TerrainCollider) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                if (c.GetComponentInParent<CharacterController>() != null) continue;
                return false;
            }
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                {
                    Vector3 tp = Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position;
                    if (new Vector2(tp.x - g.x, tp.z - g.z).sqrMagnitude < 1.4f * 1.4f) return false;
                }
            }
            return true;
        }
    }
}
