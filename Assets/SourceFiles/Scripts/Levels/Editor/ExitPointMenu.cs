using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Objectives.OldPaddle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Levels.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Levels > Suggest Exit Points For Open Scene
    ///
    /// Places 4 ExitPoints (under an "ExitPoints" object) near the edge of the map for you to look over and save.
    /// Each match the game parks the Pledge Van at one of them. A spot has to be:
    ///   - inside the invisible walls, 10-30 m from them (near the edge, where a road out would be)
    ///   - room for the van (6 x 2.5 m) and the team beside it: level (under 7°) and smooth (no bump over 18 cm), no trees or props in the way
    ///   - at least 10 m from water, 20 m from the ravine, and 100 m from every spawn area
    /// and the four are spread around the map (120 m+ apart where possible). The van parks along the wall with its
    /// door facing into the map. The next scene comes from the map's existing exit, if it has one.
    /// </summary>
    public static class ExitPointMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Levels/";
        private const int Count = 4;
        private const float Grid = 6f, MinWall = 10f, MaxWall = 30f, MinWater = 10f, MinDeath = 20f, MinFromSpawn = 100f;

        /// <summary>
        /// The menu item: checks every 6 m grid spot near the walls against the rules above, picks the 4 best spread
        /// around the map, and replaces the scene's "ExitPoints" with them (undoable), logging a report.
        /// </summary>
        [MenuItem(Menu + "Suggest Exit Points For Open Scene", priority = 1)]
        public static void Suggest()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Exit] Leave Play mode first."); return; }
            Terrain[] terrains = Terrain.activeTerrains;
            if (terrains.Length == 0) { Debug.LogWarning("[Exit] No terrain in the open scene."); return; }
            Transform existingRoot = FindRoot("ExitPoints");
            if (existingRoot != null && existingRoot.childCount > 0 &&
                !EditorUtility.DisplayDialog("Exit Points", "This scene already has exit points. Replace them with new suggestions?", "Replace", "Cancel"))
                return;

            MapBoundary boundary = MapBoundary.Find();
            if (!boundary.HasWalls) { Debug.LogWarning("[Exit] This map has no InvisibleWalls, so there's no edge to put exits on."); return; }
            WaterAreas water = WaterAreas.Find();
            var death = new List<Bounds>();
            foreach (DonkaPhiPisa.Health.KillZone k in Object.FindObjectsByType<DonkaPhiPisa.Health.KillZone>(FindObjectsSortMode.None))
                if (k.TryGetComponent(out Collider c)) death.Add(c.bounds);
            var spawns = new List<Vector3>();
            foreach (SpawnArea a in Object.FindObjectsByType<SpawnArea>(FindObjectsSortMode.None)) spawns.Add(a.transform.position);
            var trees = new List<Vector3>();
            Bounds area = default;
            bool any = false;
            foreach (Terrain t in terrains)
            {
                if (t == null || t.terrainData == null) continue;
                var b = new Bounds(t.transform.position + t.terrainData.size * 0.5f, t.terrainData.size);
                if (!any) { area = b; any = true; } else area.Encapsulate(b);
                foreach (TreeInstance tree in t.terrainData.treeInstances)
                    trees.Add(Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position);
            }

            string nextScene = GuessNextScene();
            float Ground(Vector3 p) { float h = WaterAreas.TerrainHeight(p); return float.IsNaN(h) ? p.y : h; }

            var spots = new List<(Vector3 pos, Quaternion rot, float open, float rough)>();
            int nx = Mathf.CeilToInt(area.size.x / Grid), nz = Mathf.CeilToInt(area.size.z / Grid);
            try
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    if (ix % 8 == 0) EditorUtility.DisplayProgressBar("Exit Points", "Checking the edges of the map...", ix / (float)nx);
                    for (int iz = 0; iz < nz; iz++)
                    {
                        var p = new Vector3(area.min.x + (ix + 0.5f) * Grid, 0f, area.min.z + (iz + 0.5f) * Grid);
                        p.y = Ground(p);
                        float wall = boundary.DistanceToWalls(p);
                        if (wall < MinWall || wall > MaxWall) continue;
                        bool farFromSpawns = true;
                        foreach (Vector3 s in spawns) if (Flat(s, p) < MinFromSpawn) { farFromSpawns = false; break; }
                        if (!farFromSpawns) continue;
                        if (!boundary.Inside(p, p)) continue;

                        // park along the wall, door (the van's right side) facing into the map
                        if (!boundary.NearestWall(p, out Vector3 along, out Vector3 onWall)) continue;
                        Vector3 inward = p - onWall; inward.y = 0f; inward.Normalize();
                        Vector3 forward = along;
                        if (Vector3.Dot(Vector3.Cross(Vector3.up, forward), inward) < 0f) forward = -forward; // right side = inward
                        Quaternion rot = Quaternion.LookRotation(forward);

                        // room for the van and the team: level, smooth ground (no bumps), no trees, no props
                        bool ok = true;
                        Vector3 right = rot * Vector3.right;
                        if (!ExitPoint.MeasureGround(p, rot.eulerAngles.y, out float groundY, out _, out float slope, out float bump)) continue;
                        if (slope > ExitPoint.MaxSlope || bump > ExitPoint.MaxBump) continue;
                        p.y = groundY;
                        float nearestTree = 20f;
                        foreach (Vector3 tr in trees) nearestTree = Mathf.Min(nearestTree, Flat(tr, p));
                        if (nearestTree < 4.5f) continue;
                        foreach (Collider c in Physics.OverlapBox(p + Vector3.up * 1.5f + right * 0.6f, new Vector3(2.4f, 1.3f, 3.4f), rot, ~0, QueryTriggerInteraction.Ignore))
                            if (!(c is TerrainCollider) && !boundary.WallColliders.Contains(c)) { ok = false; break; }
                        if (!ok) continue;
                        if (water.InWater(p, MinWater, Ground)) continue;
                        foreach (Bounds d in death)
                        {
                            Bounds e = d; e.Expand(new Vector3(MinDeath * 2f, 0f, MinDeath * 2f));
                            if (p.x > e.min.x && p.x < e.max.x && p.z > e.min.z && p.z < e.max.z) { ok = false; break; }
                        }
                        if (!ok) continue;
                        spots.Add((p, rot, nearestTree, slope * 0.5f + bump * 40f));
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            if (spots.Count == 0)
            {
                Debug.LogWarning("[Exit] No spot near the edge passes every check. Place ExitPoints by hand (GameObject with an ExitPoint component).");
                return;
            }

            // spread them out around the map
            var chosen = new List<(Vector3 pos, Quaternion rot, float open, float rough)>();
            foreach (float minApart in new[] { 120f, 90f, 60f, 0f })
            {
                while (chosen.Count < Count)
                {
                    int best = -1;
                    float bestScore = float.MinValue;
                    for (int i = 0; i < spots.Count; i++)
                    {
                        float apart = float.MaxValue;
                        foreach (var c in chosen) apart = Mathf.Min(apart, Flat(c.pos, spots[i].pos));
                        if (chosen.Count > 0 && apart < minApart) continue;
                        float score = (chosen.Count == 0 ? 0f : Mathf.Min(apart, 250f)) + spots[i].open * 3f - spots[i].rough * 6f; // prefer the smoothest ground
                        if (score > bestScore) { bestScore = score; best = i; }
                    }
                    if (best < 0) break;
                    chosen.Add(spots[best]);
                    spots.RemoveAt(best);
                }
                if (chosen.Count >= Count) break;
            }

            if (existingRoot != null) Undo.DestroyObjectImmediate(existingRoot.gameObject);
            var root = new GameObject("ExitPoints");
            Undo.RegisterCreatedObjectUndo(root, "Suggest Exit Points");
            var report = new StringBuilder($"[Exit] {chosen.Count} exit points for {EditorSceneManager.GetActiveScene().name} (the van leaves for \"{nextScene}\"):\n");
            for (int i = 0; i < chosen.Count; i++)
            {
                var go = new GameObject($"ExitPoint_{i + 1}");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(chosen[i].pos, chosen[i].rot);
                go.AddComponent<ExitPoint>().nextScene = nextScene;
                float nearestSpawn = float.MaxValue;
                foreach (Vector3 s in spawns) nearestSpawn = Mathf.Min(nearestSpawn, Flat(s, chosen[i].pos));
                report.AppendLine($"  {go.name} at ({chosen[i].pos.x:F0}, {chosen[i].pos.y:F1}, {chosen[i].pos.z:F0}): " +
                                  $"{boundary.DistanceToWalls(chosen[i].pos):F0} m from the walls" +
                                  (spawns.Count > 0 ? $", {nearestSpawn:F0} m from the nearest spawn area" : "") +
                                  $", nearest tree {chosen[i].open:F0} m" +
                                  (ExitPoint.MeasureGround(chosen[i].pos, chosen[i].rot.eulerAngles.y, out _, out _, out float sl, out float bu) ? $", ground tilt {sl:F1}°, bumps {bu * 100f:F0} cm" : ""));
            }
            if (spawns.Count == 0) report.AppendLine("  (This map has no spawn areas yet: run Suggest Spawn Areas first so exits keep away from them.)");
            Debug.Log(report.ToString());

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        }

        /// <summary>The scene the map's existing exit leads to; otherwise a guess from the map's name.</summary>
        private static string GuessNextScene()
        {
            LevelExitZone existing = Object.FindAnyObjectByType<LevelExitZone>();
            if (existing != null && !string.IsNullOrEmpty(existing.nextScene)) return existing.nextScene;
            string scene = EditorSceneManager.GetActiveScene().name;
            if (scene == "Forest1") return "Forest2";
            return "Camp";
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static Transform FindRoot(string name)
        {
            foreach (GameObject g in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (g.name == name) return g.transform;
            return null;
        }
    }
}
