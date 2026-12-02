using System.Collections.Generic;
using Mirror;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace DonkaPhiPisa.Monsters.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Monsters.
    ///   Build Rake Monster              makes Resources/Monsters/Rake.prefab: the network body (NetworkIdentity,
    ///                                   NetworkTransform, NavMeshAgent, collider) with Anita's Wendigo AI and
    ///                                   RakeAnimation, wearing Arman's Rake.prefab as its "Model" child; and
    ///                                   RakeMonster.controller (Locomotion blend tree, Search, Screech, Attack1/2, GetUp).
    ///                                   Also caps the Rake's textures at 2048 (the big normal map). Safe to run again:
    ///                                   the AI's settings on an existing prefab are kept, the model and controller are remade.
    ///   Play Mode: Spawn Rake Near Me   brings it out 20-30 m from you straight away (as host).
    /// The forest maps spawn it on their own (RakeSpawner), once the van has driven off.
    /// </summary>
    public static class RakeMonsterSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Monsters/";
        private const string RakeFolder = "Assets/SourceFiles/Characters/Monsters/Rake";
        private const string ModelPrefabPath = RakeFolder + "/Rake.prefab";
        private const string FbxPath = RakeFolder + "/rake remake fingers.fbx";
        private const string ControllerPath = RakeFolder + "/RakeMonster.controller";
        private const string ResourcesFolder = "Assets/SourceFiles/Resources/Monsters";
        private const string PrefabPath = ResourcesFolder + "/Rake.prefab";
        public const string SoundsFolder = RakeFolder + "/Sounds";
        public const string ScreechSoundName = "RakeScreech", LurkSoundName = "RakeLurk";
        private const string TestScenePath = "Assets/Scenes/Test/RakeSoundTest.unity";

        /// <summary>The audio clip with this name in Rake/Sounds (or anywhere under the Rake folder), or null.</summary>
        public static AudioClip FindSound(string name)
        {
            foreach (string folder in new[] { SoundsFolder, RakeFolder })
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (string guid in AssetDatabase.FindAssets(name + " t:AudioClip", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetFileNameWithoutExtension(path) == name) return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                }
            }
            return null;
        }

        /// <summary>Play mode, as host: starts the Rake's first encounter on you right now (it comes out behind you).</summary>
        [MenuItem(Menu + "Play Mode: Rake First Encounter On Me", priority = 21)]
        public static void DebutOnMe()
        {
            if (!Application.isPlaying || !NetworkServer.active)
            {
                Debug.LogWarning("[Rake] Enter Play mode and host a game first.");
                return;
            }
            RakeSpawner.ServerDebutNow();
        }

        /// <summary>
        /// A small test scene (Scenes/Test/RakeSoundTest, not in the build): the Rake on a lit floor in front of the
        /// camera with buttons to play its screech (animation + sound together), the lurk sound and its other animations,
        /// and sliders for the screech's timing, length, volume and pitch. Press Play to use it.
        /// </summary>
        [MenuItem(Menu + "Open Rake Sound Test Scene", priority = 40)]
        public static void OpenSoundTestScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Rake] Leave Play mode first."); return; }
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefabPath);
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (model == null || controller == null)
            {
                Debug.LogWarning("[Rake] Run Tools > Donka Phi Pisa > Monsters > Build Rake Monster first.");
                return;
            }

            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);

            var sun = new GameObject("Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.35f, 0.38f);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(3f, 1f, 3f);

            var rake = (GameObject)PrefabUtility.InstantiatePrefab(model);
            rake.name = "Rake";
            rake.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Animator animator = rake.GetComponentInChildren<Animator>();
            if (animator == null) animator = rake.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.gameObject.tag = "MainCamera";
            cam.gameObject.AddComponent<AudioListener>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f);

            RakeSoundPreview preview = rake.AddComponent<RakeSoundPreview>();
            preview.animator = animator;
            preview.cameraToMove = cam.transform;
            // start from what the game uses
            GameObject built = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            RakeAnimation game = built != null ? built.GetComponent<RakeAnimation>() : null;
            preview.screechClip = game != null && game.screechClip != null ? game.screechClip : FindSound(ScreechSoundName);
            preview.lurkClip = game != null && game.lurkClip != null ? game.lurkClip : FindSound(LurkSoundName);
            if (game != null)
            {
                preview.screechVolume = game.screechVolume;
                preview.screechSoundDelay = game.screechSoundDelay;
                preview.screechSoundStart = game.screechSoundStart;
                preview.screechFadeIn = game.screechFadeIn;
                preview.screechFadeOut = game.screechFadeOut;
                preview.lurkVolume = game.lurkVolume;
            }
            preview.screechSeconds = ScreechSeconds;

            EnsureFolder("Assets/Scenes/Test");
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, TestScenePath);
            Selection.activeGameObject = rake;
            Debug.Log($"[Rake] Sound test scene ready ({TestScenePath}). Press Play and use the buttons on the left.");
        }

        // how long the one-shot animations take in game (s); the clips are sped up / slowed down to fit
        private const float ScreechSeconds = RakeAnimation.ScreechSeconds; // = the AI's chaseWindup (it stands still while screeching)
        private const float AttackSeconds = 1.0f;   // = the AI's hitRecovery (it stands still after a hit)
        private const float MaxGetUpSeconds = 3.5f;

        /// <summary>The Build Rake Monster menu item: caps the textures, remakes the animator controller, then builds the prefab.</summary>
        [MenuItem(Menu + "Build Rake Monster", priority = 1)]
        public static void Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Rake] Leave Play mode first."); return; }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefabPath);
            if (model == null) { Debug.LogError($"[Rake] Couldn't find {ModelPrefabPath}."); return; }

            EnsureFolder(SoundsFolder); // where RakeScreech / RakeLurk go
            CapTextures();
            Dictionary<string, AnimationClip> clips = LoadClips();
            AnimatorController controller = BuildController(clips, out float getUpSeconds);
            BuildPrefab(model, controller, getUpSeconds);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Rake] Built {PrefabPath} and {ControllerPath}. Open a forest map, Host, and it comes out once " +
                      "the van has driven off (or use Tools > Donka Phi Pisa > Monsters > Play Mode: Spawn Rake Near Me).");
        }

        /// <summary>Play mode, as host: brings the Rake out 20-30 m from you now (replacing any that's already out).</summary>
        [MenuItem(Menu + "Play Mode: Spawn Rake Near Me", priority = 20)]
        public static void SpawnNearMe()
        {
            if (!Application.isPlaying || !NetworkServer.active)
            {
                Debug.LogWarning("[Rake] Enter Play mode and host a game first.");
                return;
            }
            RakeSpawner.ServerSpawnNow();
        }

        // ---------------- textures ----------------

        /// <summary>Lowers any texture under the Rake folder that's bigger than 2048 to 2048 and reimports it.</summary>
        private static void CapTextures()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { RakeFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.maxTextureSize > 2048)
                {
                    importer.maxTextureSize = 2048;
                    importer.SaveAndReimport();
                    Debug.Log($"[Rake] {path}: max size set to 2048 (saves video memory).");
                }
            }
        }

        // ---------------- animations ----------------

        /// <summary>The Rake FBX's animation clips by name (Unity's hidden preview clips left out).</summary>
        private static Dictionary<string, AnimationClip> LoadClips()
        {
            var clips = new Dictionary<string, AnimationClip>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) clips[c.name] = c;
            if (clips.Count == 0) Debug.LogWarning($"[Rake] No animation clips found in {FbxPath}.");
            return clips;
        }

        private static AnimationClip Clip(Dictionary<string, AnimationClip> clips, string name)
        {
            if (clips.TryGetValue(name, out AnimationClip c)) return c;
            Debug.LogWarning($"[Rake] Clip {name} is missing from the FBX; that animation is skipped.");
            return null;
        }

        /// <summary>
        /// Deletes and remakes RakeMonster.controller: the speed-driven Locomotion blend tree, Search and Stare states
        /// toggled by bools, and the one-shots. <paramref name="getUpSeconds"/> is how long the get-up animation plays.
        /// </summary>
        private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips, out float getUpSeconds)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            ctrl.AddParameter(new AnimatorControllerParameter { name = RakeAnimation.SpeedParam, type = AnimatorControllerParameterType.Float });
            ctrl.AddParameter(new AnimatorControllerParameter { name = RakeAnimation.LocoSpeedParam, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter(new AnimatorControllerParameter { name = RakeAnimation.SearchingParam, type = AnimatorControllerParameterType.Bool });
            ctrl.AddParameter(new AnimatorControllerParameter { name = RakeAnimation.StaringParam, type = AnimatorControllerParameterType.Bool });

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

            // walking / running: Idle -> Walk -> Run by speed (m/s); thresholds match RakeAnimation's clip speeds
            AnimatorState loco = ctrl.CreateBlendTreeInController(RakeAnimation.LocomotionState, out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = RakeAnimation.SpeedParam;
            tree.useAutomaticThresholds = false;
            AnimationClip idle = Clip(clips, "Rake_Idle"), walk = Clip(clips, "Rake_Walk"), run = Clip(clips, "Rake_Run");
            if (idle != null) tree.AddChild(idle, 0f);
            if (walk != null) tree.AddChild(walk, 2f);
            if (run != null) tree.AddChild(run, 6f);
            loco.speedParameterActive = true;
            loco.speedParameter = RakeAnimation.LocoSpeedParam;
            sm.defaultState = loco;

            // stopped to look around
            AnimationClip searchClip = Clip(clips, "Rake_Search");
            if (searchClip != null)
            {
                AnimatorState search = sm.AddState("Search");
                search.motion = searchClip;
                AnimatorStateTransition toSearch = loco.AddTransition(search);
                toSearch.hasExitTime = false;
                toSearch.duration = 0.25f;
                toSearch.AddCondition(AnimatorConditionMode.If, 0f, RakeAnimation.SearchingParam);
                AnimatorStateTransition back = search.AddTransition(loco);
                back.hasExitTime = false;
                back.duration = 0.25f;
                back.AddCondition(AnimatorConditionMode.IfNot, 0f, RakeAnimation.SearchingParam);
            }

            // first encounter: standing tall and still, watching (back to normal the moment it bolts)
            AnimationClip stareClip = Clip(clips, "Rake_IdleStanding");
            if (stareClip != null)
            {
                AnimatorState stare = sm.AddState("Stare");
                stare.motion = stareClip;
                AnimatorStateTransition toStare = loco.AddTransition(stare);
                toStare.hasExitTime = false;
                toStare.duration = 0.4f;
                toStare.AddCondition(AnimatorConditionMode.If, 0f, RakeAnimation.StaringParam);
                AnimatorStateTransition back = stare.AddTransition(loco);
                back.hasExitTime = false;
                back.duration = 0.2f;
                back.AddCondition(AnimatorConditionMode.IfNot, 0f, RakeAnimation.StaringParam);
            }

            // one-shots, played from code (RakeAnimation), each going back to walking/running when done
            OneShot(sm, loco, RakeAnimation.ScreechState, Clip(clips, "Rake_Screech"), ScreechSeconds, 0.97f); // runs right as the windup ends
            OneShot(sm, loco, RakeAnimation.Attack1State, Clip(clips, "Rake_Attack1"), AttackSeconds);
            OneShot(sm, loco, RakeAnimation.Attack2State, Clip(clips, "Rake_Attack2"), AttackSeconds);
            AnimationClip getUp = Clip(clips, "Rake_GetUp1");
            getUpSeconds = getUp != null ? Mathf.Min(getUp.length, MaxGetUpSeconds) : 0f;
            OneShot(sm, loco, RakeAnimation.GetUpState, getUp, getUpSeconds);

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        /// <summary>
        /// Adds a state that plays <paramref name="clip"/> once, sped up or slowed to last <paramref name="seconds"/>, then
        /// goes back to <paramref name="back"/>. Does nothing if the clip is missing.
        /// </summary>
        private static void OneShot(AnimatorStateMachine sm, AnimatorState back, string name, AnimationClip clip, float seconds,
            float exitTime = 0.85f)
        {
            if (clip == null) return;
            AnimatorState s = sm.AddState(name);
            s.motion = clip;
            s.speed = seconds > 0.05f ? Mathf.Max(0.1f, clip.length / seconds) : 1f;
            AnimatorStateTransition t = s.AddTransition(back);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = 0.15f;
        }

        // ---------------- the prefab ----------------

        /// <summary>
        /// Makes or updates Resources/Monsters/Rake.prefab: a fresh "Model" child, networking, NavMeshAgent, body collider,
        /// the Wendigo brain (tuning kept on rebuilds) and RakeAnimation with its sounds, sized to the measured model.
        /// </summary>
        private static void BuildPrefab(GameObject modelPrefab, AnimatorController controller, float getUpSeconds)
        {
            EnsureFolder(ResourcesFolder);
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
            GameObject root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("Rake");
            try
            {
                // the model, remade every time (so changes to Rake.prefab come through)
                Transform old = root.transform.Find("Model");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                Animator animator = model.GetComponentInChildren<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

                float height = MeasureHeight(root, model);

                // networking: the host runs it, everyone sees it move
                if (!root.TryGetComponent(out NetworkIdentity _)) root.AddComponent<NetworkIdentity>();
                if (!root.TryGetComponent(out NetworkTransformReliable nt)) nt = root.AddComponent<NetworkTransformReliable>();
                nt.target = root.transform;
                nt.syncDirection = SyncDirection.ServerToClient;
                nt.syncScale = false;

                // walking (the AI sets speeds itself)
                if (!root.TryGetComponent(out NavMeshAgent agent)) agent = root.AddComponent<NavMeshAgent>();
                agent.radius = 0.4f;
                agent.height = Mathf.Clamp(height, 1f, 4f);
                agent.baseOffset = 0f;

                // something solid for players to bump into
                if (!root.TryGetComponent(out CapsuleCollider body)) body = root.AddComponent<CapsuleCollider>();
                body.height = Mathf.Clamp(height, 1f, 4f);
                body.radius = 0.35f;
                body.center = new Vector3(0f, body.height * 0.5f, 0f);

                // the brain: Anita's Wendigo. First build only sets the Rake's settings; later builds keep your tuning.
                bool newBrain = !root.TryGetComponent(out Wendigo brain);
                if (newBrain) brain = root.AddComponent<Wendigo>();
                brain.eyeHeight = Mathf.Clamp(height * 0.92f, 0.8f, 3.5f);
                brain.chestHeight = Mathf.Clamp(height * 0.6f, 0.5f, 2.5f);
                brain.chaseWindup = ScreechSeconds; // it stands still for exactly the screech, every build
                if (newBrain)
                {
                    brain.showDebug = false;     // no floating state text
                    brain.colorByState = false;  // keep the real materials (no solid debug colours)
                    brain.showCompass = false;   // no compass on everyone's screen
                    brain.hitRecovery = AttackSeconds;
                    brain.startDelay = getUpSeconds + 0.5f; // rises out of the ground first
                }

                if (!root.TryGetComponent(out RakeAnimation anim)) anim = root.AddComponent<RakeAnimation>();
                anim.animator = animator;
                AudioClip screech = FindSound(ScreechSoundName), lurk = FindSound(LurkSoundName);
                if (screech != null) anim.screechClip = screech;
                if (lurk != null) anim.lurkClip = lurk;
                if (anim.screechClip == null || anim.lurkClip == null)
                    Debug.LogWarning($"[Rake] Sounds: put {ScreechSoundName} and {LurkSoundName} (any audio format) in {SoundsFolder}, " +
                                     "then run Build Rake Monster again.");

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[Rake] Model height measured at {height:0.00} m (eyes {brain.eyeHeight:0.00} m).");
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        /// <summary>How tall the model stands above the root (from its visible meshes). 2.2 m if it can't tell.</summary>
        private static float MeasureHeight(GameObject root, GameObject model)
        {
            bool any = false;
            var b = new Bounds();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) return 2.2f;
            float top = b.max.y - root.transform.position.y;
            float bottom = b.min.y - root.transform.position.y;
            if (Mathf.Abs(bottom) > 0.3f)
                Debug.LogWarning($"[Rake] The model's feet are {bottom:0.00} m from its root, so it may float or sink. " +
                                 "Move the Model child up/down in Resources/Monsters/Rake.prefab.");
            return top < 0.5f || top > 6f ? 2.2f : top;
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
