using System.Collections.Generic;
using DonkaPhiPisa.Levels;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.TPTrees
{
    /// <summary>
    /// Server: picks the trees the brothers marked for TP the Trees, fresh and random every time, and marks them
    /// (a TPTreeMark on each: ribbon, spray paint, cans, puddle). The picks are real forest trees, all the same model
    /// (the leafy birch, Birch1, see MarkedTreeModel) so the ribbon and paint fit every one exactly:
    ///   - thick ones only: at least 0.36 m across at waist height (no skinny trees)
    ///   - 75-125 m from where the team spawned (measured flat)
    ///   - spread out: at least 45 m from each other
    ///   - inside the map's walls and away from them, out of the water and away from the ravine
    /// If a map can't fit all of that, the spacing, then the distance, then (last) the thickness are relaxed step by
    /// step, so the objective always gets its trees. Called by PaddlePieceSpawner when a map rolls TP the Trees.
    /// </summary>
    public static class TPTreeSpawner
    {
        public const float MinFromSpawn = 75f, MaxFromSpawn = 125f;
        public const float MinApart = 45f;
        /// <summary>
        /// The one tree model the brothers mark: the leafy birch "Birch1". Its trunk is a single clean piece up past the
        /// ribbon (no branch comes off below about 2 m on the model), so the ribbon and paint fit it exactly. It's planted all
        /// over both forest maps. Other models are only used if a map has none of it.
        /// </summary>
        public const string MarkedTreeModel = "Birch1";

        /// <summary>How thick a tree has to be (its radius at waist height, m): 0.18 = 0.36 m across.</summary>
        public const float MinTrunkRadius = 0.18f;
        private const float MinFromEdge = 10f, WaterMargin = 2f, RavineMargin = 8f;

        private static readonly List<GameObject> Spawned = new List<GameObject>();

        /// <summary>Where the marked trees are this map (server).</summary>
        public static IReadOnlyList<GameObject> Marks => Spawned;

        private struct Candidate
        {
            public Vector3 position;
            public float distance;
            public string prototype;
            public float width, height, rotation, radius;
            public bool birch;
        }

        /// <summary>Server: takes the paint off last map's trees.</summary>
        [Server]
        public static void ServerRemove()
        {
            foreach (GameObject g in Spawned)
                if (g != null) NetworkServer.Destroy(g);
            Spawned.Clear();
        }

        /// <summary>
        /// Server: marks <paramref name="count"/> random trees. With <paramref name="ribbons"/> (TP the Trees is the objective)
        /// they also get the ribbon that says "TP this one"; without, they're just the brothers' tags (paint, cans, a puddle)
        /// that make the woods look lived-in. Returns how many it could mark.
        /// </summary>
        [Server]
        public static int ServerSpawn(int count, bool ribbons = true)
        {
            ServerRemove();
            GameObject prefab = Resources.Load<GameObject>(TPTreeMark.PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[TPTrees] No tree mark to paint with. Run Tools > Donka Phi Pisa > Objectives > TP the Trees > Build Tree Mark.");
                return 0;
            }
            TPTreeMark template = prefab.GetComponent<TPTreeMark>();

            Vector3 spawn = SpawnAreaPicker.Current != null ? SpawnAreaPicker.Current.transform.position : AltarPlacement.SpawnPosition(Vector3.zero);
            List<Candidate> all = Candidates(spawn, template);
            var rng = new System.Random(Random.Range(0, int.MaxValue) ^ System.Environment.TickCount);

            // try the real rules first, then relax: closer together, then a little further out, then (last) thinner trees
            List<Candidate> picked = null;
            foreach ((float extra, float apart, float thick) in new[]
                     {
                         (0f, MinApart, MinTrunkRadius), (0f, 35f, MinTrunkRadius), (0f, 25f, MinTrunkRadius),
                         (25f, 25f, MinTrunkRadius), (50f, 15f, MinTrunkRadius), (0f, 35f, 0.14f), (50f, 15f, 0.14f), (100f, 0f, 0f),
                     })
            {
                picked = Pick(all, rng, count, MinFromSpawn, MaxFromSpawn + extra, apart, thick);
                if (picked.Count >= count) break;
            }
            if (picked == null || picked.Count == 0)
            {
                Debug.LogWarning("[TPTrees] Couldn't find any trees to mark on this map.");
                return 0;
            }

            var report = new List<string>();
            foreach (Candidate c in picked)
            {
                // on the tree's own pivot and turned like it, so the measured trunk lines up with the one you see
                GameObject go = Object.Instantiate(prefab, c.position, Quaternion.Euler(0f, c.rotation, 0f));
                if (go.TryGetComponent(out TPTreeMark mark))
                {
                    mark.prototype = c.prototype;
                    mark.widthScale = c.width;
                    mark.heightScale = c.height;
                    mark.frontAngle = Random.Range(0f, 360f);
                    mark.objective = ribbons;
                    mark.Layout();
                }
                NetworkServer.Spawn(go);
                Spawned.Add(go);
                report.Add($"{c.distance:F0} m ({c.prototype}, {c.radius * 2f:F2} m thick)");
            }
            Debug.Log($"[TPTrees] {(ribbons ? "Marked" : "Tagged (no ribbons: not the objective)")} {picked.Count} trees, at {string.Join(", ", report)} from the spawn.");
            return picked.Count;
        }

        /// <summary>Every forest tree that could be marked: its world position, how far from the spawn, which model.</summary>
        private static List<Candidate> Candidates(Vector3 spawn, TPTreeMark template)
        {
            var list = new List<Candidate>();
            MapBoundary boundary = MapBoundary.Find();
            WaterAreas water = WaterAreas.Find();
            var ravines = new List<Bounds>();
            foreach (DonkaPhiPisa.Health.KillZone k in Object.FindObjectsByType<DonkaPhiPisa.Health.KillZone>(FindObjectsSortMode.None))
                if (k.TryGetComponent(out Collider col))
                {
                    Bounds b = col.bounds;
                    b.Expand(new Vector3(RavineMargin * 2f, 0f, RavineMargin * 2f));
                    ravines.Add(b);
                }

            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                TerrainData data = t.terrainData;
                TreePrototype[] prototypes = data.treePrototypes;
                float Ground(Vector3 q) => t.SampleHeight(q) + t.transform.position.y;
                foreach (TreeInstance tree in data.treeInstances)
                {
                    if (tree.prototypeIndex < 0 || tree.prototypeIndex >= prototypes.Length) continue;
                    GameObject proto = prototypes[tree.prototypeIndex].prefab;
                    if (proto == null) continue;
                    Vector3 p = Vector3.Scale(tree.position, data.size) + t.transform.position;
                    float d = AltarPlacement.FlatDistance(p, spawn);
                    if (d < MinFromSpawn || d > MaxFromSpawn + 100f) continue; // the furthest any relaxed pass looks

                    bool inRavine = false;
                    foreach (Bounds b in ravines)
                        if (p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z) { inRavine = true; break; }
                    if (inRavine) continue;
                    if (!boundary.Inside(p, spawn) || (boundary.HasWalls && boundary.DistanceToWalls(p) < MinFromEdge)) continue;
                    if (water.InWater(p, WaterMargin, Ground)) continue;

                    // how thick it is at waist height (from the model's measured trunk, scaled like this tree)
                    TPTreeMark.TrunkShape shape = template != null ? template.FindShape(proto.name) : null;
                    float radius = shape != null ? TPTreeMark.MeanRadiusAt(shape, 1f / Mathf.Max(0.1f, tree.heightScale)) * tree.widthScale : 0.1f * tree.widthScale;

                    list.Add(new Candidate
                    {
                        position = p,
                        distance = d,
                        prototype = proto.name,
                        width = tree.widthScale,
                        height = tree.heightScale,
                        radius = radius,
                        rotation = tree.rotation * Mathf.Rad2Deg,
                        birch = proto.name.IndexOf("birch", System.StringComparison.OrdinalIgnoreCase) >= 0,
                    });
                }
            }
            return list;
        }

        /// <summary>
        /// Up to <paramref name="count"/> random trees in the distance range and at least <paramref name="minRadius"/> thick,
        /// each at least <paramref name="apart"/> from the others. Birches first (the paint shows best on their pale bark); other trees only if there aren't enough birches.
        /// </summary>
        private static List<Candidate> Pick(List<Candidate> all, System.Random rng, int count, float min, float max, float apart, float minRadius)
        {
            // only the marked model (Birch1), unless this map has none of it: then birches, then anything
            bool hasModel = all.Exists(c => c.prototype == MarkedTreeModel);
            var birches = new List<Candidate>();
            var others = new List<Candidate>();
            foreach (Candidate c in all)
            {
                if (c.distance < min || c.distance > max || c.radius < minRadius) continue;
                if (hasModel && c.prototype != MarkedTreeModel) continue;
                (c.birch ? birches : others).Add(c);
            }
            Shuffle(birches, rng);
            Shuffle(others, rng);
            birches.AddRange(others);

            var picked = new List<Candidate>();
            foreach (Candidate c in birches)
            {
                bool far = true;
                foreach (Candidate p in picked)
                    if (AltarPlacement.FlatDistance(p.position, c.position) < apart) { far = false; break; }
                if (!far) continue;
                picked.Add(c);
                if (picked.Count == count) break;
            }
            return picked;
        }

        private static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
