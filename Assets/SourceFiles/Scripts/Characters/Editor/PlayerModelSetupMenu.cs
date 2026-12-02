using System.Collections.Generic;
using System.Linq;
using StarterAssets;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Characters.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Player > Use Fraternity Models On PlayerRobot:
    /// removes the robot body from the player and puts the fraternity pledge models in its place
    /// (one shown per player, picked by PlayerModelSelector). Safe to run again: it skips what's already done.
    /// </summary>
    public static class PlayerModelSetupMenu
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";

        /// <summary>The pledge models, in the order they're handed out.</summary>
        private static readonly (string name, string path)[] Models =
        {
            ("Pledge_Suit", "Assets/SourceFiles/Characters/Players/Player1/player1ACTUAL_RIGGED.fbx"),
            ("Pledge_GymBro", "Assets/SourceFiles/Characters/Players/Player2/player2rigged.fbx"),
            ("Pledge_Player3", "Assets/SourceFiles/Characters/Players/Player3/player3rigged.fbx"),
            ("Pledge_Player4", "Assets/SourceFiles/Characters/Players/Player4/player4rigged.fbx"),
        };

        /// <summary>
        /// Adds PlayerRagdoll and RagdollOnDeath to the player's body in the PlayerRobot prefab, if they're missing.
        /// Leaves the prefab alone when both are already there.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Player/Add Ragdoll To PlayerRobot", priority = 20)]
        public static void AddRagdoll()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) { Debug.LogError($"[Player] Couldn't open {PlayerPrefabPath}"); return; }
            try
            {
                FirstPersonController fpc = root.GetComponentInChildren<FirstPersonController>(true);
                if (fpc == null) { Debug.LogError("[Player] No FirstPersonController in PlayerRobot."); return; }
                bool changed = false;
                if (fpc.GetComponent<PlayerRagdoll>() == null) { fpc.gameObject.AddComponent<PlayerRagdoll>(); changed = true; }
                if (fpc.GetComponent<RagdollOnDeath>() == null) { fpc.gameObject.AddComponent<RagdollOnDeath>(); changed = true; }
                if (!changed) { Debug.Log("[Player] PlayerRobot already has the ragdoll."); return; }
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log("[Player] Added PlayerRagdoll + RagdollOnDeath. In Play mode press J to flop for 3 seconds.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Swaps the robot body in PlayerRobot for the pledge models: moves the audio listener to the camera root, deletes
        /// the robot mesh and skeleton, adds each model under Robot and fills in PlayerModelSelector. Then cleans up the old robot files.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Player/Use Fraternity Models On PlayerRobot", priority = 0)]
        public static void UseFraternityModels()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null) { Debug.LogError($"[Player] Couldn't open {PlayerPrefabPath}"); return; }
            try
            {
                FirstPersonController fpc = root.GetComponentInChildren<FirstPersonController>(true);
                if (fpc == null) { Debug.LogError("[Player] No FirstPersonController in PlayerRobot."); return; }
                Transform robot = fpc.transform;
                Animator animator = robot.GetComponent<Animator>();
                if (animator == null) { Debug.LogError("[Player] The Robot object has no Animator."); return; }

                // 1. keep the audio listener (it sat in the robot's head): move it to the camera root
                Transform listener = robot.GetComponentsInChildren<AudioListener>(true).Select(l => l.transform).FirstOrDefault();
                Transform cameraRoot = fpc.CinemachineCameraTarget != null ? fpc.CinemachineCameraTarget.transform : robot;
                if (listener != null && listener.parent != cameraRoot)
                {
                    listener.SetParent(cameraRoot, false);
                    listener.localPosition = Vector3.zero;
                    listener.localRotation = Quaternion.identity;
                }

                // 2. remove the robot body
                foreach (string old in new[] { "Geometry", "Skeleton" })
                {
                    Transform t = robot.Find(old);
                    if (t != null) Object.DestroyImmediate(t.gameObject);
                }

                // 3. add each pledge model under Robot, its own Animator switched off (Robot's Animator drives it)
                var models = new List<GameObject>();
                var avatars = new List<Avatar>();
                foreach ((string name, string path) in Models)
                {
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
                    if (asset == null || avatar == null)
                    {
                        Debug.LogError($"[Player] Couldn't load the model or its avatar at {path}. (Did `git lfs pull` run?)");
                        return;
                    }

                    Transform existing = robot.Find(name);
                    GameObject model = existing != null ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(asset, robot);
                    model.name = name;
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                    foreach (Animator a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
                    models.Add(model);
                    avatars.Add(avatar);
                }

                // 4. the first model on by default; the selector swaps per player at runtime
                for (int i = 0; i < models.Count; i++) models[i].SetActive(i == 0);
                animator.avatar = avatars[0];
                animator.applyRootMotion = false;
                fpc.BodyRoot = models[0].transform;

                PlayerModelSelector selector = robot.GetComponent<PlayerModelSelector>();
                if (selector == null) selector = robot.gameObject.AddComponent<PlayerModelSelector>();
                selector.models = models.ToArray();
                selector.avatars = avatars.ToArray();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log($"[Player] PlayerRobot now has {models.Count} pledge models; each player gets a different one.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            DeleteRobotAssets();
        }

        private const string RobotFolder = "Assets/SourceFiles/TimmyRobot";

        /// <summary>
        /// The old robot's model, material and texture aren't used anymore (its footstep sounds were moved to
        /// SoundFX/Footsteps). Deletes the folder once nothing in the project points at it.
        /// </summary>
        private static void DeleteRobotAssets()
        {
            if (!AssetDatabase.IsValidFolder(RobotFolder)) return;
            string[] robotAssets = AssetDatabase.FindAssets("", new[] { RobotFolder }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            var stillUsedBy = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab t:Scene t:Material t:AnimatorController"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith(RobotFolder) || !path.StartsWith("Assets/")) continue;
                if (AssetDatabase.GetDependencies(path, false).Any(d => robotAssets.Contains(d))) stillUsedBy.Add(path);
            }
            if (stillUsedBy.Count > 0)
            {
                Debug.LogWarning("[Player] Kept the robot files: still used by " + string.Join(", ", stillUsedBy));
                return;
            }
            AssetDatabase.DeleteAsset(RobotFolder);
            Debug.Log("[Player] Deleted the old robot model, material and texture (" + RobotFolder + ").");
        }
    }
}
