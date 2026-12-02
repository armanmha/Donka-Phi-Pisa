using System.Collections.Generic;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Items.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > Pledge Rope.
    ///   "Set Up Pledge Rope And Add To Open Scene": builds everything below, then puts two coils of rope near the
    ///   spawn point of the open scene (open GetStarted_Scene first). Save the scene afterwards.
    ///
    /// What it builds (safe to run again; it updates what's there):
    ///   - the Pledge Rope item (Resources/Items/Pledge Rope.asset) and its world prefab: a coil of rope, a physics pickup
    ///   - the rope link prefab (Resources/PledgeRope/PledgeRopeLink.prefab): the networked rope between two ends
    ///   - a twisted-rope texture and material
    /// The rope prefabs register themselves with Mirror at runtime (PledgeRope.RegisterPrefabs), so other scenes
    /// need no setup; the menu also adds them to the open scene's NetworkManager.
    /// </summary>
    public static class PledgeRopeSetupMenu
    {
        public const string ItemName = "Pledge Rope";
        private const string Menu = "Tools/Donka Phi Pisa/Items/Pledge Rope/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string LinkFolder = "Assets/SourceFiles/Resources/PledgeRope";
        private const string LinkPath = LinkFolder + "/PledgeRopeLink.prefab";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        private const string ModelFolder = "Assets/Prefabs/Items/Models";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";
        private static string DroppedPath => $"{PrefabFolder}/{ItemName}_Dropped.prefab";
        private static string MeshPath => $"{ModelFolder}/PledgeRope_Coil.asset";
        private static string ModelPath => $"{ModelFolder}/PledgeRope_Model.prefab";
        private static string TexturePath => $"{MaterialsFolder}/PledgeRope_Twist.png";
        private static string MaterialPath => $"{MaterialsFolder}/PledgeRope.mat";

        // the coil: ~22 cm across, a few loops stacked on each other, with a loose end trailing off
        private const float CoilRadius = 0.1f;
        private const float TubeRadius = 0.012f;
        private const float Turns = 3.5f;

        private static readonly Color RopeLight = new Color(0.72f, 0.6f, 0.42f);
        private static readonly Color RopeDark = new Color(0.47f, 0.37f, 0.24f);

        [MenuItem(Menu + "Set Up Pledge Rope And Add To Open Scene", priority = 0)]
        public static void SetUpAndAdd()
        {
            if (Application.isPlaying) { Debug.LogWarning("[PledgeRope] Leave Play mode first."); return; }
            SetUp();
            AddToOpenScene(2);
        }

        /// <summary>
        /// Builds or refreshes the rope material, the item with its coil prefab, and the rope link prefab, without touching the scene.
        /// </summary>
        [MenuItem(Menu + "Set Up Pledge Rope (no scene changes)", priority = 1)]
        public static ItemData SetUp()
        {
            Material material = GetOrCreateMaterial();
            ItemData item = CreateItem(material);
            CreateLinkPrefab(material);
            RegisterWithNetworkManager(item);
            AssetDatabase.SaveAssets();
            Debug.Log("[PledgeRope] Pledge Rope is set up. Hold it, left-click a teammate / object / tree to tie it; hold E to untie.");
            return item;
        }

        // =====================================================================
        // Item + world prefab
        // =====================================================================

        /// <summary>
        /// Creates or updates the Pledge Rope item asset (throwable, not consumable), rebuilds its world prefab and gives it physics.
        /// </summary>
        private static ItemData CreateItem(Material material)
        {
            EnsureFolder(ItemsFolder);
            string assetPath = $"{ItemsFolder}/{ItemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = PledgeRope.ItemId;
                item.displayName = ItemName;
                AssetDatabase.CreateAsset(item, assetPath);
            }
            item.maxStack = 1;
            item.description = "A coil of rope. Left-click a teammate, an object or a tree to tie it. Hold G to throw it up onto a ledge or over a beam, then E to climb it. Hold E to untie.";
            item.weight = 1.5f;
            // hold G to throw it up (with the arc and landing ring); it may catch on a ledge (PledgeRopeThrow)
            item.throwable = true;
            item.minThrowSpeed = 5f;
            item.maxThrowSpeed = 12f;
            item.chargeTime = 0.8f;
            item.throwArc = 0.35f;
            item.throwSpin = 2f;
            item.throwVerb = "Throw";
            item.showLandingMarker = true;
            item.consumable = false;
            item.worldPrefab = BuildWorldPrefab(item, material);
            EditorUtility.SetDirty(item);

            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(DroppedPath, GetOrCreateFriction());
            return item;
        }

        /// <summary>
        /// Builds the dropped coil prefab: swaps in a fresh model, a flat box to rest on and a bigger grab trigger, plus the WorldItem.
        /// An existing prefab is edited in place so its other settings survive.
        /// </summary>
        private static GameObject BuildWorldPrefab(ItemData item, Material material)
        {
            EnsureFolder(PrefabFolder);
            GameObject model = CreateModel(material);

            // keep whatever the prefab already has (physics settings, NetworkIdentity) and just refresh the look
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(DroppedPath);
            GameObject root = existing != null ? PrefabUtility.LoadPrefabContents(DroppedPath) : new GameObject(ItemName);
            try
            {
                Transform old = root.transform.Find("Model");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Model";

                // a flat solid box the coil rests on, and a bigger trigger so it's easy to aim at with E
                if (!root.TryGetComponent(out BoxCollider box)) box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.035f, 0f);
                box.size = new Vector3(CoilRadius * 2.4f, 0.07f, CoilRadius * 2.4f);
                SphereCollider grab = null;
                foreach (SphereCollider c in root.GetComponents<SphereCollider>()) if (c.isTrigger) grab = c;
                if (grab == null) { grab = root.AddComponent<SphereCollider>(); grab.isTrigger = true; }
                grab.center = new Vector3(0f, 0.05f, 0f);
                grab.radius = 0.2f;

                if (!root.TryGetComponent(out WorldItem worldItem)) worldItem = root.AddComponent<WorldItem>(); // adds NetworkIdentity
                worldItem.item = item;
                worldItem.amount = 1;

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, DroppedPath);
                return prefab;
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        /// <summary>Saves the coil mesh (overwriting the old one so references keep working) and a model prefab that shows it.</summary>
        private static GameObject CreateModel(Material material)
        {
            EnsureFolder(ModelFolder);
            Mesh mesh = BuildCoilMesh();
            Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (old != null)
            {
                EditorUtility.CopySerialized(mesh, old);
                Object.DestroyImmediate(mesh);
                mesh = old;
                EditorUtility.SetDirty(mesh);
            }
            else AssetDatabase.CreateAsset(mesh, MeshPath);

            var root = new GameObject("Pledge Rope");
            var coil = new GameObject("Coil");
            coil.transform.SetParent(root.transform, false);
            coil.AddComponent<MeshFilter>().sharedMesh = mesh;
            coil.AddComponent<MeshRenderer>().sharedMaterial = material;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ModelPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>A rope coiled in a few loops lying on top of each other, with the loose end trailing off. Pivot at the bottom.</summary>
        private static Mesh BuildCoilMesh()
        {
            var path = new List<Vector3>();
            int steps = Mathf.CeilToInt(Turns * 40f);
            float rise = TubeRadius * 1.7f; // each loop lies on the one below
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float a = t * Turns * Mathf.PI * 2f;
                float r = CoilRadius * (1f + 0.05f * Mathf.Sin(a * 2.3f)) - TubeRadius * 0.4f * (a / (Mathf.PI * 2f)); // a bit wobbly, slightly tighter on top
                float y = TubeRadius + rise * (a / (Mathf.PI * 2f)) * 0.55f + 0.004f * Mathf.Sin(a * 3.1f);
                path.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
            }
            // the loose end: off the top loop, down to the floor and along it
            Vector3 last = path[path.Count - 1];
            Vector3 tangent = (last - path[path.Count - 2]).normalized;
            Vector3 outward = new Vector3(last.x, 0f, last.z).normalized;
            Vector3 p1 = last + tangent * 0.05f + outward * 0.03f;
            Vector3 p2 = new Vector3(p1.x, TubeRadius, p1.z) + outward * 0.08f + tangent * 0.03f;
            Vector3 p3 = p2 + outward * 0.1f + Vector3.Cross(Vector3.up, outward) * 0.05f;
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f;
                // a smooth curve through the three points
                Vector3 q = t < 0.5f ? Vector3.Lerp(last, p1, t * 2f) : Vector3.Lerp(p1, p2, (t - 0.5f) * 2f);
                q.y = Mathf.Max(q.y, TubeRadius);
                path.Add(q);
            }
            for (int i = 1; i <= 8; i++) path.Add(Vector3.Lerp(p2, p3, i / 8f));

            return Tube(path, TubeRadius, 8);
        }

        /// <summary>Sweeps a round tube along a path of points, with UVs that run along the rope so the twist texture tiles.</summary>
        private static Mesh Tube(List<Vector3> path, float radius, int sides)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            Vector3 prevNormal = Vector3.zero;
            float along = 0f;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 t = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                // parallel transport, so the tube doesn't twist
                Vector3 n = i == 0 ? Vector3.Cross(t, Vector3.up).normalized : Vector3.ProjectOnPlane(prevNormal, t).normalized;
                if (n.sqrMagnitude < 0.5f) n = Vector3.Cross(t, Vector3.right).normalized;
                prevNormal = n;
                Vector3 b = Vector3.Cross(t, n);
                if (i > 0) along += Vector3.Distance(path[i], path[i - 1]);

                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    Vector3 dir = n * Mathf.Cos(a) + b * Mathf.Sin(a);
                    verts.Add(path[i] + dir * radius);
                    normals.Add(dir);
                    uvs.Add(new Vector2(along / (radius * 12f), s / (float)sides)); // matches the rope link's texture scale
                }
            }

            int ring = sides + 1;
            for (int i = 0; i < path.Count - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = i * ring + s, b = a + ring;
                tris.Add(a); tris.Add(b); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
            }

            var mesh = new Mesh { name = "PledgeRope_Coil" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        // =====================================================================
        // The networked rope (link) prefab
        // =====================================================================

        /// <summary>Creates or updates the networked rope prefab (NetworkIdentity, PledgeRope and a LineRenderer with the rope material).</summary>
        private static void CreateLinkPrefab(Material material)
        {
            EnsureFolder(LinkFolder);
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(LinkPath);
            GameObject root = existing != null ? PrefabUtility.LoadPrefabContents(LinkPath) : new GameObject("PledgeRopeLink");
            try
            {
                if (root.GetComponent<NetworkIdentity>() == null) root.AddComponent<NetworkIdentity>();
                if (!root.TryGetComponent(out PledgeRope rope)) rope = root.AddComponent<PledgeRope>();
                rope.ropeMaterial = material;
                if (!root.TryGetComponent(out LineRenderer line)) line = root.AddComponent<LineRenderer>();
                line.sharedMaterial = material;
                line.positionCount = 0;
                PrefabUtility.SaveAsPrefabAsset(root, LinkPath);
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Adds the coil and rope prefabs to the open scene's NetworkManager spawn list, if there is one (they also register at runtime).
        /// </summary>
        private static void RegisterWithNetworkManager(ItemData item)
        {
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null) return; // registered at runtime anyway
            bool changed = false;
            foreach (GameObject prefab in new[] { item.worldPrefab, AssetDatabase.LoadAssetAtPath<GameObject>(LinkPath) })
            {
                if (prefab == null || manager.spawnPrefabs.Contains(prefab)) continue;
                if (!changed) Undo.RecordObject(manager, "Register Pledge Rope");
                manager.spawnPrefabs.Add(prefab);
                changed = true;
            }
            if (!changed) return;
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        }

        // =====================================================================
        // Placing it
        // =====================================================================

        [MenuItem(Menu + "Add Pledge Rope To Open Scene", priority = 20)]
        public static void AddOne() => AddToOpenScene(1);

        /// <summary>
        /// Puts <paramref name="count"/> coils side by side a few metres in front of the spawn point (or the scene view), on the ground.
        /// </summary>
        private static void AddToOpenScene(int count)
        {
            if (Application.isPlaying) { Debug.LogWarning("[PledgeRope] Leave Play mode first."); return; }
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{ItemName}.asset");
            if (item == null || item.worldPrefab == null) item = SetUp();

            // a couple of metres in front of the spawn point, side by side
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
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = origin + right * ((i - (count - 1) * 0.5f) * 0.7f);
                if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                    pos = hit.point + Vector3.up * 0.01f;
                var rope = (GameObject)PrefabUtility.InstantiatePrefab(item.worldPrefab, EditorSceneManager.GetActiveScene());
                rope.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                Undo.RegisterCreatedObjectUndo(rope, "Add Pledge Rope");
                last = rope;
            }
            if (last == null) return;
            EditorSceneManager.MarkSceneDirty(last.scene);
            Selection.activeGameObject = last;
            Debug.Log($"[PledgeRope] Added {count} Pledge Rope(s) in front of the spawn point. Save the scene (Cmd/Ctrl+S).");
        }

        // =====================================================================
        // Look
        // =====================================================================

        /// <summary>The rope material: matte, using the twisted-rope texture (regenerated every run).</summary>
        private static Material GetOrCreateMaterial()
        {
            EnsureFolder(MaterialsFolder);
            Texture2D texture = GetOrCreateTexture();
            Material m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                AssetDatabase.CreateAsset(m, MaterialPath);
            }
            m.SetTexture("_BaseMap", texture);
            m.SetTexture("_MainTex", texture);
            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Smoothness", 0.08f);
            m.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Diagonal light and dark strands, the look of twisted rope. Tiles along the rope.</summary>
        private static Texture2D GetOrCreateTexture()
        {
            const int w = 64, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // three strands twisting: stripes running diagonally, shaded so each strand looks round
                float u = (x / (float)w + y / (float)h) * 3f;
                float strand = u - Mathf.Floor(u);
                float round = Mathf.Sin(strand * Mathf.PI);
                float fibre = Mathf.PerlinNoise(x * 0.9f, y * 0.25f) * 0.18f;
                Color c = Color.Lerp(RopeDark, RopeLight, Mathf.Clamp01(round * 0.95f + fibre));
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            System.IO.File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(TexturePath);
            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter importer)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        /// <summary>A grippy, non-bouncy physics material so a dropped coil flops and stays put.</summary>
        private static PhysicsMaterial GetOrCreateFriction()
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/PledgeRope_Friction.physicMaterial";
            PhysicsMaterial m = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (m == null)
            {
                m = new PhysicsMaterial("Pledge rope");
                AssetDatabase.CreateAsset(m, path);
            }
            m.bounciness = 0f; // a coil of rope just flops
            m.dynamicFriction = 0.8f;
            m.staticFriction = 0.9f;
            m.bounceCombine = PhysicsMaterialCombine.Minimum;
            m.frictionCombine = PhysicsMaterialCombine.Maximum;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
