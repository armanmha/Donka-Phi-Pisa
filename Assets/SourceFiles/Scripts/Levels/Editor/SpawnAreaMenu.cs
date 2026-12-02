using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Levels.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Levels > Suggest Spawn Areas For Open Scene
    ///
    /// Scores the whole map and places 4 SpawnAreas (under a "SpawnAreas" object) at the best starting spots, for
    /// you to look over, move if you like, and save. Each match the game starts the team at one of them.
    ///
    /// A spot has to be:
    ///   - inside the invisible walls and at least 40 m from them (deeper inside scores higher)
    ///   - at least 8 m from any water (lake, river), 15 m from the ravine's death zone, 60 m from the exit
    ///   - flat (within 0.4 m over a 5 m radius), no tree within 3 m, no rock or prop within 4 m
    ///   - open ground around it: no hill or mountain climbing more than 3 m within 12 m, or 6 m within 30 m
    ///     (lower is better: a spot with open land all around scores higher)
    ///   - at least 25 m from the landmarks (Campsite, Abandoned Site, Scrapyard...): you start in the woods
    ///   - with room around it for the altar (75-125 m out must be mostly inside the map)
    /// and the four are well apart (110 m+ when the map allows) without being pushed out to the edges: being deep
    /// inside the map counts as much as being far from the others. The map's existing SpawnPoint is used as the
    /// first area only if it passes every one of these checks too.
    /// </summary>
    public static class SpawnAreaMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Levels/";
        private const int AreaCount = 4;
        private const float Grid = 6f;
        private const float MinFromWall = 40f, MinFromWater = 8f, MinFromDeath = 15f, MinFromExit = 60f;
        private const float FlatRadius = 5f, FlatTolerance = 0.4f, MinFromTree = 3f, ClearRadius = 4f, MinFromLandmark = 25f;
        private static readonly string[] LandmarkWords = { "campsite", "camp", "site", "scrapyard", "yard", "cabin", "shack", "house" };

        private struct Spot
        {
            public Vector3 Pos;
            public float Open;      // distance to the nearest tree (capped): roomier is better
            public float Inside;    // distance to the nearest invisible wall: deeper inside is better
            public float Rise;      // how much the ground climbs within 30 m (a hill or mountain right there)
            public string Notes;
        }

        /// <summary>
        /// The menu item: scores every grid spot, picks the 4 best (the map's own SpawnPoint first if it passes), and
        /// replaces the scene's "SpawnAreas" with them facing the middle of the map (undoable), logging a report.
        /// </summary>
        [MenuItem(Menu + "Suggest Spawn Areas For Open Scene", priority = 0)]
        public static void Suggest()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Spawn] Leave Play mode first."); return; }
            var map = new MapData();
            if (!map.Valid) { Debug.LogWarning("[Spawn] No terrain in the open scene."); return; }

            Transform existingRoot = FindRoot("SpawnAreas");
            if (existingRoot != null && existingRoot.childCount > 0 &&
                !EditorUtility.DisplayDialog("Spawn Areas", "This scene already has spawn areas. Replace them with new suggestions?", "Replace", "Cancel"))
                return;

            List<Spot> spots;
            try
            {
                spots = map.Candidates();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            if (spots.Count == 0)
            {
                Debug.LogWarning("[Spawn] No spot in this map passes every check. Loosen the rules in SpawnAreaMenu or place SpawnAreas by hand.");
                return;
            }

            // the middle of the playable area: every area faces it, so players look into the map
            Vector3 middle = Vector3.zero;
            foreach (Spot s in spots) middle += s.Pos;
            middle /= spots.Count;

            // 1) the map's own SpawnPoint, if it's sound; 2) then the spot furthest from those already chosen
            var chosen = new List<Spot>();
            // the map's own SpawnPoint only if it passes every check like any other spot
            Vector3? designer = map.DesignerSpawn;
            if (designer.HasValue)
            {
                if (map.PassesAll(designer.Value, out string why))
                    chosen.Add(new Spot { Pos = designer.Value, Open = map.Openness(designer.Value), Inside = map.WallDistance(designer.Value),
                        Rise = map.Rise(designer.Value, 30f), Notes = "the map's original SpawnPoint" });
                else
                    Debug.Log($"[Spawn] The map's original SpawnPoint isn't used: {why}.");
            }

            foreach (float minApart in new[] { 110f, 90f, 70f, 50f, 0f })
            {
                while (chosen.Count < AreaCount)
                {
                    int best = -1;
                    float bestScore = float.MinValue;
                    for (int i = 0; i < spots.Count; i++)
                    {
                        float apart = float.MaxValue;
                        foreach (Spot c in chosen) apart = Mathf.Min(apart, Flat(c.Pos, spots[i].Pos));
                        if (chosen.Count > 0 && apart < minApart) continue;
                        // deep inside the map counts as much as being apart from the others (apart is capped, so it
                        // stops pulling areas out into the corners once they're far enough); roominess breaks ties
                        float score = chosen.Count == 0
                            ? spots[i].Inside * 2f + spots[i].Open * 2f - spots[i].Rise * 8f
                            : Mathf.Min(apart, 160f) + spots[i].Inside * 1.6f + spots[i].Open * 2f - spots[i].Rise * 8f;
                        if (score > bestScore) { bestScore = score; best = i; }
                    }
                    if (best < 0) break;
                    chosen.Add(spots[best]);
                    spots.RemoveAt(best);
                }
                if (chosen.Count >= AreaCount) break;
            }

            // build them in the scene
            if (existingRoot != null) Undo.DestroyObjectImmediate(existingRoot.gameObject);
            var root = new GameObject("SpawnAreas");
            Undo.RegisterCreatedObjectUndo(root, "Suggest Spawn Areas");
            var report = new StringBuilder($"[Spawn] {chosen.Count} spawn areas for {EditorSceneManager.GetActiveScene().name}:\n");
            for (int i = 0; i < chosen.Count; i++)
            {
                Vector3 p = chosen[i].Pos;
                Vector3 look = middle - p;
                look.y = 0f;
                var go = new GameObject($"SpawnArea_{i + 1}");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(p, look.sqrMagnitude > 1f ? Quaternion.LookRotation(look) : Quaternion.identity);
                go.AddComponent<SpawnArea>();
                report.AppendLine($"  {go.name} at ({p.x:F0}, {p.y:F1}, {p.z:F0}): {map.Describe(p)}" +
                                  (string.IsNullOrEmpty(chosen[i].Notes) ? "" : $" ({chosen[i].Notes})"));
            }
            for (int i = 0; i < chosen.Count; i++)
            for (int j = i + 1; j < chosen.Count; j++)
                report.AppendLine($"  {i + 1} to {j + 1}: {Flat(chosen[i].Pos, chosen[j].Pos):F0} m apart");
            Debug.Log(report.ToString());

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        }

        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static Transform FindRoot(string name)
        {
            foreach (GameObject g in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (g.name == name) return g.transform;
            return null;
        }

        // =====================================================================

        private class MapData
        {
            public bool Valid;
            public Vector3? DesignerSpawn;
            private Bounds _area;
            private readonly MapBoundary _boundary = MapBoundary.Find();
            private readonly WaterAreas _water = WaterAreas.Find();
            private readonly List<Bounds> _death = new List<Bounds>();
            private readonly List<Vector3> _exits = new List<Vector3>();
            private readonly List<(string name, Bounds b)> _landmarks = new List<(string, Bounds)>();
            private readonly List<Vector3> _trees = new List<Vector3>();

            /// <summary>
            /// Gathers everything the checks need from the open scene: terrain area and trees, the ravine's kill zones,
            /// exits, landmarks (by name), and the map's original SpawnPoint.
            /// </summary>
            public MapData()
            {
                bool any = false;
                foreach (Terrain t in Terrain.activeTerrains)
                {
                    if (t == null || t.terrainData == null) continue;
                    var b = new Bounds(t.transform.position + t.terrainData.size * 0.5f, t.terrainData.size);
                    if (!any) { _area = b; any = true; } else _area.Encapsulate(b);
                    foreach (TreeInstance tree in t.terrainData.treeInstances)
                        _trees.Add(Vector3.Scale(tree.position, t.terrainData.size) + t.transform.position);
                }
                Valid = any;

                foreach (DonkaPhiPisa.Health.KillZone k in Object.FindObjectsByType<DonkaPhiPisa.Health.KillZone>(FindObjectsSortMode.None))
                    if (k.TryGetComponent(out Collider c)) _death.Add(c.bounds);
                foreach (LevelExitZone e in Object.FindObjectsByType<LevelExitZone>(FindObjectsSortMode.None))
                    _exits.Add(e.transform.position);

                foreach (GameObject g in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                {
                    string n = g.name.ToLowerInvariant();
                    if (n.Contains("lake") || n.Contains("river") || n == "map") continue; // water has its own check
                    bool landmark = false;
                    foreach (string w in LandmarkWords) if (n.Contains(w)) { landmark = true; break; }
                    if (!landmark) continue;
                    Renderer[] rs = g.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    Bounds bb = rs[0].bounds;
                    foreach (Renderer r in rs) bb.Encapsulate(r.bounds);
                    _landmarks.Add((g.name, bb));
                }

                NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
                GameObject sp = start != null ? start.gameObject : GameObject.Find("SpawnPoint");
                if (sp != null)
                {
                    Vector3 p = sp.transform.position;
                    p.y = Ground(p);
                    DesignerSpawn = p;
                }
            }

            public float Ground(Vector3 p)
            {
                float h = WaterAreas.TerrainHeight(p);
                return float.IsNaN(h) ? p.y : h;
            }

            public float WallDistance(Vector3 p) => _boundary.HasWalls ? _boundary.DistanceToWalls(p) : 100f;

            /// <summary>Every rule (used for the map's own SpawnPoint), with the reason when one fails.</summary>
            public bool PassesAll(Vector3 p, out string why)
            {
                if (!HardOk(p, out why)) return false;
                if (_boundary.HasWalls && WallDistance(p) < MinFromWall) { why = $"it's only {WallDistance(p):F0} m from the walls"; return false; }
                if (!TryCheap(p)) { why = "it's too close to an exit, a landmark or trees, or the ground isn't flat"; return false; }
                if (!TryExpensive(p)) { why = "it's near water or props, or the altar wouldn't have room around it"; return false; }
                return true;
            }

            public float Openness(Vector3 p)
            {
                float nearest = 15f;
                foreach (Vector3 t in _trees) nearest = Mathf.Min(nearest, Flat(t, p));
                return nearest;
            }

            /// <summary>The rules that can never be broken: inside the map, dry, off the ravine.</summary>
            public bool HardOk(Vector3 p, out string why)
            {
                why = null;
                if (!_boundary.Inside(p, p)) { why = "it's outside the invisible walls"; return false; }
                if (_water.InWater(p, 2f, Ground)) { why = "it's in or right next to water"; return false; }
                foreach (Bounds d in _death)
                {
                    Bounds e = d; e.Expand(new Vector3(MinFromDeath * 2f, 0f, MinFromDeath * 2f));
                    if (p.x > e.min.x && p.x < e.max.x && p.z > e.min.z && p.z < e.max.z) { why = "it's by the ravine"; return false; }
                }
                return true;
            }

            /// <summary>Every spot on a 6 m grid over the map that passes all the checks (shows a progress bar while it works).</summary>
            public List<Spot> Candidates()
            {
                var result = new List<Spot>();
                int nx = Mathf.CeilToInt(_area.size.x / Grid), nz = Mathf.CeilToInt(_area.size.z / Grid);
                for (int ix = 0; ix < nx; ix++)
                {
                    if (ix % 8 == 0) EditorUtility.DisplayProgressBar("Spawn Areas", "Checking the map...", ix / (float)nx);
                    for (int iz = 0; iz < nz; iz++)
                    {
                        var p = new Vector3(_area.min.x + (ix + 0.5f) * Grid, 0f, _area.min.z + (iz + 0.5f) * Grid);
                        p.y = Ground(p);
                        if (TryCheap(p) && TryExpensive(p))
                            result.Add(new Spot { Pos = p, Open = Openness(p), Inside = WallDistance(p), Rise = Rise(p, 30f) });
                    }
                }
                return result;
            }

            /// <summary>The quick checks, run first: far enough from walls, exits, landmarks and trees, flat, no hill right beside it.</summary>
            private bool TryCheap(Vector3 p)
            {
                if (_boundary.HasWalls && _boundary.DistanceToWalls(p) < MinFromWall) return false;
                foreach (Vector3 e in _exits) if (Flat(e, p) < MinFromExit) return false;
                foreach ((string _, Bounds b) in _landmarks)
                {
                    Vector3 c = b.ClosestPoint(new Vector3(p.x, b.center.y, p.z));
                    if (Flat(c, p) < MinFromLandmark) return false;
                }
                // flat
                for (int k = 0; k < 12; k++)
                {
                    float a = k / 12f * Mathf.PI * 2f, r = k % 2 == 0 ? FlatRadius * 0.5f : FlatRadius;
                    if (Mathf.Abs(Ground(p + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r)) - p.y) > FlatTolerance) return false;
                }
                foreach (Vector3 t in _trees) if (Flat(t, p) < MinFromTree) return false;
                // no hill or mountain right next to it
                if (Rise(p, 12f) > 3f || Rise(p, 30f) > 6f) return false;
                return true;
            }

            /// <summary>The most the ground climbs above <paramref name="p"/> anywhere within <paramref name="radius"/>.</summary>
            public float Rise(Vector3 p, float radius)
            {
                float most = 0f;
                for (int ring = 1; ring <= 3; ring++)
                {
                    float r = radius * ring / 3f;
                    for (int k = 0; k < 16; k++)
                    {
                        float a = k / 16f * Mathf.PI * 2f;
                        most = Mathf.Max(most, Ground(p + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r)) - p.y);
                    }
                }
                return most;
            }

            /// <summary>The slower checks: the hard rules, away from water, no props within 4 m, and room for the altar around it.</summary>
            private bool TryExpensive(Vector3 p)
            {
                if (!HardOk(p, out _)) return false;
                if (_water.InWater(p, MinFromWater, Ground)) return false;
                foreach (Collider c in Physics.OverlapCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 2.5f, ClearRadius, ~0, QueryTriggerInteraction.Ignore))
                    if (!(c is TerrainCollider) && !_boundary.WallColliders.Contains(c)) return false;

                // room for the altar: the 75-125 m ring around it must be mostly inside the map
                int inside = 0, total = 0;
                foreach (float r in new[] { AltarPlacement.MinFromSpawn + 10f, (AltarPlacement.MinFromSpawn + AltarPlacement.MaxFromSpawn) * 0.5f, AltarPlacement.MaxFromSpawn - 10f })
                for (int k = 0; k < 16; k++)
                {
                    float a = k / 16f * Mathf.PI * 2f;
                    Vector3 q = p + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    total++;
                    if (_boundary.Inside(q, q) && _boundary.DistanceToWalls(q) >= AltarPlacement.MinFromEdge) inside++;
                }
                return inside >= total * 0.2f;
            }

            /// <summary>A line for the report: how far it is from the things that matter.</summary>
            public string Describe(Vector3 p)
            {
                string wall = _boundary.HasWalls ? $"{_boundary.DistanceToWalls(p):F0} m from the walls" : "no walls";
                string nearestLandmark = "no landmarks";
                float best = float.MaxValue;
                foreach ((string name, Bounds b) in _landmarks)
                {
                    float d = Flat(b.ClosestPoint(new Vector3(p.x, b.center.y, p.z)), p);
                    if (d < best) { best = d; nearestLandmark = $"{d:F0} m from {name}"; }
                }
                return $"{wall}, {nearestLandmark}, nearest tree {Openness(p):F0} m, ground rises {Rise(p, 30f):F1} m within 30 m";
            }
        }
    }
}
