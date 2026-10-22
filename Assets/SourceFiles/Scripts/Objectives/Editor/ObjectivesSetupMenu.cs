using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.EditorTools
{
    /// <summary>Tools > Donka Phi Pisa > Objectives: puts an objective tracker (with its HUD) in the open scene.</summary>
    public static class ObjectivesSetupMenu
    {
        [MenuItem("Tools/Donka Phi Pisa/Objectives/Add Objective Tracker To Open Scene", priority = 0)]
        public static void AddTracker()
        {
            ObjectiveTracker existing = Object.FindFirstObjectByType<ObjectiveTracker>();
            if (existing != null)
            {
                Selection.activeObject = existing.gameObject;
                Debug.Log("[Objectives] This scene already has an Objective Tracker; selected it.");
                return;
            }

            var go = new GameObject("Objectives");
            go.AddComponent<NetworkIdentity>();
            ObjectiveTracker tracker = go.AddComponent<ObjectiveTracker>();
            go.AddComponent<ObjectivesHUD>();
            tracker.startingObjectives = new[]
            {
                new ObjectiveDefinition { id = "keg", title = "Bring the keg to the party", goal = 1 },
                new ObjectiveDefinition { id = "list", title = "Find what's on the list", goal = 4 },
                new ObjectiveDefinition { id = "cups", title = "Collect the red cups", goal = 12, optional = true },
            };

            Undo.RegisterCreatedObjectUndo(go, "Add Objective Tracker");
            Selection.activeObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
            Debug.Log("[Objectives] Added an Objective Tracker with sample orders. Edit them under Starting Objectives, then save the scene.");
        }
    }
}
