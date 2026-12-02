using DonkaPhiPisa.CameraEffects;
using DonkaPhiPisa.Inventory;
using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Consumables.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Consumables.
    /// Makes a placeholder "Fermented Donkey Juice" (red cup), adds the drinking + drunk components to the player,
    /// and drops a few cups in the scene. Safe to run more than once: skips anything that already exists.
    /// </summary>
    public static class ConsumableSetupMenu
    {
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string DropPrefabsFolder = "Assets/Prefabs/Items";
        private const string Menu = "Tools/Donka Phi Pisa/Consumables/";

        private const string ItemId = "fermented_donkey_juice";
        private const string ItemName = "Fermented Donkey Juice";
        private static readonly Color CupColor = new Color(0.85f, 0.1f, 0.12f); // red party cup

        [MenuItem(Menu + "Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            CreateItemAndPrefab();
            AddComponentsToPlayerPrefab();
            RegisterWithNetworkManager();
            AddCupsToScene();
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// Makes the Fermented Donkey Juice item asset and its dropped-cup prefab if they don't exist yet, and returns the item.
        /// The other steps call this too, so they always have it.
        /// </summary>
        [MenuItem(Menu + "1. Create Fermented Donkey Juice Item + Prefab", priority = 20)]
        public static ItemData CreateItemAndPrefab()
        {
            EnsureFolder(ItemsFolder);
            string assetPath = $"{ItemsFolder}/{ItemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = ItemId;
                item.displayName = ItemName;
                item.maxStack = 1; // one cup per slot, no stacking
                item.description = "Mystery punch from the frat house. Nobody knows what's in it.";
                item.consumable = true;
                item.consumeVerb = "Chug";
                item.consumeTime = 1.2f;
                item.intoxication = 0.4f;
                item.effectDuration = 50f; // + ~10 s fade = about 1:00 total
                item.consumeMessage = "";
                AssetDatabase.CreateAsset(item, assetPath);
            }

            if (item.worldPrefab == null)
            {
                item.worldPrefab = BuildPrefab(item);
                EditorUtility.SetDirty(item);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Consumables] {ItemName} ready: {assetPath}");
            return item;
        }

        /// <summary>
        /// Adds DrunkEffects and PlayerConsumer to Robot and DrunkCameraSway to PlayerFollowCamera in the PlayerRobot prefab.
        /// Stops with an error if the inventory isn't set up on the player yet.
        /// </summary>
        [MenuItem(Menu + "2. Add Drinking + Drunk Effects To PlayerRobot Prefab", priority = 21)]
        public static void AddComponentsToPlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null)
            {
                Debug.LogError($"[Consumables] Couldn't open {PlayerPrefabPath}");
                return;
            }

            try
            {
                FirstPersonController controller = root.GetComponentInChildren<FirstPersonController>(true);
                if (controller == null)
                {
                    Debug.LogError("[Consumables] No FirstPersonController in PlayerRobot prefab.");
                    return;
                }

                bool changed = false;
                GameObject robot = controller.gameObject;
                if (robot.GetComponent<PlayerInventory>() == null)
                {
                    Debug.LogError("[Consumables] Robot has no PlayerInventory. Run Tools > Donka Phi Pisa > Inventory > Set Up Everything first.");
                    return;
                }
                if (robot.GetComponent<DrunkEffects>() == null) { robot.AddComponent<DrunkEffects>(); changed = true; }
                if (robot.GetComponent<PlayerConsumer>() == null) { robot.AddComponent<PlayerConsumer>(); changed = true; }

                CinemachineCamera followCam = root.GetComponentInChildren<CinemachineCamera>(true);
                if (followCam == null)
                    Debug.LogWarning("[Consumables] No CinemachineCamera (PlayerFollowCamera) found; camera sway not added.");
                else if (followCam.GetComponent<DrunkCameraSway>() == null)
                {
                    followCam.gameObject.AddComponent<DrunkCameraSway>();
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                    Debug.Log("[Consumables] Added DrunkEffects + PlayerConsumer to Robot and DrunkCameraSway to PlayerFollowCamera.");
                }
                else Debug.Log("[Consumables] PlayerRobot prefab already has the consumable components.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Adds the dropped-cup prefab to the open scene's NetworkManager spawn list so Mirror can spawn it. Needs a NetworkManager in the scene.</summary>
        [MenuItem(Menu + "3. Register Prefab With NetworkManager (open scene)", priority = 22)]
        public static void RegisterWithNetworkManager()
        {
            ItemData item = CreateItemAndPrefab();
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                Debug.LogWarning("[Consumables] No NetworkManager in the open scene. Open FratHouse_Tutorial (it holds the game's NetworkManager) and run this again, then run Title Screen > Set Up Networking.");
                return;
            }
            if (manager.spawnPrefabs.Contains(item.worldPrefab))
            {
                Debug.Log("[Consumables] Already registered with the NetworkManager.");
                return;
            }

            Undo.RecordObject(manager, "Register Fermented Donkey Juice");
            manager.spawnPrefabs.Add(item.worldPrefab);
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Debug.Log("[Consumables] Registered with the NetworkManager. Save the scene (Ctrl/Cmd+S).");
        }

        /// <summary>
        /// Puts a row of 3 cups on the ground about 5 m in front of SpawnPoint_1 (or the Scene view's centre), under a
        /// "Consumables" object. Skips it if that object already has cups.
        /// </summary>
        [MenuItem(Menu + "4. Add 3 Cups To Open Scene", priority = 23)]
        public static void AddCupsToScene()
        {
            ItemData item = CreateItemAndPrefab();

            Vector3 origin = Vector3.zero, forward = Vector3.forward, right = Vector3.right;
            GameObject spawn = GameObject.Find("SpawnPoint_1");
            if (spawn != null)
            {
                origin = spawn.transform.position;
                forward = Flatten(spawn.transform.forward);
                right = Flatten(spawn.transform.right);
            }
            else if (SceneView.lastActiveSceneView != null) origin = SceneView.lastActiveSceneView.pivot;

            GameObject parent = GameObject.Find("Consumables");
            if (parent != null && parent.transform.childCount > 0)
            {
                Debug.Log("[Consumables] Scene already has cups under 'Consumables'; skipping. Delete them to re-create.");
                return;
            }
            if (parent == null)
            {
                parent = new GameObject("Consumables");
                Undo.RegisterCreatedObjectUndo(parent, "Create Consumables");
            }

            // a little row of cups a bit further out than the inventory test items
            Vector3 center = origin + forward * 5f;
            for (int i = -1; i <= 1; i++)
            {
                GameObject cup = (GameObject)PrefabUtility.InstantiatePrefab(item.worldPrefab, parent.scene);
                cup.name = $"{ItemName} {i + 2}";
                cup.transform.SetParent(parent.transform, true);
                cup.transform.position = SnapToGround(center + right * (i * 0.6f));
                Undo.RegisterCreatedObjectUndo(cup, "Create Cup");
            }

            EditorSceneManager.MarkSceneDirty(parent.scene);
            Selection.activeGameObject = parent;
            Debug.Log("[Consumables] Added 3 cups under 'Consumables'. Save the scene (Ctrl/Cmd+S) so Mirror assigns scene IDs.");
        }

        // ------------------------------------------------------------------

        /// <summary>Placeholder red party cup: empty root (NetworkIdentity + WorldItem) with a "Model" child.</summary>
        private static GameObject BuildPrefab(ItemData item)
        {
            EnsureFolder(DropPrefabsFolder);
            string path = $"{DropPrefabsFolder}/{ItemName}_Dropped.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;

            GameObject root = new GameObject(ItemName);
            GameObject model = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            model.name = "Model (placeholder)";
            model.transform.SetParent(root.transform, false);
            model.transform.localScale = new Vector3(0.09f, 0.06f, 0.09f); // ~9 cm wide, 12 cm tall
            model.transform.localPosition = new Vector3(0f, 0.06f, 0f);    // root sits at the cup's base

            Material mat = GetOrCreateMaterial();
            if (mat != null) model.GetComponent<Renderer>().sharedMaterial = mat;

            WorldItem worldItem = root.AddComponent<WorldItem>(); // also adds NetworkIdentity
            worldItem.item = item;
            worldItem.amount = 1;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>The cup's red, slightly glowing URP material, made the first time. Null if the URP Lit shader isn't found.</summary>
        private static Material GetOrCreateMaterial()
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{ItemName}_Mat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            mat = new Material(shader);
            mat.SetColor("_BaseColor", CupColor);
            mat.SetFloat("_Smoothness", 0.7f);
            mat.EnableKeyword("_EMISSION"); // slight glow so it's findable in the dark, like the other items
            mat.SetColor("_EmissionColor", CupColor * 0.4f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Vector3 SnapToGround(Vector3 position)
        {
            if (Physics.Raycast(position + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.01f;
            return position;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        private static Vector3 Flatten(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 0.001f ? Vector3.forward : v.normalized;
        }
    }
}
