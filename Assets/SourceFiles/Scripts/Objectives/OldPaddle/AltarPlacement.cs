using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// Where the Stone Altar goes, and fitting it to the ground. Used by the game (the altar is put in a random
    /// clearing each match, see PaddlePieceSpawner) and by the editor menu (to place one by hand).
    /// </summary>
    public static class AltarPlacement
    {
        public static readonly Vector3 PlinthSize = new Vector3(1.5f, 0.13f, 0.9f);
        public const float RingRadius = 3.2f;

        /// <summary>How far from the players' spawn the altar may be (metres, measured flat).</summary>
        public const float MinFromSpawn = 75f, MaxFromSpawn = 125f;

        /// <summary>How close the altar may get to the edge of the map (the invisible walls), in metres.</summary>
        public const float MinFromEdge = 25f;

        /// <summary>
        /// Picks a clearing inside the map for the altar: flat open terrain with no trees or props within a few
        /// metres (room for the candle ring), inside the invisible walls, away from the spawn, water, the ravine and
        /// the exit. Of the spots that pass, the one with the most open space around it wins.
        /// </summary>
        public static bool FindClearing(out Vector3 best, System.Random rng)
        {
            // within 75-125 m of the spawn; if nothing fits, allow a little further out
            foreach (float extra in new[] { 0f, 25f, 50f })
                if (FindClearing(out best, rng, MinFromSpawn, MaxFromSpawn + extra, RingRadius, null)) return true;
            best = default;
            return false;
        }

        /// <summary>
        /// The same search for anything else that needs an open spot (e.g. the Paddle Tree): <paramref name="minFromSpawn"/>
        /// to <paramref name="maxFromSpawn"/> metres from the spawn, <paramref name="room"/> metres of clear flat ground
        /// around it, and at least the given distance from each of <paramref name="keepAway"/>. Tries a bit further
        /// out if nothing fits.
        /// </summary>
        public static bool FindOpenSpot(out Vector3 best, System.Random rng, float minFromSpawn, float maxFromSpawn, float room,
            IList<(Vector3 point, float minDistance)> keepAway)
        {
            foreach (float extra in new[] { 0f, 25f, 50f })
                if (FindClearing(out best, rng, minFromSpawn, maxFromSpawn + extra, room, keepAway)) return true;
            best = default;
            return false;
        }

        /// <summary>
        /// The search itself: tries 3000 random spots in the ring around the spawn, keeps the dry, flat, open ones inside the
        /// walls, then picks one at random (roomier ones a bit more often). False if none passed.
        /// </summary>
        private static bool FindClearing(out Vector3 best, System.Random rng, float minFromSpawn, float maxFromSpawn, float room,
            IList<(Vector3 point, float minDistance)> keepAway)
        {
            best = default;
            Terrain[] terrains = Terrain.activeTerrains;
            if (terrains.Length == 0) return false;

            Bounds area = default;
            bool any = false;
            var trees = new List<Vector3>();
            foreach (Terrain t in terrains)
            {
                if (t == null || t.terrainData == null) continue;
                var b = new Bounds(t.transform.position + t.terrainData.size * 0.5f, t.terrainData.size);
                if (!any) { area = b; any = true; } else area.Encapsulate(b);
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                    trees.Add(Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position);
            }
            if (!any) return false;

            MapBoundary boundary = MapBoundary.Find();
            HashSet<Collider> walls = boundary.WallColliders;
            Vector3 spawn = SpawnPosition(area.center);

            WaterAreas water = WaterAreas.Find();
            var avoid = new List<(Bounds b, float margin)>();
            foreach (DonkaPhiPisa.Health.KillZone k in UnityEngine.Object.FindObjectsByType<DonkaPhiPisa.Health.KillZone>(FindObjectsSortMode.None))
                if (k.TryGetComponent(out Collider c)) avoid.Add((c.bounds, 10f));
            foreach (DonkaPhiPisa.Levels.LevelExitZone e in UnityEngine.Object.FindObjectsByType<DonkaPhiPisa.Levels.LevelExitZone>(FindObjectsSortMode.None))
                avoid.Add((new Bounds(e.transform.position, Vector3.one), 15f));

            var good = new List<(Vector3 pos, float weight)>();
            for (int i = 0; i < 3000; i++)
            {
                // a random spot in the ring between min and max distance from the spawn (even spread over its area)
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Sqrt(Mathf.Lerp(minFromSpawn * minFromSpawn, maxFromSpawn * maxFromSpawn, (float)rng.NextDouble()));
                var p = new Vector3(spawn.x + Mathf.Cos(ang) * dist, 0f, spawn.z + Mathf.Sin(ang) * dist);
                if (p.x < area.min.x + 10f || p.x > area.max.x - 10f || p.z < area.min.z + 10f || p.z > area.max.z - 10f) continue;
                Terrain terrain = TerrainUnder(p);
                if (terrain == null) continue;
                float Ground(Vector3 q) => terrain.SampleHeight(q) + terrain.transform.position.y;
                p.y = Ground(p);

                bool blocked = false;
                foreach ((Bounds b, float margin) in avoid)
                {
                    Bounds e = b; e.Expand(new Vector3(margin * 2f, 0f, margin * 2f));
                    if (p.x > e.min.x && p.x < e.max.x && p.z > e.min.z && p.z < e.max.z) { blocked = true; break; }
                }
                if (blocked) continue;
                if (keepAway != null)
                    foreach ((Vector3 point, float minDistance) in keepAway)
                        if (FlatDistance(point, p) < minDistance) { blocked = true; break; }
                if (blocked) continue;

                // dry: the whole clearing (candles and stone ring too) clear of the lake and the river
                if (water.InWater(p, room + 1.5f, Ground)) continue;

                // flat: the ground 2.5 m and 4 m out stays within half a metre of the centre
                bool flat = true;
                for (int k = 0; k < 12 && flat; k++)
                {
                    float a = k / 12f * Mathf.PI * 2f, r = k % 2 == 0 ? 2.5f : 4f;
                    var q = p + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (Mathf.Abs(Ground(q) - p.y) > 0.5f) flat = false;
                }
                if (!flat) continue;

                // open: no trees within 4.5 m, no props or rocks in the way
                float nearestTree = 30f;
                foreach (Vector3 t in trees) nearestTree = Mathf.Min(nearestTree, FlatDistance(t, p));
                if (nearestTree < 4.5f) continue;
                bool cluttered = false;
                foreach (Collider c in Physics.OverlapCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 3f, 3.8f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (c is TerrainCollider || walls.Contains(c)) continue;
                    if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue; // loose items
                    if (c.GetComponentInParent<CharacterController>() != null) continue;           // players
                    cluttered = true;
                    break;
                }
                if (cluttered) continue;

                // inside the map's invisible walls and well away from them (checked top-down)
                if (!boundary.Inside(p, spawn)) continue;
                if (boundary.DistanceToWalls(p) < MinFromEdge) continue;
                bool ringInside = true;
                for (int k = 0; k < 8 && ringInside; k++)
                {
                    float a = k / 8f * Mathf.PI * 2f;
                    ringInside = boundary.Inside(p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (room + 1f), spawn);
                }
                if (!ringInside) continue;

                // a good spot: keep it (roomier clearings are a little more likely to be picked)
                good.Add((p, Mathf.Min(nearestTree, 12f)));
            }
            if (good.Count == 0) return false;

            // pick one of the good spots at random, so the altar lands somewhere different every match
            float total = 0f;
            foreach ((Vector3 _, float w) in good) total += w;
            float roll = (float)rng.NextDouble() * total;
            foreach ((Vector3 pos, float w) in good)
            {
                roll -= w;
                if (roll <= 0f) { best = pos; return true; }
            }
            best = good[good.Count - 1].pos;
            return true;
        }

        /// <summary>
        /// Fits the altar to the ground it was put on: the base sinks to the lowest point under it (so there's no gap
        /// on bumpy ground; the high side just goes into the dirt), and the candles, the stone ring and the moss on the
        /// ground each sit on the ground under them, tilted with it.
        /// </summary>
        public static void AlignToGround(Transform altar, bool moveBase)
        {
            float Ground(Vector3 p) => GroundUnder(p, altar);
            Vector3 Normal(Vector3 p) => GroundNormal(p, altar);

            // 1) the base: lowest point under the plinth's footprint
            float lowest = float.MaxValue;
            for (int i = 0; i <= 6; i++)
            for (int j = 0; j <= 4; j++)
            {
                var local = new Vector3((i / 6f - 0.5f) * PlinthSize.x, 0f, (j / 4f - 0.5f) * PlinthSize.z);
                lowest = Mathf.Min(lowest, Ground(altar.TransformPoint(local)));
            }
            if (moveBase && lowest < float.MaxValue * 0.5f)
            {
                Vector3 p = altar.position;
                p.y = lowest - 0.02f;
                altar.position = p;
            }

            // 2) everything that stands on the ground by itself
            void Settle(Transform t, float lift, float maxTilt)
            {
                Vector3 p = t.position;
                float g = Ground(p);
                if (g >= float.MaxValue * 0.5f) return;
                t.position = new Vector3(p.x, g + lift, p.z);
                Quaternion tilt = Quaternion.FromToRotation(Vector3.up, Normal(p));
                tilt = Quaternion.RotateTowards(Quaternion.identity, tilt, maxTilt);
                t.rotation = tilt * Quaternion.Euler(0f, t.rotation.eulerAngles.y, 0f); // same result if run again
            }

            Transform candles = altar.Find("Candles");
            if (candles != null) foreach (Transform c in candles) Settle(c, -0.03f, 12f);

            // each ring stone half sunk into the ground; the lift comes from the stone's own size, so fitting the
            // altar again (the host does it, then every player's game) always gives the same result
            Transform ring = altar.Find("StoneRing");
            if (ring != null)
                foreach (Transform stone in ring)
                {
                    float lift = stone.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null
                        ? mf.sharedMesh.bounds.extents.y * 0.5f : 0.02f;
                    Settle(stone, lift, 25f);
                }

            // the moss clumps on the ground around the base (not the ones on the plinth or the slab)
            Transform moss = altar.Find("Altar/Moss");
            if (moss != null)
                foreach (Transform m in moss)
                {
                    Vector3 local = altar.InverseTransformPoint(m.position);
                    bool offTheBase = Mathf.Abs(local.x) > PlinthSize.x * 0.5f || Mathf.Abs(local.z) > PlinthSize.z * 0.5f;
                    if (offTheBase) Settle(m, -0.01f, 30f);
                }
        }

        /// <summary>Ground height at p: the terrain if there is one, else the first thing hit straight down that isn't the altar
        /// itself or an invisible wall. float.MaxValue if there's nothing.</summary>
        public static float GroundUnder(Vector3 p, Transform ignore)
        {
            float h = WaterAreas.TerrainHeight(p);
            if (!float.IsNaN(h)) return h;
            RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 50f, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
                if (!hit.transform.IsChildOf(ignore) && !IsInvisibleWall(hit.collider)) return hit.point.y;
            return float.MaxValue;
        }

        /// <summary>
        /// Which way the ground faces at p (the terrain's normal, or worked out from three nearby heights; straight up if unknown).
        /// </summary>
        public static Vector3 GroundNormal(Vector3 p, Transform ignore)
        {
            Terrain t = TerrainUnder(p);
            if (t != null)
            {
                Vector3 local = p - t.transform.position;
                return t.terrainData.GetInterpolatedNormal(local.x / t.terrainData.size.x, local.z / t.terrainData.size.z);
            }
            // no terrain: from three nearby heights
            float h0 = GroundUnder(p, ignore), hx = GroundUnder(p + Vector3.right * 0.3f, ignore), hz = GroundUnder(p + Vector3.forward * 0.3f, ignore);
            if (h0 >= float.MaxValue * 0.5f || hx >= float.MaxValue * 0.5f || hz >= float.MaxValue * 0.5f) return Vector3.up;
            return Vector3.Cross(new Vector3(0f, hz - h0, 0.3f), new Vector3(0.3f, hx - h0, 0f)).normalized;
        }

        public static Vector3 SpawnPosition(Vector3 fallback)
        {
            var start = UnityEngine.Object.FindFirstObjectByType<Mirror.NetworkStartPosition>();
            if (start != null) return start.transform.position;
            GameObject sp = GameObject.Find("SpawnPoint");
            return sp != null ? sp.transform.position : fallback;
        }

        public static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        public static bool IsInvisibleWall(Collider c)
        {
            for (Transform t = c.transform; t != null; t = t.parent)
                if (t.name.StartsWith("InvisibleWall")) return true;
            return c.GetComponent<Renderer>() == null && c.GetComponentInChildren<Renderer>() == null &&
                   !(c is TerrainCollider);
        }

        /// <summary>The terrain tile under p (falls back to the active terrain when p is off every tile).</summary>
        public static Terrain TerrainUnder(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, size = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + size.x && p.z >= o.z && p.z <= o.z + size.z) return t;
            }
            return Terrain.activeTerrain;
        }
    }
}
