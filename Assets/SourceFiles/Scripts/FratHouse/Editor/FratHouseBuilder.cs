using System.Linq;
using DonkaPhiPisa.Consumables.EditorTools;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Items.EditorTools;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.NPC.EditorTools;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.FratHouse.EditorTools
{
    /// <summary>
    /// Builds the tutorial frat house: Tools > Donka Phi Pisa > Frat House.
    ///
    ///  BASEMENT (y -3.2)  rec room, the hazing room (chair under a bare bulb, paddles on the wall), storage
    ///  GROUND   (y 0)     living room (spawn), foyer with the main stairs, kitchen behind a crouch beam,
    ///                     bathroom, laundry, pantry, and the stairwell down to the basement
    ///  UPSTAIRS (y 3.2)   chapter room landing, two big bedrooms, bathroom
    ///
    /// Tutorial route: spawn in the living room (move/look/sprint) -> foyer table (pick up/drop) ->
    /// crouch under the beam into the kitchen (grab TP, TP the donkey head) -> stairwell (flashlight) -> basement,
    /// where the frat brother welcomes each pledge with a jump scare and a chug.
    ///
    /// Everything is generated from simple shapes; change the numbers here and run "Rebuild" to iterate.
    /// Real models can replace the pieces later.
    /// </summary>
    public static partial class FratHouseBuilder
    {
        private const string SourceScene = "Assets/Scenes/GetStarted_Scene.unity";
        private const string ScenePath = "Assets/Scenes/FratHouse_Tutorial.unity";
        private const string RootName = "FratHouse";
        private const string Menu = "Tools/Donka Phi Pisa/Frat House/";

        // level geometry from the test scene that the house replaces
        private static readonly string[] OldLevelRoots =
            { "Ground", "01_Box_Yellow", "02_Box_Orange", "03_Box_Orange", "04_Box_Red", "Collectibles", "Test Damage Zone", "Tutorial", "Items", "Consumables" };

        // footprint + heights (house-local metres)
        private const float W = 20f, D = 18f;
        private const float Ceil = 3.0f;             // floor to ceiling
        private const float SlabT = 0.2f;            // floor thickness
        private const float ExtT = 0.25f, IntT = 0.15f;
        private const float G = 0f, U = 3.2f, B = -3.2f;  // floor tops: ground, upstairs, basement
        private const int Steps = 16;
        private const float Rise = 0.2f, Tread = 0.28f;

        private static readonly Rect MainStairHole = Rect.MinMaxRect(11.2f, 3.5f, 12.8f, 3.5f + Steps * Tread);
        private static readonly Rect BasementStairHole = Rect.MinMaxRect(0.4f, 13f, 2.0f, 13f + Steps * Tread);

        // =====================================================================
        // Menu
        // =====================================================================

        [MenuItem(Menu + "Create Frat House Tutorial Scene", priority = 0)]
        public static void CreateScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[FratHouse] Leave Play mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                if (!EditorUtility.DisplayDialog("Frat House", $"{ScenePath} already exists. Replace it with a fresh copy?\n\n" +
                        "(To keep your edits and just regenerate the house, use 'Rebuild House In Open Scene' instead.)", "Replace", "Cancel"))
                    return;
                AssetDatabase.DeleteAsset(ScenePath);
            }

            // start from the test scene so the NetworkManager, lighting, post-processing, revive point etc. come along
            if (!AssetDatabase.CopyAsset(SourceScene, ScenePath)) { Debug.LogError($"[FratHouse] Couldn't copy {SourceScene}"); return; }
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                bool oldLevel = OldLevelRoots.Contains(root.name) || root.GetComponentInChildren<FratBrotherNPC>(true) != null;
                if (oldLevel) Object.DestroyImmediate(root);
            }

            Build(scene);
            AddToBuildSettings();
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[FratHouse] Created {ScenePath}. Press Play and Host to walk around. " +
                      "Change FratHouseBuilder.cs and use 'Rebuild House In Open Scene' to iterate.");
        }

        [MenuItem(Menu + "Rebuild House In Open Scene", priority = 1)]
        public static void Rebuild()
        {
            if (Application.isPlaying) { Debug.LogWarning("[FratHouse] Leave Play mode first."); return; }
            Scene scene = SceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == RootName) Object.DestroyImmediate(root);
            Build(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[FratHouse] Rebuilt. Save the scene (Cmd/Ctrl+S).");
        }

        private static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // =====================================================================
        // Build
        // =====================================================================

        private static void Build(Scene scene)
        {
            CreateMaterials();
            ConsumableSetupMenu.CreateItemAndPrefab(); // make sure Fermented Donkey Juice exists
            BasketballSetupMenu.CreateItemAndPrefab();
            PingPongBallSetupMenu.RegisterWithNetworkManager(); // creates it too
            TPRollSetupMenu.SetUp(); // TP roll, its pack and the kitchen TP targets

            // house-local (0,0,0) = front-left corner; centred on the world origin
            var rootGo = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(rootGo, scene);
            Transform root = rootGo.transform;
            root.position = new Vector3(-W * 0.5f, 0f, -D * 0.5f);

            Transform structure = Group(root, "Structure", Vector3.zero);
            BuildYard(structure);
            BuildBasementShell(structure);
            BuildGroundShell(structure);
            BuildUpstairsShell(structure);
            BuildRoof(structure);

            Transform furniture = Group(root, "Furniture", Vector3.zero);
            FurnishGround(furniture);
            FurnishUpstairs(furniture);
            FurnishBasement(furniture);
            FurnishYard(furniture);

            Transform lights = Group(root, "Lights", Vector3.zero);
            BuildLights(lights);

            Transform tutorial = Group(root, "Tutorial", Vector3.zero);
            BuildTutorial(tutorial, scene);

            MarkStatic(structure);
            MarkStatic(furniture);

            // tonight's orders + their HUD (outside the house root): the tutorial always has the one order below
            DonkaPhiPisa.Objectives.EditorTools.ObjectivesSetupMenu.UseTutorialObjectives(scene); // grab TP, TP the donkey head (+ bonus)

            Selection.activeGameObject = rootGo;
        }

        // =====================================================================
        // Structure
        // =====================================================================

        private static void BuildYard(Transform p)
        {
            Transform yard = Group(p, "Yard", Vector3.zero);
            Slab(yard, "Lawn", -15f, -20f, 35f, 33f, 0f, 0.3f, "Grass", true, Rect.MinMaxRect(0f, 0f, W, D));
            Box(yard, "Front path", new Vector3(10f, 0.006f, -9f), new Vector3(1.4f, 0.01f, 13f), "Dirt", false);

            // porch
            Box(yard, "Porch deck", new Vector3(10f, 0.075f, -1.25f), new Vector3(8f, 0.15f, 2.5f), "Wood");
            Box(yard, "Porch roof", new Vector3(10f, 3.075f, -1.3f), new Vector3(8.4f, 0.15f, 2.8f), "Roof");
            foreach (float x in new[] { 6.25f, 13.75f })
                Box(yard, "Porch post", new Vector3(x, 1.6f, -2.3f), new Vector3(0.18f, 2.9f, 0.18f), "Trim");

            // fence around the yard (no way out yet: the forest comes later)
            Transform fence = Group(yard, "Fence", Vector3.zero);
            float fx0 = -14.5f, fx1 = 34.5f, fz0 = -19.5f, fz1 = 32.5f;
            FenceRun(fence, new Vector3(fx0, 0f, fz0), new Vector3(fx1, 0f, fz0));
            FenceRun(fence, new Vector3(fx0, 0f, fz1), new Vector3(fx1, 0f, fz1));
            FenceRun(fence, new Vector3(fx0, 0f, fz0), new Vector3(fx0, 0f, fz1));
            FenceRun(fence, new Vector3(fx1, 0f, fz0), new Vector3(fx1, 0f, fz1));
        }

        private static void FenceRun(Transform p, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            bool alongX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
            Vector3 mid = (a + b) * 0.5f;
            int posts = Mathf.CeilToInt(len / 2.5f) + 1;
            for (int i = 0; i < posts; i++)
                Box(p, "Fence post", Vector3.Lerp(a, b, i / (float)(posts - 1)) + Vector3.up * 0.9f, new Vector3(0.12f, 1.8f, 0.12f), "Plank", false);
            foreach (float y in new[] { 0.55f, 1.4f })
                Box(p, "Fence rail", mid + Vector3.up * y, alongX ? new Vector3(len, 0.12f, 0.05f) : new Vector3(0.05f, 0.12f, len), "Plank", false);
            Blocker(p, "Fence collider", mid + Vector3.up * 1.5f, alongX ? new Vector3(len, 3f, 0.2f) : new Vector3(0.2f, 3f, len));
        }

        private static void BuildBasementShell(Transform p)
        {
            Transform g = Group(p, "Basement", Vector3.zero);
            Slab(g, "Basement floor", 0f, 0f, W, D, B, SlabT, "Concrete", true);

            // foundation walls
            WallX(g, "Front wall", 0f, 0f, W, B, Ceil, ExtT, "Concrete", "Concrete", -1);
            WallX(g, "Back wall", D, 0f, W, B, Ceil, ExtT, "Concrete", "Concrete", 1);
            WallZ(g, "Left wall", 0f, 0f, D, B, Ceil, ExtT, "Concrete", "Concrete", -1);
            WallZ(g, "Right wall", W, 0f, D, B, Ceil, ExtT, "Concrete", "Concrete", 1);

            // the hazing room (right front) and storage (back)
            WallZ(g, "Hazing room wall", 10f, 0f, 12f, B, Ceil, IntT, "Concrete", null, 0, Door(5f, 1.4f));
            WallX(g, "Storage wall", 12f, 2.1f, W, B, Ceil, IntT, "Concrete", null, 0, Door(12f, 1.2f));
            WallZ(g, "Stair wall", 2.1f, 12f, D, B, Ceil, IntT, "Concrete", null, 0);

            Stairs(g, "Basement stairs", BasementStairHole.xMin, BasementStairHole.xMax, BasementStairHole.yMin, B, Steps, Rise, Tread, "Wood");

            // pillars and exposed joists
            foreach (Vector2 c in new[] { new Vector2(5f, 4f), new Vector2(5f, 8.5f), new Vector2(15f, 3f), new Vector2(15f, 9f), new Vector2(8f, 15f), new Vector2(15f, 15f) })
                Box(g, "Pillar", new Vector3(c.x, B + Ceil * 0.5f, c.y), new Vector3(0.35f, Ceil, 0.35f), "Concrete");
            Transform joists = Group(g, "Joists", Vector3.zero);
            for (float x = 0.6f; x < W; x += 1.2f)
                Box(joists, "Joist", new Vector3(x, -SlabT - 0.12f, D * 0.5f), new Vector3(0.1f, 0.24f, D), "Wood", false);
        }

        private static void BuildGroundShell(Transform p)
        {
            Transform g = Group(p, "Ground floor", Vector3.zero);
            Slab(g, "Ground floor", 0f, 0f, W, D, G, SlabT, "WoodFloor", true, BasementStairHole);
            Finish(g, "Kitchen tile", 13f, 0f, W, 12f, G, "Tile");
            Finish(g, "Bathroom tile", 5f, 12f, 9f, D, G, "Tile");
            Finish(g, "Pantry + laundry floor", 9f, 12f, W, D, G, "Concrete");

            // exterior
            WallX(g, "Front wall", 0f, 0f, W, G, Ceil, ExtT, "WallPaint", "Siding", -1,
                Window(1.5f, 1.6f), Window(4.4f, 1.6f, boarded: false), Door(9.4f, 1.2f), Window(15f, 1.6f), Window(17.4f, 1.6f));
            WallX(g, "Back wall", D, 0f, W, G, Ceil, ExtT, "WallPaint", "Siding", 1,
                Window(6.5f, 1f, 1.5f, 2.1f), Window(10.5f, 1.2f), Window(16f, 1.4f));
            WallZ(g, "Left wall", 0f, 0f, D, G, Ceil, ExtT, "WallPaint", "Siding", -1, Window(3f, 1.6f), Window(7.5f, 1.6f));
            WallZ(g, "Right wall", W, 0f, D, G, Ceil, ExtT, "WallPaint", "Siding", 1, Window(5f, 1.6f), Window(15f, 1.2f));

            // the front door is shut and boarded from the inside: pledges don't get to leave
            Transform door = Group(g, "Front door (locked)", new Vector3(10f, G, 0f));
            Box(door, "Door", new Vector3(0f, DoorHeight * 0.5f, 0f), new Vector3(1.2f, DoorHeight, 0.06f), "DarkWood");
            Ball(door, "Knob (outside)", new Vector3(0.45f, 1.0f, -0.07f), 0.07f, "Metal");
            Ball(door, "Knob (inside)", new Vector3(0.45f, 1.0f, 0.07f), 0.07f, "Metal");
            for (int i = 0; i < 3; i++)
                Box(door, "Board", new Vector3(0f, 0.6f + i * 0.6f, 0.11f), new Vector3(1.5f, 0.15f, 0.04f), "Plank", false,
                    Quaternion.Euler(0f, 0f, i % 2 == 0 ? 8f : -6f));
            Box(door, "Frame top", new Vector3(0f, DoorHeight + 0.05f, 0f), new Vector3(1.4f, 0.1f, ExtT + 0.04f), "Trim", false);
            Box(door, "Frame side", new Vector3(-0.65f, DoorHeight * 0.5f, 0f), new Vector3(0.1f, DoorHeight, ExtT + 0.04f), "Trim", false);
            Box(door, "Frame side", new Vector3(0.65f, DoorHeight * 0.5f, 0f), new Vector3(0.1f, DoorHeight, ExtT + 0.04f), "Trim", false);

            // the stairwell door stays shut until the donkey head in the kitchen is TP'd (TutorialGate)
            Transform gate = Group(g, "Stairwell door (tutorial gate)", new Vector3(3f, G, 12f));
            Transform hinge = Group(gate, "Hinge", Vector3.zero);
            Box(hinge, "Door", new Vector3(0.6f, DoorHeight * 0.5f, 0f), new Vector3(1.18f, DoorHeight, 0.05f), "DarkWood");
            Ball(hinge, "Knob", new Vector3(1.05f, 1.0f, -0.05f), 0.07f, "Metal");
            Ball(hinge, "Knob", new Vector3(1.05f, 1.0f, 0.05f), 0.07f, "Metal");
            Box(hinge, "Padlock", new Vector3(1.0f, 1.25f, -0.06f), new Vector3(0.08f, 0.1f, 0.04f), "Metal", false);
            TutorialGate tutorialGate = gate.gameObject.AddComponent<TutorialGate>();
            tutorialGate.hinge = hinge;
            TPRollSetupMenu.SetUpGate(tutorialGate);

            // interior
            WallZ(g, "Living | foyer", 7f, 0f, 12f, G, Ceil, IntT, "WallPaint", null, 0, Arch(3f, 7f));
            WallZ(g, "Foyer | kitchen", 13f, 0f, 12f, G, Ceil, IntT, "WallPaint", null, 0, Arch(1f, 3f));
            WallX(g, "Front rooms | back rooms", 12f, 0f, W, G, Ceil, IntT, "WallPaint", null, 0,
                Door(3f, 1.2f), Door(7.4f, 0.9f), Door(10f, 1f), Door(15f, 1.2f));
            WallZ(g, "Stairwell | bathroom", 5f, 12f, D, G, Ceil, IntT, "WallPaint", null, 0);
            WallZ(g, "Bathroom | laundry", 9f, 12f, D, G, Ceil, IntT, "WallPaint", null, 0);
            WallZ(g, "Laundry | pantry", 13f, 12f, D, G, Ceil, IntT, "WallPaint", null, 0, Door(14f, 1.2f));

            // ceiling under the upstairs floor
            Slab(g, "Ceiling", 0f, 0f, W, D, U - SlabT - 0.001f, 0.01f, "Ceiling", false, MainStairHole);

            // main stairs in the foyer, and railings around the basement stairwell
            Stairs(g, "Main stairs", MainStairHole.xMin, MainStairHole.xMax, MainStairHole.yMin, G, Steps, Rise, Tread, "DarkWood");
            Railing(g, "Stairwell railing (side)", new Vector3(BasementStairHole.xMax, G, BasementStairHole.yMin), new Vector3(BasementStairHole.xMax, G, BasementStairHole.yMax));
            Railing(g, "Stairwell railing (front)", new Vector3(BasementStairHole.xMin, G, BasementStairHole.yMin), new Vector3(BasementStairHole.xMax, G, BasementStairHole.yMin));

            // the crouch beam: a fallen beam across the kitchen doorway (stand = 1.8 m won't fit, crouch = 1.0 m will)
            Box(g, "Fallen beam (crouch under)", new Vector3(13f, 1.4f, 2f), new Vector3(0.3f, 0.25f, 2.3f), "Wood", true, Quaternion.Euler(4f, 0f, 0f));
            Box(g, "Fallen beam debris", new Vector3(12.4f, 0.15f, 0.5f), new Vector3(0.12f, 0.12f, 1.4f), "Plank", false, Quaternion.Euler(0f, 30f, 12f));
        }

        private static void BuildUpstairsShell(Transform p)
        {
            Transform g = Group(p, "Upstairs", Vector3.zero);
            Slab(g, "Upstairs floor", 0f, 0f, W, D, U, SlabT, "WoodFloor", true, MainStairHole);
            // party room (x 0-20, z 0-12) keeps the wood floor; carpet in the back bedrooms
            Finish(g, "Bedroom carpet (left)", 0f, 12f, 7f, D, U, "Carpet");
            Finish(g, "Bedroom carpet (right)", 13f, 12f, W, D, U, "Carpet");
            Finish(g, "Bathroom tile", 7f, 12f, 13f, D, U, "Tile");

            WallX(g, "Front wall", 0f, 0f, W, U, Ceil, ExtT, "WallUp", "Siding", -1,
                Window(1.5f, 1.6f), Window(4.4f, 1.6f), Window(7.6f, 1.2f), Window(11.2f, 1.2f), Window(15f, 1.6f, boarded: false), Window(17.4f, 1.6f));
            WallX(g, "Back wall", D, 0f, W, U, Ceil, ExtT, "WallUp", "Siding", 1, Window(2.5f, 1.6f), Window(9.5f, 1f, 1.4f, 2.1f), Window(16f, 1.6f));
            WallZ(g, "Left wall", 0f, 0f, D, U, Ceil, ExtT, "WallUp", "Siding", -1, Window(4f, 1.6f), Window(13.5f, 1.6f));
            WallZ(g, "Right wall", W, 0f, D, U, Ceil, ExtT, "WallUp", "Siding", 1, Window(4f, 1.6f), Window(13.5f, 1.6f));

            // PARTY FLOOR: the front two-thirds (z 0-12) is one open room; bedrooms + bathroom along the back
            WallX(g, "Party room | back rooms", 12f, 0f, W, U, Ceil, IntT, "WallUp", null, 0,
                Door(2.7f, 1f), Door(7.3f, 0.9f), Door(16f, 1f));
            WallZ(g, "Bedroom 1 | bathroom", 7f, 12f, D, U, Ceil, IntT, "WallUp", null, 0);
            WallZ(g, "Bathroom | bedroom 2", 13f, 12f, D, U, Ceil, IntT, "WallUp", null, 0);

            Slab(g, "Ceiling", 0f, 0f, W, D, U + Ceil + 0.001f, 0.01f, "Ceiling", false);

            // railings around the stair opening (open at the back where the stairs arrive)
            Railing(g, "Stair railing (left)", new Vector3(MainStairHole.xMin, U, MainStairHole.yMin), new Vector3(MainStairHole.xMin, U, MainStairHole.yMax));
            Railing(g, "Stair railing (front)", new Vector3(MainStairHole.xMin, U, MainStairHole.yMin), new Vector3(MainStairHole.xMax, U, MainStairHole.yMin));
            Railing(g, "Stair railing (right)", new Vector3(MainStairHole.xMax, U, MainStairHole.yMin), new Vector3(MainStairHole.xMax, U, MainStairHole.yMax));
        }

        private static void BuildRoof(Transform p)
        {
            Transform g = Group(p, "Roof", Vector3.zero);
            float top = U + Ceil;
            Slab(g, "Attic floor", 0f, 0f, W, D, top + SlabT, SlabT, "Ceiling", true);

            const float pitch = 22f, overhang = 0.5f;
            float half = D * 0.5f + overhang;
            float rise = half * Mathf.Tan(pitch * Mathf.Deg2Rad);
            float len = half / Mathf.Cos(pitch * Mathf.Deg2Rad);
            float baseY = top + SlabT;
            Box(g, "Roof (front)", new Vector3(W * 0.5f, baseY + rise * 0.5f, D * 0.5f - half * 0.5f), new Vector3(W + 1f, 0.15f, len), "Roof", false, Quaternion.Euler(-pitch, 0f, 0f));
            Box(g, "Roof (back)", new Vector3(W * 0.5f, baseY + rise * 0.5f, D * 0.5f + half * 0.5f), new Vector3(W + 1f, 0.15f, len), "Roof", false, Quaternion.Euler(pitch, 0f, 0f));

            Mesh gable = GableMesh(D, D * 0.5f * Mathf.Tan(pitch * Mathf.Deg2Rad), ExtT);
            foreach (float x in new[] { 0f, W })
            {
                var go = new GameObject("Gable end");
                go.transform.SetParent(g, false);
                go.transform.localPosition = new Vector3(x, baseY, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = gable;
                go.AddComponent<MeshRenderer>().sharedMaterial = _mats["Siding"];
            }
            Box(g, "Chimney", new Vector3(16f, baseY + rise * 0.6f, 12f), new Vector3(0.9f, 3.2f, 0.9f), "Brick", false);
        }

        // =====================================================================
        // Furniture
        // =====================================================================

        private static void FurnishGround(Transform p)
        {
            // ---- living room (x 0-7, z 0-12): where pledges wake up ----
            Transform lr = Group(p, "Living room", Vector3.zero);
            Box(lr, "Rug", new Vector3(3.3f, G + 0.02f, 6f), new Vector3(4.2f, 0.01f, 5f), "FabricRed", false);
            Box(lr, "TV stand", new Vector3(0.45f, G + 0.3f, 6f), new Vector3(0.5f, 0.6f, 1.6f), "DarkWood");
            Box(lr, "TV", new Vector3(0.5f, G + 1.05f, 6f), new Vector3(0.08f, 0.75f, 1.3f), "Black");
            Box(lr, "TV screen", new Vector3(0.55f, G + 1.05f, 6f), new Vector3(0.01f, 0.66f, 1.2f), "Screen", false);
            Couch(lr, new Vector3(4.8f, G, 6f), 90f, 2.6f, "Fabric");      // facing the TV
            Box(lr, "Coffee table", new Vector3(2.8f, G + 0.22f, 6f), new Vector3(0.7f, 0.44f, 1.3f), "Wood");
            Box(lr, "Pizza box", new Vector3(2.75f, G + 0.46f, 5.7f), new Vector3(0.42f, 0.04f, 0.42f), "Cardboard", false, Quaternion.Euler(0f, 12f, 0f));
            Box(lr, "Pizza box", new Vector3(2.85f, G + 0.5f, 5.75f), new Vector3(0.42f, 0.04f, 0.42f), "Cardboard", false, Quaternion.Euler(0f, -8f, 0f));
            BeerPong(lr, new Vector3(3.5f, G, 10.6f));
            Letters(lr, "Frat letters banner", new Vector3(0.16f, G + 2.0f, 6f), Vector3.right, 0.42f, "Gold");
            Box(lr, "Banner cloth", new Vector3(0.14f, G + 2.25f, 6f), new Vector3(0.02f, 0.9f, 2.2f), "Maroon", false);
            Cups(lr, new Vector3(5.6f, G, 2.0f), 5, 1.2f);

            // ---- foyer (x 7-13, z 0-12) ----
            Transform fo = Group(p, "Foyer", Vector3.zero);
            Box(fo, "Side table", new Vector3(7.45f, G + 0.4f, 9.5f), new Vector3(0.6f, 0.8f, 1.3f), "Wood");
            Cyl(fo, "Coat rack", new Vector3(8.0f, G, 0.6f), 0.04f, 1.8f, "DarkWood");
            for (int i = 0; i < 4; i++)
                Box(fo, "Shoe", new Vector3(8.6f + i * 0.25f, G + 0.06f, 0.35f), new Vector3(0.12f, 0.12f, 0.28f), "Black", false, Quaternion.Euler(0f, i * 25f, 0f));
            // composite photos of past pledge classes
            foreach (float x in new[] { 9.15f, 12.0f })
            {
                Box(fo, "Composite frame", new Vector3(x, G + 1.7f, 11.9f), new Vector3(0.7f, 0.9f, 0.04f), "DarkWood", false);
                Box(fo, "Composite photo", new Vector3(x, G + 1.7f, 11.875f), new Vector3(0.6f, 0.78f, 0.01f), "Paper", false);
            }

            // ---- kitchen (x 13-20, z 0-12) ----
            Transform k = Group(p, "Kitchen", Vector3.zero);
            Box(k, "Counter", new Vector3(19.55f, G + 0.45f, 5.5f), new Vector3(0.7f, 0.9f, 10f), "Wood");
            Box(k, "Countertop", new Vector3(19.55f, G + 0.92f, 5.5f), new Vector3(0.74f, 0.04f, 10.04f), "Porcelain");
            Box(k, "Sink", new Vector3(19.55f, G + 0.94f, 5.8f), new Vector3(0.45f, 0.02f, 0.6f), "Metal", false);
            Box(k, "Stove", new Vector3(19.55f, G + 0.95f, 2.5f), new Vector3(0.6f, 0.04f, 0.7f), "Black", false);
            Box(k, "Fridge", new Vector3(19.5f, G + 0.95f, 11.2f), new Vector3(0.8f, 1.9f, 0.8f), "Porcelain");
            Box(k, "Island", new Vector3(16.5f, G + 0.45f, 6f), new Vector3(1.2f, 0.9f, 2.4f), "DarkWood");
            Box(k, "Island top", new Vector3(16.5f, G + 0.925f, 6f), new Vector3(1.3f, 0.05f, 2.5f), "Porcelain");
            Cyl(k, "Keg", new Vector3(17.6f, G, 8f), 0.25f, 0.6f, "Metal");
            Cyl(k, "Keg tap", new Vector3(17.6f, G + 0.6f, 8f), 0.04f, 0.15f, "Black", false);
            Box(k, "Keg bucket", new Vector3(17.6f, G + 0.15f, 8f), new Vector3(0.75f, 0.3f, 0.75f), "RedCup");
            foreach (Vector3 b in new[] { new Vector3(14f, G, 11.2f), new Vector3(14.6f, G, 11.4f), new Vector3(13.6f, G, 10.6f) })
                Ball(k, "Trash bag", b + Vector3.up * 0.3f, 0.65f, "Black", true);
            Cups(k, new Vector3(15f, G, 3.5f), 6, 1.5f);

            // ---- back rooms ----
            Transform back = Group(p, "Back rooms", Vector3.zero);
            // bathroom (x 5-9, z 12-18)
            Toilet(back, new Vector3(8.5f, G, 17.4f), 0f);
            Box(back, "Bathtub", new Vector3(6.2f, G + 0.3f, 17.2f), new Vector3(1.6f, 0.6f, 0.75f), "Porcelain");
            Box(back, "Bathroom sink", new Vector3(5.35f, G + 0.82f, 13.5f), new Vector3(0.5f, 0.12f, 0.6f), "Porcelain");
            Box(back, "Sink stand", new Vector3(5.35f, G + 0.38f, 13.5f), new Vector3(0.15f, 0.76f, 0.15f), "Porcelain");
            // a full-length mirror on the wall between the sink and the tub, so you can see your player model
            WallMirror(back, "Full-length mirror", new Vector3(5f + IntT * 0.5f, G + 1.1f, 15.5f), Vector3.right, 0.9f, 1.8f);
            // laundry (x 9-13, z 12-18)
            Box(back, "Washer", new Vector3(12.55f, G + 0.45f, 16.3f), new Vector3(0.75f, 0.9f, 0.75f), "Porcelain");
            Box(back, "Dryer", new Vector3(12.55f, G + 0.45f, 17.15f), new Vector3(0.75f, 0.9f, 0.75f), "Porcelain");
            for (int i = 0; i < 5; i++) Ball(back, "Laundry pile", new Vector3(10f + i * 0.3f, G + 0.15f, 17.3f - i * 0.15f), 0.45f, "Fabric");
            // pantry (x 13-20, z 12-18)
            Shelf(back, new Vector3(19.55f, G, 15f), 90f, 4f);
            Shelf(back, new Vector3(16.5f, G, 17.55f), 0f, 3f);
            // stairwell sign + junk
            Box(back, "Old mattress", new Vector3(4.6f, G + 1f, 17.5f), new Vector3(0.2f, 2f, 1.4f), "Mattress", true, Quaternion.Euler(0f, 0f, 8f));
        }

        private static void FurnishUpstairs(Transform p)
        {
            Transform g = Group(p, "Upstairs", Vector3.zero);

            // ---- party room (x 0-20, z 0-12): DJ booth against the front wall facing into the room,
            //      bar on the left wall, lounge on the right wall, open floor in the middle to dance.
            //      Placeholder shapes for now. ----

            // DJ booth: a raised stage against the front wall (turned to face into the room), step up, decks, speakers
            Transform dj = Group(g, "DJ booth", new Vector3(10f, U, 0.95f), 180f);
            Box(dj, "Stage", new Vector3(0f, 0.2f, 0f), new Vector3(3.0f, 0.4f, 1.8f), "DarkWood");
            Box(dj, "Step", new Vector3(0f, 0.1f, -1.1f), new Vector3(1.2f, 0.2f, 0.4f), "DarkWood");
            Box(dj, "Decks table", new Vector3(0f, 0.85f, 0.2f), new Vector3(1.6f, 0.9f, 0.6f), "Black");
            Cyl(dj, "Turntable", new Vector3(-0.45f, 1.3f, 0.2f), 0.17f, 0.03f, "Metal", false);
            Cyl(dj, "Turntable", new Vector3(0.45f, 1.3f, 0.2f), 0.17f, 0.03f, "Metal", false);
            Box(dj, "Mixer", new Vector3(0f, 1.32f, 0.2f), new Vector3(0.35f, 0.04f, 0.3f), "Metal", false);
            GameObject speakerL = Box(dj, "Speaker", new Vector3(-1.2f, 1.15f, 0.4f), new Vector3(0.55f, 1.5f, 0.55f), "Speaker");
            GameObject speakerR = Box(dj, "Speaker", new Vector3(1.2f, 1.15f, 0.4f), new Vector3(0.55f, 1.5f, 0.55f), "Speaker");
            DjSpeakers(dj, speakerL, speakerR);
            Letters(g, "Frat letters (behind the DJ)", new Vector3(10f, U + 1.75f, ExtT * 0.5f + 0.06f), Vector3.forward, 0.5f, "Gold");

            // bar along the left wall: counter with a bartender lane behind it, back shelf of bottles, stools
            Transform bar = Group(g, "Bar", Vector3.zero);
            Box(bar, "Counter", new Vector3(1.6f, U + 0.55f, 5.7f), new Vector3(0.6f, 1.1f, 7.6f), "DarkWood");
            Box(bar, "Counter top", new Vector3(1.6f, U + 1.12f, 5.7f), new Vector3(0.7f, 0.05f, 7.7f), "Wood");
            Box(bar, "Back shelf", new Vector3(0.35f, U + 1.0f, 5.7f), new Vector3(0.35f, 2.0f, 7.6f), "Wood");
            for (int i = 0; i < 12; i++)
            {
                string mat = i % 3 == 0 ? "Felt" : i % 3 == 1 ? "Cardboard" : "RedCup";
                Cyl(bar, "Bottle", new Vector3(0.45f, U + 2.0f, 2.3f + i * 0.6f), 0.04f, 0.3f, mat, false);
            }
            for (int i = 0; i < 6; i++)
                Cyl(bar, "Stool", new Vector3(2.3f, U, 2.5f + i * 1.3f), 0.18f, 0.75f, "Metal");

            // lounge along the right wall: two couches and a coffee table
            Transform lounge = Group(g, "Lounge", Vector3.zero);
            Couch(lounge, new Vector3(19.3f, U, 4.6f), 90f, 2.4f, "FabricRed");
            Couch(lounge, new Vector3(19.3f, U, 8.0f), 90f, 2.4f, "Fabric");
            Box(lounge, "Coffee table", new Vector3(17.8f, U + 0.22f, 6.3f), new Vector3(0.8f, 0.44f, 1.6f), "Wood");

            // chapter table along the front-right windows, chairs on the room side, gavel at the head
            Transform ct = Group(g, "Chapter table", new Vector3(16.2f, U, 1.4f));
            Box(ct, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(4.4f, 0.06f, 1.1f), "DarkWood");
            foreach (Vector2 o in new[] { new Vector2(-2.05f, -0.45f), new Vector2(2.05f, -0.45f), new Vector2(-2.05f, 0.45f), new Vector2(2.05f, 0.45f) })
                Box(ct, "Leg", new Vector3(o.x, 0.36f, o.y), new Vector3(0.08f, 0.72f, 0.08f), "DarkWood");
            for (int i = 0; i < 5; i++)
                Box(ct, "Chair", new Vector3(-1.7f + i * 0.85f, 0.23f, 1.05f), new Vector3(0.45f, 0.46f, 0.45f), "Wood");
            Box(ct, "Head chair", new Vector3(-2.65f, 0.23f, 0f), new Vector3(0.45f, 0.46f, 0.45f), "Wood");
            Box(ct, "Gavel", new Vector3(-1.9f, 0.8f, 0f), new Vector3(0.25f, 0.06f, 0.08f), "DarkWood", false);
            Letters(g, "Frat letters (over the chapter table)", new Vector3(13.7f, U + 1.4f, ExtT * 0.5f + 0.06f), Vector3.forward, 0.38f, "Gold");

            // the composite: every member's photo in one big frame, on the back wall facing the room
            Transform comp = Group(g, "Composite (all members)", new Vector3(10f, U + 1.65f, 12f - IntT * 0.5f - 0.03f), 180f);
            Box(comp, "Frame", Vector3.zero, new Vector3(2.0f, 1.3f, 0.05f), "DarkWood", false);
            Box(comp, "Matting", new Vector3(0f, 0f, 0.03f), new Vector3(1.85f, 1.15f, 0.01f), "Paper", false);
            Box(comp, "Banner", new Vector3(0f, 0.47f, 0.04f), new Vector3(1.4f, 0.12f, 0.01f), "Maroon", false);
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 7; col++)
                    Box(comp, "Member photo", new Vector3(-0.72f + col * 0.24f, 0.22f - row * 0.3f, 0.04f), new Vector3(0.17f, 0.22f, 0.01f), "SignBoard", false);

            Cups(g, new Vector3(3.5f, U, 10.5f), 5, 1.4f);
            Cups(g, new Vector3(9f, U, 6f), 6, 2.5f);

            // ---- bedroom 1 (x 0-7, z 12-18) and bedroom 2 (x 13-20, z 12-18) ----
            Bed(g, new Vector3(1.2f, U, 13.9f), 0f); Bed(g, new Vector3(1.2f, U, 16.5f), 0f);
            Desk(g, new Vector3(6.4f, U, 15f), 90f);
            Box(g, "Dresser", new Vector3(5.6f, U + 0.55f, 12.45f), new Vector3(1f, 1.1f, 0.5f), "Wood");
            Bed(g, new Vector3(18.8f, U, 13.9f), 0f); Bed(g, new Vector3(18.8f, U, 16.5f), 0f);
            Desk(g, new Vector3(13.6f, U, 15f), -90f);
            Box(g, "Dresser", new Vector3(14.4f, U + 0.55f, 12.45f), new Vector3(1f, 1.1f, 0.5f), "Wood");

            // ---- bathroom (x 7-13, z 12-18) ----
            Toilet(g, new Vector3(12.4f, U, 17.4f), 0f);
            Box(g, "Bathtub", new Vector3(8.2f, U + 0.3f, 17.2f), new Vector3(1.6f, 0.6f, 0.75f), "Porcelain");
            Box(g, "Bathroom sink", new Vector3(12.6f, U + 0.82f, 13.5f), new Vector3(0.5f, 0.12f, 0.6f), "Porcelain");
        }

        private static void FurnishBasement(Transform p)
        {
            Transform g = Group(p, "Basement", Vector3.zero);
            // rec room (x 0-10, z 0-12)
            Couch(g, new Vector3(2.2f, B, 4f), -90f, 2.2f, "FabricRed");   // facing the old TV
            Box(g, "Old TV", new Vector3(8.8f, B + 0.35f, 4f), new Vector3(0.6f, 0.7f, 0.8f), "Black");
            Box(g, "Beer fridge", new Vector3(9.4f, B + 0.5f, 10.8f), new Vector3(0.7f, 1f, 0.7f), "Porcelain");
            Cups(g, new Vector3(5f, B, 6f), 8, 2.5f);

            // the hazing room (x 10-20, z 0-12)
            Transform hz = Group(g, "Hazing room", Vector3.zero);
            Box(hz, "Chair seat", new Vector3(16f, B + 0.45f, 6f), new Vector3(0.5f, 0.06f, 0.5f), "Wood");
            Box(hz, "Chair back", new Vector3(16.23f, B + 0.8f, 6f), new Vector3(0.05f, 0.7f, 0.5f), "Wood");
            foreach (Vector2 o in new[] { new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(-0.2f, 0.2f), new Vector2(0.2f, 0.2f) })
                Box(hz, "Chair leg", new Vector3(16f + o.x, B + 0.21f, 6f + o.y), new Vector3(0.04f, 0.42f, 0.04f), "Wood", false);
            Box(hz, "Rope", new Vector3(16f, B + 0.48f, 6f), new Vector3(0.52f, 0.05f, 0.05f), "Cardboard", false);
            // paddles on the wall
            for (int i = 0; i < 3; i++)
            {
                float z = 4f + i * 2f;
                Box(hz, "Paddle blade", new Vector3(19.83f, B + 1.75f, z), new Vector3(0.04f, 0.65f, 0.22f), "Wood", false);
                Box(hz, "Paddle handle", new Vector3(19.83f, B + 1.2f, z), new Vector3(0.04f, 0.45f, 0.07f), "DarkWood", false);
            }
            Letters(hz, "Frat letters (hazing room)", new Vector3(19.84f, B + 2.3f, 6f), Vector3.left, 0.38f, "Maroon");
            Box(hz, "Folding table", new Vector3(12.8f, B + 0.74f, 10.5f), new Vector3(1.8f, 0.04f, 0.75f), "Metal");
            Cups(hz, new Vector3(12.8f, B + 0.76f, 10.5f), 8, 0.32f);
            Box(hz, "Pledge board", new Vector3(15f, B + 1.6f, ExtT * 0.5f + 0.05f), new Vector3(2.4f, 1.2f, 0.04f), "Paper", false);

            // storage (z 12-18)
            Transform st = Group(g, "Storage", Vector3.zero);
            Cyl(st, "Furnace", new Vector3(18f, B, 15.5f), 0.6f, 2f, "Metal");
            Cyl(st, "Water heater", new Vector3(16.4f, B, 16.8f), 0.35f, 1.6f, "Metal");
            for (int i = 0; i < 7; i++)
            {
                float x = 4f + (i % 4) * 1.1f, z = 16.6f - (i / 4) * 1.1f;
                Box(st, "Box", new Vector3(x, B + 0.3f + (i % 2) * 0.6f, z), new Vector3(0.7f, 0.6f, 0.7f), "Cardboard", true, Quaternion.Euler(0f, i * 17f, 0f));
            }
            Shelf(st, new Vector3(11f, B, 17.55f), 0f, 3f);
        }

        private static void FurnishYard(Transform p)
        {
            Transform g = Group(p, "Yard", Vector3.zero);
            Couch(g, new Vector3(12.6f, 0.15f, -1.4f), 0f, 1.8f, "Fabric");     // porch couch, facing the street
            Couch(g, new Vector3(3f, 0f, -6f), 160f, 2.2f, "FabricRed");          // lawn couch, obviously
            Cups(g, new Vector3(6f, 0f, -7f), 10, 4f);
            foreach (Vector3 t in new[] { new Vector3(-8f, 0f, -8f), new Vector3(-9f, 0f, 10f), new Vector3(28f, 0f, -6f), new Vector3(29f, 0f, 15f),
                         new Vector3(5f, 0f, 27f), new Vector3(20f, 0f, 26f), new Vector3(-6f, 0f, 24f), new Vector3(15f, 0f, -14f) })
                DeadTree(g, t, Mathf.Abs(t.x * 13f + t.z * 7f) % 360f);
        }

        // ---------------- furniture pieces ----------------

        private static void Couch(Transform p, Vector3 pos, float yaw, float length, string mat)
        {
            Transform g = Group(p, "Couch", pos, yaw);
            Box(g, "Seat", new Vector3(0f, 0.22f, 0f), new Vector3(length, 0.44f, 0.9f), mat);
            Box(g, "Back", new Vector3(0f, 0.6f, 0.38f), new Vector3(length, 0.8f, 0.2f), mat);
            Box(g, "Arm", new Vector3(-length * 0.5f + 0.1f, 0.4f, 0f), new Vector3(0.2f, 0.5f, 0.9f), mat);
            Box(g, "Arm", new Vector3(length * 0.5f - 0.1f, 0.4f, 0f), new Vector3(0.2f, 0.5f, 0.9f), mat);
        }

        private static void BeerPong(Transform p, Vector3 pos)
        {
            Transform g = Group(p, "Beer pong table", pos);
            Box(g, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(2.44f, 0.04f, 0.61f), "Felt");
            foreach (Vector2 o in new[] { new Vector2(-1.1f, -0.25f), new Vector2(1.1f, -0.25f), new Vector2(-1.1f, 0.25f), new Vector2(1.1f, 0.25f) })
                Box(g, "Leg", new Vector3(o.x, 0.36f, o.y), new Vector3(0.04f, 0.72f, 0.04f), "Metal", false);
            // a triangle of cups at each end
            for (int side = -1; side <= 1; side += 2)
                for (int row = 0; row < 3; row++)
                    for (int i = 0; i <= row; i++)
                    {
                        float x = side * (1.1f - row * 0.08f);
                        float z = (i - row * 0.5f) * 0.095f;
                        Cyl(g, "Cup", new Vector3(x, 0.76f, z), 0.045f, 0.12f, "RedCup", false);
                    }
        }

        /// <summary>Red cups scattered on the floor, some knocked over. Deterministic so a rebuild doesn't reshuffle them.</summary>
        private static void Cups(Transform p, Vector3 center, int count, float spread)
        {
            Transform g = Group(p, "Cups", center);
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f, r = spread * Mathf.Sqrt((i + 0.5f) / count);
                Vector3 pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                bool tipped = i % 3 == 0;
                GameObject cup = Cyl(g, "Cup", pos + (tipped ? Vector3.up * 0.045f : Vector3.zero), 0.045f, 0.12f, "RedCup", false);
                if (tipped) { cup.transform.localRotation = Quaternion.Euler(90f, i * 47f, 0f); cup.transform.localPosition = pos + Vector3.up * 0.045f; }
            }
        }

        private static void Bed(Transform p, Vector3 pos, float yaw)
        {
            Transform g = Group(p, "Bed", pos, yaw);
            Box(g, "Frame", new Vector3(0f, 0.15f, 0f), new Vector3(1.0f, 0.3f, 2.0f), "Wood");
            Box(g, "Mattress", new Vector3(0f, 0.4f, 0f), new Vector3(0.95f, 0.2f, 1.95f), "Mattress");
            Box(g, "Pillow", new Vector3(0f, 0.55f, -0.75f), new Vector3(0.6f, 0.1f, 0.3f), "Mattress", false);
            Box(g, "Blanket", new Vector3(0f, 0.51f, 0.3f), new Vector3(0.97f, 0.04f, 1.2f), "Maroon", false, Quaternion.Euler(0f, 4f, 0f));
        }

        private static void Desk(Transform p, Vector3 pos, float yaw)
        {
            Transform g = Group(p, "Desk", pos, yaw);
            Box(g, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(1.2f, 0.04f, 0.6f), "Wood");
            Box(g, "Side", new Vector3(-0.55f, 0.36f, 0f), new Vector3(0.05f, 0.72f, 0.6f), "Wood");
            Box(g, "Side", new Vector3(0.55f, 0.36f, 0f), new Vector3(0.05f, 0.72f, 0.6f), "Wood");
            Box(g, "Laptop", new Vector3(0f, 0.77f, 0f), new Vector3(0.35f, 0.02f, 0.25f), "Black", false);
        }

        private static void Toilet(Transform p, Vector3 pos, float yaw)
        {
            Transform g = Group(p, "Toilet", pos, yaw);
            Box(g, "Bowl", new Vector3(0f, 0.2f, -0.1f), new Vector3(0.4f, 0.4f, 0.5f), "Porcelain");
            Box(g, "Tank", new Vector3(0f, 0.55f, 0.2f), new Vector3(0.45f, 0.4f, 0.2f), "Porcelain");
        }

        private static void Shelf(Transform p, Vector3 pos, float yaw, float length)
        {
            Transform g = Group(p, "Shelf", pos, yaw);
            for (int i = 0; i < 4; i++)
                Box(g, "Shelf board", new Vector3(0f, 0.1f + i * 0.55f, 0f), new Vector3(length, 0.04f, 0.4f), "Wood");
            Box(g, "Shelf side", new Vector3(-length * 0.5f, 0.9f, 0f), new Vector3(0.04f, 1.8f, 0.4f), "Wood");
            Box(g, "Shelf side", new Vector3(length * 0.5f, 0.9f, 0f), new Vector3(0.04f, 1.8f, 0.4f), "Wood");
            for (int i = 0; i < 8; i++)
            {
                float x = -length * 0.4f + (i % 4) * length * 0.27f;
                float y = 0.12f + (i / 4) * 1.1f;
                Box(g, "Box", new Vector3(x, y + 0.15f, 0f), new Vector3(0.35f, 0.3f, 0.3f), "Cardboard", false, Quaternion.Euler(0f, i * 11f, 0f));
            }
        }

        private static void DeadTree(Transform p, Vector3 pos, float yaw)
        {
            Transform g = Group(p, "Dead tree", pos, yaw);
            Cyl(g, "Trunk", Vector3.zero, 0.25f, 6f, "Bark");
            Box(g, "Branch", new Vector3(0.6f, 4f, 0f), new Vector3(1.6f, 0.12f, 0.12f), "Bark", false, Quaternion.Euler(0f, 0f, 35f));
            Box(g, "Branch", new Vector3(-0.5f, 4.8f, 0.2f), new Vector3(1.3f, 0.1f, 0.1f), "Bark", false, Quaternion.Euler(0f, 40f, -40f));
            Box(g, "Branch", new Vector3(0.2f, 5.5f, -0.4f), new Vector3(0.1f, 0.1f, 1.2f), "Bark", false, Quaternion.Euler(30f, 0f, 0f));
        }

        // =====================================================================
        // Lights
        // =====================================================================

        private static readonly Color Cozy = new Color(1f, 0.8f, 0.6f);       // warm bulbs

        /// <summary>Scales the basement's bulbs. Raise for a brighter basement, lower to make the flashlight matter more.</summary>
        private const float BasementBrightness = 1f;
        private static readonly Color KitchenWhite = new Color(1f, 0.92f, 0.82f);

        /// <summary>
        /// Warm, steady house lighting everywhere you live (it should feel like a real, lived-in house at night),
        /// except the stairwell (no light, so you reach for the flashlight) and the basement (a few weak bare bulbs).
        /// </summary>
        private static void BuildLights(Transform p)
        {
            float gc = G + Ceil - 0.3f, uc = U + Ceil - 0.3f, bc = B + Ceil - 0.5f;

            // ---- ground floor ----
            Lamp(p, "Living room light (front)", new Vector3(3.5f, gc, 3.5f), Cozy, 3.2f, 8.5f, shadows: true);
            Lamp(p, "Living room light (back)", new Vector3(3.5f, gc, 9f), Cozy, 2.8f, 8f);
            FloorLamp(p, "Living room floor lamp", new Vector3(5.9f, G, 8f), 1.8f, 4.5f);
            Light tv = Lamp(p, "TV glow", new Vector3(1.0f, G + 1.1f, 6f), new Color(0.5f, 0.65f, 1f), 0.9f, 4f, bulb: false);
            FlickerLight tvf = tv.gameObject.AddComponent<FlickerLight>();
            tvf.jitter = 0.25f; tvf.blackoutEvery = 100000f; // TV shimmer, never cuts out

            Lamp(p, "Foyer light", new Vector3(10f, gc, 1.8f), Cozy, 3f, 8f, shadows: true);
            Lamp(p, "Foyer back light", new Vector3(9.3f, gc, 9.8f), Cozy, 2.5f, 7f);
            Lamp(p, "Porch light", new Vector3(10f, 2.75f, -0.35f), Cozy, 2.2f, 7f);

            Lamp(p, "Kitchen light (front)", new Vector3(16.5f, gc, 3.5f), KitchenWhite, 3.2f, 8f, shadows: true);
            Lamp(p, "Kitchen light (back)", new Vector3(16.5f, gc, 8.8f), KitchenWhite, 3f, 8f);
            Lamp(p, "Over the counter", new Vector3(19.2f, G + 2.2f, 5.5f), KitchenWhite, 1.4f, 4f, bulb: false);

            Lamp(p, "Bathroom light", new Vector3(7f, gc, 15f), Cozy, 2.4f, 5.5f);
            Lamp(p, "Laundry light", new Vector3(11f, gc, 15f), Cozy, 2.4f, 5.5f);
            Lamp(p, "Pantry light", new Vector3(16.5f, gc, 15f), Cozy, 2.4f, 6f);
            // stairwell (x 0-5, z 12-18): no light. That's the flashlight lesson.

            // ---- upstairs ----
            // party room: a 3 x 2 grid of ceiling lights over the open floor, dimmed so the party lights read
            foreach (float x in new[] { 3.5f, 10f, 16.5f })
            {
                Lamp(p, "Party room light (front)", new Vector3(x, uc, 3.5f), Cozy, 2.8f * PartyRoomHouseLights, 8f, shadows: x == 10f);
                Lamp(p, "Party room light (back)", new Vector3(x, uc, 9f), Cozy, 2.6f * PartyRoomHouseLights, 8f);
            }
            Lamp(p, "Bedroom 1 light", new Vector3(3.5f, uc, 15f), Cozy, 2.4f * BackRoomHouseLights, 7f);
            DeskLamp(p, "Bedroom 1 desk lamp", new Vector3(6.4f, U + 0.76f, 15.4f));
            Lamp(p, "Bedroom 2 light", new Vector3(16.5f, uc, 15f), Cozy, 2.4f * BackRoomHouseLights, 7f);
            DeskLamp(p, "Bedroom 2 desk lamp", new Vector3(13.6f, U + 0.76f, 15.4f));
            Lamp(p, "Upstairs bathroom light", new Vector3(10f, uc, 15f), Cozy, 2.4f * BackRoomHouseLights, 5.5f);
            PartyLights(p);

            // ---- basement: dim (a few weak bulbs), the flashlight still helps ----
            Light bulb = Lamp(p, "Hazing bulb", new Vector3(16f, bc, 6f), new Color(1f, 0.55f, 0.35f), BasementBrightness * 3.2f, 8f, shadows: true, boost: false);
            Lamp(p, "Rec room bulb", new Vector3(5f, bc, 6f), Cozy, BasementBrightness * 1.3f, 8f, flicker: true, boost: false);
            Lamp(p, "Stairs bottom bulb", new Vector3(1.6f, bc, 11f), Cozy, BasementBrightness * 0.7f, 5f, boost: false);
            Lamp(p, "Storage bulb (left)", new Vector3(8f, bc, 15f), Cozy, BasementBrightness * 0.9f, 7f, boost: false);
            Lamp(p, "Storage bulb (right)", new Vector3(16f, bc, 15f), Cozy, BasementBrightness * 0.8f, 7f, flicker: true, boost: false);
            FlickerLight bf = bulb.gameObject.AddComponent<FlickerLight>();
            bf.jitter = 0.1f; bf.blackoutEvery = 9f;

            InteriorExposure(p);
        }

        // ---------------- party lights (upstairs) ----------------

        /// <summary>How bright the normal ceiling lights stay in the party room (1 = full). Lower = more club.</summary>
        private const float PartyRoomHouseLights = 0.55f;
        /// <summary>Same for the bedrooms and bathroom upstairs.</summary>
        private const float BackRoomHouseLights = 0.65f;

        private static readonly string[] StringColors = { "LED_Red", "LED_Yellow", "LED_Green", "LED_Blue", "LED_Pink" };

        /// <summary>
        /// The whole second floor is a party: string lights around the ceiling, color washes that pulse on the beat,
        /// moving heads on the DJ speakers, LED strips on the bar and stage, a lava lamp in the lounge,
        /// colored LED strips in the bedrooms and a blacklight in the bathroom. Animated by PartyLight.
        /// </summary>
        private static void PartyLights(Transform p)
        {
            Transform g = Group(p, "Party lights (upstairs)", Vector3.zero);
            float top = U + Ceil;

            // string lights: scalloped strands hooked along the walls, plus strands draped from a center hook
            //   out to the corners and side walls, like a tent of lights over the dance floor
            float e = 0.18f, sy = top - 0.12f;
            StringLights(g, "String lights (front wall)", new Vector3(e, sy, e), new Vector3(W - e, sy, e), 0.32f, 1.7f);
            StringLights(g, "String lights (back wall)", new Vector3(e, sy, 12f - e), new Vector3(W - e, sy, 12f - e), 0.32f, 1.7f);
            StringLights(g, "String lights (left wall)", new Vector3(e, sy, e), new Vector3(e, sy, 12f - e), 0.32f, 1.7f);
            StringLights(g, "String lights (right wall)", new Vector3(W - e, sy, e), new Vector3(W - e, sy, 12f - e), 0.32f, 1.7f);
            Vector3 hub = new Vector3(8f, top - 0.05f, 6f);
            Ball(g, "String lights hook", hub, 0.08f, "Black");
            foreach (Vector3 end in new[]
                     {
                         new Vector3(e, top - 0.05f, e), new Vector3(W - e, top - 0.05f, e),
                         new Vector3(e, top - 0.05f, 12f - e), new Vector3(W - e, top - 0.05f, 12f - e),
                         new Vector3(e, top - 0.05f, 6f), new Vector3(W - e, top - 0.05f, 6f),
                     })
                StringLights(g, "String lights (drape)", hub, end, 0.6f, 100f);

            // color washes in the four corners, rainbow-cycling a quarter apart and pulsing on the beat
            float wy = top - 0.35f;
            Vector2[] corners = { new Vector2(4f, 2.5f), new Vector2(16f, 2.5f), new Vector2(16f, 10f), new Vector2(4f, 10f) };
            for (int i = 0; i < corners.Length; i++)
            {
                Light l = Lamp(g, "Color wash", new Vector3(corners[i].x, wy, corners[i].y), Color.white, 1.4f, 7f, bulb: false);
                PartyLight pl = l.gameObject.AddComponent<PartyLight>();
                pl.hueOffset = i * 0.25f;
                pl.pulse = 0.35f;
            }

            // moving heads on top of the DJ speakers, sweeping the crowd
            for (int side = -1; side <= 1; side += 2)
            {
                float x = 10f + side * 1.2f;
                Box(g, "Moving head base", new Vector3(x, U + 1.95f, 0.55f), new Vector3(0.28f, 0.1f, 0.28f), "Black", false);
                var head = new GameObject("Moving head");
                head.transform.SetParent(g, false);
                head.transform.localPosition = new Vector3(x, U + 2.15f, 0.55f);
                head.transform.localRotation = Quaternion.LookRotation(new Vector3(side * 0.35f, -0.4f, 1f));
                Light spot = head.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.spotAngle = 24f;
                spot.innerSpotAngle = 10f;
                spot.range = 14f;
                spot.intensity = 9f;
                spot.shadows = LightShadows.None;
                spot.lightmapBakeType = LightmapBakeType.Realtime;
                Box(head.transform, "Housing", new Vector3(0f, 0f, -0.05f), new Vector3(0.2f, 0.2f, 0.26f), "Black", false);
                GameObject lens = Ball(head.transform, "Lens", new Vector3(0f, 0f, 0.09f), 0.14f, "LED");
                PartyLight pl = head.AddComponent<PartyLight>();
                pl.hueOffset = side < 0 ? 0f : 0.5f;
                pl.hueSpeed = 0.1f;
                pl.pulse = 0.2f;
                pl.sweepYaw = 40f;
                pl.sweepPitch = 12f;
                pl.sweepSpeed = 0.13f;
                pl.tint = new[] { lens.GetComponent<Renderer>() };
            }

            // party spotlights: ceiling cans around the room aimed at the floor and furniture, slowly sweeping
            float cy = top - 0.12f;
            PartySpot(g, "Party spot (front left)", new Vector3(3f, cy, 0.5f), new Vector3(6f, U, 5f), 0.0f, 20f);
            PartySpot(g, "Party spot (front right)", new Vector3(18.2f, cy, 2.4f), new Vector3(13f, U, 6f), 0.2f, 20f);
            PartySpot(g, "Party spot (back left)", new Vector3(3f, cy, 11.5f), new Vector3(6f, U, 7f), 0.4f, 20f);
            PartySpot(g, "Party spot (back right)", new Vector3(17f, cy, 11.5f), new Vector3(14f, U, 7f), 0.6f, 20f);
            PartySpot(g, "Party spot (dance floor)", new Vector3(7f, cy, 3f), new Vector3(7.5f, U, 8f), 0.8f, 30f);
            PartySpot(g, "Party spot (dance floor)", new Vector3(9.5f, cy, 10f), new Vector3(7f, U, 4f), 0.1f, 30f);
            PartySpot(g, "Party spot (bar)", new Vector3(3.6f, cy, 5.7f), new Vector3(1.6f, U + 1.1f, 5.7f), 0.3f, 8f);
            PartySpot(g, "Party spot (lounge)", new Vector3(15.8f, cy, 6.3f), new Vector3(18.2f, U + 0.4f, 6.3f), 0.7f, 10f);
            PartySpot(g, "Party spot (composite)", new Vector3(10f, cy, 9.6f), new Vector3(10f, U + 1.65f, 12f), 0.5f, 0f);
            PartySpot(g, "Party spot (bedroom 1)", new Vector3(6.5f, cy, 12.4f), new Vector3(2.5f, U, 15f), 0.05f, 15f);
            PartySpot(g, "Party spot (bedroom 2)", new Vector3(13.5f, cy, 12.4f), new Vector3(17.5f, U, 15f), 0.55f, 15f);

            // DJ booth: the glow behind the decks plus an LED strip along the front edge of the stage
            Light djGlow = Lamp(g, "DJ booth glow", new Vector3(10f, U + 1.7f, 1.6f), Color.white, 1.2f, 4.5f, bulb: false);
            djGlow.gameObject.AddComponent<PartyLight>().hueOffset = 0.6f;
            LedStrip(g, "Stage LED strip", new Vector3(10f, U + 0.37f, 1.87f), new Vector3(3.0f, 0.03f, 0.02f), 0.8f, 3f, 0.3f);

            // bar: underglow along the counter, and a strip lighting up the bottles on the back shelf
            LedStrip(g, "Bar underglow", new Vector3(1.92f, U + 0.12f, 5.7f), new Vector3(0.02f, 0.04f, 7.6f), 1.2f, 3.5f, 0.25f,
                new[] { new Color(0.1f, 0.9f, 1f), new Color(1f, 0.2f, 0.8f) });
            LedStrip(g, "Bottle shelf glow", new Vector3(0.53f, U + 1.98f, 5.7f), new Vector3(0.03f, 0.03f, 7.6f), 1.0f, 3f, 0.2f,
                new[] { new Color(1f, 0.2f, 0.8f), new Color(0.1f, 0.9f, 1f) });

            // lounge: a lava lamp on the coffee table, slowly drifting through colors
            Light lava = Lamp(g, "Lava lamp", new Vector3(17.8f, U + 0.95f, 6.75f), Color.white, 1.1f, 4f, bulb: false);
            Cyl(lava.transform, "Lamp base", new Vector3(0f, -0.51f, 0f), 0.07f, 0.1f, "Metal", false);
            GameObject glass = Cyl(lava.transform, "Lamp glass", new Vector3(0f, -0.41f, 0f), 0.05f, 0.35f, "LED", false);
            PartyLight ll = lava.gameObject.AddComponent<PartyLight>();
            ll.hueSpeed = 0.02f;
            ll.saturation = 0.8f;
            ll.pulse = 0f;
            ll.tint = new[] { glass.GetComponent<Renderer>() };

            // bedrooms: LED strips along the top of the back wall (red room / blue room), bathroom: blacklight tube
            LedStrip(g, "Bedroom 1 LED strip", new Vector3(3.5f, top - 0.06f, D - ExtT * 0.5f - 0.03f), new Vector3(6.6f, 0.03f, 0.03f), 1.6f, 6f, 0.15f,
                new[] { new Color(1f, 0.1f, 0.2f), new Color(1f, 0.15f, 0.6f) });
            LedStrip(g, "Bedroom 2 LED strip", new Vector3(16.5f, top - 0.06f, D - ExtT * 0.5f - 0.03f), new Vector3(6.6f, 0.03f, 0.03f), 1.6f, 6f, 0.15f,
                new[] { new Color(0.2f, 0.3f, 1f), new Color(0.55f, 0.2f, 1f) });
            Box(g, "Blacklight tube", new Vector3(10f, top - 0.05f, 16.6f), new Vector3(1.0f, 0.05f, 0.07f), "Blacklight", false);
            Lamp(g, "Blacklight", new Vector3(10f, top - 0.2f, 16.6f), new Color(0.45f, 0.15f, 1f), 1.2f, 5f, bulb: false);
        }

        /// <summary>
        /// A strand of colored bulbs on a thin wire from a to b, hooked every <paramref name="hookEvery"/> meters and drooping
        /// between hooks. Each droop sags a slightly different amount so it looks hung by hand. No real lights, just glowing bulbs.
        /// </summary>
        private static void StringLights(Transform p, string name, Vector3 a, Vector3 b, float sag, float hookEvery)
        {
            Transform g = Group(p, name, Vector3.zero);
            var rng = new System.Random(name.GetHashCode() ^ a.GetHashCode() ^ b.GetHashCode());
            float len = Vector3.Distance(a, b);
            int spans = Mathf.Max(1, Mathf.RoundToInt(len / hookEvery));
            var sags = new float[spans];
            for (int s = 0; s < spans; s++) sags[s] = sag * (0.75f + 0.5f * (float)rng.NextDouble());

            Vector3 Point(float t)
            {
                float st = t * spans;
                int s = Mathf.Min(spans - 1, Mathf.FloorToInt(st));
                float u = st - s;
                return Vector3.Lerp(a, b, t) + Vector3.down * (sags[s] * 4f * u * (1f - u));
            }

            // the wire
            int segs = Mathf.Max(spans * 6, Mathf.RoundToInt(len / 0.3f));
            Vector3 prev = Point(0f);
            for (int i = 1; i <= segs; i++)
            {
                Vector3 next = Point(i / (float)segs);
                Vector3 d = next - prev;
                Box(g, "Wire", (prev + next) * 0.5f, new Vector3(0.012f, 0.012f, d.magnitude + 0.01f), "Black", false,
                    Quaternion.LookRotation(d));
                prev = next;
            }
            // the bulbs, hanging just under the wire
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.4f));
            for (int i = 1; i < n; i++)
                Ball(g, "Bulb", Point(i / (float)n) + Vector3.down * 0.035f, 0.07f, StringColors[(i + rng.Next(2)) % StringColors.Length]);
        }

        /// <summary>A ceiling spotlight can aimed at <paramref name="target"/>, color-cycling and sweeping a little.</summary>
        private static void PartySpot(Transform p, string name, Vector3 pos, Vector3 target, float hueOffset, float sweep,
            float intensity = 7f, float angle = 30f)
        {
            Box(p, name + " mount", pos + Vector3.up * 0.07f, new Vector3(0.1f, 0.1f, 0.1f), "Black", false);
            var go = new GameObject(name);
            go.transform.SetParent(p, false);
            go.transform.localPosition = pos - Vector3.up * 0.05f;
            go.transform.localRotation = Quaternion.LookRotation(target - go.transform.localPosition);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.45f;
            l.range = Vector3.Distance(go.transform.localPosition, target) + 4f;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            Box(go.transform, "Can", new Vector3(0f, 0f, -0.08f), new Vector3(0.16f, 0.16f, 0.24f), "Black", false);
            GameObject lens = Ball(go.transform, "Lens", new Vector3(0f, 0f, 0.04f), 0.12f, "LED");
            PartyLight pl = go.AddComponent<PartyLight>();
            pl.hueOffset = hueOffset;
            pl.hueSpeed = 0.07f;
            pl.pulse = 0.25f;
            pl.sweepYaw = sweep;
            pl.sweepPitch = sweep * 0.4f;
            pl.sweepSpeed = 0.08f + hueOffset * 0.05f;
            pl.tint = new[] { lens.GetComponent<Renderer>() };
        }

        /// <summary>A thin glowing strip with a light at its middle; both cycle together (or step through a palette).</summary>
        private static void LedStrip(Transform p, string name, Vector3 center, Vector3 size, float intensity, float range, float pulse,
            Color[] palette = null)
        {
            Light l = Lamp(p, name, center, Color.white, intensity, range, bulb: false);
            GameObject strip = Box(l.transform, "Strip", Vector3.zero, size, "LED", false);
            PartyLight pl = l.gameObject.AddComponent<PartyLight>();
            pl.pulse = pulse;
            pl.palette = palette;
            pl.beatsPerColor = 8;
            pl.tint = new[] { strip.GetComponent<Renderer>() };
        }

        /// <summary>A brighter look while you're in the lit rooms (see InteriorLighting). Stairwell + basement excluded.</summary>
        private static void InteriorExposure(Transform p)
        {
            const string folder = "Assets/SourceFiles/Settings/FratHouse";
            const string path = folder + "/Interior Profile.asset";
            EnsureFolder(folder);
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            // (re)apply the values every build, so changing the constants here takes effect on Rebuild
            if (!profile.TryGet(out ColorAdjustments color)) color = AddToProfile<ColorAdjustments>(profile);
            color.postExposure.Override(InteriorExposureBoost);
            color.saturation.Override(5f);
            if (!profile.TryGet(out Vignette vignette)) vignette = AddToProfile<Vignette>(profile);
            vignette.intensity.Override(0.15f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            Transform g = Group(p, "Interior lighting (brighter indoors)", Vector3.zero);
            Volume volume = g.gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f; // above the scene's horror profile, below the drunk effect
            volume.sharedProfile = profile;
            InteriorLighting interior = g.gameObject.AddComponent<InteriorLighting>();

            // ground floor minus the stairwell (x 0-5, z 12-18), and all of upstairs
            Rect[] groundRooms = { Rect.MinMaxRect(0f, 0f, W, 12f), Rect.MinMaxRect(5f, 12f, W, D) };
            var rooms = new System.Collections.Generic.List<Bounds>();
            foreach (Rect r in groundRooms) rooms.Add(WorldBox(p, r, G - 0.5f, G + Ceil));
            rooms.Add(WorldBox(p, Rect.MinMaxRect(0f, 0f, W, D), U - 0.5f, U + Ceil));
            interior.litRooms = rooms.ToArray();
        }

        private static T AddToProfile<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T c = profile.Add<T>(false);
            c.hideFlags = HideFlags.HideInHierarchy | HideFlags.HideInInspector;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        /// <summary>Exposure (in stops) used indoors instead of the horror profile's. Raise for brighter rooms.</summary>
        private const float InteriorExposureBoost = 0.8f;

        private static Bounds WorldBox(Transform p, Rect r, float y0, float y1)
        {
            Vector3 a = p.TransformPoint(new Vector3(r.xMin, y0, r.yMin));
            Vector3 b = p.TransformPoint(new Vector3(r.xMax, y1, r.yMax));
            var bounds = new Bounds((a + b) * 0.5f, Vector3.zero);
            bounds.Encapsulate(a);
            bounds.Encapsulate(b);
            return bounds;
        }

        private static void FloorLamp(Transform p, string name, Vector3 pos, float intensity, float range)
        {
            Transform g = Group(p, name, pos);
            Cyl(g, "Base", Vector3.zero, 0.18f, 0.03f, "Black");
            Cyl(g, "Pole", Vector3.zero, 0.02f, 1.5f, "Black", false);
            Cyl(g, "Shade", new Vector3(0f, 1.45f, 0f), 0.22f, 0.3f, "Lampshade", false);
            Lamp(g, "Light", new Vector3(0f, 1.55f, 0f), Cozy, intensity, range, bulb: false);
        }

        private static void DeskLamp(Transform p, string name, Vector3 pos)
        {
            Transform g = Group(p, name, pos);
            Cyl(g, "Base", Vector3.zero, 0.07f, 0.02f, "Black", false);
            Cyl(g, "Neck", Vector3.zero, 0.012f, 0.35f, "Black", false);
            Cyl(g, "Shade", new Vector3(0f, 0.32f, 0f), 0.1f, 0.12f, "Lampshade", false);
            Lamp(g, "Light", new Vector3(0f, 0.36f, 0f), Cozy, 1.2f, 3.5f, bulb: false);
        }

        // =====================================================================
        // Tutorial: spawns, signs, items, the frat brother
        // =====================================================================

        private static void BuildTutorial(Transform p, Scene scene)
        {
            // spawn points in the living room, facing the TV
            Vector3[] spawns = { new Vector3(3.3f, G, 4.3f), new Vector3(3.3f, G, 7.7f), new Vector3(1.7f, G, 4.3f), new Vector3(1.7f, G, 7.7f) };
            for (int i = 0; i < spawns.Length; i++)
            {
                Transform s = Group(p, $"SpawnPoint_{i + 1}", spawns[i], -90f);
                s.gameObject.AddComponent<NetworkStartPosition>();
            }

            // signs along the route
            Sign(p, "Sign: movement", new Vector3(6.9f, G + 1.6f, 9.6f), Vector3.left, 1.5f, 1.0f,
                "WELCOME, PLEDGES\n\nWASD  move\nMouse  look\nShift  sprint\nSpace  jump");
            Sign(p, "Sign: items", new Vector3(7.1f, G + 1.65f, 9.5f), Vector3.right, 1.3f, 0.9f,
                "E  pick up\nG  drop\n1-4 / scroll  switch item");
            Sign(p, "Sign: crouch", new Vector3(12.84f, G + 2.05f, 2f), Vector3.left, 1.2f, 0.45f, "Hold C to crouch");
            Sign(p, "Sign: fermented donkey juice", new Vector3(17.6f, G + 1.7f, 11.9f), Vector3.back, 1.5f, 0.9f,
                "FERMENTED DONKEY JUICE\n\nHold F to chug");
            Sign(p, "Sign: flashlight", new Vector3(4.9f, G + 1.6f, 15.8f), Vector3.left, 1.3f, 1.0f,
                "TOO DARK?\n\nF  flashlight\nR  new battery\n\nBASEMENT: down the stairs");
            Sign(p, "Sign: basement", new Vector3(3.6f, G + 2.55f, 11.92f), Vector3.back, 1.5f, 0.55f, "PLEDGES ONLY\nTP the donkey head first");
            Sign(p, "Sign: TP", new Vector3(19.86f, G + 1.75f, 8.4f), Vector3.left, 1.2f, 0.75f,
                "TP ROLLS\n\nE  grab\nHold G  aim\nLet go  throw");

            // items: batteries + a flare on the foyer table, Fermented Donkey Juice on the kitchen island
            Item(p, "Battery", new Vector3(7.45f, G + 0.8f, 9.1f), 2);
            Item(p, "Flare", new Vector3(7.45f, G + 0.8f, 9.8f));
            Item(p, "Basketball", new Vector3(5.9f, G, 9.6f)); // by the beer pong table, no use yet
            foreach (float z in new[] { 5.2f, 5.75f, 6.3f, 6.85f }) // one per pledge (up to 4)
                Item(p, "Fermented Donkey Juice", new Vector3(16.5f, G + 0.95f, z));
            Item(p, PingPongBallSetupMenu.ItemName, new Vector3(16.95f, G + 0.95f, 6.55f)); // on the island, beside the cups

            // the TP pack, the mounted donkey head and the bonus targets (ceiling fan, composite) in the kitchen
            TPRollSetupMenu.PlaceInFratHouse(p);

            // the frat brother waits in the hazing room and welcomes each pledge at the bottom of the stairs
            GameObject brotherPrefab = FratBrotherSetupMenu.CreatePrefab();
            var brother = (GameObject)PrefabUtility.InstantiatePrefab(brotherPrefab, scene);
            brother.transform.SetParent(p, false);
            brother.transform.localPosition = new Vector3(15f, B, 7f);
            brother.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

            Transform intro = Group(p, "Frat brother intro (basement)", new Vector3(3f, B + 1.2f, 10.6f));
            var trigger = intro.gameObject.AddComponent<FratBrotherIntroTrigger>();
            trigger.size = new Vector3(6f, 2.4f, 3.6f);
            trigger.outcome = 1; // a welcome chug
            trigger.brother = brother.GetComponent<FratBrotherNPC>();

            // preferred hiding spots for him
            Transform spots = Group(p, "Hiding spots", Vector3.zero);
            foreach (Vector3 s in new[]
                     {
                         new Vector3(5.8f, G, 3.8f), new Vector3(17.9f, G, 9.6f), new Vector3(18.6f, G, 16.4f), new Vector3(10.1f, G, 16.8f),
                         new Vector3(4.2f, G, 17.2f), new Vector3(5.7f, G, 16.6f), new Vector3(0.8f, U, 17f), new Vector3(6.1f, U, 0.9f),
                         new Vector3(19.1f, U, 17f), new Vector3(12.6f, U, 0.9f), new Vector3(12.1f, U, 16.4f), new Vector3(7.9f, U, 11.2f),
                         new Vector3(0.9f, U, 1.4f), new Vector3(7.5f, U, 0.9f),
                         new Vector3(8.6f, B, 1f), new Vector3(6f, B, 15.8f), new Vector3(19f, B, 13f), new Vector3(19f, B, 1f)
                     })
                Group(spots, "Hiding spot", s).gameObject.AddComponent<HidingSpot>();

            // echo in the basement and bathrooms (voice chat sounds right down there too)
            Reverb(p, "Basement reverb", new Vector3(10f, B + 1.5f, 9f), 7f, 14f, AudioReverbPreset.Stoneroom);
            Reverb(p, "Bathroom reverb", new Vector3(7f, G + 1.5f, 15f), 1.5f, 3f, AudioReverbPreset.Bathroom);
            Reverb(p, "Upstairs bathroom reverb", new Vector3(10f, U + 1.5f, 15f), 1.5f, 3f, AudioReverbPreset.Bathroom);
            Reverb(p, "Party room reverb", new Vector3(10f, U + 1.5f, 6f), 4f, 7f, AudioReverbPreset.Livingroom);

            // move the revive point and the recharge station from the test scene into the house
            MoveRoot(scene, "Revive Point", p.TransformPoint(new Vector3(2.2f, G, 9.2f)));
            MoveRoot(scene, "Recharge Station", p.TransformPoint(new Vector3(14.3f, G, 9.8f)));
        }

        private static void Item(Transform p, string itemName, Vector3 surface, int amount = 1)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Items/{itemName}_Dropped.prefab");
            if (prefab == null)
            {
                Debug.LogWarning($"[FratHouse] No {itemName}_Dropped prefab yet (run that item's setup menu), skipping it.");
                return;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, p.gameObject.scene);
            go.transform.SetParent(p, false);
            go.transform.localPosition = surface;
            if (amount > 1 && go.TryGetComponent(out WorldItem worldItem)) worldItem.amount = amount;

            // sit it on the surface whatever its pivot is
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
            go.transform.position += Vector3.up * (p.TransformPoint(surface).y - bounds.min.y + 0.005f);
        }

        private const string DjTrack = "Assets/SourceFiles/SoundFX/Music/house slop v1.wav";
        private const string DjBeatMap = "Assets/SourceFiles/SoundFX/Music/house slop v1_Beats.bytes";

        /// <summary>
        /// The DJ track plays out of the booth speakers as 3D sound: full volume within 5 metres,
        /// fading across the party room, and muffled through the floors (SoundOcclusion). The party lights follow it.
        /// </summary>
        private static void DjSpeakers(Transform dj, params GameObject[] speakers)
        {
            // stream it rather than holding the whole song in memory
            if (AssetImporter.GetAtPath(DjTrack) is AudioImporter importer)
            {
                AudioImporterSampleSettings s = importer.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.Streaming)
                {
                    s.loadType = AudioClipLoadType.Streaming;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.6f;
                    importer.defaultSampleSettings = s;
                    importer.SaveAndReimport();
                }
            }
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(DjTrack);
            if (clip == null)
            {
                Debug.LogWarning($"[FratHouse] No DJ track at {DjTrack}, the speakers stay quiet.");
                return;
            }

            DjMusic music = dj.gameObject.AddComponent<DjMusic>();
            music.beatMap = AssetDatabase.LoadAssetAtPath<TextAsset>(DjBeatMap);
            music.speakers = speakers.Select(go =>
            {
                AudioSource src = go.AddComponent<AudioSource>();
                src.clip = clip;
                src.playOnAwake = false;
                src.loop = true;
                src.volume = 1f;
                src.priority = 0;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 5f;
                src.maxDistance = 40f;
                src.spread = 60f;
                src.dopplerLevel = 0f;
                go.AddComponent<SoundOcclusion>();
                return src;
            }).Append(HouseThumpSource(dj, clip)).ToArray();
        }

        /// <summary>The bass-only copy of the track that thumps through the whole house from behind walls and floors.</summary>
        private static AudioSource HouseThumpSource(Transform dj, AudioClip clip)
        {
            Transform t = Group(dj, "House thump", new Vector3(0f, 1.8f, 0.4f)); // above the decks, between the speakers
            AudioSource src = t.gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.playOnAwake = false;
            src.loop = true;
            src.volume = 0f; // HouseThump fades it in behind walls
            src.priority = 0;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 25f; // the whole house
            src.maxDistance = 80f;
            src.spread = 180f;
            src.dopplerLevel = 0f;
            t.gameObject.AddComponent<HouseThump>();
            return src;
        }

        private static void Reverb(Transform p, string name, Vector3 pos, float min, float max, AudioReverbPreset preset)
        {
            Transform t = Group(p, name, pos);
            AudioReverbZone zone = t.gameObject.AddComponent<AudioReverbZone>();
            zone.minDistance = min;
            zone.maxDistance = max;
            zone.reverbPreset = preset;
        }

        private static void MoveRoot(Scene scene, string rootName, Vector3 worldPos)
        {
            GameObject go = scene.GetRootGameObjects().FirstOrDefault(r => r.name == rootName);
            if (go == null) return;
            go.transform.position = worldPos;
        }
    }
}
