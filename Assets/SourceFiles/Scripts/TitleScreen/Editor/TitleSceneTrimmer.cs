using System.Collections.Generic;
using System.Linq;
using System.Text;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Title Screen > Trim Scene To Camera View: the title scene is a copy of the whole forest
    /// map, but only what TitleCamera sees matters. Removes:
    ///  - top-level objects with nothing inside the camera's view (or only parts hidden by the fog),
    ///  - lights whose reach doesn't touch the view,
    ///  - terrain trees outside the view, past the fog, or hidden behind the ground (a hill or mountain in the way),
    ///  - painted grass / plants (terrain details) in the same places.
    /// The view is widened by a margin so nothing at the edges (or a shadow falling into it) goes missing.
    /// Lists everything in the Console and asks before removing; Ctrl+Z undoes it, and git keeps the old scene.
    /// Never touches cameras, UI, the NetworkManager, sound, the terrain itself, volumes or probes.
    /// </summary>
    public static class TitleSceneTrimmer
    {
        private const string CameraName = "TitleCamera";

        private const float ViewMargin = 5f;  // metres outside the camera's edges that are still kept
        private const float FogVisible = 0.1f; // keep things the fog still lets at least this much of through (10%)

        /// <summary>
        /// Works out what TitleCamera can't see (widened view, cut off where the fog hides things), lists it in the Console,
        /// and removes it if you say yes. Out of Play mode only.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Trim Scene To Camera View", priority = 42)]
        public static void Trim()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Title Trim] Leave Play mode first.");
                return;
            }
            Camera cam = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(c => c.name == CameraName);
            if (cam == null)
            {
                EditorUtility.DisplayDialog("Trim Scene", $"No camera named \"{CameraName}\" in the open scene.", "OK");
                return;
            }

            float keepDistance = Mathf.Min(cam.farClipPlane, FogDistance(FogVisible));
            Plane[] view = GeometryUtility.CalculateFrustumPlanes(cam);
            for (int i = 0; i < view.Length; i++) view[i].distance += ViewMargin; // widen every side
            Vector3 eye = cam.transform.position;

            bool Visible(Bounds b) => GeometryUtility.TestPlanesAABB(view, b) && b.SqrDistance(eye) <= keepDistance * keepDistance;

            // ---- top-level objects ----
            var remove = new List<GameObject>();
            foreach (GameObject root in cam.gameObject.scene.GetRootGameObjects())
            {
                if (Protected(root)) continue;

                bool any = false, seen = false;
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                {
                    any = true;
                    if (Visible(r.bounds)) { seen = true; break; }
                }
                if (!seen)
                    foreach (Light l in root.GetComponentsInChildren<Light>(true))
                    {
                        any = true;
                        if (l.type == LightType.Directional || Visible(new Bounds(l.transform.position, Vector3.one * l.range * 2f)))
                        {
                            seen = true;
                            break;
                        }
                    }
                if (any && !seen) remove.Add(root);
            }

            // ---- terrain trees ----
            var treeCuts = new List<(Terrain terrain, TreeInstance[] keep, int before)>();
            var detailCuts = new List<(Terrain terrain, int layer, int[,] map, int cleared)>();
            int treeTotal = 0, detailTotal = 0;
            foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (terrain.gameObject.scene != cam.gameObject.scene || terrain.terrainData == null) continue;
                TerrainData data = terrain.terrainData;
                TreeInstance[] trees = data.treeInstances;
                var keep = new List<TreeInstance>(trees.Length);
                foreach (TreeInstance tree in trees)
                {
                    Vector3 pos = terrain.transform.position + Vector3.Scale(tree.position, data.size);
                    float height = 20f * Mathf.Max(0.5f, tree.heightScale); // generous: trees are tall
                    var bounds = new Bounds(pos + Vector3.up * height * 0.5f, new Vector3(height * 0.5f, height, height * 0.5f));
                    if (Visible(bounds) && !HiddenByGround(terrain, eye, pos, height)) keep.Add(tree);
                }
                if (keep.Count < trees.Length) treeCuts.Add((terrain, keep.ToArray(), trees.Length));
                treeTotal += trees.Length;

                // grass / small plants painted on the terrain ("details"): clear the patches out of view
                int res = data.detailResolution;
                for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
                {
                    int[,] map = data.GetDetailLayer(0, 0, res, res, layer);
                    int cleared = 0;
                    for (int y = 0; y < res; y++)
                    for (int x = 0; x < res; x++)
                    {
                        if (map[y, x] == 0) continue;
                        detailTotal++;
                        Vector3 cell = terrain.transform.position + new Vector3((x + 0.5f) / res * data.size.x, 0f, (y + 0.5f) / res * data.size.z);
                        cell.y = terrain.SampleHeight(cell) + terrain.transform.position.y;
                        if (Visible(new Bounds(cell + Vector3.up, new Vector3(2f, 2f, 2f))) && !HiddenByGround(terrain, eye, cell, 1.5f)) continue;
                        map[y, x] = 0;
                        cleared++;
                    }
                    if (cleared > 0) detailCuts.Add((terrain, layer, map, cleared));
                }
            }

            // ---- report and ask ----
            int treesRemoved = treeCuts.Sum(t => t.before - t.keep.Length);
            int detailsRemoved = detailCuts.Sum(d => d.cleared);
            Debug.Log($"[Title Trim] Terrain has {treeTotal} trees and {detailTotal} grass/plant patches. " +
                      $"Out of view: {treesRemoved} trees, {detailsRemoved} patches. Keep distance {keepDistance:0} m.");
            if (remove.Count == 0 && treesRemoved == 0 && detailsRemoved == 0)
            {
                EditorUtility.DisplayDialog("Trim Scene", "Nothing to remove: everything is in or near the camera's view.", "OK");
                return;
            }

            var report = new StringBuilder($"[Title Trim] Would remove {remove.Count} objects and {treesRemoved} trees " +
                                           $"(keeping what's within {keepDistance:0} m and in view):\n");
            foreach (GameObject go in remove) report.Append("  - ").Append(go.name).Append('\n');
            foreach (var cut in treeCuts)
                report.Append($"  - {cut.terrain.name}: {cut.before - cut.keep.Length} of {cut.before} trees\n");
            Debug.Log(report.ToString());

            if (!EditorUtility.DisplayDialog("Trim Scene",
                    $"Remove {remove.Count} objects, {treesRemoved} trees and {detailsRemoved} grass patches that TitleCamera can't see?\n\n" +
                    "The full list is in the Console. Ctrl+Z undoes it.",
                    "Remove", "Cancel"))
                return;

            Undo.SetCurrentGroupName("Trim Title Scene");
            int group = Undo.GetCurrentGroup();
            foreach (GameObject go in remove) Undo.DestroyObjectImmediate(go);
            foreach (var cut in treeCuts)
            {
                Undo.RegisterCompleteObjectUndo(cut.terrain.terrainData, "Trim Title Scene");
                cut.terrain.terrainData.treeInstances = cut.keep;
                cut.terrain.Flush();
                EditorUtility.SetDirty(cut.terrain.terrainData);
            }
            foreach (var cut in detailCuts)
            {
                Undo.RegisterCompleteObjectUndo(cut.terrain.terrainData, "Trim Title Scene");
                cut.terrain.terrainData.SetDetailLayer(0, 0, cut.layer, cut.map);
                EditorUtility.SetDirty(cut.terrain.terrainData);
            }
            Undo.CollapseUndoOperations(group);

            EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
            Debug.Log("[Title Trim] Done. Check the Game view, then save (Ctrl+S).");
        }

        /// <summary>
        /// Whether the terrain blocks the camera's view of a whole tree: lines from the camera to its top and to its
        /// middle both pass below the ground somewhere on the way (e.g. trees behind the mountain ridge).
        /// </summary>
        private static bool HiddenByGround(Terrain terrain, Vector3 eye, Vector3 treeBase, float height)
        {
            return Blocked(terrain, eye, treeBase + Vector3.up * height) && Blocked(terrain, eye, treeBase + Vector3.up * height * 0.5f);
        }

        /// <summary>Whether a straight line dips well under the terrain anywhere along the way (checked every couple of metres).</summary>
        private static bool Blocked(Terrain terrain, Vector3 from, Vector3 to)
        {
            const float step = 2f;          // metres between ground checks along the line
            const float clearance = 1f;     // the line must be this far under the ground to count as blocked
            float length = Vector3.Distance(from, to);
            for (float d = step; d < length - step * 2f; d += step)
            {
                Vector3 p = Vector3.Lerp(from, to, d / length);
                float ground = terrain.SampleHeight(p) + terrain.transform.position.y;
                if (p.y < ground - clearance) return true;
            }
            return false;
        }

        /// <summary>Things the title screen needs no matter where they are.</summary>
        private static bool Protected(GameObject root)
        {
            return root.GetComponentInChildren<Camera>(true) != null
                   || root.GetComponentInChildren<Canvas>(true) != null
                   || root.GetComponentInChildren<EventSystem>(true) != null
                   || root.GetComponentInChildren<NetworkManager>(true) != null
                   || root.GetComponentInChildren<NetworkStartPosition>(true) != null
                   || root.GetComponentInChildren<AudioSource>(true) != null
                   || root.GetComponentInChildren<Terrain>(true) != null
                   || root.GetComponentInChildren<Volume>(true) != null
                   || root.GetComponentInChildren<ReflectionProbe>(true) != null;
        }

        /// <summary>How far away something is when the fog lets only this fraction of it through (far, with no fog).</summary>
        private static float FogDistance(float visible)
        {
            if (!RenderSettings.fog) return 10000f;
            float density = Mathf.Max(0.0001f, RenderSettings.fogDensity);
            float k = Mathf.Log(1f / visible);
            switch (RenderSettings.fogMode)
            {
                case FogMode.Linear: return RenderSettings.fogEndDistance;
                case FogMode.Exponential: return k / density;               // e^-(d*x) = visible
                default: return Mathf.Sqrt(k) / density;                    // e^-(d*x)^2 = visible
            }
        }
    }
}
