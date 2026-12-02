using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// Line-of-sight blocking by terrain trees. Most of the forest's tree prefabs have no collider, so raycasts
    /// (NPCVision) go straight through them. This treats every terrain tree as a solid trunk (a cylinder) instead.
    /// Server only, read-only: it doesn't change the trees or make them solid for players.
    /// </summary>
    public static class TreeOcclusion
    {
        private struct Trunk { public Vector2 xz; public float baseY, top, radius; }

        private static readonly List<Trunk> Trunks = new List<Trunk>();
        private static bool _built;

        /// <summary>True if a tree trunk is between the two points.</summary>
        /// <param name="trunkRadius">Trunk radius at scale 1 (m). Scaled by each tree's width.</param>
        /// <param name="trunkHeight">How tall the blocking part is at scale 1 (m). Scaled by each tree's height.</param>
        public static bool Blocks(Vector3 from, Vector3 to, float trunkRadius = 0.35f, float trunkHeight = 6f)
        {
            if (!_built) Build(trunkRadius, trunkHeight);

            Vector2 a = new Vector2(from.x, from.z), b = new Vector2(to.x, to.z);
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 0.0001f) return false;

            float minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
            float minZ = Mathf.Min(a.y, b.y), maxZ = Mathf.Max(a.y, b.y);

            foreach (Trunk t in Trunks)
            {
                // quick reject: outside the line's bounding box
                if (t.xz.x < minX - t.radius || t.xz.x > maxX + t.radius ||
                    t.xz.y < minZ - t.radius || t.xz.y > maxZ + t.radius) continue;

                // closest point on the line (top-down) to the trunk's centre
                float k = Mathf.Clamp01(Vector2.Dot(t.xz - a, ab) / len2);
                if ((a + ab * k - t.xz).sqrMagnitude > t.radius * t.radius) continue;

                // skip a trunk right at either end (someone standing against a tree can still see/be seen past it)
                if (k * k * len2 < 0.25f || (1f - k) * (1f - k) * len2 < 0.25f) continue;

                // the line's height there must be within the trunk
                float y = Mathf.Lerp(from.y, to.y, k);
                if (y >= t.baseY && y <= t.top) return true;
            }
            return false;
        }

        /// <summary>
        /// Makes a trunk for every tree on the loaded terrains, sized by that tree's scale. Done once per level, so the
        /// sizes passed to the first <see cref="Blocks"/> call are the ones used for the rest of it.
        /// </summary>
        private static void Build(float trunkRadius, float trunkHeight)
        {
            Trunks.Clear();
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                TerrainData data = terrain.terrainData;
                if (data == null) continue;
                Vector3 origin = terrain.GetPosition();
                foreach (TreeInstance tree in data.treeInstances)
                {
                    Vector3 p = origin + Vector3.Scale(tree.position, data.size);
                    Trunks.Add(new Trunk
                    {
                        xz = new Vector2(p.x, p.z),
                        baseY = p.y - 0.5f,
                        top = p.y + trunkHeight * tree.heightScale,
                        radius = trunkRadius * tree.widthScale
                    });
                }
            }
            _built = true;
        }

        // a new level has different trees
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Init()
        {
            Trunks.Clear();
            _built = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => _built = false;
    }
}
