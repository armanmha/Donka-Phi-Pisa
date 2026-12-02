using Mirror;
using StarterAssets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace DonkaPhiPisa.NPC.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Frat Brother NPC.
    /// Builds a placeholder frat brother prefab, adds PlayerHazing to the player, and puts him in the open scene.
    /// Safe to run more than once: skips anything that already exists.
    /// </summary>
    public static class FratBrotherSetupMenu
    {
        private const string PrefabFolder = "Assets/Prefabs/NPC";
        private const string PrefabPath = PrefabFolder + "/FratBrother.prefab";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/NPC";
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string SoundsFolder = "Assets/SourceFiles/SoundFX/FratSounds";
        private const string Menu = "Tools/Donka Phi Pisa/Frat Brother NPC/";

        /// <summary>Runs every step below in order: player prefab, prefab and sounds, NetworkManager, then the open scene.</summary>
        [MenuItem(Menu + "Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            AddHazingToPlayerPrefab();
            AddConsequencesToPlayerPrefab();
            CreatePrefab(); // also assigns the hazing sounds
            RegisterWithNetworkManager();
            AddToScene();
        }

        // ------------------------------------------------------------------

        /// <summary>Adds PlayerHazing next to the FirstPersonController ("Robot") in PlayerRobot.prefab, unless it's already there.</summary>
        [MenuItem(Menu + "1. Add PlayerHazing To PlayerRobot Prefab", priority = 20)]
        public static void AddHazingToPlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) { Debug.LogError($"[FratBrother] Couldn't open {PlayerPrefabPath}"); return; }
            try
            {
                FirstPersonController controller = root.GetComponentInChildren<FirstPersonController>(true);
                if (controller == null) { Debug.LogError("[FratBrother] No FirstPersonController in PlayerRobot prefab."); return; }

                if (controller.GetComponent<PlayerHazing>() != null)
                {
                    Debug.Log("[FratBrother] PlayerRobot already has PlayerHazing.");
                    return;
                }
                controller.gameObject.AddComponent<PlayerHazing>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log("[FratBrother] Added PlayerHazing to Robot in PlayerRobot.prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Adds whatever's missing to PlayerRobot.prefab: PlayerConsequences and each consequence on "Robot" (with the pants
        /// pull-up sound), and the waddle and kick camera effects on the follow camera. Saves only if something changed.
        /// </summary>
        [MenuItem(Menu + "5. Add Consequences To PlayerRobot Prefab", priority = 24)]
        public static void AddConsequencesToPlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) { Debug.LogError($"[FratBrother] Couldn't open {PlayerPrefabPath}"); return; }
            try
            {
                FirstPersonController controller = root.GetComponentInChildren<FirstPersonController>(true);
                if (controller == null) { Debug.LogError("[FratBrother] No FirstPersonController in PlayerRobot prefab."); return; }

                bool changed = false;
                // the manager first, then every consequence (add new ones here too)
                if (controller.GetComponent<PlayerConsequences>() == null) { controller.gameObject.AddComponent<PlayerConsequences>(); changed = true; }
                PlayerPants pants = controller.GetComponent<PlayerPants>();
                if (pants == null) { pants = controller.gameObject.AddComponent<PlayerPants>(); changed = true; }
                if (pants.pullUpSound == null)
                {
                    pants.pullUpSound = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SoundsFolder}/pants_on.wav");
                    changed |= pants.pullUpSound != null;
                }
                if (controller.GetComponent<PlayerSlap>() == null) { controller.gameObject.AddComponent<PlayerSlap>(); changed = true; }
                if (controller.GetComponent<PlayerForcedDrink>() == null) { controller.gameObject.AddComponent<PlayerForcedDrink>(); changed = true; }
                Unity.Cinemachine.CinemachineCamera followCam = root.GetComponentInChildren<Unity.Cinemachine.CinemachineCamera>(true);
                if (followCam != null && followCam.GetComponent<CameraEffects.PantsWaddleCamera>() == null)
                {
                    followCam.gameObject.AddComponent<CameraEffects.PantsWaddleCamera>();
                    changed = true;
                }
                if (followCam != null && followCam.GetComponent<CameraEffects.CameraKick>() == null)
                {
                    followCam.gameObject.AddComponent<CameraEffects.CameraKick>();
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                    Debug.Log("[FratBrother] Added the consequences (PlayerConsequences, PlayerPants with its pull-up sound, PlayerSlap, PlayerForcedDrink) to Robot and their camera effects to PlayerFollowCamera.");
                }
                else Debug.Log("[FratBrother] PlayerRobot already has the consequences.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Makes FratBrother.prefab: networking, a NavMeshAgent (off), a body capsule, a placeholder capsule-and-spheres look,
        /// the Face marker and FratBrotherNPC with its sounds. If it already exists, just fills in its sounds and returns it.
        /// </summary>
        [MenuItem(Menu + "2. Create Placeholder Frat Brother Prefab", priority = 21)]
        public static GameObject CreatePrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) { AssignHazingSounds(); return existing; }
            EnsureFolder(PrefabFolder);

            GameObject root = new GameObject("FratBrother");

            // networking: server moves him, everyone sees it
            root.AddComponent<NetworkIdentity>();
            NetworkTransformReliable nt = root.AddComponent<NetworkTransformReliable>();
            nt.target = root.transform;

            // walking (server only; FratBrotherNPC turns it on)
            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.4f;
            agent.height = 1.9f;
            agent.enabled = false;

            // one capsule for the whole body (so players bump into him)
            CapsuleCollider body = root.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0f, 0.95f, 0f);
            body.height = 1.9f;
            body.radius = 0.35f;

            // placeholder look: maroon tank-top body, head, glowing eyes
            GameObject model = new GameObject("Model (placeholder)");
            model.transform.SetParent(root.transform, false);
            Part(model.transform, "Body", PrimitiveType.Capsule, new Vector3(0f, 0.74f, 0f), new Vector3(0.7f, 0.74f, 0.55f),
                Mat("FratBrother_Body", new Color(0.35f, 0.07f, 0.1f), 0f));
            Part(model.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.66f, 0f), Vector3.one * 0.4f,
                Mat("FratBrother_Skin", new Color(0.78f, 0.6f, 0.5f), 0f));
            Material eye = Mat("FratBrother_Eyes", Color.white, 4f);
            Part(model.transform, "Eye_L", PrimitiveType.Sphere, new Vector3(-0.08f, 1.7f, 0.17f), Vector3.one * 0.06f, eye);
            Part(model.transform, "Eye_R", PrimitiveType.Sphere, new Vector3(0.08f, 1.7f, 0.17f), Vector3.one * 0.06f, eye);

            GameObject faceGo = new GameObject("Face");
            faceGo.transform.SetParent(root.transform, false);
            faceGo.transform.localPosition = new Vector3(0f, 1.68f, 0.15f);

            FratBrotherNPC npc = root.AddComponent<FratBrotherNPC>();
            npc.face = faceGo.transform;
            FillHazingSounds(npc);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[FratBrother] Created {PrefabPath}. Swap 'Model (placeholder)' for the real model later.");
            return prefab;
        }

        /// <summary>Fills any empty hazing sound slots on the frat brother prefab and saves it (if the prefab exists).</summary>
        [MenuItem(Menu + "6. Assign Hazing Sounds To Frat Brother Prefab", priority = 25)]
        public static void AssignHazingSounds()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) return;
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                FratBrotherNPC npc = root.GetComponent<FratBrotherNPC>();
                if (npc != null && FillHazingSounds(npc))
                {
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    Debug.Log($"[FratBrother] Assigned the hazing sounds from {SoundsFolder}.");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Fills any empty hazing sound slot from the FratSounds folder. True if anything changed.</summary>
        private static bool FillHazingSounds(FratBrotherNPC npc)
        {
            bool changed = false;
            void Fill(ref AudioClip slot, string file)
            {
                if (slot != null) return;
                slot = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SoundsFolder}/{file}");
                changed |= slot != null;
            }
            Fill(ref npc.minigameIntroSound, "talking.wav");
            Fill(ref npc.hitSound, "gotit.wav");
            Fill(ref npc.missSound, "missed.wav");
            Fill(ref npc.passSound, "game_pass.wav");
            Fill(ref npc.failSound, "game_fail.wav");
            Fill(ref npc.strikeWriteSound, "pencil_writing.wav");
            Fill(ref npc.gulpSound, "gulp.wav");
            if (npc.jumpScareSound == null)
            {
                // the same jumpscare as the title screen
                npc.jumpScareSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/SourceFiles/TitleScreen/Audio/jumpscare.mp3");
                changed |= npc.jumpScareSound != null;
            }
            return changed;
        }

        /// <summary>Adds the frat brother prefab (made if needed) to the open scene's NetworkManager spawnable prefabs, undoable.</summary>
        [MenuItem(Menu + "3. Register With NetworkManager (open scene)", priority = 22)]
        public static void RegisterWithNetworkManager()
        {
            GameObject prefab = CreatePrefab();
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null) { Debug.LogWarning("[FratBrother] No NetworkManager in the open scene. Open FratHouse_Tutorial (it holds the game's NetworkManager) and run this again, then run Title Screen > Set Up Networking."); return; }
            if (manager.spawnPrefabs.Contains(prefab)) return;

            Undo.RecordObject(manager, "Register Frat Brother");
            manager.spawnPrefabs.Add(prefab);
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Debug.Log("[FratBrother] Registered with the NetworkManager.");
        }

        /// <summary>
        /// Puts a frat brother in the open scene (unless it has one) on solid ground a few metres from SpawnPoint_1, facing
        /// it (or at the Scene view's pivot if there's no spawn point).
        /// </summary>
        [MenuItem(Menu + "4. Add Frat Brother To Open Scene", priority = 23)]
        public static void AddToScene()
        {
            GameObject prefab = CreatePrefab();
            if (Object.FindFirstObjectByType<FratBrotherNPC>() != null)
            {
                Debug.Log("[FratBrother] The scene already has a frat brother; skipping.");
                return;
            }

            Vector3 origin = Vector3.zero, forward = Vector3.forward;
            GameObject spawn = GameObject.Find("SpawnPoint_1");
            if (spawn != null)
            {
                origin = spawn.transform.position;
                forward = spawn.transform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
                forward.Normalize();
            }
            else if (SceneView.lastActiveSceneView != null) origin = SceneView.lastActiveSceneView.pivot;

            // a spot in front of (or behind) the spawn that actually has ground under it
            Vector3 pos = origin;
            bool found = false;
            foreach (float d in new[] { 10f, -10f, 7f, -7f, 5f, -5f, 3f })
            {
                Vector3 test = origin + forward * d;
                if (!Physics.Raycast(test + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.GetComponentInParent<NetworkIdentity>() != null) continue; // landed on an item
                pos = hit.point;
                if (d < 0f) forward = -forward;
                found = true;
                break;
            }
            if (!found) Debug.LogWarning("[FratBrother] Couldn't find ground near the spawn; placed him at the spawn point. Move him somewhere sensible.");

            GameObject npc = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
            npc.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-forward));
            Undo.RegisterCreatedObjectUndo(npc, "Add Frat Brother");
            EditorSceneManager.MarkSceneDirty(npc.scene);
            Selection.activeGameObject = npc;
            Debug.Log("[FratBrother] Added to the scene. Save the scene (Ctrl/Cmd+S) so Mirror assigns his scene ID.");
        }

        // ------------------------------------------------------------------

        /// <summary>One placeholder body part: a primitive without a collider, placed and scaled under <paramref name="parent"/>.</summary>
        private static void Part(Transform parent, string partName, PrimitiveType shape, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            go.name = partName;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // the root capsule is the only collider
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>
        /// Loads the placeholder material with this name, or creates it (URP Lit, glowing if <paramref name="emission"/> &gt; 0).
        /// Null if URP's Lit shader isn't found.
        /// </summary>
        private static Material Mat(string matName, Color color, float emission)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            if (emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emission);
            }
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
