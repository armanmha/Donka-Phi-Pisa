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
        private static UnityEngine.SceneManagement.Scene _builtForScene; // which map the built NavMesh belongs to (a new map needs its own)

        /// <summary>True while BuildAsync is running.</summary>
        public static bool Building { get; private set; }

        /// <summary>The built NavMesh is from an earlier map: drop it, so this map gets its own.</summary>
        private static void DropStale()
        {
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (_instance.valid && _builtForScene != scene)
            {
                _instance.Remove();
                _instance = default;
            }
        }

        /// <summary>
        /// Server: builds this map's NavMesh in the background (big forest maps take a moment; doing it in one go would
        /// freeze the host). Waits for it. Does nothing if the map already has one.
        /// </summary>
        public static System.Collections.IEnumerator BuildAsync()
        {
            while (Building) yield return null;
            DropStale();
            if (HasAny()) yield break;
            Building = true;
            try
            {
                Bounds bounds = LevelBounds();
                var sources = new List<NavMeshBuildSource>();
                NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
                sources.RemoveAll(IsDynamic);
                NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
                var data = new NavMeshData(settings.agentTypeID);
                _instance = NavMesh.AddNavMeshData(data);
                _builtForScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                float started = Time.realtimeSinceStartup;
                AsyncOperation op = NavMeshBuilder.UpdateNavMeshDataAsync(data, settings, sources, bounds);
                while (op != null && !op.isDone) yield return null;
                Debug.Log($"[RuntimeNavMesh] Built this map's NavMesh from {sources.Count} colliders in {Time.realtimeSinceStartup - started:0.0} s.");
            }
            finally { Building = false; }
        }

        /// <summary>Builds a NavMesh if the scene has none at all. True if one exists afterwards.</summary>
        public static bool Ensure()
        {
            DropStale();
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
            _builtForScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            Debug.Log($"[RuntimeNavMesh] Built a NavMesh from {sources.Count} colliders.");
            return HasAny();
        }

        private static bool HasAny() => NavMesh.CalculateTriangulation().vertices.Length > 0;

        /// <summary>
        /// Colliders left out of the NavMesh: triggers, anything marked NavMeshIgnore, and networked objects (they move or get picked up).
        /// </summary>
        private static bool IsDynamic(NavMeshBuildSource source)
        {
            Component c = source.component;
            if (c == null) return false;
            if (c is Collider col && col.isTrigger) return true;
            if (c.GetComponentInParent<NavMeshIgnore>() != null) return true;
            return c.GetComponentInParent<NetworkIdentity>() != null;
        }

        /// <summary>
        /// A box around all the level's solid, non-networked colliders (capped at 800 x 200 x 800 m) to build the NavMesh in.
        /// </summary>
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
        private static void ResetStatics() { _instance = default; _builtForScene = default; Building = false; }
#endif
    }
}
