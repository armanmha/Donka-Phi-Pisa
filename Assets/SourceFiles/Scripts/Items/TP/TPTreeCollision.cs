using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Server: gives the forest's trees real shapes for TP. Terrain trees only have a simple trunk collider (some none at
    /// all), so thrown rolls flew through the branches and the paper fell through them to the ground.
    ///
    /// While a roll is flying, the trees around it get a collider in their exact shape (trunk, branches and leaves; baked
    /// from each tree model by Tools > Donka Phi Pisa > Objectives > TP the Trees > Build Tree Mark, into
    /// Resources/TPTreeCollision). The roll bounces off branches and gets caught in them, and its paper lands on and drapes
    /// over them. Trees a roll actually touched keep their collider (a roll stuck up there stays up there, the paper stays
    /// draped); the others are taken away again a few seconds after the roll has gone, so this costs nothing the rest of
    /// the time. Players never collide with these (they only exist for TP and items), and they only exist on the host,
    /// where thrown items are simulated.
    ///
    /// The trees' own simple colliders (a capsule round the trunk as tall as the whole tree, which keeps players out of
    /// trunks) are left out for TP: a roll up in the air ignores the terrain (and with it the terrain trees' capsules) and
    /// only hits these real shapes; the paper's casts skip those capsules too. See <see cref="IsSimpleTreeCollider"/>.
    /// </summary>
    public static class TPTreeCollision
    {
        public const string MeshFolder = "TPTreeCollision";
        private const float CellSize = 12f;
        private const float DropAfter = 4f;

        private class Proxy
        {
            public GameObject go;
            public MeshCollider collider;
            public float lastNeeded;
            public bool keep;
        }

        private struct TreeRef
        {
            public Vector3 position;
            public float rotation, width, height;
            public string prototype;
        }

        private static readonly Dictionary<Vector2Int, List<TreeRef>> Grid = new Dictionary<Vector2Int, List<TreeRef>>();
        private static readonly Dictionary<Vector3Int, Proxy> Proxies = new Dictionary<Vector3Int, Proxy>();
        private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();
        private static readonly HashSet<Collider> ProxyColliders = new HashSet<Collider>();
        /// <summary>Placed tree copies' own simple colliders (the tall trunk capsule): TP ignores them.</summary>
        private static readonly HashSet<Collider> SimpleColliders = new HashSet<Collider>();
        private static readonly HashSet<string> Missing = new HashSet<string>();
        private static readonly Dictionary<Terrain, int> GridFor = new Dictionary<Terrain, int>();
        private static Transform _root;

        /// <summary>Fast to cook and to collide with (the trees are big meshes, made on the fly while a roll flies).</summary>
        private const MeshColliderCookingOptions Cooking = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.EnableMeshCleaning |
                                                              MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
        private static float _nextCleanup, _nextIgnore;

        /// <summary>True if this collider is one of the TP tree shapes.</summary>
        public static bool IsTreeShape(Collider c) => c != null && ProxyColliders.Contains(c);

        /// <summary>
        /// True if a hit at <paramref name="point"/> on <paramref name="c"/> is a tree's simple collider, which TP ignores:
        /// a placed tree copy's trunk capsule, or a terrain hit above the ground (that's a terrain tree's capsule).
        /// </summary>
        public static bool IsSimpleTreeCollider(Collider c, Vector3 point)
        {
            if (c == null) return false;
            if (SimpleColliders.Contains(c)) return true;
            if (c is TerrainCollider tc && tc.TryGetComponent(out Terrain t) && t.terrainData != null)
                return point.y > t.SampleHeight(point) + t.transform.position.y + 0.06f;
            return false;
        }

        /// <summary>Makes these colliders (a thrown roll's) ignore every placed tree copy's simple collider.</summary>
        public static void IgnoreSimpleColliders(Collider[] mine)
        {
            SimpleColliders.RemoveWhere(c => c == null);
            foreach (Collider s in SimpleColliders)
                foreach (Collider m in mine)
                    if (m != null) Physics.IgnoreCollision(m, s, true);
        }

        /// <summary>Server: the trees within <paramref name="radius"/> of <paramref name="point"/> get their real shape now.</summary>
        public static void EnsureAround(Vector3 point, float radius)
        {
            RefreshGrid();
            float now = Time.time;
            int r = Mathf.CeilToInt(radius / CellSize);
            var cell = new Vector2Int(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.z / CellSize));
            for (int dx = -r; dx <= r; dx++)
            for (int dz = -r; dz <= r; dz++)
            {
                if (!Grid.TryGetValue(new Vector2Int(cell.x + dx, cell.y + dz), out List<TreeRef> trees)) continue;
                foreach (TreeRef t in trees)
                {
                    if (new Vector2(t.position.x - point.x, t.position.z - point.z).sqrMagnitude > radius * radius) continue;
                    Vector3Int key = Key(t.position);
                    if (!Proxies.TryGetValue(key, out Proxy p) || p.go == null)
                    {
                        p = Make(t);
                        if (p == null) continue;
                        Proxies[key] = p;
                    }
                    p.lastNeeded = now;
                }
            }
            Cleanup(now);
        }

        /// <summary>Server: a roll touched this tree shape: it stays (so whatever got caught up there stays up there).</summary>
        public static void Keep(Collider c)
        {
            if (!IsTreeShape(c)) return;
            foreach (Proxy p in Proxies.Values)
                if (p.collider == c) { p.keep = true; return; }
        }

        /// <summary>
        /// Gives a placed copy of a tree (e.g. a marked TP tree) its real shape for TP too, for good. Returns the collider.
        /// </summary>
        public static Collider AttachTo(Transform tree, string prototype)
        {
            Mesh mesh = MeshFor(prototype);
            if (mesh == null || tree == null) return null;
            // the copy's own simple collider (the tall trunk capsule) is left to players; TP ignores it
            foreach (Collider simple in tree.GetComponentsInChildren<Collider>(true)) SimpleColliders.Add(simple);
            var go = new GameObject("TP Tree Shape");
            go.transform.SetParent(tree, false);
            var col = go.AddComponent<MeshCollider>();
            col.cookingOptions = Cooking;
            col.sharedMesh = mesh;
            ProxyColliders.Add(col);
            IgnorePlayers(col);
            return col;
        }

        // ---------------- the trees ----------------

        private static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 10f), Mathf.RoundToInt(p.y * 10f), Mathf.RoundToInt(p.z * 10f));

        /// <summary>Indexes every terrain tree by where it is (again whenever a terrain's trees change).</summary>
        private static void RefreshGrid()
        {
            bool changed = false;
            foreach (Terrain t in Terrain.activeTerrains)
                if (t != null && t.terrainData != null && (!GridFor.TryGetValue(t, out int n) || n != t.terrainData.treeInstanceCount)) changed = true;
            if (!changed && GridFor.Count == Terrain.activeTerrains.Length) return;

            Grid.Clear();
            GridFor.Clear();
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                TerrainData data = t.terrainData;
                TreePrototype[] prototypes = data.treePrototypes;
                foreach (TreeInstance tree in data.treeInstances)
                {
                    if (tree.prototypeIndex < 0 || tree.prototypeIndex >= prototypes.Length || prototypes[tree.prototypeIndex].prefab == null) continue;
                    var r = new TreeRef
                    {
                        position = Vector3.Scale(tree.position, data.size) + t.transform.position,
                        rotation = tree.rotation * Mathf.Rad2Deg,
                        width = tree.widthScale,
                        height = tree.heightScale,
                        prototype = prototypes[tree.prototypeIndex].prefab.name,
                    };
                    var cell = new Vector2Int(Mathf.FloorToInt(r.position.x / CellSize), Mathf.FloorToInt(r.position.z / CellSize));
                    if (!Grid.TryGetValue(cell, out List<TreeRef> list)) Grid[cell] = list = new List<TreeRef>();
                    list.Add(r);
                }
                GridFor[t] = data.treeInstanceCount;
            }
        }

        /// <summary>The baked collision shape for a tree model (cached), or null with a one-time warning if it hasn't been baked.</summary>
        private static Mesh MeshFor(string prototype)
        {
            if (Meshes.TryGetValue(prototype, out Mesh m)) return m;
            m = Resources.Load<Mesh>(MeshFolder + "/" + prototype);
            Meshes[prototype] = m;
            if (m == null && Missing.Add(prototype))
                Debug.LogWarning($"[TPTrees] No TP collision shape for the tree model \"{prototype}\", so TP goes through its branches. " +
                                 "Run Tools > Donka Phi Pisa > Objectives > TP the Trees > Build Tree Mark (or Bake Tree Collision Only).");
            return m;
        }

        /// <summary>
        /// Makes the real-shape collider for one terrain tree (placed, turned and scaled like it, players ignore it). Null if there's no shape.
        /// </summary>
        private static Proxy Make(TreeRef t)
        {
            Mesh mesh = MeshFor(t.prototype);
            if (mesh == null) return null;
            if (_root == null) _root = new GameObject("TP Tree Shapes (host)").transform;
            var go = new GameObject("TP Tree Shape (" + t.prototype + ")");
            go.transform.SetParent(_root, false);
            go.transform.SetPositionAndRotation(t.position, Quaternion.Euler(0f, t.rotation, 0f));
            go.transform.localScale = new Vector3(t.width, t.height, t.width);
            var col = go.AddComponent<MeshCollider>();
            col.cookingOptions = Cooking;
            col.sharedMesh = mesh;
            ProxyColliders.Add(col);
            IgnorePlayers(col);
            return new Proxy { go = go, collider = col };
        }

        /// <summary>Players walk through these (they're only for TP and thrown items).</summary>
        private static void IgnorePlayers(Collider col)
        {
            foreach (CharacterController cc in Object.FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                if (cc != null) Physics.IgnoreCollision(cc, col, true);
        }

        /// <summary>
        /// Every couple of seconds makes newly joined players walk through the shapes too; every second removes shapes
        /// nothing has needed for <see cref="DropAfter"/> seconds (unless a roll touched them).
        /// </summary>
        private static void Cleanup(float now)
        {
            // players who joined since: they walk through the kept shapes too
            if (now >= _nextIgnore)
            {
                _nextIgnore = now + 2f;
                foreach (Collider c in ProxyColliders) if (c != null) IgnorePlayers(c);
            }
            if (now < _nextCleanup) return;
            _nextCleanup = now + 1f;
            var drop = new List<Vector3Int>();
            foreach (KeyValuePair<Vector3Int, Proxy> kv in Proxies)
            {
                Proxy p = kv.Value;
                if (p.go == null) { drop.Add(kv.Key); continue; }
                if (p.keep || now - p.lastNeeded < DropAfter) continue;
                ProxyColliders.Remove(p.collider);
                Object.Destroy(p.go);
                drop.Add(kv.Key);
            }
            foreach (Vector3Int k in drop) Proxies.Remove(k);
            ProxyColliders.RemoveWhere(c => c == null);
        }

        /// <summary>Clears all the cached trees and shapes when Play starts (they'd survive between runs with domain reload off).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Grid.Clear();
            Proxies.Clear();
            Meshes.Clear();
            ProxyColliders.Clear();
            SimpleColliders.Clear();
            Missing.Clear();
            GridFor.Clear();
            _root = null;
        }
    }
}
