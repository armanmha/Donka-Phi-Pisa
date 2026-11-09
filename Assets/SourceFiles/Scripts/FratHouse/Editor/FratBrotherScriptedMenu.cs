using DonkaPhiPisa.NPC;
using DonkaPhiPisa.NPC.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.FratHouse.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Frat House > Scripted Frat Brother (Open Scene).
    /// No frat brother roams the house. Instead:
    ///  - the basement one waits in the hazing room and welcomes each pledge at the bottom of the stairs (a chug);
    ///  - a second one stands in the pantry, just outside the doorway to the laundry room. The first time each pledge walks in,
    ///    he jump scares them and it's push-ups. Afterwards he walks to the corner and stays there.
    /// The frat house Rebuild does this too. Safe to run more than once.
    /// </summary>
    public static class FratBrotherScriptedMenu
    {
        private const string PantryBrotherName = "Frat brother (pantry)";
        private const string PantryCornerName = "Frat brother corner (pantry)";
        private const string PantryTrigger = "Frat brother push-ups (pantry)";
        private const string OldTrigger = "Frat brother push-ups (laundry + pantry)";

        // the pantry: x 13-20, z 12-18 (the laundry room is through the door in its left wall, the kitchen through the front)
        // just outside the laundry room's doorway (pantry side; the doorway is in the pantry's left wall, x 13, z 14-15.2)...
        private static readonly Vector3 PantryStand = new Vector3(13.85f, 0f, 14.6f);
        private const float PantryStandYaw = 147f;                                     // ...looking at the door you come in by from the kitchen
        private static readonly Vector3 PantryCorner = new Vector3(19.1f, 0f, 12.7f);  // front-right corner, by the shelves
        private const float PantryCornerYaw = -135f;                                   // looking back into the room
        private static readonly Vector3 PantryTriggerCenter = new Vector3(16.5f, 1.2f, 15f);
        private static readonly Vector3 PantryTriggerSize = new Vector3(6.4f, 2.4f, 5.4f);

        [MenuItem("Tools/Donka Phi Pisa/Frat House/Scripted Frat Brother (Open Scene)", priority = 10)]
        public static void ApplyToOpenScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            GameObject house = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "FratHouse") house = root;
            if (house == null)
            {
                Debug.LogError("[FratBrother] No \"FratHouse\" in the open scene. Open FratHouse_Tutorial first.");
                return;
            }
            Transform tutorial = house.transform.Find("Tutorial");
            if (tutorial == null) tutorial = house.transform;
            UseScriptedBrother(tutorial);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[FratBrother] No one roams the house now: the basement brother welcomes you at the stairs (chug), and a " +
                      "brother in the pantry makes you do push-ups, then goes to the corner. Save the scene (Ctrl+S).");
        }

        /// <summary>Makes the frat brothers scripted-only and sets up the pantry one (house-local coordinates under <paramref name="tutorial"/>).</summary>
        public static void UseScriptedBrother(Transform tutorial)
        {
            Scene scene = tutorial.gameObject.scene;
            foreach (string name in new[] { PantryBrotherName, PantryCornerName, PantryTrigger, OldTrigger })
            {
                Transform old = tutorial.Find(name);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            }

            // every other brother (the basement one): doesn't roam, pops up behind you when called, walks back after
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (FratBrotherNPC brother in root.GetComponentsInChildren<FratBrotherNPC>(true))
            {
                Undo.RecordObject(brother, "Scripted frat brother");
                brother.scriptedOnly = true;
                brother.appearBehindPlayer = true;
                brother.restSpot = null;
                EditorUtility.SetDirty(brother);
            }

            // the pantry brother: already in the room, goes for you from there, then to the corner
            var pantry = (GameObject)PrefabUtility.InstantiatePrefab(FratBrotherSetupMenu.CreatePrefab(), scene);
            Undo.RegisterCreatedObjectUndo(pantry, "Pantry frat brother");
            pantry.name = PantryBrotherName;
            pantry.transform.SetParent(tutorial, false);
            pantry.transform.localPosition = PantryStand;
            pantry.transform.localRotation = Quaternion.Euler(0f, PantryStandYaw, 0f);

            var corner = new GameObject(PantryCornerName).transform;
            Undo.RegisterCreatedObjectUndo(corner.gameObject, "Pantry corner");
            corner.SetParent(tutorial, false);
            corner.localPosition = PantryCorner;
            corner.localRotation = Quaternion.Euler(0f, PantryCornerYaw, 0f);

            FratBrotherNPC npc = pantry.GetComponent<FratBrotherNPC>();
            npc.scriptedOnly = true;
            npc.appearBehindPlayer = false;
            npc.restSpot = corner;
            EditorUtility.SetDirty(npc);

            // the first time each pledge walks into the pantry: push-ups, always
            var go = new GameObject(PantryTrigger);
            Undo.RegisterCreatedObjectUndo(go, "Push-ups trigger");
            go.transform.SetParent(tutorial, false);
            go.transform.localPosition = PantryTriggerCenter;
            FratBrotherIntroTrigger trigger = go.AddComponent<FratBrotherIntroTrigger>();
            trigger.size = PantryTriggerSize;
            trigger.outcome = 0;
            trigger.oncePerPlayer = true;
            trigger.brother = npc;
        }
    }
}
