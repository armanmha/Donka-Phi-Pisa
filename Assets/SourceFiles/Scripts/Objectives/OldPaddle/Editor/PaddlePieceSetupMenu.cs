using System.Collections.Generic;
using System.IO;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces
    ///
    /// Builds the four pieces of the old paddle from the same picture the death/revive paddle uses
    /// (Resources/HUD/Paddle_Stage0_Full_Clean.png), so they match it exactly:
    ///   Handle | Donka (the Delta) | Phi | Pisa (the Pi)
    /// Each piece is a thin slab (letters on both faces, dark edges, raw light wood on the jagged break lines).
    /// The break lines are shared between neighbours, so the pieces fit back together on the altar.
    ///
    /// Creates, for each piece: a mesh asset, an item (Resources/Items) and a world-item prefab (Prefabs/Items).
    /// Safe to run again: it refreshes the meshes and keeps prefab settings.
    /// </summary>
    public static class PaddlePieceSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Objectives/Broken Paddle Pieces/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        private const string ModelFolder = "Assets/Prefabs/Items/Models";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";
        private const string PaddleTexturePath = "Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png";
        private const string PaddleMaterialPath = "Assets/SourceFiles/Materials/Revive/RevivePaddle_Mat.mat";
        private const string RawWoodMaterialPath = MaterialsFolder + "/PaddlePiece_RawWood.mat";

        // the picture is 800 x 284 px and the revive paddle is 0.8 m long, so 1 px = 1 mm
        private const float MetresPerPixel = 0.001f;
        private const float Thickness = 0.022f;

        // where the paddle is cut, in picture pixels (x from the left, y from the top)
        private const float HandleCut = 211f;   // the handle snaps off where it meets the blade
        private const float DeltaPhiCut = 418f; // between the Delta and the Phi
        private const float PhiPiCut = 530f;    // between the Phi and the Pi
        private const float HandleCutDepth = 5f;
        private const float BladeCutDepth = 10f;
        private const float ToothSpacing = 12f; // pixels between a peak and the next dip of the jagged edge
        private const float RowStep = 2f;
        private const float GlowIntensity = 0.03f;
        private const float GlowRange = 0.6f;

        // spots on the picture used to colour the slab's outer edges
        private static readonly Vector2 BladeEdgePixel = new Vector2(207f, 120f); // the dark outline
        private static readonly Vector2 HandleEdgePixel = new Vector2(150f, 130f); // the dark wrapped handle
        private static readonly Color RawWood = new Color(0.86f, 0.7f, 0.48f);

        [MenuItem(Menu + "Set Up Paddle Pieces And Add To Open Scene", priority = 0)]
        public static void SetUpAndAdd()
        {
            if (Application.isPlaying) { Debug.LogWarning("[OldPaddle] Leave Play mode first."); return; }
            if (SetUp()) AddToOpenScene();
        }

        /// <summary>
        /// Menu: builds (or refreshes) the four pieces' meshes, items and prefabs and registers them. False if the picture or the revive
        /// paddle's material is missing.
        /// </summary>
        [MenuItem(Menu + "Set Up Paddle Pieces (no scene changes)", priority = 1)]
        public static bool SetUp()
        {
            if (Application.isPlaying) { Debug.LogWarning("[OldPaddle] Leave Play mode first."); return false; }

            Picture picture = Picture.Load(PaddleTexturePath);
            if (picture == null) { Debug.LogError($"[OldPaddle] Couldn't read {PaddleTexturePath}."); return false; }

            Material paddleMat = AssetDatabase.LoadAssetAtPath<Material>(PaddleMaterialPath);
            if (paddleMat == null)
            {
                Debug.LogError($"[OldPaddle] {PaddleMaterialPath} is missing. Run Tools > Donka Phi Pisa > Revive first.");
                return false;
            }
            Material rawWood = GetOrCreateRawWoodMaterial();

            EnsureFolder(ItemsFolder);
            EnsureFolder(PrefabFolder);
            EnsureFolder(ModelFolder);
            RenameOldPieces();

            var created = new List<GameObject>();
            for (int i = 0; i < PaddlePiece.PieceCount; i++)
            {
                var part = (PaddlePiece.Part)i;
                PieceShape shape = PieceShape.Build(part, picture);
                Mesh mesh = SaveMesh(part, shape, picture);
                ItemData item = GetOrCreateItem(part);
                item.worldPrefab = BuildWorldPrefab(part, item, mesh, shape, paddleMat, rawWood);
                EditorUtility.SetDirty(item);
                if (item.worldPrefab != null) created.Add(item.worldPrefab);
            }

            RegisterWithNetworkManager(created);
            AssetDatabase.SaveAssets();
            Debug.Log("[OldPaddle] The 4 paddle pieces are set up (Handle, Donka, Phi, Pisa) in Resources/Items and Prefabs/Items.");
            return true;
        }

        // =====================================================================
        // The picture
        // =====================================================================

        private class Picture
        {
            public int Width, Height;
            private Color32[] _pixels;

            /// <summary>
            /// Reads the PNG's pixels straight from the file (no import settings needed). Null if it's missing or unreadable.
            /// </summary>
            public static Picture Load(string path)
            {
                if (!File.Exists(path)) return null;
                var texture = new Texture2D(2, 2);
                if (!texture.LoadImage(File.ReadAllBytes(path))) { Object.DestroyImmediate(texture); return null; }
                var picture = new Picture { Width = texture.width, Height = texture.height, _pixels = texture.GetPixels32() };
                Object.DestroyImmediate(texture);
                return picture;
            }

            /// <summary>y counts from the top of the picture.</summary>
            public bool Solid(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
                return _pixels[(Height - 1 - y) * Width + x].a > 127;
            }

            public bool FirstSolid(int y, int from, int to, out int x)
            {
                for (x = Mathf.Max(0, from); x <= Mathf.Min(Width - 1, to); x++) if (Solid(x, y)) return true;
                return false;
            }

            public bool LastSolid(int y, int from, int to, out int x)
            {
                for (x = Mathf.Min(Width - 1, to); x >= Mathf.Max(0, from); x--) if (Solid(x, y)) return true;
                return false;
            }

            public Vector2 UV(float x, float y) => new Vector2(x / Width, 1f - y / Height);
        }

        // =====================================================================
        // The shape of a piece: one left and one right edge point per row of the picture
        // =====================================================================

        private class PieceShape
        {
            public readonly List<float> Rows = new List<float>();
            public readonly List<float> Left = new List<float>();
            public readonly List<float> Right = new List<float>();
            public readonly List<bool> LeftIsBreak = new List<bool>();
            public readonly List<bool> RightIsBreak = new List<bool>();
            public Vector2 Centre; // in pixels
            public Vector2 Size;   // in pixels

            /// <summary>
            /// Traces one piece row by row: the picture's own outline, cut off by the jagged break lines it shares with its
            /// neighbours, remembering which edges are breaks (raw wood). Also works out its centre and size.
            /// </summary>
            public static PieceShape Build(PaddlePiece.Part part, Picture picture)
            {
                var shape = new PieceShape();
                // the handle only covers the rows the handle is drawn on; the blade pieces cover the blade's rows
                FindRows(picture, part == PaddlePiece.Part.Handle ? 100 : 400, out int top, out int bottom);
                FindRows(picture, 100, out int handleTop, out int handleBottom);

                for (float y = top; ; y += RowStep)
                {
                    if (y > bottom) y = bottom;
                    int row = Mathf.RoundToInt(y);

                    float? cutLeft = null, cutRight = null;
                    switch (part)
                    {
                        case PaddlePiece.Part.Handle:
                            cutRight = Jagged(HandleCut, HandleCutDepth, y, 1);
                            break;
                        case PaddlePiece.Part.Donka:
                            if (row >= handleTop && row <= handleBottom) cutLeft = Jagged(HandleCut, HandleCutDepth, y, 1);
                            cutRight = Jagged(DeltaPhiCut, BladeCutDepth, y, 2);
                            break;
                        case PaddlePiece.Part.Phi:
                            cutLeft = Jagged(DeltaPhiCut, BladeCutDepth, y, 2);
                            cutRight = Jagged(PhiPiCut, BladeCutDepth, y, 3);
                            break;
                        case PaddlePiece.Part.Pisa:
                            cutLeft = Jagged(PhiPiCut, BladeCutDepth, y, 3);
                            break;
                    }

                    // the picture's own outline, so rounded corners and the handle's end are followed
                    int searchFrom = cutLeft.HasValue ? Mathf.FloorToInt(cutLeft.Value) : 0;
                    int searchTo = cutRight.HasValue ? Mathf.CeilToInt(cutRight.Value) : picture.Width - 1;
                    if (!picture.FirstSolid(row, searchFrom, searchTo, out int solidLeft) ||
                        !picture.LastSolid(row, searchFrom, searchTo, out int solidRight))
                    {
                        if (y >= bottom) break;
                        continue;
                    }

                    float left = solidLeft, right = solidRight + 1f;
                    bool leftBreak = false, rightBreak = false;
                    if (cutLeft.HasValue && cutLeft.Value >= left) { left = cutLeft.Value; leftBreak = true; }
                    if (cutRight.HasValue && cutRight.Value <= right) { right = cutRight.Value; rightBreak = true; }
                    if (right - left > 1f)
                    {
                        shape.Rows.Add(y);
                        shape.Left.Add(left);
                        shape.Right.Add(right);
                        shape.LeftIsBreak.Add(leftBreak);
                        shape.RightIsBreak.Add(rightBreak);
                    }
                    if (y >= bottom) break;
                }

                float minX = float.MaxValue, maxX = float.MinValue;
                for (int i = 0; i < shape.Rows.Count; i++)
                {
                    minX = Mathf.Min(minX, shape.Left[i]);
                    maxX = Mathf.Max(maxX, shape.Right[i]);
                }
                float minY = shape.Rows[0], maxY = shape.Rows[shape.Rows.Count - 1];
                shape.Centre = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
                shape.Size = new Vector2(maxX - minX, maxY - minY);
                return shape;
            }

            /// <summary>The first and last solid rows of the picture's column x.</summary>
            private static void FindRows(Picture picture, int x, out int top, out int bottom)
            {
                top = 0;
                while (top < picture.Height - 1 && !picture.Solid(x, top)) top++;
                bottom = picture.Height - 1;
                while (bottom > top && !picture.Solid(x, bottom)) bottom--;
                bottom += 1;
            }

            /// <summary>
            /// A jagged break line around x = centre: straight segments between peaks and dips spaced
            /// ToothSpacing apart, each a slightly different depth so it looks snapped rather than drawn.
            /// The same seed gives the same line, so both neighbours share it exactly.
            /// </summary>
            private static float Jagged(float centre, float depth, float y, int seed)
            {
                float t = y / ToothSpacing;
                int k = Mathf.FloorToInt(t);
                float a = Peak(k, seed), b = Peak(k + 1, seed);
                return centre + depth * Mathf.Lerp(a, b, t - k);
            }

            /// <summary>The height of tooth k: up and down in turn, each a repeatable random depth.</summary>
            private static float Peak(int k, int seed)
            {
                float sign = (k & 1) == 0 ? 1f : -1f;
                uint h = (uint)(k * 73856093) ^ (uint)(seed * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                float jitter = (h % 1000) / 1000f; // 0..1
                return sign * (0.45f + 0.55f * jitter);
            }
        }

        // =====================================================================
        // Mesh: front + back faces (sub-mesh 0, the paddle picture), outer edges (sub-mesh 0, coloured by a
        // dark spot on the picture), break edges (sub-mesh 1, raw wood)
        // =====================================================================

        /// <summary>
        /// Builds the piece's mesh and saves it as an asset, updating the existing one in place so prefabs keep their link.
        /// </summary>
        private static Mesh SaveMesh(PaddlePiece.Part part, PieceShape shape, Picture picture)
        {
            Mesh mesh = BuildMesh(part, shape, picture);
            string path = $"{ModelFolder}/PaddlePiece_{part}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            mesh.name = $"PaddlePiece_{part}";
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// The slab: picture on the front and back, outer edges in the paddle's dark outline colour, break edges as a second sub-mesh (raw
        /// wood).
        /// </summary>
        private static Mesh BuildMesh(PaddlePiece.Part part, PieceShape shape, Picture picture)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var normals = new List<Vector3>();
            var faceTris = new List<int>();
            var breakTris = new List<int>();

            float half = Thickness * 0.5f;
            Vector3 P(float x, float y, float z) =>
                new Vector3((x - shape.Centre.x) * MetresPerPixel, (shape.Centre.y - y) * MetresPerPixel, z);

            int n = shape.Rows.Count;

            // --- front (facing -Z) and back (facing +Z): a strip between the left and right edge of each row
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? -half : half;
                Vector3 normal = side == 0 ? Vector3.back : Vector3.forward;
                int start = verts.Count;
                for (int i = 0; i < n; i++)
                {
                    float y = shape.Rows[i];
                    verts.Add(P(shape.Left[i], y, z)); uvs.Add(picture.UV(shape.Left[i], y)); normals.Add(normal);
                    verts.Add(P(shape.Right[i], y, z)); uvs.Add(picture.UV(shape.Right[i], y)); normals.Add(normal);
                }
                for (int i = 0; i < n - 1; i++)
                {
                    int l0 = start + i * 2, r0 = l0 + 1, l1 = l0 + 2, r1 = l0 + 3; // row i is above row i + 1
                    if (side == 0) faceTris.AddRange(new[] { l1, l0, r0, l1, r0, r1 });
                    else faceTris.AddRange(new[] { l1, r0, l0, l1, r1, r0 });
                }
            }

            // --- edges: walk the outline clockwise as seen from the front
            var edges = new List<(float ax, float ay, float bx, float by, bool isBreak)>();
            edges.Add((shape.Left[0], shape.Rows[0], shape.Right[0], shape.Rows[0], false));             // top, left to right
            for (int i = 0; i < n - 1; i++)                                                                // right side, down
                edges.Add((shape.Right[i], shape.Rows[i], shape.Right[i + 1], shape.Rows[i + 1],
                    shape.RightIsBreak[i] && shape.RightIsBreak[i + 1]));
            edges.Add((shape.Right[n - 1], shape.Rows[n - 1], shape.Left[n - 1], shape.Rows[n - 1], false)); // bottom, right to left
            for (int i = n - 1; i > 0; i--)                                                                // left side, up
                edges.Add((shape.Left[i], shape.Rows[i], shape.Left[i - 1], shape.Rows[i - 1],
                    shape.LeftIsBreak[i] && shape.LeftIsBreak[i - 1]));

            Vector2 edgeUV = part == PaddlePiece.Part.Handle
                ? picture.UV(HandleEdgePixel.x, HandleEdgePixel.y)
                : picture.UV(BladeEdgePixel.x, BladeEdgePixel.y);

            foreach (var e in edges)
            {
                Vector3 af = P(e.ax, e.ay, -half), bf = P(e.bx, e.by, -half);
                Vector3 ab = P(e.ax, e.ay, half), bb = P(e.bx, e.by, half);
                Vector3 dir = bf - af;
                if (dir.sqrMagnitude < 1e-10f) continue;
                Vector3 normal = new Vector3(-dir.y, dir.x, 0f).normalized; // outward for a clockwise outline

                bool isBreak = e.isBreak;
                int s = verts.Count;
                verts.AddRange(new[] { af, bf, bb, ab });
                normals.AddRange(new[] { normal, normal, normal, normal });
                if (isBreak)
                {
                    // raw wood: stretch a little grain along the break
                    uvs.AddRange(new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
                    breakTris.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
                }
                else
                {
                    uvs.AddRange(new[] { edgeUV, edgeUV, edgeUV, edgeUV });
                    faceTris.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
                }
            }

            var mesh = new Mesh { name = $"PaddlePiece_{part}" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(faceTris, 0);
            mesh.SetTriangles(breakTris, 1);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        // =====================================================================
        // Item + world prefab
        // =====================================================================

        /// <summary>The piece's item asset in Resources/Items (made if missing), with its id, name and description filled in.</summary>
        private static ItemData GetOrCreateItem(PaddlePiece.Part part)
        {
            string name = PaddlePiece.DisplayNames[(int)part];
            string path = $"{ItemsFolder}/{name}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, path);
            }
            item.itemId = PaddlePiece.ItemIds[(int)part];
            item.displayName = name;
            item.maxStack = 1;
            item.weight = 0.4f;
            item.description = part == PaddlePiece.Part.Handle
                ? "The handle of the old Donka Phi Pisa paddle. Bring it to the stone altar."
                : "A piece of the old Donka Phi Pisa paddle. Bring it to the stone altar.";
            item.throwable = false;
            item.consumable = false;
            return item;
        }

        /// <summary>
        /// The piece's dropped prefab: the slab model, a solid collider and a bigger grab trigger, a faint glow, the WorldItem,
        /// and the PaddlePiece with where it sits on the assembled paddle. Keeps an existing prefab's other settings.
        /// </summary>
        private static GameObject BuildWorldPrefab(PaddlePiece.Part part, ItemData item, Mesh mesh, PieceShape shape,
            Material paddleMat, Material rawWood)
        {
            string path = $"{PrefabFolder}/{item.displayName}_Dropped.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            GameObject root = existing != null ? PrefabUtility.LoadPrefabContents(path) : new GameObject(item.displayName);
            try
            {
                Transform old = root.transform.Find("Model");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var model = new GameObject("Model");
                model.transform.SetParent(root.transform, false);
                model.AddComponent<MeshFilter>().sharedMesh = mesh;
                model.AddComponent<MeshRenderer>().sharedMaterials = new[] { paddleMat, rawWood };

                Vector3 size = new Vector3(shape.Size.x * MetresPerPixel, shape.Size.y * MetresPerPixel, Thickness);

                // a solid box that matches the slab, and a bigger trigger so it's easy to aim at with E
                BoxCollider solid = null, grab = null;
                foreach (BoxCollider c in root.GetComponents<BoxCollider>())
                {
                    if (c.isTrigger) grab = c; else solid = c;
                }
                if (solid == null) solid = root.AddComponent<BoxCollider>();
                solid.center = Vector3.zero;
                solid.size = size;
                if (grab == null) { grab = root.AddComponent<BoxCollider>(); grab.isTrigger = true; }
                grab.center = Vector3.zero;
                grab.size = new Vector3(Mathf.Max(size.x, 0.25f), Mathf.Max(size.y, 0.25f), 0.2f);

                // a very faint warm glow so a piece can be spotted in the dark from close by
                Transform glowT = root.transform.Find("Glow");
                if (glowT == null)
                {
                    glowT = new GameObject("Glow").transform;
                    glowT.SetParent(root.transform, false);
                }
                if (!glowT.TryGetComponent(out Light light)) light = glowT.gameObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.6f, 0.35f);
                light.range = GlowRange;
                light.intensity = GlowIntensity;
                light.shadows = LightShadows.None;
                glowT.localPosition = new Vector3(0f, 0f, -0.15f);

                if (!root.TryGetComponent(out WorldItem worldItem)) worldItem = root.AddComponent<WorldItem>(); // adds NetworkIdentity
                worldItem.item = item;
                worldItem.amount = 1;

                if (!root.TryGetComponent(out PaddlePiece piece)) piece = root.AddComponent<PaddlePiece>();
                piece.part = part;
                // the revive paddle's quads are centred on the picture's centre
                piece.assembledOffset = new Vector3(
                    (shape.Centre.x - 400f) * MetresPerPixel,
                    (142f - shape.Centre.y) * MetresPerPixel,
                    0f);

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }

            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(path, null);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        /// <summary>The light raw-wood material for the break edges (made once).</summary>
        private static Material GetOrCreateRawWoodMaterial()
        {
            EnsureFolder(MaterialsFolder);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(RawWoodMaterialPath);
            if (mat != null) return mat;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader);
            mat.SetColor("_BaseColor", RawWood);
            mat.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(mat, RawWoodMaterialPath);
            return mat;
        }

        /// <summary>Adds the prefabs to the open scene's NetworkManager spawn list, if there is one and they aren't on it yet.</summary>
        private static void RegisterWithNetworkManager(List<GameObject> prefabs)
        {
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null) return; // world items are registered at runtime anyway
            bool changed = false;
            foreach (GameObject prefab in prefabs)
            {
                if (prefab == null || manager.spawnPrefabs.Contains(prefab)) continue;
                if (!changed) Undo.RecordObject(manager, "Register Paddle Pieces");
                manager.spawnPrefabs.Add(prefab);
                changed = true;
            }
            if (!changed) return;
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        }

        // =====================================================================
        // Preview: drop all four in front of the spawn point
        // =====================================================================

        /// <summary>
        /// Menu: drops all four pieces in a row, lying flat, in front of the spawn point (or the scene view's pivot) to look at.
        /// </summary>
        [MenuItem(Menu + "Add All 4 Pieces To Open Scene (preview)", priority = 20)]
        public static void AddToOpenScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[OldPaddle] Leave Play mode first."); return; }

            Vector3 origin = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            Vector3 forward = Vector3.forward, right = Vector3.right;
            NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
            if (start != null)
            {
                forward = Vector3.ProjectOnPlane(start.transform.forward, Vector3.up).normalized;
                right = Vector3.Cross(Vector3.up, forward);
                origin = start.transform.position + forward * 2.5f;
            }

            GameObject last = null;
            for (int i = 0; i < PaddlePiece.PieceCount; i++)
            {
                ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{PaddlePiece.DisplayNames[i]}.asset");
                if (item == null || item.worldPrefab == null) { Debug.LogWarning("[OldPaddle] Run Set Up Paddle Pieces first."); return; }

                Vector3 pos = origin + right * ((i - 1.5f) * 0.45f);
                if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                    pos = hit.point + Vector3.up * 0.02f;
                var piece = (GameObject)PrefabUtility.InstantiatePrefab(item.worldPrefab, EditorSceneManager.GetActiveScene());
                // lying flat, letters up
                piece.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.down, forward));
                Undo.RegisterCreatedObjectUndo(piece, "Add Paddle Pieces");
                last = piece;
            }
            if (last == null) return;
            EditorSceneManager.MarkSceneDirty(last.scene);
            Selection.activeGameObject = last;
            Debug.Log("[OldPaddle] Added the 4 paddle pieces in front of the spawn point (preview). " +
                      "Delete them before saving if you don't want them in this scene.");
        }

        // =====================================================================
        // Testing in Play mode (as the host)
        // =====================================================================

        /// <summary>
        /// Play mode, host only: adds the paddle objective to this map if it didn't roll, and spawns the pieces (for testing).
        /// </summary>
        [MenuItem(Menu + "Play Mode: Force Broken Paddle Pieces + Respawn", priority = 40)]
        public static void ForceObjective()
        {
            if (!Application.isPlaying || !NetworkServer.active)
            {
                Debug.LogWarning("[OldPaddle] Enter Play mode and host a game on a forest map first.");
                return;
            }
            PaddlePieceSpawner.ServerForceObjective();
        }

        private const string AlwaysMenu = Menu + "Always Include This Objective (while it's the only one that works)";

        [MenuItem(AlwaysMenu, priority = 42)]
        private static void ToggleAlways() => PaddlePieceSpawner.AlwaysIncludeObjective = !PaddlePieceSpawner.AlwaysIncludeObjective;

        [MenuItem(AlwaysMenu, true)]
        private static bool ToggleAlwaysCheck()
        {
            UnityEditor.Menu.SetChecked(AlwaysMenu, PaddlePieceSpawner.AlwaysIncludeObjective);
            return true;
        }

        private const string MarkersMenu = Menu + "Show Test Markers";

        [MenuItem(MarkersMenu, priority = 41)]
        private static void ToggleMarkers() => PaddlePiece.ShowTestMarkers = !PaddlePiece.ShowTestMarkers;

        [MenuItem(MarkersMenu, true)]
        private static bool ToggleMarkersCheck()
        {
            UnityEditor.Menu.SetChecked(MarkersMenu, PaddlePiece.ShowTestMarkers);
            return true;
        }

        /// <summary>The Delta and Pi pieces were renamed Donka and Pisa: rename their old files (keeps every reference).</summary>
        private static void RenameOldPieces()
        {
            (string from, string to)[] names = { ("Delta Piece", "Donka Piece"), ("Pi Piece", "Pisa Piece") };
            foreach (var (from, to) in names)
            {
                Rename($"{ItemsFolder}/{from}.asset", to);
                Rename($"{PrefabFolder}/{from}_Dropped.prefab", $"{to}_Dropped");
            }
            Rename($"{ModelFolder}/PaddlePiece_Delta.asset", "PaddlePiece_Donka");
            Rename($"{ModelFolder}/PaddlePiece_Pi.asset", "PaddlePiece_Pisa");
        }

        private static void Rename(string path, string newName)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) == null) return;
            string error = AssetDatabase.RenameAsset(path, newName);
            if (!string.IsNullOrEmpty(error)) Debug.LogWarning($"[OldPaddle] Couldn't rename {path}: {error}");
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
