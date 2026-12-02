using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Objectives.EditorTools
{
    /// <summary>Tools > Donka Phi Pisa > Objectives: puts an objective tracker (with its HUD) in the open scene.</summary>
    public static class ObjectivesSetupMenu
    {
        /// <summary>Menu: adds an Objective Tracker to the open scene and selects it (or just selects the one already there).</summary>
        [MenuItem("Tools/Donka Phi Pisa/Objectives/Add Objective Tracker To Open Scene", priority = 0)]
        public static void AddTracker()
        {
            Scene scene = SceneManager.GetActiveScene();
            bool existed = FindTracker(scene) != null;
            ObjectiveTracker tracker = EnsureTracker(scene);
            Selection.activeObject = tracker.gameObject;
            Debug.Log(existed
                ? "[Objectives] This scene already has an Objective Tracker; selected it."
                : "[Objectives] Added an Objective Tracker. Use 'Use Tutorial Objectives' or 'Use Forest Objectives', or set it up by hand, then save the scene.");
        }

        /// <summary>
        /// Makes sure <paramref name="scene"/> has an Objective Tracker (with its HUD), keeping one that's already there
        /// and its orders. Used by the menu above and by level builders (the frat house Rebuild), so rebuilding a
        /// scene never loses the objectives.
        /// </summary>
        public static ObjectiveTracker EnsureTracker(Scene scene)
        {
            ObjectiveTracker tracker = FindTracker(scene);
            if (tracker != null)
            {
                if (tracker.GetComponent<ObjectivesHUD>() == null) tracker.gameObject.AddComponent<ObjectivesHUD>();
                return tracker;
            }

            var go = new GameObject("Objectives");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<NetworkIdentity>();
            tracker = go.AddComponent<ObjectiveTracker>();
            go.AddComponent<ObjectivesHUD>();
            tracker.selection = ObjectiveSelection.Fixed;
            tracker.startingObjectives = new ObjectiveDefinition[0];
            Undo.RegisterCreatedObjectUndo(go, "Add Objective Tracker");
            EditorSceneManager.MarkSceneDirty(scene);
            return tracker;
        }

        // ---------------- per-level presets ----------------

        public const string ForestPoolPath = "Assets/SourceFiles/Objectives/Forest Objectives.asset";

        [MenuItem("Tools/Donka Phi Pisa/Objectives/Use Tutorial Objectives (open scene)", priority = 20)]
        public static void UseTutorialObjectivesMenu()
        {
            UseTutorialObjectives(SceneManager.GetActiveScene());
            Debug.Log("[Objectives] This scene's orders are now the TP tutorial (grab TP, TP the donkey head, bonus). Save the scene.");
        }

        /// <summary>
        /// The tutorial (phase 1, step 1): grab TP from the kitchen pack, TP the mounted donkey head (opens the
        /// stairwell door for now), and an optional bonus for TPing the ceiling fan and the composite.
        /// The ids match TPRollSetupMenu's ObjectiveTargets and the TutorialGate.
        /// </summary>
        public static ObjectiveTracker UseTutorialObjectives(Scene scene)
        {
            ObjectiveTracker tracker = EnsureTracker(scene);
            Undo.RecordObject(tracker, "Tutorial Objectives");
            tracker.selection = ObjectiveSelection.Fixed;
            tracker.pool = null;
            tracker.startingObjectives = new[]
            {
                new ObjectiveDefinition
                {
                    id = "grab_tp",
                    title = "Grab TP from the kitchen counter",
                    goal = 1,
                    completeOn = ObjectiveEvents.TPGrabbed,
                },
                new ObjectiveDefinition
                {
                    id = "tp_donkey_head",
                    title = "TP the donkey head",
                    goal = 1,
                    completeOn = ObjectiveEvents.TPHit("donkey_head"),
                },
                new ObjectiveDefinition
                {
                    id = "tp_bonus",
                    title = "TP the ceiling fan and the composite", // the HUD adds "Optional: "
                    goal = 2,
                    optional = true,
                    completeOn = ObjectiveEvents.TPBonus,
                },
                new ObjectiveDefinition
                {
                    id = "through_laundry",
                    title = "Sneak through the laundry room",
                    goal = 1,
                    completeOn = ObjectiveEvents.Reached("laundry"),
                },
                new ObjectiveDefinition
                {
                    id = "find_key",
                    title = "Find the hidden basement key on the second floor",
                    goal = 1,
                    completeOn = ObjectiveEvents.PickUp("basement_key"),
                },
                new ObjectiveDefinition
                {
                    id = "unlock_basement",
                    title = "Unlock the basement door",
                    goal = 1,
                    completeOn = ObjectiveEvents.DoorUnlocked("basement"),
                },
                new ObjectiveDefinition
                {
                    id = "find_batteries",
                    title = "Find the batteries in storage",
                    goal = 1,
                    completeOn = ObjectiveEvents.PickUp("battery"),
                },
                new ObjectiveDefinition
                {
                    id = "take_seat",
                    title = "Take a seat in the hazing room",
                    goal = 1,
                    completeOn = ObjectiveEvents.SeatTaken,
                },
            };
            ObjectivesHUD hud = tracker.GetComponent<ObjectivesHUD>();
            if (hud != null)
            {
                Undo.RecordObject(hud, "Tutorial Objectives");
                hud.showLeaveLine = false; // the tutorial isn't about leaving yet
                EditorUtility.SetDirty(hud);
            }
            EditorUtility.SetDirty(tracker);
            EditorSceneManager.MarkSceneDirty(scene);
            return tracker;
        }

        /// <summary>
        /// Menu: the open scene picks 3 random orders + 1 optional from the forest pool each game (makes the pool if missing).
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Objectives/Use Forest Objectives (open scene)", priority = 21)]
        public static void UseForestObjectivesMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            ObjectiveTracker tracker = EnsureTracker(scene);
            Undo.RecordObject(tracker, "Forest Objectives");
            tracker.selection = ObjectiveSelection.RandomFromPool;
            tracker.pool = GetOrCreateForestPool();
            tracker.randomCount = 3;
            tracker.optionalCount = 1;
            tracker.startingObjectives = new ObjectiveDefinition[0];
            EditorUtility.SetDirty(tracker);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeObject = tracker.gameObject;
            Debug.Log($"[Objectives] This scene now picks 3 random orders + 1 optional from {ForestPoolPath}, never repeating. Save the scene.");
        }

        /// <summary>The forest's objective pool (created with the objectives from the Level Objectives doc if missing).</summary>
        public static ObjectivePool GetOrCreateForestPool()
        {
            ObjectivePool pool = AssetDatabase.LoadAssetAtPath<ObjectivePool>(ForestPoolPath);
            if (pool != null) return pool;
            EnsureFolder("Assets/SourceFiles/Objectives");
            pool = ScriptableObject.CreateInstance<ObjectivePool>();
            pool.objectives = new[]
            {
                new ObjectiveDefinition { id = "keg", title = "Bring the keg to the party", goal = 1, completeOn = ObjectiveEvents.KegDelivered },
                new ObjectiveDefinition { id = "scavenger", title = "Find what's on the list", goal = 4, completeOn = ObjectiveEvents.ScavengerItemFound },
                new ObjectiveDefinition { id = "bonfire", title = "Light the bonfire", goal = 1, completeOn = ObjectiveEvents.BonfireLit },
                new ObjectiveDefinition { id = "candles", title = "Light the candle circle", goal = 5, completeOn = ObjectiveEvents.CandleLit },
                new ObjectiveDefinition { id = "pins", title = "Find the pledge pins", goal = 5, completeOn = ObjectiveEvents.PledgePinFound },
                new ObjectiveDefinition { id = "rock", title = "Paint the letters on the rock", goal = 1, completeOn = ObjectiveEvents.RockPainted },
                new ObjectiveDefinition { id = "paddle", title = "Find the broken pledge paddle pieces", goal = 4, completeOn = ObjectiveEvents.PaddlePieceFound },
                new ObjectiveDefinition { id = "cups", title = "Collect the red cups", goal = 12, optional = true, completeOn = ObjectiveEvents.RedCupCollected },
                new ObjectiveDefinition { id = "jacket", title = "Find the lost frat jacket", goal = 1, optional = true, completeOn = ObjectiveEvents.JacketFound },
            };
            AssetDatabase.CreateAsset(pool, ForestPoolPath);
            AssetDatabase.SaveAssets();
            return pool;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        /// <summary>The scene's Objective Tracker (inactive ones too), or null.</summary>
        private static ObjectiveTracker FindTracker(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                ObjectiveTracker t = root.GetComponentInChildren<ObjectiveTracker>(true);
                if (t != null) return t;
            }
            return null;
        }
    }
}
