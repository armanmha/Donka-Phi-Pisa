using DonkaPhiPisa.FratHouse;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Items.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > Basement Key.
    ///   Set Up Basement Key                      the Basement Key item (pick up with E) and its world prefab, registered with Mirror.
    ///   Add Basement Key To Open Frat House      hides the key on the floor behind the upstairs bar (always the same spot),
    ///                                            locks the stairwell (basement) door with a KeyLock, and refreshes the
    ///                                            tutorial objectives ("Find the hidden basement key on the second floor",
    ///                                            "Unlock the basement door"). No rebuild needed.
    /// The frat house Rebuild does both too. Safe to run more than once.
    /// </summary>
    public static class BasementKeySetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Items/Basement Key/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";

        public const string ItemId = "basement_key";
        public const string ItemName = "Basement Key";
        private static string DroppedPath => $"{PrefabFolder}/{ItemName}_Dropped.prefab";

        /// <summary>Where it hides, house-local: upstairs, on the floor in the bartender lane behind the bar counter.</summary>
        private static readonly Vector3 HidingSpot = new Vector3(0.9f, 3.2f, 8.4f);

        /// <summary>Menu: makes the key item and prefab, and adds the prefab to the open scene's NetworkManager spawn list.</summary>
        [MenuItem(Menu + "Set Up Basement Key", priority = 0)]
        public static void SetUp()
        {
            ItemData item = CreateItemAndPrefab();
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                Debug.LogWarning("[Key] No NetworkManager in the open scene; open a game scene and run this again so dropping the key works.");
                return;
            }
            if (manager.spawnPrefabs.Contains(item.worldPrefab)) return;
            Undo.RecordObject(manager, "Register Basement Key");
            manager.spawnPrefabs.Add(item.worldPrefab);
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        }

        /// <summary>
        /// Menu: in the open frat house, hides the key behind the upstairs bar, moves the batteries to basement storage,
        /// puts a KeyLock on the stairwell door and refreshes the tutorial objectives.
        /// </summary>
        [MenuItem(Menu + "Add Basement Key To Open Frat House", priority = 1)]
        public static void AddToOpenFratHouse()
        {
            SetUp();
            Scene scene = SceneManager.GetActiveScene();
            GameObject house = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "FratHouse") house = root;
            if (house == null)
            {
                Debug.LogError("[Key] No \"FratHouse\" in the open scene. Open FratHouse_Tutorial first.");
                return;
            }
            Transform tutorial = house.transform.Find("Tutorial");
            if (tutorial == null) tutorial = house.transform;
            PlaceInFratHouse(tutorial);
            PlaceStorageBatteries(tutorial);

            int doors = 0;
            foreach (TutorialGate gate in house.GetComponentsInChildren<TutorialGate>(true))
                if (gate.name.StartsWith("Stairwell door")) { SetUpBasementDoor(gate); doors++; }
            if (doors == 0) Debug.LogWarning("[Key] Couldn't find the stairwell door (\"Stairwell door (tutorial gate)\").");

            DonkaPhiPisa.Objectives.EditorTools.ObjectivesSetupMenu.UseTutorialObjectives(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Key] The basement key is hidden behind the upstairs bar, the basement door now needs it, and the batteries " +
                      "are in the basement storage. Save the scene (Ctrl+S).");
        }

        /// <summary>Puts the key in its hiding spot under <paramref name="tutorial"/> (house-local coordinates). Replaces an older copy.</summary>
        public static void PlaceInFratHouse(Transform tutorial)
        {
            Transform old = tutorial.Find("Basement key (behind the upstairs bar)");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DroppedPath);
            if (prefab == null) prefab = CreateItemAndPrefab().worldPrefab;
            var key = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tutorial.gameObject.scene);
            key.name = "Basement key (behind the upstairs bar)";
            key.transform.SetParent(tutorial, false);
            key.transform.localPosition = HidingSpot + Vector3.up * 0.005f;
            key.transform.localRotation = Quaternion.Euler(0f, 35f, 0f); // dropped, not neatly placed
        }

        private const string StorageBatteriesName = "Batteries (basement storage)";
        /// <summary>On top of a stack of boxes in the back corner of the basement storage room (house-local).</summary>
        private static readonly Vector3 StorageBatteriesSpot = new Vector3(5.1f, -3.2f + 1.2f, 16.6f);

        /// <summary>
        /// Puts a pack of 2 batteries in the dark basement storage room, and removes any other batteries lying around
        /// the house (the old foyer table ones), so "Find the batteries in storage" is the way to get them.
        /// </summary>
        public static void PlaceStorageBatteries(Transform tutorial)
        {
            Transform house = tutorial.root;
            foreach (WorldItem w in house.GetComponentsInChildren<WorldItem>(true))
                if (w != null && w.item != null && w.item.itemId == "battery") Undo.DestroyObjectImmediate(w.gameObject);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Battery_Dropped.prefab");
            if (prefab == null) { Debug.LogWarning("[Key] No Battery_Dropped prefab (run the Inventory setup), so no batteries in storage."); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tutorial.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(go, "Storage batteries");
            go.name = StorageBatteriesName;
            go.transform.SetParent(tutorial, false);
            go.transform.localPosition = StorageBatteriesSpot;
            go.transform.localRotation = Quaternion.Euler(0f, 20f, 0f);
            if (go.TryGetComponent(out WorldItem worldItem)) worldItem.amount = 2;

            // sit it on the box whatever its pivot is
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            go.transform.position += Vector3.up * (tutorial.TransformPoint(StorageBatteriesSpot).y - b.min.y + 0.005f);
        }

        /// <summary>The stairwell door: locked until someone carrying the key uses it (KeyLock), then open for everyone.</summary>
        public static void SetUpBasementDoor(TutorialGate gate)
        {
            Undo.RecordObject(gate, "Basement key door");
            gate.requiredObjective = "";
            gate.lockedMessage = "Locked. You need the basement key.";
            EditorUtility.SetDirty(gate);

            if (gate.GetComponent<NetworkIdentity>() == null) Undo.AddComponent<NetworkIdentity>(gate.gameObject);
            KeyLock keyLock = gate.GetComponent<KeyLock>();
            if (keyLock == null) keyLock = Undo.AddComponent<KeyLock>(gate.gameObject);
            keyLock.keyItemId = ItemId;
            keyLock.doorId = "basement";
            EditorUtility.SetDirty(keyLock);
        }

        // ---------------- item + prefab ----------------

        /// <summary>
        /// Makes (or updates) the Basement Key item asset and its dropped prefab, with drop physics, and returns the item.
        /// Also called by the frat house Rebuild.
        /// </summary>
        public static ItemData CreateItemAndPrefab()
        {
            EnsureFolder(ItemsFolder);
            EnsureFolder(PrefabFolder);
            string assetPath = $"{ItemsFolder}/{ItemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = ItemId;
                item.displayName = ItemName;
                item.maxStack = 1;
                item.description = "An old brass key on a ring. Opens the basement.";
                AssetDatabase.CreateAsset(item, assetPath);
            }
            if (Mathf.Approximately(item.weight, 0.5f)) item.weight = 0.05f;
            if (item.worldPrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(DroppedPath) == null)
                item.worldPrefab = BuildPrefab(item);
            EditorUtility.SetDirty(item);

            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(DroppedPath, null); // G drops it like other items
            AssetDatabase.SaveAssets();
            return item;
        }

        /// <summary>A brass key lying flat: a ring, a shaft and a few teeth. Pivot at the bottom.</summary>
        private static GameObject BuildPrefab(ItemData item)
        {
            Material brass = GetMaterial("Key_Brass", new Color(0.8f, 0.62f, 0.25f), 0.75f, 0.9f);
            Material dark = GetMaterial("Key_Dark", new Color(0.08f, 0.07f, 0.06f), 0.2f, 0f);

            var root = new GameObject(ItemName);
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            const float t = 0.008f; // thickness
            Prim(model, PrimitiveType.Cylinder, "Ring", new Vector3(0f, t * 0.5f, -0.05f), new Vector3(0.05f, t * 0.5f, 0.05f), brass);
            Prim(model, PrimitiveType.Cylinder, "Ring hole", new Vector3(0f, t * 0.5f, -0.05f), new Vector3(0.026f, t * 0.52f, 0.026f), dark);
            Prim(model, PrimitiveType.Cube, "Shaft", new Vector3(0f, t * 0.5f, 0.02f), new Vector3(0.012f, t, 0.1f), brass);
            Prim(model, PrimitiveType.Cube, "Tooth", new Vector3(0.012f, t * 0.5f, 0.06f), new Vector3(0.016f, t, 0.012f), brass);
            Prim(model, PrimitiveType.Cube, "Tooth", new Vector3(0.01f, t * 0.5f, 0.04f), new Vector3(0.012f, t, 0.01f), brass);

            BoxCollider solid = root.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, t * 0.5f, -0.005f);
            solid.size = new Vector3(0.05f, t, 0.15f);

            SphereCollider grab = root.AddComponent<SphereCollider>(); // tiny item: a bigger zone to aim E at
            grab.isTrigger = true;
            grab.center = new Vector3(0f, 0.02f, 0f);
            grab.radius = 0.14f;

            WorldItem worldItem = root.AddComponent<WorldItem>(); // also adds NetworkIdentity
            worldItem.item = item;
            worldItem.amount = 1;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, DroppedPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>A primitive model part with its collider removed (the prefab root has the colliders).</summary>
        private static void Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>Loads (or makes) a key material and re-applies its color, smoothness and metallic every time.</summary>
        private static Material GetMaterial(string name, Color color, float smoothness, float metallic)
        {
            EnsureFolder(MaterialsFolder);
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
            m.SetFloat("_Metallic", metallic); // shiny brass: catches the flashlight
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
