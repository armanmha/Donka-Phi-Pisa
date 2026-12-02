using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Characters.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Player > Use Pledge Animations:
    /// makes an Animator Override Controller that keeps every Starter Assets state (jumping, falling, landing,
    /// the Speed blend) but swaps the idle / walk / run clips for Arman's Mixamo ones, adds footstep events to
    /// his walk and run so footsteps still play, and plugs it into the player's PlayerModelSelector.
    /// </summary>
    public static class PledgeAnimationsMenu
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string OverridePath = "Assets/SourceFiles/Characters/PledgeAnimations.overrideController";
        private const string BaseController = "Assets/SourceFiles/StarterAssets/ThirdPersonController/Character/Animations/StarterAssetsThirdPerson.controller";
        private const string ArmanFolder = "Assets/SourceFiles/Characters/Animations/";

        // Starter Assets clip file -> Arman's replacement
        private static readonly (string original, string replacement)[] Swaps =
        {
            ("Assets/SourceFiles/StarterAssets/ThirdPersonController/Character/Animations/Stand--Idle.anim.fbx", ArmanFolder + "Idle.fbx"),
            ("Assets/SourceFiles/StarterAssets/ThirdPersonController/Character/Animations/Locomotion--Walk_N.anim.fbx", ArmanFolder + "Walk.fbx"),
            ("Assets/SourceFiles/StarterAssets/ThirdPersonController/Character/Animations/Locomotion--Run_N.anim.fbx", ArmanFolder + "Run.fbx"),
        };

        /// <summary>
        /// Makes (or updates) the override controller with Arman's idle / walk / run swapped in, adds footstep events to his
        /// walk and run, then turns it on in PlayerRobot's PlayerModelSelector. Needs the pledge models set up first.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Player/Use Pledge Animations (Arman's)", priority = 10)]
        public static void UsePledgeAnimations()
        {
            var baseController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(BaseController);
            if (baseController == null) { Debug.LogError($"[Player] Couldn't find {BaseController}"); return; }

            AddFootsteps(ArmanFolder + "Walk.fbx");
            AddFootsteps(ArmanFolder + "Run.fbx");

            var overrides = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(OverridePath);
            if (overrides == null)
            {
                overrides = new AnimatorOverrideController(baseController);
                AssetDatabase.CreateAsset(overrides, OverridePath);
            }
            overrides.runtimeAnimatorController = baseController;

            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>(overrides.overridesCount);
            overrides.GetOverrides(pairs);
            int swapped = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                string from = AssetDatabase.GetAssetPath(pairs[i].Key);
                foreach ((string original, string replacement) in Swaps)
                {
                    if (from != original) continue;
                    AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(replacement).OfType<AnimationClip>()
                        .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                    if (clip == null) { Debug.LogError($"[Player] No animation clip in {replacement} (did `git lfs pull` run?)"); continue; }
                    pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(pairs[i].Key, clip);
                    swapped++;
                }
            }
            overrides.ApplyOverrides(pairs);
            EditorUtility.SetDirty(overrides);
            AssetDatabase.SaveAssets();

            // plug it into the player
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                PlayerModelSelector selector = root.GetComponentInChildren<PlayerModelSelector>(true);
                if (selector == null)
                {
                    Debug.LogError("[Player] No PlayerModelSelector yet. Run 'Use Fraternity Models On PlayerRobot' first.");
                    return;
                }
                selector.pledgeAnimations = overrides;
                selector.usePledgeAnimations = true;
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            Debug.Log($"[Player] Pledges now use Arman's idle / walk / run ({swapped} clips swapped). " +
                      "Untick 'Use Pledge Animations' on PlayerModelSelector (even in Play mode) to compare with the old ones.");
        }

        /// <summary>Footstep events at the two foot plants of a looping walk/run, so FirstPersonController plays footsteps.</summary>
        private static void AddFootsteps(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
            bool changed = false;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                if (clip.events != null && clip.events.Any(e => e.functionName == "OnFootstep")) continue;
                clip.events = new[]
                {
                    new AnimationEvent { functionName = "OnFootstep", time = 0.05f },
                    new AnimationEvent { functionName = "OnFootstep", time = 0.55f },
                };
                clip.loopTime = true;
                changed = true;
            }
            if (!changed) return;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
    }
}
