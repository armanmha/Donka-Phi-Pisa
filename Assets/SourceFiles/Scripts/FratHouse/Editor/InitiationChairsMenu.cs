using System.Collections.Generic;
using System.Linq;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.FratHouse.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Frat House > Add Initiation Chairs (Open Scene).
    /// Replaces the single chair in the basement hazing room with a row of 4 (one per pledge). [E] Sit, once you've
    /// put new batteries in your flashlight. When every pledge is seated: fade to black, then the forest (Forest1).
    /// Also makes sure Forest1 is in the build's scene list (Mirror can only change to scenes in it).
    /// The frat house Rebuild does this too. Safe to run more than once.
    /// </summary>
    public static class InitiationChairsMenu
    {
        private const float B = -3.2f;                 // basement floor (house-local)
        private const string GroupName = "Initiation chairs (hazing room)";
        private const string ForestScene = "Assets/Scenes/Forest1.unity";

        // the old chair was at (16, B, 6), back to the paddle wall, facing the doorway (-x): a row of 4 along z around it
        private static readonly float[] RowZ = { 4.2f, 5.4f, 6.6f, 7.8f };
        private const float RowX = 16f;

        /// <summary>
        /// Menu: in the open frat house, deletes the old single hazing-room chair, places the row of 4 initiation chairs
        /// and switches the scene to the tutorial objectives. Logs an error if there's no FratHouse in the scene.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Frat House/Add Initiation Chairs (Open Scene)", priority = 11)]
        public static void ApplyToOpenScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            GameObject house = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "FratHouse");
            if (house == null)
            {
                Debug.LogError("[Chairs] No \"FratHouse\" in the open scene. Open FratHouse_Tutorial first.");
                return;
            }
            Transform tutorial = house.transform.Find("Tutorial");
            if (tutorial == null) tutorial = house.transform;

            // the old single chair (furniture, not interactive)
            var old = new List<GameObject>();
            foreach (Transform t in house.GetComponentsInChildren<Transform>(true))
                if (t.parent != null && t.parent.name == "Hazing room" &&
                    (t.name == "Chair seat" || t.name == "Chair back" || t.name == "Chair leg" || t.name == "Rope"))
                    old.Add(t.gameObject);
            foreach (GameObject go in old) Undo.DestroyObjectImmediate(go);

            PlaceChairs(tutorial);
            DonkaPhiPisa.Objectives.EditorTools.ObjectivesSetupMenu.UseTutorialObjectives(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Chairs] 4 chairs in the hazing room: sit (after new batteries) and once everyone's seated it fades " +
                      "to the forest. Save the scene (Ctrl+S).");
        }

        /// <summary>Puts the row of chairs under <paramref name="tutorial"/> (house-local coordinates). Replaces an older copy.</summary>
        public static void PlaceChairs(Transform tutorial)
        {
            Transform previous = tutorial.Find(GroupName);
            if (previous != null) Undo.DestroyObjectImmediate(previous.gameObject);

            var group = new GameObject(GroupName).transform;
            Undo.RegisterCreatedObjectUndo(group.gameObject, "Initiation chairs");
            group.SetParent(tutorial, false);

            Material wood = Mat("Wood"), rope = Mat("Cardboard");
            for (int i = 0; i < RowZ.Length; i++) Chair(group, $"Chair {i + 1}", new Vector3(RowX, B, RowZ[i]), wood, rope);
            EnsureForestInBuild();
        }

        /// <summary>A wooden chair facing -x (toward the hazing room door), with a rope across the seat.</summary>
        private static void Chair(Transform parent, string name, Vector3 pos, Material wood, Material rope)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(0f, -90f, 0f); // its forward (+z) points at -x

            Box(root.transform, "Seat", new Vector3(0f, 0.45f, 0f), new Vector3(0.5f, 0.06f, 0.5f), wood);
            Box(root.transform, "Back", new Vector3(0f, 0.8f, -0.23f), new Vector3(0.5f, 0.7f, 0.05f), wood);
            foreach (Vector2 o in new[] { new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(-0.2f, 0.2f), new Vector2(0.2f, 0.2f) })
                Box(root.transform, "Leg", new Vector3(o.x, 0.21f, o.y), new Vector3(0.04f, 0.42f, 0.04f), wood);
            Box(root.transform, "Rope", new Vector3(0f, 0.48f, 0f), new Vector3(0.05f, 0.05f, 0.52f), rope);

            // a trigger box to look at for [E] Sit (a trigger, so the seated player isn't pushed out of the chair)
            BoxCollider c = root.AddComponent<BoxCollider>();
            c.isTrigger = true;
            c.center = new Vector3(0f, 0.6f, -0.02f);
            c.size = new Vector3(0.55f, 1.2f, 0.55f);

            var seat = new GameObject("Seat point").transform;
            seat.SetParent(root.transform, false);
            seat.localPosition = new Vector3(0f, 0f, 0.05f); // the player's feet, just in front of the chair back

            root.AddComponent<NetworkIdentity>();
            InitiationChair chair = root.AddComponent<InitiationChair>();
            chair.seatPoint = seat;
            Undo.RegisterCreatedObjectUndo(root, "Initiation chair");
        }

        /// <summary>A plain cube part with its collider removed (the chair's one trigger box is added separately).</summary>
        private static void Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Material Mat(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"Assets/SourceFiles/Materials/FratHouse/{name}.mat");

        /// <summary>Mirror can only change to scenes in the build list: add the forest if it's missing.</summary>
        private static void EnsureForestInBuild()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ForestScene) == null)
            {
                Debug.LogWarning($"[Chairs] {ForestScene} not found; set Next Scene on the chairs to your forest scene and add it to the build.");
                return;
            }
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ForestScene)) return;
            scenes.Add(new EditorBuildSettingsScene(ForestScene, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"[Chairs] Added {ForestScene} to the build's scene list (needed to load it).");
        }
    }
}
