using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// Finds the water in a map (the lake and river planes) so things aren't placed in it.
    ///
    /// The forest's water is one big flat plane (named "Plane" under "Lake", with the Water material) that covers
    /// much more than the water you see: it only shows where the terrain dips below it (the river bed, the lake).
    /// So "in the water" means: under that plane's outline AND the ground there is below the water's surface.
    /// </summary>
    public class WaterAreas
    {
        private struct Area { public Bounds Bounds; public float Surface; public Collider Collider; }

        private readonly List<Area> _areas = new List<Area>();

        public int Count => _areas.Count;

        /// <summary>Scans the open scene(s) for anything that looks like water (by name, material or shader).</summary>
        public static WaterAreas Find()
        {
            var result = new WaterAreas();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!LooksLikeWater(r)) continue;
                result._areas.Add(new Area
                {
                    Bounds = r.bounds,
                    Surface = r.bounds.max.y,
                    Collider = r.GetComponent<Collider>(),
                });
            }
            return result;
        }

        /// <summary>True if the renderer, one of its parents, or one of its materials/shaders has a water word (water, lake,
        /// river...) in its name.</summary>
        public static bool LooksLikeWater(Renderer r)
        {
            if (r == null) return false;
            for (Transform t = r.transform; t != null; t = t.parent)
                if (IsWaterWord(t.name)) return true;
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                if (IsWaterWord(m.name)) return true;
                if (m.shader != null && IsWaterWord(m.shader.name)) return true;
            }
            return false;
        }

        private static bool IsWaterWord(string s)
        {
            s = s.ToLowerInvariant();
            return s.Contains("water") || s.Contains("lake") || s.Contains("river") || s.Contains("pond") || s.Contains("stream");
        }

        /// <summary>True if this collider is a water surface (so a ray that hits it didn't find ground).</summary>
        public bool IsWater(Collider c)
        {
            if (c == null) return false;
            foreach (Area a in _areas) if (a.Collider == c) return true;
            return false;
        }

        /// <summary>
        /// True if <paramref name="point"/>, or the ground anywhere within <paramref name="margin"/> metres of it,
        /// is under water. <paramref name="groundAt"/> gives the ground height at an (x, z) spot.
        /// </summary>
        public bool InWater(Vector3 point, float margin, System.Func<Vector3, float> groundAt)
        {
            foreach (Area a in _areas)
            {
                Bounds b = a.Bounds;
                b.Expand(new Vector3(margin * 2f, 0f, margin * 2f));
                if (point.x < b.min.x || point.x > b.max.x || point.z < b.min.z || point.z > b.max.z) continue;

                // the spot itself, then two rings around it
                if (Under(a, point, groundAt)) return true;
                if (margin <= 0f) continue;
                for (int ring = 1; ring <= 2; ring++)
                {
                    float r = margin * ring / 2f;
                    for (int k = 0; k < 10; k++)
                    {
                        float ang = k / 10f * Mathf.PI * 2f;
                        if (Under(a, point + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r), groundAt)) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// True if someone with their feet at <paramref name="feet"/> is standing in the water: over a water area, the
        /// ground there is below the surface, and they're down at the water (not on a bridge or a jetty above it).
        /// </summary>
        public bool Wading(Vector3 feet)
        {
            foreach (Area a in _areas)
            {
                Bounds b = a.Bounds;
                if (feet.x < b.min.x || feet.x > b.max.x || feet.z < b.min.z || feet.z > b.max.z) continue;
                if (feet.y > a.Surface + 0.35f) continue;
                float ground = TerrainHeight(feet);
                if (float.IsNaN(ground) || ground < a.Surface + 0.05f) return true;
            }
            return false;
        }

        private static bool Under(Area a,Vector3 p, System.Func<Vector3, float> groundAt)
        {
            if (p.x < a.Bounds.min.x || p.x > a.Bounds.max.x || p.z < a.Bounds.min.z || p.z > a.Bounds.max.z) return false;
            return groundAt(p) < a.Surface + 0.15f; // the shore counts too
        }

        /// <summary>The terrain height at (x, z), or NaN if there's no terrain there.</summary>
        public static float TerrainHeight(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z)
                    return t.SampleHeight(p) + o.y;
            }
            return float.NaN;
        }
    }
}
