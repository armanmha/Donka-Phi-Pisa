using DonkaPhiPisa.Health;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Revive.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Revive.
    /// Open the game scene to set up (FratHouse_Tutorial or Forest1) first. Safe to run more than once.
    /// </summary>
    public static class ReviveSetupMenu
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string ReviveFolder = "Assets/Prefabs/Revive";
        private const string PaddlePrefabPath = ReviveFolder + "/RevivePaddle.prefab";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Revive";
        private const string PaddleTexturePath = "Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png";
        private const string Menu = "Tools/Donka Phi Pisa/Revive/";

        // the paddle image is 800 x 284 px; the 3D paddle keeps that shape at 80 cm long
        private const float PaddleLength = 0.8f;
        private const float PaddleHeight = PaddleLength * 284f / 800f;

        [MenuItem(Menu + "Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            CreatePaddlePrefab();
            AddRevivePoint();
        }

        /// <summary>
        /// Builds the paddle prefab if it's missing, sets it as what PlayerRobot drops on death (and turns off auto-respawn),
        /// then registers it with the open scene's NetworkManager so the server can spawn it.
        /// </summary>
        [MenuItem(Menu + "1. Create Paddle Prefab + Hook Up Player and NetworkManager", priority = 20)]
        public static void CreatePaddlePrefab()
        {
            RevivePaddle paddle = GetOrBuildPaddlePrefab();
            if (paddle == null) return;

            // 1) PlayerHealth needs to know what to drop
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null)
            {
                Debug.LogError($"[Revive] Couldn't open {PlayerPrefabPath}");
                return;
            }
            try
            {
                PlayerHealth health = root.GetComponentInChildren<PlayerHealth>(true);
                if (health == null)
                {
                    Debug.LogError("[Revive] PlayerRobot has no PlayerHealth. Run Tools > Donka Phi Pisa > Health first.");
                    return;
                }
                if (health.revivePaddlePrefab != paddle || health.autoRespawn)
                {
                    health.revivePaddlePrefab = paddle;
                    health.autoRespawn = false;
                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            // 2) Mirror only lets the server spawn prefabs that are in this list,
            //    because every client needs to know the prefab to build its own copy
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                Debug.LogWarning("[Revive] Paddle prefab ready, but no NetworkManager in the open scene. " +
                                 "Open FratHouse_Tutorial (it holds the game's NetworkManager) and run this again to register it, " +
                                 "then run Title Screen > Set Up Networking.");
                return;
            }
            if (!manager.spawnPrefabs.Contains(paddle.gameObject))
            {
                Undo.RecordObject(manager, "Register Revive Paddle");
                manager.spawnPrefabs.Add(paddle.gameObject);
                EditorUtility.SetDirty(manager);
                EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            }

            Debug.Log($"[Revive] Paddle prefab ready at {PaddlePrefabPath}, set on PlayerRobot's PlayerHealth " +
                      "and registered with the NetworkManager. Save the scene (Ctrl+S).");
        }

        /// <summary>
        /// Drops a glowing green Revive Point on the ground a few metres from the player spawn (or the scene view).
        /// Does nothing if the scene already has one.
        /// </summary>
        [MenuItem(Menu + "2. Add Revive Point To Open Scene", priority = 21)]
        public static void AddRevivePoint()
        {
            if (Object.FindFirstObjectByType<RevivePoint>() != null)
            {
                Debug.Log("[Revive] The scene already has a RevivePoint; skipping. Duplicate it to add more.");
                return;
            }

            // a few metres from where players start, so it's easy to test
            Vector3 position = Vector3.zero;
            NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
            GameObject spawn = start != null ? start.gameObject : GameObject.Find("SpawnPoint_1");
            if (spawn != null)
            {
                Vector3 left = -spawn.transform.right;
                left.y = 0f;
                position = spawn.transform.position + left.normalized * 5f;
            }
            else if (SceneView.lastActiveSceneView != null)
            {
                position = SceneView.lastActiveSceneView.pivot;
            }
            if (Physics.Raycast(position + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                position = hit.point;

            GameObject point = new GameObject("Revive Point");
            point.transform.position = position;

            // the zone: carry a paddle within 2 m of the centre
            point.AddComponent<RevivePoint>().radius = 2f;

            // a glowing circle on the ground so it's findable in the dark forest
            GameObject circle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            circle.name = "Circle";
            Object.DestroyImmediate(circle.GetComponent<Collider>());
            circle.transform.SetParent(point.transform, false);
            circle.transform.localScale = new Vector3(3.4f, 0.02f, 3.4f); // matches where the 2 m zone meets the floor
            circle.transform.localPosition = Vector3.up * 0.02f;
            Material mat = GetOrCreateGlowMaterial("RevivePoint_Mat", new Color(0.25f, 0.9f, 0.45f));
            if (mat != null) circle.GetComponent<Renderer>().sharedMaterial = mat;

            GameObject lightObject = new GameObject("Light");
            lightObject.transform.SetParent(point.transform, false);
            lightObject.transform.localPosition = Vector3.up * 1.5f;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.35f, 1f, 0.5f);
            light.range = 6f;
            light.intensity = 2f;

            Undo.RegisterCreatedObjectUndo(point, "Create Revive Point");
            EditorSceneManager.MarkSceneDirty(point.scene);
            Selection.activeGameObject = point;
            Debug.Log("[Revive] Added 'Revive Point'. Move it where you like, then save the scene (Ctrl+S).");
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// Prefab = root (NetworkIdentity + RevivePaddle + trigger BoxCollider) with a "Model" child:
        /// the paddle picture on a front and back quad, built lying along X with the blade at +X.
        /// A small warm light makes it findable in the dark.
        /// </summary>
        private static RevivePaddle GetOrBuildPaddlePrefab()
        {
            RevivePaddle existing = AssetDatabase.LoadAssetAtPath<RevivePaddle>(PaddlePrefabPath);
            if (existing != null) return existing;

            EnsureFolder(ReviveFolder);

            GameObject root = new GameObject("RevivePaddle");
            root.AddComponent<RevivePaddle>(); // also adds NetworkIdentity

            // trigger: the E look-ray still hits it, but nobody bumps into it
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(PaddleLength, PaddleHeight, 0.12f);

            GameObject model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);

            Material paddleMat = GetOrCreatePaddleMaterial();
            CreateFace(model.transform, "Front", Quaternion.identity, paddleMat);
            CreateFace(model.transform, "Back", Quaternion.Euler(0f, 180f, 0f), paddleMat);

            GameObject lightObject = new GameObject("Glow");
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 0f, -0.3f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.3f);
            light.range = 2.5f;
            light.intensity = 1.5f;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PaddlePrefabPath);
            Object.DestroyImmediate(root);
            return prefab != null ? prefab.GetComponent<RevivePaddle>() : null;
        }

        /// <summary>One side of the paddle: a collider-free quad the size of the paddle picture, nudged off the middle.</summary>
        private static void CreateFace(Transform parent, string name, Quaternion rotation, Material mat)
        {
            GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            face.name = name;
            Object.DestroyImmediate(face.GetComponent<Collider>());
            face.transform.SetParent(parent, false);
            face.transform.localRotation = rotation;
            face.transform.localPosition = rotation * new Vector3(0f, 0f, -0.006f); // tiny gap so the faces don't flicker
            face.transform.localScale = new Vector3(PaddleLength, PaddleHeight, 1f);
            if (mat != null) face.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>URP Lit using the HUD paddle picture, with the transparent background cut away.</summary>
        private static Material GetOrCreatePaddleMaterial()
        {
            EnsureFolder(MaterialsFolder);
            string path = MaterialsFolder + "/RevivePaddle_Mat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            mat = new Material(shader);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PaddleTexturePath);
            if (texture != null)
            {
                mat.SetTexture("_BaseMap", texture);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else
            {
                Debug.LogWarning($"[Revive] {PaddleTexturePath} not found; the paddle will be plain brown.");
                mat.SetColor("_BaseColor", new Color(0.6f, 0.4f, 0.22f));
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>A glowing (emissive) URP Lit material in the given colour, made once and reused after that.</summary>
        private static Material GetOrCreateGlowMaterial(string name, Color color)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 1.5f);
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
