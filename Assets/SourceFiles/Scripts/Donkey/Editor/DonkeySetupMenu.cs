using System.Collections.Generic;
using DonkaPhiPisa.Networking;
using kcp2k;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Donkey.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Donkey.
    /// Open the game scene to set up (FratHouse_Tutorial or Forest1) first, and don't be in Play mode. Safe to run more than once.
    /// Model: "Donkey" by Quaternius (CC0, poly.pizza), in Models/Donkey/Donkey.glb.
    /// </summary>
    public static class DonkeySetupMenu
    {
        private const string ModelPath = "Assets/SourceFiles/Models/Donkey/Donkey.glb";
        private const string PrefabPath = "Assets/Prefabs/Donkey/RidableDonkey.prefab";
        private const string Menu = "Tools/Donka Phi Pisa/Donkey/";
        private const string TestScenePath = "Assets/Scenes/Test/DonkeyTest.unity";
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";

        private const float TargetLength = 2.0f; // nose to tail, metres

        [MenuItem(Menu + "Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            if (CreatePrefab() != null) AddDonkeysToScene();
        }

        [MenuItem(Menu + "1. Create Donkey Prefab + Register With NetworkManager", priority = 20)]
        public static GameObject CreatePrefab()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Donkey] Leave Play mode first.");
                return null;
            }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[Donkey] Couldn't load {ModelPath} as a model. Is the glTFast package installed?");
                return null;
            }

            GameObject root = new GameObject("RidableDonkey");
            try
            {
                // the model, turned to face +Z, scaled to ~2 m long, standing on the ground at the root
                GameObject visual = PrefabUtility.InstantiatePrefab(model, root.transform) as GameObject;
                if (visual == null) visual = Object.Instantiate(model, root.transform);
                visual.name = "Model";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;

                Bounds b = WorldBounds(visual);
                float yaw = b.size.x > b.size.z ? 90f : 0f;
                visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                b = WorldBounds(visual);
                Transform head = FindChild(visual.transform, "head");
                if (head != null && head.position.z < b.center.z) yaw += 180f; // head should point forward (+Z)
                visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

                b = WorldBounds(visual);
                float scale = TargetLength / Mathf.Max(0.001f, b.size.z);
                visual.transform.localScale = Vector3.one * scale;
                b = WorldBounds(visual);
                visual.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
                b = WorldBounds(visual);

                // the animations play from code (Idle / Walk / Gallop / Eating)
                Animation animation = visual.GetComponentInChildren<Animation>();
                if (animation != null) animation.playAutomatically = false;
                else Debug.LogWarning("[Donkey] The model has no Animation component; it won't animate. " +
                                      "Check the .glb's import settings: Animation Method should be Legacy.");

                // body for moving and bumping into things (upright capsule around the middle)
                CharacterController controller = root.AddComponent<CharacterController>();
                float height = Mathf.Clamp(b.size.y * 0.85f, 1f, 2f);
                controller.height = height;
                controller.radius = Mathf.Clamp(b.size.x * 0.5f, 0.3f, 0.6f);
                controller.center = new Vector3(0f, height / 2f + controller.skinWidth, 0f);
                controller.stepOffset = 0.4f;
                controller.slopeLimit = 45f;

                // a trigger covering the whole donkey so "look at it and press E" works from nose to tail
                GameObject volume = new GameObject("Interact Volume");
                volume.transform.SetParent(root.transform, false);
                BoxCollider box = volume.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = b.center;
                box.size = b.size;

                // where the rider sits
                GameObject seat = new GameObject("Seat");
                seat.transform.SetParent(root.transform, false);
                seat.transform.localPosition = new Vector3(0f, b.size.y * 0.62f, -b.size.z * 0.05f);

                // networking: the rider's computer steers (authority is handed over on mount)
                RidableDonkey donkey = root.AddComponent<RidableDonkey>(); // also adds NetworkIdentity
                donkey.seat = seat.transform;
                NetworkTransformReliable sync = root.AddComponent<NetworkTransformReliable>();
                sync.target = root.transform;
                sync.syncDirection = SyncDirection.ClientToServer;
                sync.syncScale = false;

                EnsureFolder(System.IO.Path.GetDirectoryName(PrefabPath).Replace('\\', '/'));
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);

                // Mirror needs to know the prefab to create it on every computer
                NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
                if (manager != null && prefab != null && !manager.spawnPrefabs.Contains(prefab))
                {
                    Undo.RecordObject(manager, "Register Donkey");
                    manager.spawnPrefabs.Add(prefab);
                    EditorUtility.SetDirty(manager);
                    EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
                }

                Debug.Log($"[Donkey] Made {PrefabPath} ({b.size.z:0.0} m long, {b.size.y:0.0} m tall).");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [MenuItem(Menu + "2. Add Donkeys To Open Scene", priority = 21)]
        public static void AddDonkeysToScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Donkey] Leave Play mode first."); return; }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[Donkey] Make the prefab first (step 1)."); return; }
            if (Object.FindFirstObjectByType<RidableDonkey>() != null)
            {
                Debug.Log("[Donkey] The scene already has donkeys; skipping. Drag more in from " + PrefabPath + ".");
                return;
            }

            // a few, spread out a short walk from where players spawn
            NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
            Vector3 origin = start != null ? start.transform.position : Vector3.zero;
            Vector3 forward = start != null ? Vector3.ProjectOnPlane(start.transform.forward, Vector3.up).normalized : Vector3.forward;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            Vector3[] spots = { forward * 8f + right * 3f, forward * 9f - right * 2f, forward * 12f + right * 6f };
            GameObject parent = new GameObject("Donkeys");
            Undo.RegisterCreatedObjectUndo(parent, "Add Donkeys");
            foreach (Vector3 offset in spots)
            {
                Vector3 position = origin + offset;
                if (Physics.Raycast(position + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
                    position = hit.point;
                GameObject donkey = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.scene);
                donkey.transform.SetParent(parent.transform, true);
                donkey.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            }

            EditorSceneManager.MarkSceneDirty(parent.scene);
            Selection.activeGameObject = parent;
            Debug.Log("[Donkey] Added 3 donkeys near the spawn. Move them where you like, then save the scene (Ctrl+S).");
        }

        /// <summary>
        /// Builds Scenes/Test/DonkeyTest: a flat field with a ramp and some boxes, a NetworkManager set up like the
        /// open scene's (same player and spawnable prefabs), two spawn points and three donkeys. Doesn't touch any
        /// other scene. Press Play, Host, and ride.
        /// </summary>
        [MenuItem(Menu + "3. Create Donkey Test Scene", priority = 40)]
        public static void CreateTestScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Donkey] Leave Play mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            GameObject donkeyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (donkeyPrefab == null) donkeyPrefab = CreatePrefab();
            if (donkeyPrefab == null) return;

            // copy the network setup from the scene that's open now (forest or frat house), before switching
            NetworkManager source = Object.FindFirstObjectByType<NetworkManager>();
            GameObject playerPrefab = source != null && source.playerPrefab != null
                ? source.playerPrefab
                : AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var spawnables = new List<GameObject>();
            if (source != null) spawnables.AddRange(source.spawnPrefabs);
            if (!spawnables.Contains(donkeyPrefab)) spawnables.Add(donkeyPrefab);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // light and ground
            GameObject sun = new GameObject("Directional Light");
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(15f, 1f, 15f); // 150 x 150 m

            // something to ride over and into
            GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "Ramp";
            ramp.transform.position = new Vector3(0f, 0.9f, 25f);
            ramp.transform.rotation = Quaternion.Euler(-12f, 0f, 0f);
            ramp.transform.localScale = new Vector3(6f, 0.4f, 10f);
            for (int i = 0; i < 4; i++)
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = "Box " + (i + 1);
                box.transform.position = new Vector3(-12f + i * 3.5f, 0.75f, 14f + (i % 2) * 4f);
                box.transform.localScale = Vector3.one * 1.5f;
            }

            // networking: same player and prefabs as the real scene, the scaled-up Host / Client board
            GameObject managerObject = new GameObject("NetworkManager");
            KcpTransport transport = managerObject.AddComponent<KcpTransport>();
            NetworkManager manager = managerObject.AddComponent<NetworkManager>();
            manager.transport = transport;
            manager.playerPrefab = playerPrefab;
            manager.spawnPrefabs = spawnables;
            manager.playerSpawnMethod = PlayerSpawnMethod.RoundRobin;
            managerObject.AddComponent<BigNetworkManagerHUD>();

            for (int i = 0; i < 2; i++)
            {
                GameObject spawn = new GameObject("Player Spawn " + (i + 1));
                spawn.transform.position = new Vector3(-2f + i * 4f, 0f, 0f);
                spawn.AddComponent<NetworkStartPosition>();
            }

            // three donkeys a few steps ahead
            Vector3[] spots = { new Vector3(-4f, 0f, 7f), new Vector3(1f, 0f, 9f), new Vector3(6f, 0f, 7f) };
            foreach (Vector3 spot in spots)
            {
                GameObject donkey = (GameObject)PrefabUtility.InstantiatePrefab(donkeyPrefab, scene);
                donkey.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, Random.Range(150f, 210f), 0f));
            }

            EnsureFolder(System.IO.Path.GetDirectoryName(TestScenePath).Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, TestScenePath);
            Debug.Log($"[Donkey] Made {TestScenePath}. Press Play, click Host, walk up to a donkey and press E.");
        }

        // ------------------------------------------------------------------

        private static Bounds WorldBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static Transform FindChild(Transform root, string part)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.ToLowerInvariant().Contains(part) && !t.name.ToLowerInvariant().Contains("headlow")) return t;
            return null;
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
