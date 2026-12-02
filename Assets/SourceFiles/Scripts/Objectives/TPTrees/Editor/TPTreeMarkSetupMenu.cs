using System.Collections.Generic;
using System.IO;
using DonkaPhiPisa.Items;
using DonkaPhiPisa.Objectives.OldPaddle;
using DonkaPhiPisa.Props.EditorTools;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace DonkaPhiPisa.Objectives.TPTrees.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Objectives > TP the Trees > Build Tree Mark
    ///
    /// Builds what the brothers leave on each tree to TP (Resources/Objectives/TP Tree Mark.prefab), all made in code:
    ///   - a maroon satin ribbon (woven texture, a sheen, stitched edges) with a bow: a knot, two loops, two tails cut in a V
    ///   - the frat's letters in spray paint with drips (the same paint as the Pledge Van, traced from the paddle art)
    ///   - two spray cans (shaped like real ones: domed bottom, rolled rims, shoulder, valve cup, nozzle) with a worn label
    ///     and paint run down their sides, and a cap that came off
    ///   - a glossy puddle of red paint with splatter round it
    ///   - a TPTarget ("forest_tree") round the trunk, and a test label
    /// It also measures every tree model on the forest terrains (the trunk's middle and thickness every 10 cm up), so in
    /// the game the ribbon and paint wrap each tree's real trunk. Run it once, and again if the forest's tree models change.
    /// </summary>
    public static class TPTreeMarkSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Objectives/TP the Trees/";
        private const string PrefabFolder = "Assets/SourceFiles/Resources/Objectives";
        private const string PrefabPath = PrefabFolder + "/TP Tree Mark.prefab";
        private const string Folder = "Assets/Prefabs/Objectives/TPTrees";
        private const string MeshFolder = Folder + "/Meshes";
        private static readonly string[] TerrainAssets = { "Assets/Forest1_Terrain.asset", "Assets/Forest2_Terrain.asset" };

        private const int SprayW = 768, SprayH = 384;
        private static readonly Color RibbonRed = new Color(0.56f, 0.04f, 0.07f);
        private static readonly Color PaintRed = new Color(0.62f, 0.03f, 0.05f);

        /// <summary>The menu item: makes the materials, meshes and tree measurements, bakes the TP collision, and saves the tree
        /// mark prefab.</summary>
        [MenuItem(Menu + "Build Tree Mark", priority = 60)]
        public static void Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[TPTrees] Leave Play mode first."); return; }
            EnsureFolder(PrefabFolder);
            EnsureFolder(Folder);
            if (AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.DeleteAsset(MeshFolder);
            EnsureFolder(MeshFolder);

            Material spray = SprayMaterial();
            Material ribbon = RibbonMaterial();
            Material can = CanMaterial();
            Material capMat = Plastic("TPTree_CapPlastic", new Color(0.5f, 0.035f, 0.06f), 0.62f);
            Material nozzleMat = Plastic("TPTree_NozzlePlastic", new Color(0.03f, 0.03f, 0.03f), 0.45f);
            Material puddleMat = PuddleMaterial();
            List<TPTreeMark.TrunkShape> shapes = MeasureTrees();
            int baked = BakeTreeCollision();

            Mesh canMesh = Save(Lathe("TPTree_Can", CanProfile, 40));
            Mesh nozzleMesh = Save(Lathe("TPTree_Nozzle", NozzleProfile, 20));
            Mesh capMesh = Save(Lathe("TPTree_Cap", CapProfile, 40));
            Mesh knotMesh = Save(Knot());
            Mesh loopL = Save(Loop("TPTree_BowLoopL", -1f)), loopR = Save(Loop("TPTree_BowLoopR", 1f));
            Mesh tailL = Save(Tail("TPTree_TailL", -1f, 0.42f)), tailR = Save(Tail("TPTree_TailR", 1f, 0.36f));

            var root = new GameObject("TP Tree Mark");
            try
            {
                root.AddComponent<NetworkIdentity>();
                var area = root.AddComponent<CapsuleCollider>();

                TPTarget target = root.AddComponent<TPTarget>();
                target.targetId = TPTreesObjective.TreeTargetId;
                target.hitRadius = 0.5f;
                target.hitArea = area;
                target.hitMessage = "";

                TPTreeMark mark = root.AddComponent<TPTreeMark>();
                mark.trunkArea = area;
                mark.sprayAspect = SprayW / (float)SprayH;
                mark.trunkShapes = shapes.ToArray();
                mark.spray = Part(root.transform, "SprayPaint", null, spray, false).GetComponent<MeshFilter>();
                mark.spray.GetComponent<MeshRenderer>().receiveShadows = true;
                mark.ribbon = Part(root.transform, "Ribbon", null, ribbon, true).GetComponent<MeshFilter>();

                // the bow (placed on the ribbon at the front in the game); its +Z points away from the trunk
                var bow = new GameObject("Bow").transform;
                bow.SetParent(root.transform, false);
                mark.bow = bow;
                Part(bow, "Knot", knotMesh, ribbon, true);
                Part(bow, "LoopLeft", loopL, ribbon, true);
                Part(bow, "LoopRight", loopR, ribbon, true);
                mark.tailLeft = Part(bow, "TailLeft", tailL, ribbon, true).transform;
                mark.tailRight = Part(bow, "TailRight", tailR, ribbon, true).transform;

                // the cans and the cap at the roots
                mark.canStanding = Can(root.transform, "SprayCan", canMesh, can, nozzleMesh, nozzleMat).transform;
                mark.canLying = Can(root.transform, "SprayCanDropped", canMesh, can, nozzleMesh, nozzleMat).transform;
                mark.cap = Part(root.transform, "Cap", capMesh, capMat, true).transform;
                mark.puddle = Part(root.transform, "PaintPuddle", null, puddleMat, false).GetComponent<MeshFilter>();

                ObjectiveTestMarker marker = root.AddComponent<ObjectiveTestMarker>();
                marker.label = "TP Tree";
                marker.color = new Color(1f, 0.55f, 0.85f); // pink: its own colour (the cooler is white, the Paddle Tree green)
                marker.height = 2.6f;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(root); }

            var names = new List<string>();
            foreach (TPTreeMark.TrunkShape s in shapes)
                names.Add($"{s.prototype} ({TPTreeMark.MeanRadiusAt(s, 0.5f) * 2f:F2} m across at 0.5 m)");
            Debug.Log($"[TPTrees] Built the tree mark at {PrefabPath}. Measured {shapes.Count} tree models: {string.Join(", ", names)}. " +
                      $"Baked TP collision shapes for {baked} tree models (Resources/{DonkaPhiPisa.Items.TPTreeCollision.MeshFolder}).");
        }

        /// <summary>A child object showing <paramref name="mesh"/> with <paramref name="mat"/>, casting shadows or not.</summary>
        private static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>A spray can: the body with its nozzle on top, turned a little.</summary>
        private static GameObject Can(Transform parent, string name, Mesh body, Material mat, Mesh nozzle, Material nozzleMat)
        {
            GameObject go = Part(parent, name, body, mat, true);
            GameObject n = Part(go.transform, "Nozzle", nozzle, nozzleMat, true);
            n.transform.localPosition = new Vector3(0f, 0.1755f, 0f);
            n.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);
            return go;
        }

        private static Mesh Save(Mesh m)
        {
            AssetDatabase.CreateAsset(m, $"{MeshFolder}/{m.name}.asset");
            return m;
        }

        // =====================================================================
        // How thick the forest's trees are
        // =====================================================================

        /// <summary>
        /// For every tree model planted on the forest terrains: the trunk's exact outline every 10 cm up to 4 m (model size),
        /// traced from where the model's triangles cross each height, followed up from the roots (branches are their own
        /// outlines and get left out). Stored as the outline's middle and how far the bark is from it in 48 directions, so in
        /// the game the ribbon and paint follow every flat face of the trunk. Scaled by each tree's width and height there.
        /// </summary>
        private static List<TPTreeMark.TrunkShape> MeasureTrees()
        {
            var shapes = new List<TPTreeMark.TrunkShape>();
            var done = new HashSet<string>();
            foreach (string path in TerrainAssets)
            {
                var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
                if (data == null) continue;
                foreach (TreePrototype p in data.treePrototypes)
                {
                    if (p.prefab == null || !done.Add(p.prefab.name)) continue;
                    TPTreeMark.TrunkShape shape = Measure(p.prefab);
                    if (shape != null) shapes.Add(shape);
                }
            }
            if (shapes.Count == 0) Debug.LogWarning("[TPTrees] Couldn't measure the forest's trees; the ribbon will use a default trunk size.");
            return shapes;
        }

        /// <summary>One tree model's trunk shape (see <see cref="MeasureTrees"/>): follows the trunk's outline up from the roots,
        /// 10 cm at a time. Null if the model has no mesh or no trunk near the ground.</summary>
        private static TPTreeMark.TrunkShape Measure(GameObject prefab)
        {
            MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return null;
            Matrix4x4 toTree = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Vector3[] raw = mf.sharedMesh.vertices;
            int[] tris = mf.sharedMesh.triangles;
            var v = new Vector3[raw.Length];
            for (int i = 0; i < raw.Length; i++) v[i] = toTree.MultiplyPoint3x4(raw[i]);

            const float step = 0.1f;
            const int count = 41, bins = TPTreeMark.Bins;
            var shape = new TPTreeMark.TrunkShape
            {
                prototype = prefab.name, step = step, bins = bins,
                radius = new float[count * bins], centre = new Vector2[count],
            };

            // start from the trunk just above the roots: the biggest outline there
            List<List<Vector2>> start = Outlines(v, tris, 0.4f);
            if (start.Count == 0) return null;
            List<Vector2> trunk0 = start[0];
            foreach (List<Vector2> o in start) if (Area(o) > Area(trunk0)) trunk0 = o;
            Vector2 previous = Centroid(trunk0);

            for (int k = 0; k < count; k++)
            {
                float y = Mathf.Max(0.02f, k * step);
                // the trunk's outline at this height: the one that goes round where the trunk was just below
                // (a branch is its own outline once it splits off, so it's left out)
                List<Vector2> trunk = null;
                float nearest = float.MaxValue;
                foreach (List<Vector2> o in Outlines(v, tris, y))
                {
                    if (Contains(o, previous)) { trunk = o; break; }
                    float d = (Centroid(o) - previous).magnitude;
                    if (d < nearest && d < 0.25f) { nearest = d; trunk = o; }
                }
                if (trunk == null)
                {
                    if (k == 0) return null;
                    shape.centre[k] = shape.centre[k - 1];
                    System.Array.Copy(shape.radius, (k - 1) * bins, shape.radius, k * bins, bins);
                    continue;
                }
                Vector2 c = Centroid(trunk);
                previous = c;
                shape.centre[k] = c;
                // how far the bark is from the middle, in each direction (x = sin, z = cos of the angle, like the game)
                for (int b = 0; b < bins; b++)
                {
                    float a = b / (float)bins * Mathf.PI * 2f;
                    shape.radius[k * bins + b] = RayOut(trunk, c, new Vector2(Mathf.Sin(a), Mathf.Cos(a)));
                }
            }
            return shape;
        }

        /// <summary>
        /// Where the model's surface crosses the height <paramref name="y"/>: closed outlines (x, z), one per piece of the model
        /// at that height (the trunk, each branch...). Built by joining the little segments each triangle makes there.
        /// </summary>
        private static List<List<Vector2>> Outlines(Vector3[] v, int[] tris, float y)
        {
            var segs = new List<(Vector2 a, Vector2 b)>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector2 p0 = default, p1 = default;
                int found = 0;
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = v[tris[t + e]], b = v[tris[t + (e + 1) % 3]];
                    if ((a.y - y) * (b.y - y) >= 0f) continue;
                    Vector3 p = Vector3.Lerp(a, b, (y - a.y) / (b.y - a.y));
                    if (found == 0) p0 = new Vector2(p.x, p.z); else p1 = new Vector2(p.x, p.z);
                    found++;
                }
                if (found == 2) segs.Add((p0, p1));
            }
            long Key(Vector2 p) => (long)Mathf.Round(p.x * 10000f) * 100000000L + (long)Mathf.Round(p.y * 10000f);
            var at = new Dictionary<long, List<int>>();
            for (int i = 0; i < segs.Count; i++)
                foreach (Vector2 p in new[] { segs[i].a, segs[i].b })
                {
                    long key = Key(p);
                    if (!at.TryGetValue(key, out List<int> list)) at[key] = list = new List<int>();
                    list.Add(i);
                }
            var used = new bool[segs.Count];
            var outlines = new List<List<Vector2>>();
            for (int i = 0; i < segs.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                var loop = new List<Vector2> { segs[i].a, segs[i].b };
                long current = Key(segs[i].b);
                while (true)
                {
                    int next = -1;
                    if (at.TryGetValue(current, out List<int> list))
                        foreach (int j in list) if (!used[j]) { next = j; break; }
                    if (next < 0) break;
                    used[next] = true;
                    Vector2 other = Key(segs[next].a) == current ? segs[next].b : segs[next].a;
                    loop.Add(other);
                    current = Key(other);
                }
                if (loop.Count >= 4) outlines.Add(loop);
            }
            return outlines;
        }

        private static float Area(List<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++) { Vector2 q = p[i], r = p[(i + 1) % p.Count]; a += q.x * r.y - r.x * q.y; }
            return Mathf.Abs(a) * 0.5f;
        }

        /// <summary>The middle of an outline (its area's centre), or the average of its points if it has no area.</summary>
        private static Vector2 Centroid(List<Vector2> p)
        {
            float a = 0f, cx = 0f, cy = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 q = p[i], r = p[(i + 1) % p.Count];
                float cross = q.x * r.y - r.x * q.y;
                a += cross;
                cx += (q.x + r.x) * cross;
                cy += (q.y + r.y) * cross;
            }
            if (Mathf.Abs(a) < 1e-9f)
            {
                Vector2 sum = Vector2.zero;
                foreach (Vector2 q in p) sum += q;
                return sum / p.Count;
            }
            return new Vector2(cx / (3f * a), cy / (3f * a));
        }

        /// <summary>True if <paramref name="pt"/> is inside the outline.</summary>
        private static bool Contains(List<Vector2> p, Vector2 pt)
        {
            bool inside = false;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                if ((p[i].y > pt.y) != (p[j].y > pt.y) &&
                    pt.x < (p[j].x - p[i].x) * (pt.y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                    inside = !inside;
            return inside;
        }

        /// <summary>How far from <paramref name="c"/> the outline is, going out in <paramref name="dir"/> (its farthest crossing).</summary>
        private static float RayOut(List<Vector2> p, Vector2 c, Vector2 dir)
        {
            float best = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = p[i], e = p[(i + 1) % p.Count] - a;
                float det = dir.x * -e.y - dir.y * -e.x;
                if (Mathf.Abs(det) < 1e-10f) continue;
                Vector2 w = a - c;
                float t = (w.x * -e.y - w.y * -e.x) / det;
                float s = (dir.x * w.y - dir.y * w.x) / det;
                if (t > 0f && s >= 0f && s <= 1f) best = Mathf.Max(best, t);
            }
            if (best <= 0f)
            {
                foreach (Vector2 q in p) best = Mathf.Max(best, (q - c).magnitude);
            }
            return best;
        }

        // =====================================================================
        // TP collision: every tree model's real shape (trunk, branches, leaves)
        // =====================================================================

        private const string CollisionFolder = "Assets/SourceFiles/Resources/" + DonkaPhiPisa.Items.TPTreeCollision.MeshFolder;

        /// <summary>
        /// For every tree model on the forest terrains: a copy of its mesh (in the tree's own space) that TP rolls and their
        /// paper collide with. Single-sided like the model: rolls collide with both sides anyway, and the paper's casts
        /// look at back faces too. (Doubling every face made each pair push a roll both ways, so it slipped through.)
        /// Returns how many.
        /// </summary>
        [MenuItem(Menu + "Bake Tree Collision Only", priority = 61)]
        private static void BakeTreeCollisionMenu() => Debug.Log($"[TPTrees] Baked TP collision shapes for {BakeTreeCollision()} tree models.");

        /// <summary>Does the baking described above: saves one combined collision mesh per forest tree model, returns how many.</summary>

        private static int BakeTreeCollision()
        {
            EnsureFolder(CollisionFolder);
            var done = new HashSet<string>();
            foreach (string path in TerrainAssets)
            {
                var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
                if (data == null) continue;
                foreach (TreePrototype p in data.treePrototypes)
                {
                    if (p.prefab == null || done.Contains(p.prefab.name)) continue;
                    // every mesh in the model, in the tree's own space
                    var v = new List<Vector3>();
                    var t = new List<int>();
                    foreach (MeshFilter mf in p.prefab.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        Matrix4x4 m = p.prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                        int start = v.Count;
                        foreach (Vector3 q in mf.sharedMesh.vertices) v.Add(m.MultiplyPoint3x4(q));
                        foreach (int i in mf.sharedMesh.triangles) t.Add(start + i);
                    }
                    if (t.Count == 0) continue;
                    var mesh = new Mesh { name = p.prefab.name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                    mesh.SetVertices(v);
                    mesh.SetTriangles(t, 0);
                    mesh.RecalculateBounds();
                    string assetPath = $"{CollisionFolder}/{p.prefab.name}.asset";
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
                    AssetDatabase.CreateAsset(mesh, assetPath);
                    done.Add(p.prefab.name);
                }
            }
            AssetDatabase.SaveAssets();
            return done.Count;
        }

        // =====================================================================
        // Models
        // =====================================================================

        // a 400 ml spray can, 65 mm across: (radius, height) from the middle of the bottom, round the outside, to the top
        private static readonly Vector2[] CanProfile =
        {
            new Vector2(0f, 0.007f), new Vector2(0.018f, 0.005f), new Vector2(0.026f, 0.0015f), new Vector2(0.03f, 0f),
            new Vector2(0.0322f, 0.0012f), new Vector2(0.0328f, 0.005f), new Vector2(0.0328f, 0.149f), new Vector2(0.0318f, 0.155f),
            new Vector2(0.0285f, 0.161f), new Vector2(0.0235f, 0.1665f), new Vector2(0.0185f, 0.1695f), new Vector2(0.0178f, 0.1712f),
            new Vector2(0.018f, 0.1735f), new Vector2(0.0165f, 0.1748f), new Vector2(0.0135f, 0.1745f), new Vector2(0.0125f, 0.1738f),
            new Vector2(0.0075f, 0.1742f), new Vector2(0.0062f, 0.1755f), new Vector2(0f, 0.1758f),
        };

        // the push-button nozzle on top
        private static readonly Vector2[] NozzleProfile =
        {
            new Vector2(0f, 0f), new Vector2(0.0085f, 0f), new Vector2(0.0092f, 0.002f), new Vector2(0.0092f, 0.0115f),
            new Vector2(0.0083f, 0.0145f), new Vector2(0.006f, 0.0158f), new Vector2(0f, 0.016f),
        };

        // the cap: open at the bottom (inside surface too), with a ridge at the top
        private static readonly Vector2[] CapProfile =
        {
            new Vector2(0f, 0.0585f), new Vector2(0.0292f, 0.0565f), new Vector2(0.0304f, 0.004f), new Vector2(0.0312f, 0f),
            new Vector2(0.0339f, 0f), new Vector2(0.0341f, 0.002f), new Vector2(0.0341f, 0.0545f), new Vector2(0.033f, 0.0598f),
            new Vector2(0.0295f, 0.0622f), new Vector2(0.026f, 0.0628f), new Vector2(0f, 0.063f),
        };

        /// <summary>
        /// Spins a profile (radius, height) round the Y axis. Every step of the profile gets its own ring of vertices, so the
        /// rims stay crisp; v runs up the height (for the label). Faces point the way the profile turns (out on the outside).
        /// </summary>
        private static Mesh Lathe(string name, Vector2[] profile, int seg)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float top = 0f;
            foreach (Vector2 p in profile) top = Mathf.Max(top, p.y);
            for (int s = 0; s + 1 < profile.Length; s++)
            {
                Vector2 p0 = profile[s], p1 = profile[s + 1];
                Vector2 along = p1 - p0;
                var outward2 = new Vector2(along.y, -along.x); // (radial, up) the face should point
                int start = verts.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    verts.Add(dir * p0.x + Vector3.up * p0.y);
                    verts.Add(dir * p1.x + Vector3.up * p1.y);
                    uvs.Add(new Vector2(1f - i / (float)seg, p0.y / top));
                    uvs.Add(new Vector2(1f - i / (float)seg, p1.y / top));
                }
                for (int i = 0; i < seg; i++)
                {
                    int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
                    float ang = (i + 0.5f) / seg * Mathf.PI * 2f;
                    Vector3 expected = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * outward2.x + Vector3.up * outward2.y;
                    AddQuad(tris, verts, a, b, d, c, expected);
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Adds quad a-b-c-d, wound so it faces <paramref name="expected"/>.</summary>
        private static void AddQuad(List<int> tris, List<Vector3> v, int a, int b, int c, int d, Vector3 expected)
        {
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]) + Vector3.Cross(v[c] - v[a], v[d] - v[a]);
            if (n.sqrMagnitude < 1e-14f) n = expected;
            if (Vector3.Dot(n, expected) >= 0f) tris.AddRange(new[] { a, b, c, a, c, d });
            else tris.AddRange(new[] { a, c, b, a, d, c });
        }

        /// <summary>
        /// A strip of ribbon along a path: <paramref name="centre"/>[i] with <paramref name="across"/>[i] pointing across it
        /// (half the ribbon's width each way) and the face toward <paramref name="facing"/>[i]. Three columns, so the
        /// middle can be pulled in (the V cut at a tail's end). u runs along the ribbon (in metres / 0.5), v across.
        /// </summary>
        private static Mesh Strip(string name, List<Vector3> centre, List<Vector3> across, List<Vector3> facing, float notch)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float run = 0f;
            for (int i = 0; i < centre.Count; i++)
            {
                if (i > 0) run += (centre[i] - centre[i - 1]).magnitude;
                Vector3 mid = centre[i];
                if (notch > 0f && i == centre.Count - 1)
                    mid -= (centre[i] - centre[i - 1]).normalized * notch; // the V cut
                verts.Add(centre[i] - across[i]);
                verts.Add(mid);
                verts.Add(centre[i] + across[i]);
                uvs.Add(new Vector2(run / 0.5f, 0f));
                uvs.Add(new Vector2(run / 0.5f, 0.5f));
                uvs.Add(new Vector2(run / 0.5f, 1f));
            }
            for (int i = 0; i + 1 < centre.Count; i++)
                for (int c = 0; c < 2; c++)
                {
                    int a = i * 3 + c, b = a + 1, d = a + 3, e = a + 4;
                    AddQuad(tris, verts, a, b, e, d, facing[i]);
                }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>One loop of the bow, out to one side (<paramref name="side"/> -1 or 1), with a soft twist.</summary>
        private static Mesh Loop(string name, float side)
        {
            var c = new List<Vector3>();
            var a = new List<Vector3>();
            var f = new List<Vector3>();
            const int n = 28;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, ang = t * Mathf.PI * 2f;
                // an egg shape out from the knot: wide at the far end, pinched at the knot
                float x = side * (0.058f - 0.056f * Mathf.Cos(ang));
                float y = 0.008f + 0.034f * Mathf.Sin(ang) * (0.75f + 0.25f * (1f - Mathf.Cos(ang)) * 0.5f) - 0.006f * (1f - Mathf.Cos(ang));
                float z = 0.006f + 0.016f * Mathf.Sin(ang * 0.5f); // puffs out away from the trunk
                var p = new Vector3(x, y, z);
                c.Add(p);
                // the ribbon's width runs mostly toward the trunk, tipped so its face shows from the front
                Vector3 tangent = new Vector3(side * 0.056f * Mathf.Sin(ang), 0.034f * Mathf.Cos(ang), 0.008f * Mathf.Cos(ang * 0.5f)).normalized;
                Vector3 inPlane = Vector3.Cross(Vector3.forward, tangent).normalized;
                Vector3 width = (Vector3.forward * 0.75f + inPlane * 0.66f).normalized;
                width = (width - Vector3.Dot(width, tangent) * tangent).normalized;
                a.Add(width * 0.026f);
                f.Add(Vector3.Cross(tangent, width).normalized * side + Vector3.forward * 0.3f);
            }
            return Strip(name, c, a, f, 0f);
        }

        /// <summary>A tail hanging from the knot, drifting out to one side, with a V cut at its end. Pivot at the knot.</summary>
        private static Mesh Tail(string name, float side, float length)
        {
            var c = new List<Vector3>();
            var a = new List<Vector3>();
            var f = new List<Vector3>();
            const int n = 16;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                var p = new Vector3(side * (0.012f + 0.06f * t + 0.012f * Mathf.Sin(t * 5f)), -0.012f - length * t, 0.008f + 0.022f * Mathf.Sin(t * Mathf.PI * 0.7f));
                c.Add(p);
                float twist = side * (10f + 28f * t) + 8f * Mathf.Sin(t * 7f); // degrees, the ribbon turning as it hangs
                Vector3 width = Quaternion.AngleAxis(twist, Vector3.up) * Vector3.right;
                a.Add(width * 0.028f);
                f.Add(Quaternion.AngleAxis(twist, Vector3.up) * Vector3.forward);
            }
            return Strip(name, c, a, f, 0.034f);
        }

        /// <summary>The knot in the middle of the bow: a pinched, slightly flattened ball of ribbon.</summary>
        private static Mesh Knot()
        {
            const int seg = 18, rings = 12;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float v = j / (float)rings, lat = Mathf.Lerp(-Mathf.PI / 2f, Mathf.PI / 2f, v);
                for (int i = 0; i <= seg; i++)
                {
                    float u = i / (float)seg, lon = u * Mathf.PI * 2f;
                    var p = new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Cos(lon));
                    float pinch = 1f - 0.18f * Mathf.Abs(Mathf.Sin(lat)) + 0.05f * Mathf.Sin(lon * 3f + lat * 2f); // folds
                    verts.Add(Vector3.Scale(p * pinch, new Vector3(0.026f, 0.03f, 0.02f)) + new Vector3(0f, 0.006f, 0.012f));
                    uvs.Add(new Vector2(u * 0.3f, v));
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    int a = j * (seg + 1) + i, b = a + 1, c = a + seg + 1, d = c + 1;
                    Vector3 mid = (verts[a] + verts[d]) * 0.5f - new Vector3(0f, 0.006f, 0.012f);
                    AddQuad(tris, verts, a, b, d, c, mid);
                }
            var mesh = new Mesh { name = "TPTree_BowKnot" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // =====================================================================
        // Textures and materials
        // =====================================================================

        /// <summary>The frat letters in red spray paint with drips, as a cut-out material so it's lit like the bark it's painted
        /// on.</summary>
        private static Material SprayMaterial()
        {
            // letters as wide as the texture allows, with room under them for drips
            Color32[] px = FratSprayPaint.Pixels(SprayW, SprayH, 22, 110, 14, 31, PaintRed);
            Texture2D tex = SaveTexture("TPTree_Spray", SprayW, SprayH, px, true, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
            Material mat = Lit("TPTree_SprayPaint", Color.white, tex, 0f, 0.3f);
            // solid paint cut out by the letters' shape (not see-through): it's lit and shadowed exactly like the bark
            // it's on, so it reads as painted onto the tree instead of floating in front of it
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.45f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Maroon satin ribbon: fine woven threads along it, a soft sheen down the middle, stitched edges.</summary>
        private static Material RibbonMaterial()
        {
            const int w = 256, h = 64;
            var px = new Color32[w * h];
            var rng = new Random(7);
            var threadNoise = new float[h];
            for (int y = 0; y < h; y++) threadNoise[y] = (float)rng.NextDouble();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y / (h - 1f);
                float sheen = Mathf.Pow(Mathf.Sin(v * Mathf.PI), 1.6f) * 0.32f;               // satin catches light in the middle
                float thread = (threadNoise[y] - 0.5f) * 0.1f + Mathf.Sin(x * 1.7f + y * 0.3f) * 0.025f; // woven lines along it
                bool edge = v < 0.06f || v > 0.94f;
                bool stitch = (v > 0.08f && v < 0.11f || v > 0.89f && v < 0.92f) && (x / 4) % 2 == 0;
                float shade = 0.82f + sheen + thread - (edge ? 0.18f : 0f) + (stitch ? 0.12f : 0f);
                Color c = RibbonRed * shade;
                c.a = 1f;
                px[y * w + x] = c;
            }
            Texture2D tex = SaveTexture("TPTree_Ribbon", w, h, px, false, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
            Material mat = Lit("TPTree_RibbonSatin", Color.white, tex, 0f, 0.58f);
            mat.SetFloat("_Cull", 0f); // both sides (you see the inside of the loops and tails)
            mat.doubleSidedGI = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// The can: bare aluminium at the bottom rim and the shoulder, a black label with a red band and a white stripe in
        /// between, scuffed, with red paint run down from the nozzle.
        /// </summary>
        private static Material CanMaterial()
        {
            const int w = 256, h = 512;
            var px = new Color32[w * h];
            var rng = new Random(11);
            var drips = new List<(float x, float len, float width)>();
            for (int i = 0; i < 7; i++)
                drips.Add(((float)rng.NextDouble() * w, 40f + (float)rng.NextDouble() * 160f, 2f + (float)rng.NextDouble() * 3f));
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y / (h - 1f); // 0 = bottom of the can, 1 = top
                Color c;
                float metalNoise = Hash(x, y, 1) * 0.06f;
                if (v < 0.035f || v > 0.84f)
                    c = new Color(0.66f, 0.67f, 0.69f) * (0.92f + metalNoise + 0.05f * Mathf.Sin(x * 0.4f)); // brushed aluminium
                else if (v > 0.62f && v < 0.74f)
                    c = PaintRed * 1.15f;                       // the red band: the colour inside
                else if (v > 0.58f && v <= 0.62f || v >= 0.74f && v < 0.765f)
                    c = new Color(0.92f, 0.9f, 0.86f);          // white stripes
                else
                    c = new Color(0.06f, 0.06f, 0.065f);        // black label
                // a little "paint swatch" panel on the label, and a barcode-ish block on the back
                if (v > 0.3f && v < 0.46f && x > 20 && x < 70) c = PaintRed;
                if (v > 0.12f && v < 0.2f && x > 150 && x < 200) c = ((x / 3) % 2 == 0) ? new Color(0.9f, 0.9f, 0.88f) : new Color(0.08f, 0.08f, 0.08f);
                // scuffs: worn label showing metal
                if (v > 0.035f && v < 0.84f && Hash(x / 3, y / 3, 5) > 0.985f) c = Color.Lerp(c, new Color(0.6f, 0.6f, 0.62f), 0.6f);
                // paint run down from the top
                foreach ((float dx, float len, float dw) in drips)
                {
                    float fromTop = (1f - v) * h - 40f;
                    if (fromTop < 0f || fromTop > len) continue;
                    float wNow = dw * (1f - fromTop / len * 0.4f) + (fromTop > len - dw * 2.2f ? dw * 0.5f : 0f);
                    if (Mathf.Abs(x - dx) < wNow) c = PaintRed * 1.05f;
                }
                if (v > 0.84f && Hash(x, y / 2, 9) > 0.93f) c = Color.Lerp(c, PaintRed, 0.8f); // overspray round the nozzle
                c.a = 1f;
                px[y * w + x] = c;
            }
            Texture2D tex = SaveTexture("TPTree_CanLabel", w, h, px, false, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
            return Lit("TPTree_SprayCan", Color.white, tex, 0.35f, 0.55f);
        }

        /// <summary>A glossy puddle of red paint with an uneven edge, a thicker middle, and splatter flicked round it.</summary>
        private static Material PuddleMaterial()
        {
            const int n = 512;
            var px = new Color32[n * n];
            var rng = new Random(23);
            var blobs = new List<(Vector2 c, float r)>();
            for (int i = 0; i < 9; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = (float)rng.NextDouble() * 0.16f;
                blobs.Add((new Vector2(0.5f + Mathf.Cos(a) * d, 0.42f + Mathf.Sin(a) * d * 1.3f), 0.09f + (float)rng.NextDouble() * 0.1f));
            }
            var dots = new List<(Vector2 c, float r)>();
            for (int i = 0; i < 70; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = 0.22f + (float)rng.NextDouble() * 0.26f;
                dots.Add((new Vector2(0.5f + Mathf.Cos(a) * d * 0.9f, 0.42f + Mathf.Sin(a) * d * 1.15f), 0.003f + (float)rng.NextDouble() * 0.011f));
            }
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(x / (n - 1f), y / (n - 1f));
                // the puddle: soft union of blobs, edge roughened by noise
                float field = 0f;
                foreach ((Vector2 c, float r) in blobs) field += Mathf.Exp(-(p - c).sqrMagnitude / (r * r));
                field += (Mathf.PerlinNoise(p.x * 18f, p.y * 18f) - 0.5f) * 0.35f;
                float puddle = Mathf.Clamp01((field - 0.55f) * 9f);
                float dot = 0f;
                foreach ((Vector2 c, float r) in dots) dot = Mathf.Max(dot, Mathf.Clamp01((r - (p - c).magnitude) / 0.0025f));
                float alpha = Mathf.Max(puddle, dot * 0.95f);
                float depth = Mathf.Clamp01((field - 0.55f) * 1.5f); // darker where it's pooled thick
                Color c2 = Color.Lerp(PaintRed * 1.1f, PaintRed * 0.55f, depth);
                c2.a = alpha * 0.97f;
                px[y * n + x] = c2;
            }
            Texture2D tex = SaveTexture("TPTree_PaintPuddle", n, n, px, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
            Material mat = Lit("TPTree_PaintPuddle", Color.white, tex, 0f, 0.93f);
            Transparent(mat);
            return mat;
        }

        private static Material Plastic(string name, Color color, float smoothness) => Lit(name, color, null, 0f, smoothness);

        /// <summary>Loads or makes a URP Lit material in the folder and sets its colour, texture, metallic and smoothness.</summary>
        private static Material Lit(string name, Color color, Texture2D map, float metallic, float smoothness)
        {
            string path = $"{Folder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetTexture("_BaseMap", map);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Switches a URP Lit material to see-through (alpha blended, no depth writes).</summary>
        private static void Transparent(Material mat)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(mat);
        }

        /// <summary>Saves the pixels as a PNG in the folder, sets its import settings, and returns the imported texture.</summary>
        private static Texture2D SaveTexture(string name, int w, int h, Color32[] px, bool alpha, TextureWrapMode wrapU, TextureWrapMode wrapV)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            string path = $"{Folder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.alphaIsTransparency = alpha;
            imp.wrapModeU = wrapU;
            imp.wrapModeV = wrapV;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
