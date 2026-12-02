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

        /// <summary>
        /// Spots on the ground right beside the cooler (cooler space: x along it, -z is its front, facing the team), for
        /// things that don't go on the lid: extra piles of TP, or anything when the lid is full.
        /// </summary>
        private static readonly Vector3[] GroundSpots =
        {
            new Vector3(0.58f, 0.45f, -0.12f), new Vector3(-0.6f, 0.45f, 0.08f), new Vector3(0.32f, 0.45f, -0.58f),
            new Vector3(-0.38f, 0.45f, -0.6f), new Vector3(0.62f, 0.45f, 0.32f), new Vector3(-0.64f, 0.45f, -0.3f),
            // a wider ring for lots of piles (TP the Trees: 10 piles of TP)
            new Vector3(0.95f, 0.45f, 0.05f), new Vector3(-0.98f, 0.45f, -0.05f), new Vector3(0.75f, 0.45f, -0.75f),
            new Vector3(-0.8f, 0.45f, -0.78f), new Vector3(0.85f, 0.45f, 0.65f), new Vector3(-0.88f, 0.45f, 0.55f),
            new Vector3(0.05f, 0.45f, -0.98f), new Vector3(0.3f, 0.45f, 0.9f), new Vector3(-0.3f, 0.45f, 0.9f),
        };

        [Server]
        public static void ServerSpawn(IList<string> tools) => ServerSpawn(tools, null);

        /// <summary>
        /// Server: the cooler at the team's spawn with <paramref name="tools"/> on its lid (what the rolled objective
        /// needs) plus 1-2 random leftovers. <paramref name="amounts"/> makes a tool a stack, e.g. { "tp_roll", 8 }.
        /// </summary>
        [Server]
        public static void ServerSpawn(IList<string> tools, IDictionary<string, int> amounts)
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

            // the first spot that's clear ground (and clear of the van, if it's dropping the team off here)
            Physics.SyncTransforms();
            Vector3 spot = origin + forward * 3.5f;
            foreach (Vector2 o in Offsets)
            {
                Vector3 p = origin + right * o.x + forward * o.y;
                if (Ground(p, out Vector3 g) && Clear(g, forward)) { spot = g; break; }
            }

            // front facing the team, turned a little at random; kept level (a tilted lid sends things rolling off)
            Quaternion rot = Quaternion.LookRotation(forward) * Quaternion.Euler(0f, Random.Range(-18f, 18f), 0f);
            GameObject cooler = Object.Instantiate(prefab, spot, rot);
            NetworkServer.Spawn(cooler);
            Spawned.Add(cooler);

            // the night's items on the lid: tools first, then 1-2 leftovers
            var ids = new List<string>(tools ?? new string[0]);
            var pool = new List<string>(Leftovers);
            pool.RemoveAll(ids.Contains); // a tool isn't a leftover too (TP rolls on the TP objective)
            int extra = Random.Range(1, 3);
            for (int i = 0; i < extra && pool.Count > 0; i++)
            {
                int k = Random.Range(0, pool.Count);
                ids.Add(pool[k]);
                pool.RemoveAt(k);
            }
            Transform[] slots = cooler.TryGetComponent(out FratCooler fc) ? fc.lidSlots : new Transform[0];
            Physics.SyncTransforms();
            int slot = 0, ground = 0;
            var onLid = new HashSet<string>();
            foreach (string id in ids)
            {
                ItemData item = ItemDatabase.Get(id);
                if (item == null || item.worldPrefab == null) continue;
                Quaternion yaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                // where it goes: the ball in a cup holder, the basketball on the ground against the cooler,
                // everything else on the lid, lying down if it would tip over standing up
                Vector3 at;
                Quaternion turn = yaw;
                if (id == "ping_pong_ball") at = cooler.transform.TransformPoint(new Vector3(0.27f, 0.6f, -0.13f));
                else if (id == "basketball") at = cooler.transform.TransformPoint(new Vector3(-0.12f, 0.6f, -0.48f));
                else
                {
                    // one of each thing on the lid; a second pile of the same (more TP), or anything once the lid is full,
                    // goes on the ground right beside the cooler
                    bool lid = slot < slots.Length && slots[slot] != null && onLid.Add(id);
                    if (lid) at = slots[slot++].position + Vector3.up * 0.3f;
                    else if (ground < GroundSpots.Length) at = cooler.transform.TransformPoint(GroundSpots[ground++]);
                    else continue;
                    if (id == PaddleLighterId) turn = yaw * Quaternion.Euler(0f, 0f, 90f); // a lighter lies on its side
                }

                GameObject go = Object.Instantiate(item.worldPrefab, at, turn);
                if (go.TryGetComponent(out WorldItem w))
                {
                    w.item = item;
                    w.amount = amounts != null && amounts.TryGetValue(id, out int n) ? Mathf.Max(1, n) : 1;
                }
                // set it down on whatever is under it (the lid, or the ground), asleep so it stays there
                float surface = SurfaceUnder(at, go);
                ItemPhysics.PlaceResting(go, surface);
                NetworkServer.Spawn(go);
                Spawned.Add(go);
            }
            Debug.Log($"[Cooler] Frat cooler at {spot} with: {string.Join(", ", ids.ConvertAll(i => amounts != null && amounts.TryGetValue(i, out int n) ? $"{i} x{n}" : i))}.");
        }

        private const string PaddleLighterId = "lighter";

        /// <summary>The top of whatever is below a point (ignoring the item itself and triggers).</summary>
        private static float SurfaceUnder(Vector3 p, GameObject ignore)
        {
            float best = float.NegativeInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(ignore.transform) && hit.point.y > best) best = hit.point.y;
            if (!float.IsNegativeInfinity(best)) return best;
            return Ground(p, out Vector3 g) ? g.y : p.y;
        }

        /// <summary>Server: takes away the cooler and whatever of its items is still lying around.</summary>
        [Server]
        public static void ServerRemove()
        {
            foreach (GameObject go in Spawned)
                if (go != null && go.TryGetComponent(out NetworkIdentity id) && id.isServer) NetworkServer.Destroy(go);
            Spawned.Clear();
        }

        /// <summary>The ground under p: the terrain's height, or else whatever a ray down hits. False (and p) if there's nothing.</summary>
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

        /// <summary>Which way the terrain faces under p (straight up off the terrain).</summary>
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
