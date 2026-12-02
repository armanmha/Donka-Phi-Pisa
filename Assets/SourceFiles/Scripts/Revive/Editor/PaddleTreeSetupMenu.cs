using System.Collections.Generic;
using System.IO;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace DonkaPhiPisa.Revive.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Revive > Build Paddle Tree
    ///
    /// Builds the Paddle Tree (Resources/Revive/Paddle Tree.prefab) from the same PSX birch the forest is planted with
    /// (Birch3Leafless, its own bark), sized from how big the birches actually are on Forest1/Forest2's terrain, then
    /// made wider (1.8x) and a bit taller. On it: the old paddles of pledges who didn't make it, hanging from the
    /// branches on rope (some still missing pieces); a plank nailed to the trunk with ΔΦΠ burned in; four iron hooks
    /// in the trunk where a dead teammate's paddle gets hung (PaddleTree.hangSpots); a ring of stones at its roots
    /// with old candle stubs still burning, very dimly.
    /// </summary>
    public static class PaddleTreeSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Revive/";
        private const string PrefabFolder = "Assets/SourceFiles/Resources/Revive";
        private const string PrefabPath = PrefabFolder + "/Paddle Tree.prefab";
        private const string Folder = "Assets/Prefabs/Revive/PaddleTree";
        private const string MeshFolder = Folder + "/Meshes";
        private const string TextureFolder = Folder + "/Textures";
        private const string MaterialFolder = Folder + "/Materials";
        private const string BaseTreePath = "Assets/suffercord/PSX Autumn Forest Asset Pack/Models/Birch3Leafless.prefab";
        private static readonly string[] TerrainAssets = { "Assets/Forest1_Terrain.asset", "Assets/Forest2_Terrain.asset" };
        private const string PiecePrefabFolder = "Assets/Prefabs/Items/";
        private static readonly string[] PieceNames = { "Paddle Handle", "Donka Piece", "Phi Piece", "Pisa Piece" };

        private const float Wider = 1.8f, Taller = 1.15f;
        private const float HookHeight = 1.5f, PlankHeight = 2.05f;
        private const float PaddleHalfLength = 0.4f; // the paddle is 0.8 m long, lying along X with the handle at -X

        private static readonly HashSet<string> UsedMeshNames = new HashSet<string>();

        /// <summary>The menu item: scales the forest's birch to the terrain's tree size (then wider and taller), adds the hooks, plank,
        /// hanging paddles and roots, and saves the prefab. Returns it (null in Play mode or without the birch).</summary>
        [MenuItem(Menu + "Build Paddle Tree", priority = 40)]
        public static GameObject Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[PaddleTree] Leave Play mode first."); return null; }
            var birch = AssetDatabase.LoadAssetAtPath<GameObject>(BaseTreePath);
            MeshFilter birchFilter = birch != null ? birch.GetComponentInChildren<MeshFilter>() : null;
            MeshRenderer birchRenderer = birch != null ? birch.GetComponentInChildren<MeshRenderer>() : null;
            if (birchFilter == null || birchRenderer == null || birchFilter.sharedMesh == null)
            {
                Debug.LogError($"[PaddleTree] Can't find the forest's birch at {BaseTreePath}.");
                return null;
            }
            if (AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.DeleteAsset(MeshFolder);
            foreach (string f in new[] { PrefabFolder, MeshFolder, TextureFolder, MaterialFolder }) EnsureFolder(f);
            UsedMeshNames.Clear();

            GameTreeSize(out float gameWidth, out float gameHeight, out int counted);
            var scale = new Vector3(gameWidth * Wider, gameHeight * Taller, gameWidth * Wider);

            var root = new GameObject("Paddle Tree");
            try
            {
                root.AddComponent<NetworkIdentity>();
                PaddleTree tree = root.AddComponent<PaddleTree>();
                var rng = new Random(180);

                // the birch itself: the forest's own mesh and bark, wider and taller
                var trunk = new GameObject("Birch");
                trunk.transform.SetParent(root.transform, false);
                Matrix4x4 inPrefab = birch.transform.worldToLocalMatrix * birchFilter.transform.localToWorldMatrix;
                trunk.transform.localPosition = inPrefab.GetColumn(3);
                trunk.transform.localRotation = inPrefab.rotation;
                trunk.transform.localScale = Vector3.Scale(inPrefab.lossyScale, scale);
                trunk.AddComponent<MeshFilter>().sharedMesh = birchFilter.sharedMesh;
                trunk.AddComponent<MeshRenderer>().sharedMaterials = birchRenderer.sharedMaterials;

                // read its shape (in the tree's own space, scaled): where the trunk is, how thick, where the branches are
                Matrix4x4 toTree = Matrix4x4.Scale(scale) * inPrefab;
                var verts = new List<Vector3>();
                foreach (Vector3 v in birchFilter.sharedMesh.vertices) verts.Add(toTree.MultiplyPoint3x4(v));
                int[] tris = birchFilter.sharedMesh.triangles; // for finding the bark's real surface
                float treeHeight = 0f;
                foreach (Vector3 v in verts) treeHeight = Mathf.Max(treeHeight, v.y);
                Vector3 centre = TrunkCentre(verts, 0.5f, scale);
                float rHook = TrunkRadius(verts, centre, HookHeight, scale);
                float rPlank = TrunkRadius(verts, centre, PlankHeight, scale);
                float rBase = TrunkRadius(verts, centre, 0.3f, scale);
                tree.trunkBase = new Vector3(centre.x, 0f, centre.z);
                tree.trunkRadius = rHook;
                tree.revivePaddlePrefab = BuildPaddleItem(); // the dead player's paddle (an inventory item); it's also what hangs on a hook

                Mats m = MakeMaterials();
                tree.hangSpots = BuildHooks(root.transform, m, verts, tris, centre, rHook, scale);
                BuildPlank(root.transform, m, verts, tris, centre, rPlank, scale);
                BuildHangingPaddles(root.transform, m, verts, centre, treeHeight, rng);
                BuildRoots(root.transform, m, centre, rBase, rng);

                var col = root.AddComponent<CapsuleCollider>();
                col.center = new Vector3(centre.x, 2f, centre.z);
                col.radius = Mathf.Max(0.15f, rHook);
                col.height = 4f;

                ObjectiveTestMarker marker = root.AddComponent<ObjectiveTestMarker>();
                marker.label = "Paddle Tree";
                marker.color = new Color(0.55f, 0.95f, 0.55f);
                marker.height = treeHeight * 0.6f;

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log($"[PaddleTree] Built at {PrefabPath}: {treeHeight:F1} m tall, trunk {rHook * 2f:F2} m across at chest height " +
                          $"(the forest's birches are about {gameWidth:F2} wide x {gameHeight:F2} tall on the terrain, from {counted} trees; this one is {Wider}x wider).");
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>The preview menu item: drops the Paddle Tree (building it first if needed) on the ground where the Scene view
        /// is looking.</summary>
        [MenuItem(Menu + "Add Paddle Tree To Open Scene (preview)", priority = 41)]
        public static void AddToOpenScene()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) prefab = Build();
            if (prefab == null) return;
            SceneView view = SceneView.lastActiveSceneView;
            Vector3 at = view != null ? view.pivot : Vector3.zero;
            if (Physics.Raycast(at + Vector3.up * 200f, Vector3.down, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = at;
            Undo.RegisterCreatedObjectUndo(go, "Add Paddle Tree");
            Selection.activeGameObject = go;
            if (view != null) view.FrameSelected();
            Debug.Log("[PaddleTree] Added a preview Paddle Tree where the Scene view is looking. Delete it when you're done looking (it'll spawn on its own later).");
        }

        // =====================================================================
        // The dead player's paddle, as an item
        // =====================================================================

        private const string PaddleItemPath = "Assets/SourceFiles/Resources/Items/Revive Paddle.asset";
        private const string PaddleItemPrefabPath = "Assets/Prefabs/Items/Revive Paddle_Dropped.prefab";

        [MenuItem(Menu + "Build Dead Player's Paddle Item", priority = 42)]
        private static void BuildPaddleItemMenu() => BuildPaddleItem();

        /// <summary>
        /// The paddle a player drops when they die, as a real item: a whole paddle (the objective's four piece models
        /// put together), solid, with physics, picked up with E into an inventory slot. Every player's copy is named
        /// after them at runtime (RevivePaddleItem). Returns its world prefab.
        /// </summary>
        public static GameObject BuildPaddleItem()
        {
            EnsureFolder("Assets/SourceFiles/Resources/Items");
            EnsureFolder("Assets/Prefabs/Items");
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(PaddleItemPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, PaddleItemPath);
            }
            item.itemId = RevivePaddleItem.BaseId;
            item.displayName = "Paddle";
            item.description = "A dead teammate's paddle. Hang it on the Paddle Tree to bring them back.";
            item.maxStack = 1;
            item.weight = 0.6f;
            item.throwable = false;
            item.consumable = false;
            Texture2D picture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png");
            if (picture != null && item.icon == null)
            {
                Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(picture)) is Object[] subs
                    ? System.Array.Find(subs, o => o is Sprite) as Sprite : null;
                if (sprite != null) item.icon = sprite; // otherwise RevivePaddleItem makes one at runtime
            }

            var root = new GameObject("Revive Paddle");
            try
            {
                var model = new GameObject("Model").transform;
                model.SetParent(root.transform, false);
                for (int part = 0; part < PieceNames.Length; part++)
                {
                    var piecePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PiecePrefabFolder + PieceNames[part] + "_Dropped.prefab");
                    Transform pieceModel = piecePrefab != null ? piecePrefab.transform.Find("Model") : null;
                    if (pieceModel == null) continue;
                    PaddlePiece piece = piecePrefab.GetComponent<PaddlePiece>();
                    GameObject copy = Object.Instantiate(pieceModel.gameObject, model, false);
                    copy.name = PieceNames[part];
                    copy.transform.localPosition = piece != null ? piece.assembledOffset : Vector3.zero;
                    copy.transform.localRotation = Quaternion.identity;
                    copy.transform.localScale = pieceModel.localScale;
                    foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    foreach (Light l in copy.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
                }
                if (model.childCount == 0)
                    Debug.LogWarning("[PaddleTree] The paddle piece models are missing: run Broken Paddle Pieces > Set Up Paddle Pieces, then build again.");

                // a solid slab, and a bigger trigger so it's easy to aim at with E
                var solid = root.AddComponent<BoxCollider>();
                solid.size = new Vector3(0.8f, 0.284f, 0.024f);
                var grab = root.AddComponent<BoxCollider>();
                grab.isTrigger = true;
                grab.size = new Vector3(0.85f, 0.34f, 0.2f);

                // a faint warm glow so it can be found in the dark
                var glow = new GameObject("Glow");
                glow.transform.SetParent(root.transform, false);
                glow.transform.localPosition = new Vector3(0f, 0f, -0.25f);
                Light light = glow.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.55f, 0.3f);
                light.range = 2f;
                light.intensity = 0.8f;
                light.shadows = LightShadows.None;

                WorldItem worldItem = root.AddComponent<WorldItem>(); // adds the NetworkIdentity
                worldItem.item = item;
                worldItem.amount = 1;

                PrefabUtility.SaveAsPrefabAsset(root, PaddleItemPrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(PaddleItemPrefabPath, null);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PaddleItemPrefabPath);
            item.worldPrefab = prefab;
            EditorUtility.SetDirty(item);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PaddleTree] Built the dead player's paddle item ({PaddleItemPath}).");
            return prefab;
        }

        // =====================================================================
        // Size of the forest's birches
        // =====================================================================

        /// <summary>The average width/height scale the birches are planted at on the forest maps' terrain.</summary>
        private static void GameTreeSize(out float width, out float height, out int count)
        {
            double w = 0, h = 0;
            count = 0;
            foreach (string path in TerrainAssets)
            {
                var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
                if (data == null) continue;
                TreePrototype[] prototypes = data.treePrototypes;
                foreach (TreeInstance t in data.treeInstances)
                {
                    if (t.prototypeIndex < 0 || t.prototypeIndex >= prototypes.Length) continue;
                    GameObject p = prototypes[t.prototypeIndex].prefab;
                    if (p == null || !p.name.StartsWith("Birch")) continue;
                    w += t.widthScale;
                    h += t.heightScale;
                    count++;
                }
            }
            width = count > 0 ? (float)(w / count) : 1f;
            height = count > 0 ? (float)(h / count) : 1f;
        }

        /// <summary>The middle of the trunk near the ground (x/z), from the mesh's lowest vertices.</summary>
        private static Vector3 TrunkCentre(List<Vector3> verts, float height, Vector3 scale)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            float window = 0.35f * scale.y, near = 0.5f * scale.x;
            foreach (Vector3 v in verts)
            {
                if (Mathf.Abs(v.y - height) > window || new Vector2(v.x, v.z).magnitude > near) continue;
                sum += v;
                n++;
            }
            return n > 0 ? new Vector3(sum.x / n, 0f, sum.z / n) : Vector3.zero;
        }

        /// <summary>
        /// How thick the trunk is at a height. The PSX trunk only has a few rings of vertices, so this finds the ring just
        /// below and just above the height and blends their radius.
        /// </summary>
        private static float TrunkRadius(List<Vector3> verts, Vector3 centre, float height, Vector3 scale)
        {
            float near = 0.4f * scale.x, lowY = float.MinValue, highY = float.MaxValue;
            foreach (Vector3 v in verts)
            {
                if (new Vector2(v.x - centre.x, v.z - centre.z).magnitude >= near) continue;
                if (v.y <= height) lowY = Mathf.Max(lowY, v.y); else highY = Mathf.Min(highY, v.y);
            }
            float RingRadius(float y)
            {
                float r = 0f;
                foreach (Vector3 v in verts)
                {
                    if (Mathf.Abs(v.y - y) > 0.03f) continue;
                    float d = new Vector2(v.x - centre.x, v.z - centre.z).magnitude;
                    if (d < near) r = Mathf.Max(r, d);
                }
                return r;
            }
            if (lowY == float.MinValue && highY == float.MaxValue) return 0.15f * scale.x;
            if (lowY == float.MinValue) return RingRadius(highY);
            if (highY == float.MaxValue) return RingRadius(lowY);
            return Mathf.Lerp(RingRadius(lowY), RingRadius(highY), Mathf.InverseLerp(lowY, highY, height));
        }

        /// <summary>
        /// The middle of the trunk at a height (the trunk leans and bends, so this isn't the same as at the ground):
        /// the average of the trunk's vertices around that height.
        /// </summary>
        private static Vector3 TrunkCentreAt(List<Vector3> verts, Vector3 baseCentre, float height, Vector3 scale)
        {
            float window = 0.3f * scale.y, near = 0.6f * scale.x;
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (Vector3 v in verts)
            {
                if (Mathf.Abs(v.y - height) > window || new Vector2(v.x - baseCentre.x, v.z - baseCentre.z).magnitude > near) continue;
                sum += v;
                n++;
            }
            return n > 0 ? new Vector3(sum.x / n, height, sum.z / n) : new Vector3(baseCentre.x, height, baseCentre.z);
        }

        /// <summary>
        /// How far it is from a point inside the trunk, going out in a direction, to the bark: a ray against the birch's
        /// own triangles (both faces), so things sit right on the real surface. Returns the fallback if nothing is hit.
        /// </summary>
        private static float DistanceToBark(List<Vector3> verts, int[] tris, Vector3 from, Vector3 dir, float fallback)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-8f) continue;
                float inv = 1f / det;
                Vector3 t0 = from - a;
                float u = Vector3.Dot(t0, p) * inv;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(t0, e1);
                float v = Vector3.Dot(dir, q) * inv;
                if (v < 0f || u + v > 1f) continue;
                float t = Vector3.Dot(e2, q) * inv;
                if (t > 0.001f && t < best) best = t;
            }
            return best < 3f ? best : fallback;
        }

        // =====================================================================
        // Parts
        // =====================================================================

        /// <summary>Four iron hooks driven into the trunk (not on the plank's side): one per player's paddle.</summary>
        private static Transform[] BuildHooks(Transform root, Mats m, List<Vector3> verts, int[] tris, Vector3 centre, float radius, Vector3 scale)
        {
            var parent = new GameObject("HangSpots").transform;
            parent.SetParent(root, false);
            Mesh spike = Cylinder("PT_HookSpike", 0.009f, 0.16f, 8);
            Mesh tip = Cylinder("PT_HookTip", 0.008f, 0.06f, 8);
            Mesh head = Cylinder("PT_HookHead", 0.02f, 0.012f, 10);
            var spots = new List<Transform>();
            float[] angles = { 55f, 125f, 235f, 305f };
            for (int i = 0; i < angles.Length; i++)
            {
                var dir = Quaternion.Euler(0f, angles[i], 0f) * Vector3.forward;
                // find the bark itself in this direction, and drive the hook in a little way
                Vector3 middle = TrunkCentreAt(verts, centre, HookHeight, scale);
                Vector3 onBark = middle + dir * (DistanceToBark(verts, tris, middle, dir, radius) - 0.012f);
                var hook = new GameObject($"Hook_{i + 1}").transform;
                hook.SetParent(parent, false);
                hook.localPosition = onBark;
                hook.localRotation = Quaternion.LookRotation(dir); // +Z out of the trunk
                // the spike sticks out of the bark, tipped up at the end so a rope loop can't slide off
                Part(hook, "Spike", spike, m.Iron, new Vector3(0f, 0f, 0.05f), Quaternion.Euler(90f, 0f, 0f));
                Part(hook, "Tip", tip, m.Iron, new Vector3(0f, 0.025f, 0.125f), Quaternion.identity);
                Part(hook, "Head", head, m.Iron, new Vector3(0f, 0.052f, 0.125f), Quaternion.identity);
                // where a paddle hangs: its handle end at the hook, letters facing out
                var spot = new GameObject("HangSpot").transform;
                spot.SetParent(hook, false);
                spot.localPosition = new Vector3(0f, 0f, 0.11f);
                spot.localRotation = Quaternion.identity;
                spots.Add(spot);
            }
            return spots.ToArray();
        }

        /// <summary>An old plank nailed to the front of the trunk with ΔΦΠ burned into it.</summary>
        private static void BuildPlank(Transform root, Mats m, List<Vector3> verts, int[] tris, Vector3 centre, float radius, Vector3 scale)
        {
            var plank = new GameObject("Plank").transform;
            plank.SetParent(root, false);
            Vector3 middle = TrunkCentreAt(verts, centre, PlankHeight, scale);
            plank.localPosition = middle + Vector3.forward * (DistanceToBark(verts, tris, middle, Vector3.forward, radius) + 0.012f); // its back on the bark
            plank.localRotation = Quaternion.Euler(0f, 0f, 3.5f); // nailed up a little crooked
            Part(plank, "Board", Box("PT_Plank", new Vector3(0.62f, 0.22f, 0.035f), 0.008f), m.Wood, Vector3.zero);
            Part(plank, "Letters", Quad("PT_PlankLetters", 0.56f, 0.2f, Vector3.forward), m.Burn, new Vector3(0f, 0f, 0.0185f), shadows: false);
            Mesh nail = Cylinder("PT_Nail", 0.008f, 0.01f, 8);
            foreach (float x in new[] { -0.26f, 0.26f })
                Part(plank, "Nail", nail, m.Iron, new Vector3(x, 0f, 0.02f), Quaternion.Euler(90f, 0f, 0f), shadows: false);
        }

        /// <summary>The paddles of the pledges who never made it, hanging from the branches on rope; some are still broken.</summary>
        private static void BuildHangingPaddles(Transform root, Mats m, List<Vector3> verts, Vector3 centre, float treeHeight, Random rng)
        {
            var parent = new GameObject("OldPaddles").transform;
            parent.SetParent(root, false);

            // branch points: up in the crown, well out from the trunk
            float crown = 0f;
            foreach (Vector3 v in verts) crown = Mathf.Max(crown, new Vector2(v.x - centre.x, v.z - centre.z).magnitude);
            var candidates = new List<Vector3>();
            foreach (Vector3 v in verts)
            {
                float d = new Vector2(v.x - centre.x, v.z - centre.z).magnitude;
                if (v.y > treeHeight * 0.4f && v.y < treeHeight * 0.72f && d > Mathf.Max(0.6f, crown * 0.3f) && d < crown * 0.85f)
                    candidates.Add(v);
            }
            for (int i = candidates.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (candidates[i], candidates[j]) = (candidates[j], candidates[i]); }
            var picked = new List<Vector3>();
            foreach (Vector3 c in candidates)
            {
                float angle = Mathf.Atan2(c.x - centre.x, c.z - centre.z) * Mathf.Rad2Deg;
                bool apart = true;
                foreach (Vector3 p in picked)
                    if (Mathf.Abs(Mathf.DeltaAngle(angle, Mathf.Atan2(p.x - centre.x, p.z - centre.z) * Mathf.Rad2Deg)) < 55f) { apart = false; break; }
                if (!apart) continue;
                picked.Add(c);
                if (picked.Count == 5) break;
            }
            if (picked.Count == 0) Debug.LogWarning("[PaddleTree] Couldn't find branches to hang the old paddles from.");

            Mesh rope = Cylinder("PT_Rope", 0.011f, 1f, 6);
            var weathered = new Dictionary<Material, Material>();
            for (int i = 0; i < picked.Count; i++)
            {
                Vector3 at = picked[i];
                float ropeLength = 0.5f + (float)rng.NextDouble() * 1.1f;
                Vector3 end = at + Vector3.down * ropeLength;
                var holder = new GameObject($"OldPaddle_{i + 1}").transform;
                holder.SetParent(parent, false);
                holder.localPosition = end;
                Vector3 outward = new Vector3(at.x - centre.x, 0f, at.z - centre.z).normalized;
                holder.localRotation = Quaternion.LookRotation(-outward) * Quaternion.Euler(0f, (float)(rng.NextDouble() * 50 - 25), 0f);
                Vector3 tied = at + Vector3.up * 0.04f; // the top of the rope goes a little into the branch, so it's tied on, not touching
                Part(parent, "Rope", rope, m.Rope, (tied + end) * 0.5f, Quaternion.identity, shadows: false, scale: new Vector3(1f, ropeLength + 0.04f, 1f));

                // the paddle hangs from its handle, letters out; some have had their bottom end broken off
                // (only ever from the bottom up, so every piece left is still joined to the one above it)
                var keep = new[] { true, true, true, true };
                if (i % 2 == 1)
                    for (int k = 4 - (1 + rng.Next(2)); k < 4; k++) keep[k] = false; // lose Pisa, or Phi and Pisa
                Transform paddle = OldPaddle(holder, weathered, keep);
                paddle.localRotation = Quaternion.Euler(0f, 0f, -90f) * Quaternion.Euler((float)(rng.NextDouble() * 10 - 5), 0f, 0f);
                paddle.localPosition = paddle.localRotation * new Vector3(PaddleHalfLength, 0f, 0f);
            }

            // two frayed ribbons in the frat's colours, tied on lower branches
            Mesh ribbon = Box("PT_Ribbon", new Vector3(0.04f, 0.55f, 0.004f), 0.002f);
            for (int i = 0; i < 2 && i + picked.Count < candidates.Count; i++)
            {
                Vector3 at = candidates[candidates.Count - 1 - i];
                Part(parent, "Ribbon", ribbon, i == 0 ? m.Maroon : m.Gold, at + Vector3.down * 0.27f,
                    Quaternion.Euler(0f, (float)(rng.NextDouble() * 360), (float)(rng.NextDouble() * 12 - 6)), shadows: false);
            }
        }

        /// <summary>A whole paddle put together from the four broken pieces' models (the same as the objective's), weathered.</summary>
        private static Transform OldPaddle(Transform parent, Dictionary<Material, Material> weathered, bool[] keep)
        {
            var paddle = new GameObject("Paddle").transform;
            paddle.SetParent(parent, false);
            for (int part = 0; part < PieceNames.Length; part++)
            {
                if (!keep[part]) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PiecePrefabFolder + PieceNames[part] + "_Dropped.prefab");
                Transform model = prefab != null ? prefab.transform.Find("Model") : null;
                if (model == null) continue;
                PaddlePiece piece = prefab.GetComponent<PaddlePiece>();
                GameObject copy = Object.Instantiate(model.gameObject, paddle, false);
                copy.name = PieceNames[part];
                copy.transform.localPosition = piece != null ? piece.assembledOffset : Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                copy.transform.localScale = model.localScale;
                foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (Light l in copy.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject == copy ? (Object)l : l.gameObject);
                foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = Weathered(mats[i], weathered);
                    r.sharedMaterials = mats;
                }
            }
            if (paddle.childCount == 0)
                Debug.LogWarning("[PaddleTree] The paddle piece models are missing: run Broken Paddle Pieces > Set Up Paddle Pieces first.");
            return paddle;
        }

        /// <summary>A darker, greyed, no-glow copy of a paddle material: left out in the woods for years.</summary>
        private static Material Weathered(Material source, Dictionary<Material, Material> cache)
        {
            if (source == null) return null;
            if (cache.TryGetValue(source, out Material done)) return done;
            string path = $"{MaterialFolder}/Weathered_{source.name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(source);
                AssetDatabase.CreateAsset(mat, path);
            }
            else mat.CopyPropertiesFromMaterial(source);
            Color c = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : Color.white;
            mat.SetColor("_BaseColor", new Color(c.r * 0.55f, c.g * 0.55f, c.b * 0.5f, c.a));
            mat.DisableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(mat);
            cache[source] = mat;
            return mat;
        }

        /// <summary>A ring of stones around the roots, with old candle stubs burned almost down, still (barely) lit.</summary>
        private static void BuildRoots(Transform root, Mats m, Vector3 centre, float baseRadius, Random rng)
        {
            var parent = new GameObject("Roots").transform;
            parent.SetParent(root, false);
            float ring = baseRadius + 0.9f;
            int stones = 11;
            for (int i = 0; i < stones; i++)
            {
                float a = (i + (float)rng.NextDouble() * 0.4f) / stones * Mathf.PI * 2f;
                var size = new Vector3(0.22f + (float)rng.NextDouble() * 0.2f, 0.12f + (float)rng.NextDouble() * 0.1f, 0.18f + (float)rng.NextDouble() * 0.16f);
                float r = ring + (float)(rng.NextDouble() * 0.25 - 0.12);
                Part(parent, "Stone", Box($"PT_Stone{i}", size, Mathf.Min(size.y, size.z) * 0.45f), m.Stone,
                    centre + new Vector3(Mathf.Sin(a) * r, size.y * 0.3f, Mathf.Cos(a) * r),
                    Quaternion.Euler((float)(rng.NextDouble() * 14 - 7), a * Mathf.Rad2Deg + (float)(rng.NextDouble() * 30 - 15), (float)(rng.NextDouble() * 14 - 7)));
            }
            Mesh stub = Lathe("PT_CandleStub", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.032f, 0f), new Vector2(0.03f, 0.05f), new Vector2(0.034f, 0.07f),
                new Vector2(0.026f, 0.085f), new Vector2(0.012f, 0.08f), new Vector2(0f, 0.082f),
            }, 12);
            Mesh puddle = Lathe("PT_WaxPuddle", new[] { new Vector2(0f, 0f), new Vector2(0.07f, 0f), new Vector2(0.05f, 0.008f), new Vector2(0f, 0.01f) }, 14);
            Mesh wick = Cylinder("PT_Wick", 0.0025f, 0.015f, 4);
            // tiny flames, barely there: someone keeps these burning
            Mesh flame = Lathe("PT_Flame", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.004f, 0.003f), new Vector2(0.0065f, 0.009f), new Vector2(0.005f, 0.017f),
                new Vector2(0.002f, 0.026f), new Vector2(0f, 0.032f),
            }, 10);
            for (int i = 0; i < 6; i++)
            {
                float a = (i + 0.5f) / 6f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.3f;
                float r = baseRadius + 0.35f + (float)rng.NextDouble() * 0.3f;
                Vector3 at = centre + new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                float tall = 0.6f + (float)rng.NextDouble() * 0.9f;
                Part(parent, "WaxPuddle", puddle, m.Wax, at + Vector3.up * 0.002f, Quaternion.identity, shadows: false);
                Part(parent, "CandleStub", stub, m.Wax, at, Quaternion.Euler((float)(rng.NextDouble() * 10 - 5), 0f, 0f), scale: new Vector3(1f, tall, 1f));
                Transform stubT = parent.GetChild(parent.childCount - 1);
                Part(parent, "Wick", wick, m.Iron, at + Vector3.up * (0.082f * tall + 0.006f), Quaternion.identity, shadows: false);
                // the flame rides on the stub (undoing its height stretch so it stays flame-shaped)
                var flameGo = new GameObject("Flame");
                flameGo.transform.SetParent(stubT, false);
                flameGo.transform.localPosition = new Vector3(0f, (0.082f * tall + 0.012f) / tall, 0f);
                flameGo.transform.localScale = new Vector3(1f, 1f / tall, 1f);
                Part(flameGo.transform, "FlameMesh", flame, m.Flame, Vector3.zero, Quaternion.identity, shadows: false);
                flameGo.AddComponent<CandleFlame>();
            }

            // one weak, flickering glow for all of them: you only notice it when you're close, or between the trees at night
            var glow = new GameObject("CandleGlow");
            glow.transform.SetParent(parent, false);
            glow.transform.localPosition = centre + new Vector3(0f, 0.35f, 0f);
            Light light = glow.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.6f, 0.28f);
            light.range = 4.5f;
            light.intensity = 0.7f;
            light.shadows = LightShadows.None;
            glow.AddComponent<TorchFlicker>();
        }

        // =====================================================================
        // Materials and textures
        // =====================================================================

        private struct Mats { public Material Iron, Wood, Burn, Rope, Stone, Wax, Maroon, Gold, Flame; }

        private static Mats MakeMaterials() => new Mats
        {
            Iron = Lit("PT_Iron", new Color(0.16f, 0.1f, 0.07f), 0.6f, 0.25f),
            Wood = WoodMaterial(),
            Burn = BurnMaterial(),
            Rope = Lit("PT_Rope", new Color(0.42f, 0.34f, 0.22f), 0f, 0.05f),
            Stone = Lit("PT_Stone", new Color(0.36f, 0.36f, 0.35f), 0f, 0.12f),
            Wax = Lit("PT_Wax", new Color(0.7f, 0.66f, 0.56f), 0f, 0.3f),
            Maroon = Lit("PT_RibbonMaroon", new Color(0.3f, 0.05f, 0.06f), 0f, 0.2f),
            Gold = Lit("PT_RibbonGold", new Color(0.55f, 0.44f, 0.2f), 0f, 0.2f),
            Flame = FlameMaterial(),
        };

        /// <summary>A dim, unlit orange: the flame shows in the dark without lighting anything up.</summary>
        private static Material FlameMaterial()
        {
            string path = $"{MaterialFolder}/PT_Flame.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", new Color(1f, 0.68f, 0.3f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Grey, weathered plank wood, low-res and unfiltered like the forest's PSX textures.</summary>
        private static Material WoodMaterial()
        {
            const int w = 128, h = 48;
            var px = new Color32[w * h];
            var rng = new Random(5);
            float[] grainOffset = new float[h];
            for (int y = 0; y < h; y++) grainOffset[y] = (float)rng.NextDouble();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float grain = Mathf.PerlinNoise(x * 0.05f + grainOffset[y] * 0.5f, y * 0.9f) * 0.6f + Mathf.PerlinNoise(x * 0.3f, y * 0.25f) * 0.4f;
                float knot = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(92, 30)) / 6f);
                Color c = Color.Lerp(new Color(0.36f, 0.33f, 0.28f), new Color(0.52f, 0.48f, 0.41f), grain);
                c = Color.Lerp(c, new Color(0.2f, 0.17f, 0.13f), knot * 0.8f);
                if (y == 0 || y == h - 1) c *= 0.7f;
                c.a = 1f;
                px[y * w + x] = c;
            }
            Material mat = Lit("PT_PlankWood", Color.white, 0f, 0.08f);
            mat.SetTexture("_BaseMap", SaveTexture("PT_PlankWood", w, h, px, false));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// The frat's letters burned into the plank: Donka (the Δ with donkey ears), Φ and Pisa (the leaning two-bar Π),
        /// taken straight from the paddle artwork so they match everywhere else. Black char in the letters, browned wood
        /// around them.
        /// </summary>
        private static Material BurnMaterial()
        {
            const int w = 224, h = 80, pad = 6;
            const string art = "Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png";
            bool[] letter = new bool[w * h];

            var source = new Texture2D(2, 2);
            if (File.Exists(art) && source.LoadImage(File.ReadAllBytes(art)))
            {
                Color32[] src = source.GetPixels32();
                int sw = source.width, sh = source.height;
                // only the middle of the blade, where the three letters are (not the grain lines, the knot or the edge)
                int areaX0 = Mathf.RoundToInt(sw * 0.375f), areaX1 = Mathf.RoundToInt(sw * 0.8f);
                int areaY0 = sh - 1 - Mathf.RoundToInt(sh * 0.623f), areaY1 = sh - 1 - Mathf.RoundToInt(sh * 0.275f);
                bool IsLetter(int x, int y) // y from the bottom; the dark red letters
                {
                    if (x < areaX0 || x > areaX1 || y < areaY0 || y > areaY1) return false;
                    Color32 c = src[y * sw + x];
                    return c.a > 127 && c.r > 95 && c.g < 70 && c.b < 80;
                }
                // the letters' bounding box
                int minX = sw, maxX = -1, minY = sh, maxY = -1;
                for (int y = 0; y < sh; y++)
                for (int x = 0; x < sw; x++)
                    if (IsLetter(x, y)) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
                if (maxX >= minX)
                {
                    // fit them in the plank, keeping their shape
                    float scale = Mathf.Min((w - 2f * pad) / (maxX - minX + 1), (h - 2f * pad) / (maxY - minY + 1));
                    float offX = (w - (maxX - minX + 1) * scale) * 0.5f, offY = (h - (maxY - minY + 1) * scale) * 0.5f;
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int sx = minX + Mathf.FloorToInt((x + 0.5f - offX) / scale);
                        int sy = minY + Mathf.FloorToInt((y + 0.5f - offY) / scale);
                        letter[y * w + x] = IsLetter(sx, sy);
                    }
                }
            }
            else Debug.LogWarning($"[PaddleTree] Couldn't read {art}; the plank will be blank.");
            Object.DestroyImmediate(source);

            // how far each pixel is from the nearest letter pixel (a two-pass chamfer distance)
            var dist = new float[w * h];
            for (int i = 0; i < dist.Length; i++) dist[i] = letter[i] ? 0f : 999f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = dist[y * w + x];
                if (x > 0) d = Mathf.Min(d, dist[y * w + x - 1] + 1f);
                if (y > 0) d = Mathf.Min(d, dist[(y - 1) * w + x] + 1f);
                if (x > 0 && y > 0) d = Mathf.Min(d, dist[(y - 1) * w + x - 1] + 1.414f);
                if (x < w - 1 && y > 0) d = Mathf.Min(d, dist[(y - 1) * w + x + 1] + 1.414f);
                dist[y * w + x] = d;
            }
            for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                float d = dist[y * w + x];
                if (x < w - 1) d = Mathf.Min(d, dist[y * w + x + 1] + 1f);
                if (y < h - 1) d = Mathf.Min(d, dist[(y + 1) * w + x] + 1f);
                if (x < w - 1 && y < h - 1) d = Mathf.Min(d, dist[(y + 1) * w + x + 1] + 1.414f);
                if (x > 0 && y < h - 1) d = Mathf.Min(d, dist[(y + 1) * w + x - 1] + 1.414f);
                dist[y * w + x] = d;
            }

            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = dist[y * w + x] - Hash(x, y) * 0.8f; // ragged, like it was burned in by hand
                float core = letter[y * w + x] ? 1f : 0f;
                float scorch = Mathf.Clamp01((4.5f - d) / 4f) * 0.55f;
                Color c = Color.Lerp(new Color(0.24f, 0.15f, 0.08f), new Color(0.03f, 0.02f, 0.015f), core);
                c.a = Mathf.Max(core, scorch);
                px[y * w + x] = c;
            }
            Material mat = Lit("PT_BurnedLetters", Color.white, 0f, 0.05f);
            mat.SetTexture("_BaseMap", SaveTexture("PT_BurnedLetters", w, h, px, true));
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.2f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }

        /// <summary>Loads or makes a URP Lit material in the materials folder and sets its colour, metallic and smoothness.</summary>
        private static Material Lit(string name, Color color, float metallic, float smoothness)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Saves the pixels as a PNG in the textures folder, imported crunchy (point filtered, no mipmaps) like the PSX
        /// trees.</summary>
        private static Texture2D SaveTexture(string name, int w, int h, Color32[] pixels, bool cutout)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            string path = $"{TextureFolder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = cutout;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Point; // crunchy, like the PSX trees
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // =====================================================================
        // Meshes
        // =====================================================================

        /// <summary>A child object showing <paramref name="mesh"/> with <paramref name="mat"/> at a local position, rotation and
        /// scale.</summary>
        private static void Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion? rot = null,
            bool shadows = true, Vector3? scale = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>A box with rounded edges and smooth normals.</summary>
        private static Mesh Box(string name, Vector3 size, float bevel)
        {
            Vector3 h = size * 0.5f;
            bevel = Mathf.Min(bevel, h.x, h.y, h.z);
            var inner = new Vector3(h.x - bevel, h.y - bevel, h.z - bevel);
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            (int axis, int sign, int u, int v)[] faces = { (0, 1, 1, 2), (0, -1, 2, 1), (1, 1, 2, 0), (1, -1, 0, 2), (2, 1, 0, 1), (2, -1, 1, 0) };
            const int seg = 6;
            foreach ((int axis, int sign, int ua, int va) in faces)
            {
                int start = verts.Count;
                for (int j = 0; j <= seg; j++)
                for (int i = 0; i <= seg; i++)
                {
                    var p = Vector3.zero;
                    p[axis] = sign * h[axis];
                    p[ua] = Mathf.Lerp(-h[ua], h[ua], 0.5f - 0.5f * Mathf.Cos(i / (float)seg * Mathf.PI));
                    p[va] = Mathf.Lerp(-h[va], h[va], 0.5f - 0.5f * Mathf.Cos(j / (float)seg * Mathf.PI));
                    var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 d = p - q;
                    Vector3 n;
                    if (d.sqrMagnitude < 1e-12f) { n = Vector3.zero; n[axis] = sign; } else n = d.normalized;
                    verts.Add(q + n * bevel);
                    normals.Add(n);
                    uvs.Add(new Vector2(p[ua] / size[ua] + 0.5f, p[va] / size[va] + 0.5f));
                }
                for (int j = 0; j < seg; j++)
                for (int i = 0; i < seg; i++)
                {
                    int a = start + j * (seg + 1) + i, b = a + 1, c = a + seg + 1, dd = c + 1;
                    tris.AddRange(new[] { a, b, c, b, dd, c });
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        private static Mesh Cylinder(string name, float radius, float height, int sides) =>
            Lathe(name, new[] { new Vector2(0f, -height * 0.5f), new Vector2(radius, -height * 0.5f), new Vector2(radius, height * 0.5f), new Vector2(0f, height * 0.5f) }, sides);

        /// <summary>A round mesh made by spinning a (radius, height) profile round the Y axis.</summary>
        private static Mesh Lathe(string name, Vector2[] profile, int segments)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j < profile.Length; j++)
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * profile[j].x, profile[j].y, Mathf.Sin(a) * profile[j].x));
                uvs.Add(new Vector2(i / (float)segments, j / (float)(profile.Length - 1)));
            }
            for (int j = 0; j < profile.Length - 1; j++)
            for (int i = 0; i < segments; i++)
            {
                int i2 = (i + 1) % segments;
                int a = j * segments + i, b = j * segments + i2, c = (j + 1) * segments + i, d = (j + 1) * segments + i2;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>A flat sheet facing <paramref name="facing"/> (+Z or -Z), centred on its origin.</summary>
        private static Mesh Quad(string name, float w, float h, Vector3 facing)
        {
            var verts = new List<Vector3> { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0) };
            // a viewer in front sees the texture the right way round (u to their right)
            bool front = facing.z > 0f;
            var uvs = front
                ? new List<Vector2> { new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1) }
                : new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            Vector3 n = Vector3.Cross(verts[1] - verts[0], verts[2] - verts[0]);
            var tris = Vector3.Dot(n, facing) >= 0f ? new List<int> { 0, 1, 2, 0, 2, 3 } : new List<int> { 0, 2, 1, 0, 3, 2 };
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>Saves a mesh asset under its own name (a repeated name gets a number, so nothing overwrites another part).</summary>
        private static Mesh SaveMesh(Mesh mesh)
        {
            string baseName = mesh.name;
            for (int i = 2; UsedMeshNames.Contains(mesh.name); i++) mesh.name = $"{baseName}_{i}";
            UsedMeshNames.Add(mesh.name);
            string path = $"{MeshFolder}/{mesh.name}.asset";
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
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
