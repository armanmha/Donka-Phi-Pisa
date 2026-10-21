using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Server: makes sure there's a NavMesh for the NPC to walk on. If the scene doesn't have a baked one,
    /// it builds one at startup from the level's colliders (skipping players, items and anything networked).
    /// No package or baking step needed. If you later install AI Navigation and bake a NavMeshSurface, this skips itself.
    /// Note for builds: MeshColliders need "Read/Write" enabled on their mesh to be included.
    /// </summary>
    public static class RuntimeNavMesh
    {
        private static NavMeshDataInstance _instance;

        /// <summary>Builds a NavMesh if the scene has none at all. True if one exists afterwards.</summary>
        public static bool Ensure()
        {
            if (HasAny()) return true;

            Bounds bounds = LevelBounds();
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            sources.RemoveAll(IsDynamic);

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0); // the default "Humanoid" agent
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) return false;

            if (_instance.valid) _instance.Remove();
            _instance = NavMesh.AddNavMeshData(data);
            Debug.Log($"[RuntimeNavMesh] Built a NavMesh from {sources.Count} colliders.");
            return HasAny();
        }

        private static bool HasAny() => NavMesh.CalculateTriangulation().vertices.Length > 0;

        private static bool IsDynamic(NavMeshBuildSource source)
        {
            Component c = source.component;
            if (c == null) return false;
            if (c is Collider col && col.isTrigger) return true;
            if (c.GetComponentInParent<NavMeshIgnore>() != null) return true;
            return c.GetComponentInParent<NetworkIdentity>() != null;
        }

        private static Bounds LevelBounds()
        {
            bool any = false;
            Bounds b = default;
            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c.isTrigger || c.GetComponentInParent<NetworkIdentity>() != null) continue;
                if (!any) { b = c.bounds; any = true; }
                else b.Encapsulate(c.bounds);
            }
            if (!any) b = new Bounds(Vector3.zero, Vector3.one * 100f);
            b.Expand(2f);
            b.size = Vector3.Min(b.size, new Vector3(800f, 200f, 800f));
            return b;
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = default;
#endif
    }
}
