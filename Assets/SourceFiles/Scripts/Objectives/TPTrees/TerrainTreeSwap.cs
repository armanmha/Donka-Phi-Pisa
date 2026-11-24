using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.TPTrees
{
    /// <summary>
    /// Swaps single terrain trees for real objects (and back), on this machine only, without touching the saved map.
    ///
    /// Terrain trees aren't objects: the terrain draws them all in bulk, so nothing can be attached to one. To put
    /// something exactly on a tree (the TP mark's ribbon and paint), its terrain tree is taken out and a real copy of
    /// the same model is placed at the same spot instead. The first time that happens on a terrain, the terrain gets
    /// its own copy of its TerrainData for this session, so the map asset itself never changes.
    /// </summary>
    public static class TerrainTreeSwap
    {
        private static readonly HashSet<Terrain> Owned = new HashSet<Terrain>();

        /// <summary>The terrain that covers a point (x, z), or null.</summary>
        public static Terrain TerrainAt(Vector3 world)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (world.x >= o.x && world.x <= o.x + s.x && world.z >= o.z && world.z <= o.z + s.z) return t;
            }
            return null;
        }

        /// <summary>This session's copy of the terrain's data (made the first time), so changes don't touch the asset.</summary>
        private static TerrainData Own(Terrain terrain)
        {
            Owned.RemoveWhere(t => t == null);
            if (Owned.Contains(terrain)) return terrain.terrainData;
            TerrainData copy = Object.Instantiate(terrain.terrainData);
            copy.name = terrain.terrainData.name + " (this session)";
            terrain.terrainData = copy;
            if (terrain.TryGetComponent(out TerrainCollider col)) col.terrainData = copy;
            Owned.Add(terrain);
            return copy;
        }

        /// <summary>
        /// Takes out the terrain tree of model <paramref name="prototype"/> standing at <paramref name="world"/> (within 30 cm).
        /// Returns the tree's prefab (to place a copy of) and the removed tree (to put back later); false if there's none.
        /// </summary>
        public static bool Remove(Vector3 world, string prototype, out Terrain terrain, out TreeInstance removed, out GameObject prefab)
        {
            removed = default;
            prefab = null;
            terrain = TerrainAt(world);
            if (terrain == null) return false;
            TerrainData data = terrain.terrainData;
            TreePrototype[] prototypes = data.treePrototypes;
            TreeInstance[] trees = data.treeInstances;
            Vector3 o = terrain.transform.position, size = data.size;
            int best = -1;
            float bestDistance = 0.3f;
            for (int i = 0; i < trees.Length; i++)
            {
                int p = trees[i].prototypeIndex;
                if (p < 0 || p >= prototypes.Length || prototypes[p].prefab == null || prototypes[p].prefab.name != prototype) continue;
                Vector3 at = Vector3.Scale(trees[i].position, size) + o;
                float d = new Vector2(at.x - world.x, at.z - world.z).magnitude;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            if (best < 0) return false;

            removed = trees[best];
            prefab = prototypes[removed.prototypeIndex].prefab;
            data = Own(terrain);
            var list = new List<TreeInstance>(data.treeInstances);
            list.RemoveAt(best);
            data.SetTreeInstances(list.ToArray(), false);
            return true;
        }

        /// <summary>Puts a tree taken out with <see cref="Remove"/> back (if its terrain is still there).</summary>
        public static void Restore(Terrain terrain, TreeInstance tree)
        {
            if (terrain == null || terrain.terrainData == null) return;
            var list = new List<TreeInstance>(terrain.terrainData.treeInstances) { tree };
            terrain.terrainData.SetTreeInstances(list.ToArray(), false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Owned.Clear();
    }
}
