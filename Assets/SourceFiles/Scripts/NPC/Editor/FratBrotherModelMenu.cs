using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DonkaPhiPisa.NPC.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Frat Brother NPC > Apply Frat Bro Models + Animations
    ///
    /// Swaps the frat brother's placeholder capsule for the real frat bro models (FratBro1, 2, 3 and the frat leader) and animates them:
    ///   - an Animator Controller (Assets/SourceFiles/Characters/NPC/FratBrother.controller): the pledges' Idle / Walk /
    ///     Run blended by speed, Cheer as the jump scare lunge, Laugh while hazing or watching you drink;
    ///   - all four models under "Looks" in the FratBrother prefab, each scaled to a frat guy's height and stood on the
    ///     ground; FratBrotherLook shows one (picked at random per brother) and drives the animation.
    /// Every frat brother made from the prefab updates, including the ones in the frat house tutorial. Safe to run again.
    /// </summary>
    public static class FratBrotherModelMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Frat Brother NPC/";
        private const string PrefabPath = "Assets/Prefabs/NPC/FratBrother.prefab";
        private const string ControllerPath = "Assets/SourceFiles/Characters/NPC/FratBrother.controller";
        private const string Anims = "Assets/SourceFiles/Characters/Animations/";

        private static readonly string[] Models =
        {
            "Assets/SourceFiles/Characters/NPC/FratBro1/fratguynpc1rigged.fbx",
            "Assets/SourceFiles/Characters/NPC/FratBro2/fratguynpc2RIGGED.fbx",
            "Assets/SourceFiles/Characters/NPC/FratBro3/fratnpc3rigged.fbx",
            "Assets/SourceFiles/Characters/NPC/FratLeader/fratleadernpcRIGGED.fbx",
        };
        private static readonly float[] Heights = { 1.86f, 1.9f, 1.83f, 1.88f }; // not all the same build

        // walking and running speeds (m/s) the Walk and Run clips line up with
        private const float WalkSpeed = 1.6f, RunSpeed = 5.5f;

        /// <summary>
        /// The menu item: builds the controller, swaps the prefab's placeholder (or old Looks) for the four sized models
        /// under a new "Looks", wires up FratBrotherLook, saves, and makes sure the forest spawning settings exist.
        /// </summary>
        [MenuItem(Menu + "Apply Frat Bro Models + Animations", priority = 40)]
        public static void Apply()
        {
            if (Application.isPlaying) { Debug.LogWarning("[FratBrother] Leave Play mode first."); return; }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                Debug.LogError($"[FratBrother] No frat brother prefab at {PrefabPath}. Run Frat Brother NPC > 2. Create Placeholder Frat Brother Prefab first.");
                return;
            }
            AnimatorController controller = BuildController();
            if (controller == null) return;

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                // out with the placeholder (and an older Looks, when run again)
                foreach (string old in new[] { "Model (placeholder)", "Looks" })
                {
                    Transform t = root.transform.Find(old);
                    if (t != null) Object.DestroyImmediate(t.gameObject);
                }
                // the Face marker back on the root (FratBrotherLook moves it onto the shown model's head at runtime)
                FratBrotherNPC npc = root.GetComponent<FratBrotherNPC>();
                if (npc != null && npc.face != null && npc.face != root.transform)
                {
                    npc.face.SetParent(root.transform, false);
                    npc.face.localPosition = new Vector3(0f, 1.68f, 0.15f);
                    npc.face.localRotation = Quaternion.identity;
                }

                var looksRoot = new GameObject("Looks").transform;
                looksRoot.SetParent(root.transform, false);
                var looks = new List<GameObject>();
                for (int i = 0; i < Models.Length; i++)
                {
                    GameObject model = AddLook(root, looksRoot, i, controller);
                    if (model == null) continue;
                    model.SetActive(i == 0);
                    looks.Add(model);
                }
                if (looks.Count == 0) { Debug.LogError("[FratBrother] None of the frat bro models were found."); return; }

                FratBrotherLook look = root.GetComponent<FratBrotherLook>();
                if (look == null) look = root.AddComponent<FratBrotherLook>();
                look.looks = looks.ToArray();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[FratBrother] {looks.Count} frat bro models + animations on {PrefabPath}. Every frat brother uses them now, the tutorial's too.");
                EnsureSpawningSettings();
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Adds model <paramref name="i"/> under Looks, named FratBro{i+1}, animated by <paramref name="controller"/>, with no
        /// colliders, scaled to its frat guy height with its feet on the ground. Null (with a warning) if the model's missing.
        /// </summary>
        private static GameObject AddLook(GameObject root, Transform looksRoot, int i, RuntimeAnimatorController controller)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Models[i]);
            if (asset == null) { Debug.LogWarning($"[FratBrother] Missing model {Models[i]}; skipped."); return null; }
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, looksRoot);
            model.name = $"FratBro{i + 1}";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            Animator animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // the jump scare camera follows his head
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            // a frat guy's height, feet on the ground
            Bounds b = Measure(model);
            if (b.size.y > 0.01f)
            {
                model.transform.localScale = Vector3.one * (Heights[i] / b.size.y);
                b = Measure(model);
                model.transform.position += Vector3.up * (root.transform.position.y - b.min.y);
            }
            return model;
        }

        /// <summary>
        /// Tools > Donka Phi Pisa > Frat Brother NPC > Add Missing Frat Bro Looks: adds any of the four frat bro models the
        /// prefab doesn't have yet (e.g. the frat leader, the 4th look) under Looks, leaving the ones already there and
        /// their tweaks alone, and lists all of them in FratBrotherLook. Four looks = four different brothers in the forest.
        /// </summary>
        [MenuItem(Menu + "Add Missing Frat Bro Looks", priority = 42)]
        public static void AddMissingLooks()
        {
            if (Application.isPlaying) { Debug.LogWarning("[FratBrother] Leave Play mode first."); return; }
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (root == null) { Debug.LogError($"[FratBrother] Couldn't open {PrefabPath}."); return; }
            try
            {
                Transform looksRoot = root.transform.Find("Looks");
                FratBrotherLook look = root.GetComponent<FratBrotherLook>();
                if (looksRoot == null || look == null)
                {
                    Debug.LogError("[FratBrother] The prefab has no Looks yet: run Apply Frat Bro Models + Animations instead.");
                    return;
                }
                // the controller the existing looks use
                RuntimeAnimatorController controller = null;
                foreach (Animator a in looksRoot.GetComponentsInChildren<Animator>(true))
                    if (a.runtimeAnimatorController != null) { controller = a.runtimeAnimatorController; break; }
                if (controller == null) controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);

                var looks = new List<GameObject>();
                int added = 0;
                for (int i = 0; i < Models.Length; i++)
                {
                    Transform existing = looksRoot.Find($"FratBro{i + 1}");
                    GameObject model = existing != null ? existing.gameObject : AddLook(root, looksRoot, i, controller);
                    if (model == null) continue;
                    if (existing == null) { model.SetActive(false); added++; }
                    looks.Add(model);
                }
                look.looks = looks.ToArray();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log(added > 0
                    ? $"[FratBrother] Added {added} look(s); the frat brother now has {looks.Count} different models."
                    : $"[FratBrother] Nothing to add: the frat brother already has all {looks.Count} models.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private const string SpawningPath = "Assets/SourceFiles/Resources/NPC/Frat Brother Spawning.asset";

        /// <summary>The forest maps' spawning settings (Resources/NPC/Frat Brother Spawning), pointing at the prefab.</summary>
        [MenuItem(Menu + "Create Forest Spawning Settings", priority = 41)]
        public static void EnsureSpawningSettings()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SpawningPath));
            AssetDatabase.Refresh();
            var settings = AssetDatabase.LoadAssetAtPath<FratBrotherSpawning>(SpawningPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<FratBrotherSpawning>();
                AssetDatabase.CreateAsset(settings, SpawningPath);
            }
            settings.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FratBrother] Forest spawning settings: {SpawningPath} (tweak how many, when and where there).");
        }

        /// <summary>The world-space box around all of the object's renderers (an empty box at its position if it has none).</summary>
        private static Bounds Measure(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        /// <summary>Idle / Walk / Run blended by Speed; Act 1 = Cheer (jump scare), Act 2 = Laugh (hazing, watching).</summary>
        private static AnimatorController BuildController()
        {
            AnimationClip idle = Clip(Anims + "Idle.fbx"), walk = Clip(Anims + "Walk.fbx"), run = Clip(Anims + "Run.fbx");
            AnimationClip cheer = Clip(Anims + "Emotes/Cheer.fbx"), laugh = Clip(Anims + "Emotes/Laugh.fbx");
            if (idle == null || walk == null || run == null)
            {
                Debug.LogError($"[FratBrother] Couldn't find the Idle / Walk / Run animations in {Anims}.");
                return null;
            }
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath));
            AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            c.AddParameter("Speed", AnimatorControllerParameterType.Float);
            c.AddParameter("Act", AnimatorControllerParameterType.Int);

            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState move = c.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, WalkSpeed);
            tree.AddChild(run, RunSpeed);
            sm.defaultState = move;

            void Act(string name, AnimationClip clip, int value)
            {
                if (clip == null) return;
                AnimatorState state = sm.AddState(name);
                state.motion = clip;
                AnimatorStateTransition into = sm.AddAnyStateTransition(state);
                into.AddCondition(AnimatorConditionMode.Equals, value, "Act");
                into.canTransitionToSelf = false;
                into.duration = 0.1f;
                into.hasExitTime = false;
                AnimatorStateTransition back = state.AddTransition(move);
                back.AddCondition(AnimatorConditionMode.NotEqual, value, "Act");
                back.duration = 0.25f;
                back.hasExitTime = false;
            }
            Act("Jump Scare", cheer, 1);
            Act("Laugh", laugh, 2);

            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return c;
        }

        private static AnimationClip Clip(string fbx)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(fbx))
                if (o is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
            return null;
        }
    }
}
