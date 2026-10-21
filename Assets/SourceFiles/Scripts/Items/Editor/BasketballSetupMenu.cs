using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Items.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > Basketball. A plain inventory item for now (pick up with E, drop with G),
    /// shown as a placeholder orange ball. No special behaviour yet; swap the "Model (placeholder)" child for the
    /// real model later. Safe to run more than once.
    /// </summary>
    public static class BasketballSetupMenu
    {
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";
        private const string ItemName = "Basketball";
        private const string Menu = "Tools/Donka Phi Pisa/Items/Basketball/";
        private const float Diameter = 0.24f; // a real basketball is about 24 cm across
        private static readonly Color Orange = new Color(0.93f, 0.42f, 0.08f);

        [MenuItem(Menu + "Set Up Basketball", priority = 0)]
        public static void SetUp()
        {
            CreateItemAndPrefab();
            RegisterWithNetworkManager();
        }

        [MenuItem(Menu + "Add Basketball To Open Scene", priority = 20)]
        public static void AddToScene()
        {
            ItemData item = CreateItemAndPrefab();
            RegisterWithNetworkManager();

            Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
            if (start != null) pos = start.transform.position + start.transform.forward * 2f;
            if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore))
                pos = hit.point;

            var ball = (GameObject)PrefabUtility.InstantiatePrefab(item.worldPrefab, EditorSceneManager.GetActiveScene());
            ball.transform.position = pos;
            Undo.RegisterCreatedObjectUndo(ball, "Add Basketball");
            EditorSceneManager.MarkSceneDirty(ball.scene);
            Selection.activeGameObject = ball;
            Debug.Log("[Basketball] Added to the open scene. Save the scene (Cmd/Ctrl+S).");
        }

        /// <summary>Creates (or finds) the Basketball item and its world prefab.</summary>
        public static ItemData CreateItemAndPrefab()
        {
            EnsureFolder(ItemsFolder);
            string assetPath = $"{ItemsFolder}/{ItemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = "basketball";
                item.displayName = ItemName;
                item.maxStack = 1;
                item.description = "A basketball. Doesn't do anything yet.";
                AssetDatabase.CreateAsset(item, assetPath);
            }
            if (item.worldPrefab == null)
            {
                item.worldPrefab = BuildPrefab(item);
                EditorUtility.SetDirty(item);
            }
            AssetDatabase.SaveAssets();
            return item;
        }

        private static GameObject BuildPrefab(ItemData item)
        {
            EnsureFolder(PrefabFolder);
            string path = $"{PrefabFolder}/{ItemName}_Dropped.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            // root sits at the bottom of the ball, so it rests on whatever it's placed on
            var root = new GameObject(ItemName);
            GameObject model = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            model.name = "Model (placeholder)";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = new Vector3(0f, Diameter * 0.5f, 0f);
            model.transform.localScale = Vector3.one * Diameter;
            Material mat = GetOrCreateMaterial();
            if (mat != null) model.GetComponent<Renderer>().sharedMaterial = mat;

            WorldItem worldItem = root.AddComponent<WorldItem>(); // also adds NetworkIdentity
            worldItem.item = item;
            worldItem.amount = 1;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            Debug.Log($"[Basketball] Created {path}.");
            return prefab;
        }

        /// <summary>Mirror only spawns prefabs it knows about (needed when someone drops the ball).</summary>
        public static void RegisterWithNetworkManager()
        {
            ItemData item = CreateItemAndPrefab();
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                Debug.LogWarning("[Basketball] No NetworkManager in the open scene; open a game scene and run this again so dropping it works.");
                return;
            }
            if (manager.spawnPrefabs.Contains(item.worldPrefab)) return;
            Undo.RecordObject(manager, "Register Basketball");
            manager.spawnPrefabs.Add(item.worldPrefab);
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Debug.Log("[Basketball] Registered with the NetworkManager. Save the scene (Cmd/Ctrl+S).");
        }

        private static Material GetOrCreateMaterial()
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{ItemName}_Mat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            mat = new Material(shader);
            mat.SetColor("_BaseColor", Orange);
            mat.SetFloat("_Smoothness", 0.3f);
            mat.EnableKeyword("_EMISSION"); // slight glow so it's findable in the dark, like the other items
            mat.SetColor("_EmissionColor", Orange * 0.25f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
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
