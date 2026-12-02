using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Items.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > Ping Pong Ball. A ping pong ball, a bit bigger than a real 40 mm one so it reads on screen (matte off-white plastic with the faint
    /// seam real balls have) that works like the basketball: pick it up with E, hold G to charge and let go to throw.
    /// It's a real physics ball, simulated by the host and synced to everyone: almost weightless, very bouncy,
    /// floats down gently and slows in the air. The frat house puts one on the kitchen island.
    /// Safe to run more than once.
    /// </summary>
    public static class PingPongBallSetupMenu
    {
        public const string ModelPath = "Assets/Prefabs/Items/Models/PingPongBall_Model.prefab";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";
        private const string Menu = "Tools/Donka Phi Pisa/Items/Ping Pong Ball/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        public const string ItemName = "Ping Pong Ball";
        private static string DroppedPath => $"{PrefabFolder}/{ItemName}_Dropped.prefab";

        /// <summary>Ball size in metres. A real one is 0.04 (40 mm); a bit bigger reads better on screen.</summary>
        public const float Diameter = 0.055f;

        private static readonly Color Plastic = new Color(0.84f, 0.83f, 0.79f);  // off-white, a touch darker so it doesn't blow out
        private static readonly Color Seam = new Color(0.7f, 0.69f, 0.65f);      // a hair darker
        private static readonly Color OutlineColor = new Color(0.12f, 0.11f, 0.1f);
        /// <summary>How much bigger than the ball its outline shell is (1.1 = a rim 5% of the ball's width).</summary>
        private const float OutlineScale = 1.1f;

        [MenuItem(Menu + "Set Up Ping Pong Ball", priority = 0)]
        public static void SetUp()
        {
            CreateItemAndPrefab();
            RegisterWithNetworkManager();
        }

        /// <summary>Creates (or updates) the Ping Pong Ball item and its world prefab with physics.</summary>
        public static ItemData CreateItemAndPrefab()
        {
            EnsureFolder(ItemsFolder);
            string assetPath = $"{ItemsFolder}/{ItemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = "ping_pong_ball";
                item.displayName = ItemName;
                item.maxStack = 1;
                item.description = "A ping pong ball. Light, loud and very bouncy.";
                AssetDatabase.CreateAsset(item, assetPath);
            }
            if (item.worldPrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(DroppedPath) == null)
                item.worldPrefab = BuildPrefab(item);

            // weight (kg) and throwing (G): a light flick, not a basketball shot
            if (Mathf.Approximately(item.weight, 0.5f)) item.weight = 0.0027f; // a real one is 2.7 g
            item.throwable = true;
            item.minThrowSpeed = 2.5f;
            item.maxThrowSpeed = 9f;
            item.chargeTime = 0.6f;
            item.throwArc = 0.12f;
            item.throwSpin = 12f;
            EditorUtility.SetDirty(item);

            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(DroppedPath, GetOrCreateBounce());
            FitGrabZone();
            AssetDatabase.SaveAssets();
            return item;
        }

        /// <summary>
        /// The dropped prefab: the ball model (made if missing) with a draggy Rigidbody so it floats, a big trigger to aim E at,
        /// and WorldItem.
        /// </summary>
        private static GameObject BuildPrefab(ItemData item)
        {
            EnsureFolder(PrefabFolder);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) ?? CreateModel();

            var root = new GameObject(ItemName);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "Model";

            // air drag: a ping pong ball loses speed fast and floats, unlike the basketball
            Rigidbody body = root.AddComponent<Rigidbody>();
            body.linearDamping = 0.35f;
            body.angularDamping = 0.6f;

            // the ball is tiny, so a bigger invisible trigger makes it easy to aim at with E
            SphereCollider grab = root.AddComponent<SphereCollider>();
            grab.isTrigger = true;
            grab.center = new Vector3(0f, Diameter * 0.5f, 0f);
            grab.radius = 0.07f;

            WorldItem worldItem = root.AddComponent<WorldItem>(); // also adds NetworkIdentity
            worldItem.item = item;
            worldItem.amount = 1;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, DroppedPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[PingPongBall] Created {DroppedPath}.");
            return prefab;
        }

        /// <summary>Keeps the pickup trigger centred on the ball if the ball's size changes.</summary>
        private static void FitGrabZone()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(DroppedPath);
            if (root == null) return;
            try
            {
                foreach (SphereCollider c in root.GetComponents<SphereCollider>())
                {
                    if (!c.isTrigger) continue;
                    c.center = new Vector3(0f, Diameter * 0.5f, 0f);
                    c.radius = Mathf.Max(0.07f, Diameter);
                }
                PrefabUtility.SaveAsPrefabAsset(root, DroppedPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Loads (or makes) the ball's very bouncy physics material and re-applies its settings every time.</summary>
        private static PhysicsMaterial GetOrCreateBounce()
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/PingPongBall_Bounce.physicMaterial";
            PhysicsMaterial m = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (m == null)
            {
                m = new PhysicsMaterial("Ping pong ball bounce");
                AssetDatabase.CreateAsset(m, path);
            }
            m.bounciness = 0.88f; // bounces higher than the basketball
            m.dynamicFriction = 0.3f;
            m.staticFriction = 0.35f;
            m.bounceCombine = PhysicsMaterialCombine.Maximum;
            m.frictionCombine = PhysicsMaterialCombine.Average;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Mirror only spawns prefabs it knows about (needed when someone drops the ball).</summary>
        public static void RegisterWithNetworkManager()
        {
            ItemData item = CreateItemAndPrefab();
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                Debug.LogWarning("[PingPongBall] No NetworkManager in the open scene; open a game scene and run this again so dropping it works.");
                return;
            }
            if (manager.spawnPrefabs.Contains(item.worldPrefab)) return;
            Undo.RecordObject(manager, "Register Ping Pong Ball");
            manager.spawnPrefabs.Add(item.worldPrefab);
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Debug.Log("[PingPongBall] Registered with the NetworkManager. Save the scene (Cmd/Ctrl+S).");
        }

        /// <summary>
        /// Menu: builds the ball model prefab (off-white sphere, a thin seam ring and a dark inverted-hull outline), pivot at
        /// the bottom, and selects it. Overwrites the old model.
        /// </summary>
        [MenuItem(Menu + "Create Model", priority = 20)]
        public static GameObject CreateModel()
        {
            EnsureFolder("Assets/Prefabs/Items/Models");
            EnsureFolder(MaterialsFolder);

            // root at the bottom of the ball, so it sits on whatever it's placed on
            var root = new GameObject("Ping Pong Ball");

            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Ball";
            ball.transform.SetParent(root.transform, false);
            ball.transform.localPosition = new Vector3(0f, Diameter * 0.5f, 0f);
            ball.transform.localScale = Vector3.one * Diameter;
            ball.GetComponent<Renderer>().sharedMaterial = GetMaterial("PingPongBall_Plastic", Plastic, 0.35f);

            // the seam where the two halves are joined: a paper-thin ring just proud of the surface
            GameObject seam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            seam.name = "Seam";
            seam.transform.SetParent(ball.transform, false);
            seam.transform.localScale = new Vector3(1.006f, 0.004f, 1.006f); // relative to the ball: ~0.3 mm thick
            Object.DestroyImmediate(seam.GetComponent<Collider>());
            Renderer seamRenderer = seam.GetComponent<Renderer>();
            seamRenderer.sharedMaterial = GetMaterial("PingPongBall_Seam", Seam, 0.2f);
            seamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // a thin dark outline so it stands out against tables and floors: a slightly bigger shell
            // that only draws its inside faces (the classic "inverted hull" outline)
            GameObject outline = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            outline.name = "Outline";
            outline.transform.SetParent(ball.transform, false);
            outline.transform.localScale = Vector3.one * OutlineScale;
            Object.DestroyImmediate(outline.GetComponent<Collider>());
            Renderer outlineRenderer = outline.GetComponent<Renderer>();
            outlineRenderer.sharedMaterial = GetOutlineMaterial();
            outlineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ModelPath);
            Object.DestroyImmediate(root);
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log($"[PingPongBall] Created the model at {ModelPath} ({Diameter * 1000f:0} mm). Drag it into a scene to look at it.");
            return prefab;
        }

        /// <summary>Loads (or makes) the dark unlit outline material that only draws back faces, so it shows as a rim around the ball.</summary>
        private static Material GetOutlineMaterial()
        {
            string path = $"{MaterialsFolder}/PingPongBall_Outline.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", OutlineColor);
            m.SetColor("_Color", OutlineColor);
            m.SetFloat("_Cull", 1f); // 1 = cull front faces: only the inside of the shell draws, peeking out as a rim
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Loads (or makes) a plain non-metal material and re-applies its color and smoothness every time.</summary>
        private static Material GetMaterial(string name, Color color, float smoothness)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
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
