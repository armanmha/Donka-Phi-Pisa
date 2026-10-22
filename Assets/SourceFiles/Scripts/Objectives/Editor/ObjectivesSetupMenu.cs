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
        [MenuItem("Tools/Donka Phi Pisa/Objectives/Add Objective Tracker To Open Scene", priority = 0)]
        public static void AddTracker()
        {
            Scene scene = SceneManager.GetActiveScene();
            bool existed = FindTracker(scene) != null;
            ObjectiveTracker tracker = EnsureTracker(scene);
            Selection.activeObject = tracker.gameObject;
            Debug.Log(existed
                ? "[Objectives] This scene already has an Objective Tracker; selected it."
                : "[Objectives] Added an Objective Tracker with sample orders. Edit them under Starting Objectives, then save the scene.");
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
            tracker.startingObjectives = new[]
            {
                new ObjectiveDefinition { id = "keg", title = "Bring the keg to the party", goal = 1 },
                new ObjectiveDefinition { id = "list", title = "Find what's on the list", goal = 4 },
                new ObjectiveDefinition { id = "cups", title = "Collect the red cups", goal = 12, optional = true },
            };
            Undo.RegisterCreatedObjectUndo(go, "Add Objective Tracker");
            EditorSceneManager.MarkSceneDirty(scene);
            return tracker;
        }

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
