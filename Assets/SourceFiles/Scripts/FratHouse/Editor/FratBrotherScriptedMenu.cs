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
    ///  - room brothers stand in a room. The first time each pledge walks in, he jump scares them and hazes them with
    ///    his one minigame, then walks to the room's corner and stays there:
    ///      pantry (just outside the laundry doorway)       push-ups
    ///      upstairs bedroom 1, bathroom, bedroom 2          rock paper scissors
    /// The frat house Rebuild does this too. Safe to run more than once.
    /// </summary>
    public static class FratBrotherScriptedMenu
    {
        private const int PushUps = 0, RockPaperScissors = 2; // minigame numbers (FratBrotherIntroTrigger.outcome)
        private const float U = 3.2f;                         // upstairs floor height (house-local)

        /// <summary>A brother who waits in a room (house-local coordinates).</summary>
        private struct RoomBrother
        {
            public string room;
            public Vector3 stand; public float standYaw;   // where he waits, facing the way pledges come in
            public Vector3 corner; public float cornerYaw; // where he goes after the minigame
            public Vector3 zoneCenter, zoneSize;           // walking in here sets him off
            public int minigame;
        }

        private static readonly RoomBrother[] Rooms =
        {
            // pantry (x 13-20, z 12-18): just outside the laundry doorway (left wall, z 14-15.2), looking at the kitchen door
            new RoomBrother
            {
                room = "pantry", minigame = PushUps,
                stand = new Vector3(13.85f, 0f, 14.6f), standYaw = 147f,
                corner = new Vector3(19.1f, 0f, 12.7f), cornerYaw = -135f,
                zoneCenter = new Vector3(16.5f, 1.2f, 15f), zoneSize = new Vector3(6.4f, 2.4f, 5.4f),
            },
            // upstairs bedroom 1 (x 0-7, z 12-18, door at x 2.7-3.7): between the beds and the desk, facing the door
            new RoomBrother
            {
                room = "bedroom 1", minigame = RockPaperScissors,
                stand = new Vector3(3.8f, U, 15.2f), standYaw = 180f,
                corner = new Vector3(5.2f, U, 17.4f), cornerYaw = -160f,
                zoneCenter = new Vector3(3.5f, U + 1.2f, 15.05f), zoneSize = new Vector3(6.4f, 2.4f, 5.5f),
            },
            // upstairs bathroom (x 7-13, z 12-18, door at x 7.3-8.2): in the middle, facing the door
            new RoomBrother
            {
                room = "upstairs bathroom", minigame = RockPaperScissors,
                stand = new Vector3(10f, U, 14.8f), standYaw = -141f,
                corner = new Vector3(12.3f, U, 15.6f), cornerYaw = -128f,
                zoneCenter = new Vector3(10f, U + 1.2f, 15.05f), zoneSize = new Vector3(5.4f, 2.4f, 5.5f),
            },
            // upstairs bedroom 2 (x 13-20, z 12-18, door at x 16-17): in the middle, facing the door
            new RoomBrother
            {
                room = "bedroom 2", minigame = RockPaperScissors,
                stand = new Vector3(16.5f, U, 15.2f), standYaw = 180f,
                corner = new Vector3(14.0f, U, 17.4f), cornerYaw = 155f,
                zoneCenter = new Vector3(16.5f, U + 1.2f, 15.05f), zoneSize = new Vector3(6.4f, 2.4f, 5.5f),
            },
        };

        private static string BrotherName(RoomBrother r) => $"Frat brother ({r.room})";
        private static string CornerName(RoomBrother r) => $"Frat brother corner ({r.room})";
        private static string ZoneName(RoomBrother r) => $"Frat brother {(r.minigame == PushUps ? "push-ups" : "rock paper scissors")} ({r.room})";
        private const string OldTrigger = "Frat brother push-ups (laundry + pantry)"; // an earlier version

        /// <summary>Finds the FratHouse in the open scene and runs <see cref="UseScriptedBrother"/> on its Tutorial object (or the house itself).</summary>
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
            Debug.Log("[FratBrother] No one roams the house now: basement stairs (chug), pantry (push-ups), and the three " +
                      "upstairs rooms (rock paper scissors). Each goes to his corner afterwards. Save the scene (Ctrl+S).");
        }

        /// <summary>Makes the frat brothers scripted-only and (re)creates the room brothers under <paramref name="tutorial"/>.</summary>
        public static void UseScriptedBrother(Transform tutorial)
        {
            Scene scene = tutorial.gameObject.scene;

            // clear out the room brothers from a previous run
            foreach (RoomBrother r in Rooms)
                foreach (string name in new[] { BrotherName(r), CornerName(r), ZoneName(r) })
                    RemoveChild(tutorial, name);
            RemoveChild(tutorial, OldTrigger);
            RemoveChild(tutorial, "Frat brother push-ups (pantry)");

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

            // the basement welcome is where pledges get their flashlight (they start the level without one)
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (FratBrotherIntroTrigger intro in root.GetComponentsInChildren<FratBrotherIntroTrigger>(true))
            {
                if (!intro.name.Contains("basement")) continue;
                Undo.RecordObject(intro, "Flashlight unlock");
                intro.unlocksFlashlight = true;
                EditorUtility.SetDirty(intro);
            }

            GameObject prefab = FratBrotherSetupMenu.CreatePrefab();
            foreach (RoomBrother r in Rooms) AddRoomBrother(tutorial, prefab, r);
        }

        /// <summary>
        /// Places one room brother: the brother where he waits, his corner to walk to afterwards, and a trigger zone that
        /// starts his minigame the first time each pledge walks in.
        /// </summary>
        private static void AddRoomBrother(Transform tutorial, GameObject prefab, RoomBrother r)
        {
            // he's already in the room and goes for you from where he stands, then to the corner
            var brother = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tutorial.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(brother, "Room frat brother");
            brother.name = BrotherName(r);
            brother.transform.SetParent(tutorial, false);
            brother.transform.localPosition = r.stand;
            brother.transform.localRotation = Quaternion.Euler(0f, r.standYaw, 0f);

            var corner = new GameObject(CornerName(r)).transform;
            Undo.RegisterCreatedObjectUndo(corner.gameObject, "Room corner");
            corner.SetParent(tutorial, false);
            corner.localPosition = r.corner;
            corner.localRotation = Quaternion.Euler(0f, r.cornerYaw, 0f);

            FratBrotherNPC npc = brother.GetComponent<FratBrotherNPC>();
            npc.scriptedOnly = true;
            npc.appearBehindPlayer = false;
            npc.restSpot = corner;
            EditorUtility.SetDirty(npc);

            // the first time each pledge walks into the room: his minigame, always
            var zone = new GameObject(ZoneName(r));
            Undo.RegisterCreatedObjectUndo(zone, "Room trigger");
            zone.transform.SetParent(tutorial, false);
            zone.transform.localPosition = r.zoneCenter;
            FratBrotherIntroTrigger trigger = zone.AddComponent<FratBrotherIntroTrigger>();
            trigger.size = r.zoneSize;
            trigger.outcome = r.minigame;
            trigger.oncePerPlayer = true;
            trigger.brother = npc;
        }

        /// <summary>Deletes every child of <paramref name="parent"/> with that name (undoable).</summary>
        private static void RemoveChild(Transform parent, string name)
        {
            Transform old = parent.Find(name);
            while (old != null)
            {
                Undo.DestroyObjectImmediate(old.gameObject);
                old = parent.Find(name);
            }
        }
    }
}
