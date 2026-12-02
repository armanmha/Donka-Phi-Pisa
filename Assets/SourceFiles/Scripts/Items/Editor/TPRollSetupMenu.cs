using DonkaPhiPisa.FratHouse;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Items.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > TP Roll.
    ///   Set Up TP Roll                      the TP Roll item (stacks to 3, hold G to aim with a landing ring, let go to throw),
    ///                                       its unrolled-TP trail, the TP pack, and the TP targets; registers them with Mirror.
    ///   Add TP Tutorial To Open Frat House  puts the pack, the mounted donkey head and the two bonus targets in the
    ///                                       kitchen, switches the tutorial orders to the TP ones and makes the stairwell
    ///                                       door wait for the donkey head instead of the donkey juice. No rebuild needed.
    /// The frat house Rebuild does both of these too. Safe to run more than once.
    /// </summary>
    public static class TPRollSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Items/TP Roll/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        private const string TargetsFolder = "Assets/Prefabs/Items/TP";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";

        public const string ItemId = "tp_roll";
        public const string ItemName = "TP Roll";
        public const string DonkeyHeadObjective = "tp_donkey_head";
        public const string GrabObjective = "grab_tp";
        public const string BonusObjective = "tp_bonus";

        private static string DroppedPath => $"{PrefabFolder}/{ItemName}_Dropped.prefab";
        private static string StreamerPath => $"{TargetsFolder}/TP Streamer.prefab";
        private static string PackPath => $"{TargetsFolder}/TP Pack.prefab";
        private static string DonkeyHeadPath => $"{TargetsFolder}/TP Target - Donkey Head.prefab";
        private static string FanPath => $"{TargetsFolder}/TP Target - Ceiling Fan.prefab";
        private static string CompositePath => $"{TargetsFolder}/TP Target - Composite.prefab";

        private const float RollDiameter = 0.11f, RollHeight = 0.1f;

        // =====================================================================
        // Menu
        // =====================================================================

        [MenuItem(Menu + "Set Up TP Roll", priority = 0)]
        public static void SetUp()
        {
            CreateItemAndPrefabs();
            RegisterWithNetworkManager();
        }

        /// <summary>
        /// Sets up the TP assets, then adds the kitchen TP setup to the open scene's FratHouse, removes its instruction signs,
        /// points the "(opens after TP)" doors at the donkey head and switches the tutorial orders to the TP ones.
        /// </summary>
        [MenuItem(Menu + "Add TP Tutorial To Open Frat House", priority = 1)]
        public static void AddToOpenFratHouse()
        {
            SetUp();
            Scene scene = SceneManager.GetActiveScene();
            GameObject house = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "FratHouse") house = root;
            if (house == null)
            {
                Debug.LogError("[TP] No \"FratHouse\" in the open scene. Open FratHouse_Tutorial (or run Frat House > Create) first.");
                return;
            }
            Transform tutorial = house.transform.Find("Tutorial");
            if (tutorial == null) tutorial = house.transform;
            Transform group = PlaceInFratHouse(tutorial);
            // no instruction signs anywhere in the house (players learn from their objectives, Tab)
            var signs = new System.Collections.Generic.List<GameObject>();
            foreach (Transform t in house.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Sign: ")) signs.Add(t.gameObject);
            foreach (GameObject sign in signs)
                if (sign != null) Undo.DestroyObjectImmediate(sign);
            UseTPGate(scene);
            DonkaPhiPisa.Objectives.EditorTools.ObjectivesSetupMenu.UseTutorialObjectives(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = group.gameObject;
            Debug.Log("[TP] Added the TP pack, donkey head, ceiling fan and composite to the kitchen and switched the tutorial " +
                      "orders to TP. Save the scene (Ctrl+S).");
        }

        // =====================================================================
        // Assets
        // =====================================================================

        /// <summary>Creates (or updates) the TP Roll item, its world prefab, the streamer, the pack and the targets.</summary>
        public static ItemData CreateItemAndPrefabs()
        {
            EnsureFolder(ItemsFolder);
            EnsureFolder(PrefabFolder);
            EnsureFolder(TargetsFolder);

            GameObject streamer = AssetDatabase.LoadAssetAtPath<GameObject>(StreamerPath) ?? BuildStreamer();

            string assetPath = $"{ItemsFolder}/{ItemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.itemId = ItemId;
                item.displayName = ItemName;
                item.description = "Toilet paper. Throw it at things. It unspools as it flies and rolls, and makes noise where it lands.";
                AssetDatabase.CreateAsset(item, assetPath);
            }
            item.maxStack = 3;
            if (Mathf.Approximately(item.weight, 0.5f)) item.weight = 0.15f;
            item.throwable = true;
            item.minThrowSpeed = 5f;
            item.maxThrowSpeed = 12f;
            item.chargeTime = 0.8f;
            item.throwArc = 0.2f;
            item.throwSpin = -10f; // topspin: it lands and keeps rolling forward, unspooling
            item.throwVerb = "Throw";
            item.showLandingMarker = true;
            if (item.worldPrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(DroppedPath) == null)
                item.worldPrefab = BuildRollPrefab(item);
            EditorUtility.SetDirty(item);

            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(DroppedPath, null);
            UpdateRollPrefab(streamer);

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PackPath) == null) BuildPack();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(DonkeyHeadPath) == null) BuildDonkeyHead();
            FitDonkeyHeadColliders();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(FanPath) == null) BuildCeilingFan();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(CompositePath) == null) BuildComposite();
            foreach (string path in new[] { DonkeyHeadPath, FanPath, CompositePath }) ClearHitMessage(path);

            AssetDatabase.SaveAssets();
            return item;
        }

        /// <summary>Mirror only spawns prefabs it knows about: the thrown roll and the TP it leaves behind.</summary>
        public static void RegisterWithNetworkManager()
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{ItemName}.asset") ?? CreateItemAndPrefabs();
            GameObject streamer = AssetDatabase.LoadAssetAtPath<GameObject>(StreamerPath);
            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager == null)
            {
                Debug.LogWarning("[TP] No NetworkManager in the open scene; open a game scene and run Set Up TP Roll again so throwing works.");
                return;
            }
            bool changed = false;
            foreach (GameObject prefab in new[] { item.worldPrefab, streamer })
            {
                if (prefab == null || manager.spawnPrefabs.Contains(prefab)) continue;
                if (!changed) Undo.RecordObject(manager, "Register TP Roll");
                manager.spawnPrefabs.Add(prefab);
                changed = true;
            }
            if (!changed) return;
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Debug.Log("[TP] Registered the TP Roll and TP Streamer with the NetworkManager. Save the scene (Ctrl+S).");
        }

        /// <summary>
        /// Makes a bare-bones roll prefab (model, Rigidbody, WorldItem, TPRoll); UpdateRollPrefab then fills in its colliders and pose.
        /// </summary>
        private static GameObject BuildRollPrefab(ItemData item)
        {
            var root = new GameObject(ItemName);
            GameObject model = RollModel(root.transform, Vector3.zero);
            model.name = "Model";

            root.AddComponent<Rigidbody>(); // colliders, damping and the lying-down pose: UpdateRollPrefab

            WorldItem worldItem = root.AddComponent<WorldItem>(); // also adds NetworkIdentity
            worldItem.item = item;
            worldItem.amount = 1;
            root.AddComponent<TPRoll>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, DroppedPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[TP] Created {DroppedPath}.");
            return prefab;
        }

        /// <summary>
        /// Brings the roll's world prefab up to date (also fixes ones made by older versions of this menu):
        /// lying on its side so it rolls forward, a round collider, and a little grip so it rolls instead of sliding.
        /// </summary>
        private static void UpdateRollPrefab(GameObject streamer)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(DroppedPath);
            if (root == null) return;
            try
            {
                float r = RollDiameter * 0.5f;

                // lying on its side, axis along X: the throw's spin (around the player's right) rolls it forward
                Transform model = root.transform.Find("Model");
                if (model != null)
                {
                    model.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    model.localPosition = new Vector3(RollHeight * 0.5f, r, 0f); // keeps its middle at (0, r, 0)
                }

                // old versions had a box: swap it for a ball-shaped collider so it rolls
                foreach (BoxCollider box in root.GetComponents<BoxCollider>()) Object.DestroyImmediate(box, true);
                SphereCollider solid = null, grab = null;
                foreach (SphereCollider c in root.GetComponents<SphereCollider>())
                    if (c.isTrigger) grab = c; else solid = c;
                if (solid == null) solid = root.AddComponent<SphereCollider>();
                solid.center = new Vector3(0f, r, 0f);
                solid.radius = r;
                solid.sharedMaterial = GetGrip();
                if (grab == null) { grab = root.AddComponent<SphereCollider>(); grab.isTrigger = true; } // easier to aim at with E
                grab.center = new Vector3(0f, r, 0f);
                grab.radius = 0.13f;

                Rigidbody body = root.GetComponent<Rigidbody>();
                if (body == null) body = root.AddComponent<Rigidbody>();
                body.linearDamping = 0.2f;   // paper: a bit of air drag
                body.angularDamping = 0.3f;  // rolls freely; TPRoll's unspool drag is what stops it
                body.maxAngularVelocity = 60f;

                TPRoll roll = root.GetComponent<TPRoll>();
                if (roll == null) roll = root.AddComponent<TPRoll>(); // (not ??: Unity's fake-null objects)
                roll.streamerPrefab = streamer;
                PrefabUtility.SaveAsPrefabAsset(root, DroppedPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The roll's physics material: grippy with a little bounce, so a spinning roll rolls along instead of sliding.</summary>
        private static PhysicsMaterial GetGrip()
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/TP_Roll_Grip.physicMaterial";
            PhysicsMaterial m = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (m == null)
            {
                m = new PhysicsMaterial("TP roll grip");
                AssetDatabase.CreateAsset(m, path);
            }
            m.bounciness = 0.15f;     // a soft thud, a small hop
            m.dynamicFriction = 0.7f; // grips the floor, so the spin turns into rolling
            m.staticFriction = 0.8f;
            m.bounceCombine = PhysicsMaterialCombine.Average;
            m.frictionCombine = PhysicsMaterialCombine.Maximum;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The networked trail of unrolled paper a thrown roll leaves behind (NetworkIdentity + TPStreamer, two-sided paper).</summary>
        private static GameObject BuildStreamer()
        {
            var root = new GameObject("TP Streamer");
            root.AddComponent<NetworkIdentity>();
            TPStreamer s = root.AddComponent<TPStreamer>();
            s.paper = GetMaterial("TP_Paper", new Color(0.93f, 0.92f, 0.88f), 0.05f, twoSided: true);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, StreamerPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>A bulk pack on the counter: 6 rolls in plastic wrap. E tops you up to 3.</summary>
        private static void BuildPack()
        {
            var root = new GameObject("TP Pack");
            root.AddComponent<NetworkIdentity>();
            root.AddComponent<TPPack>();
            root.AddComponent<ObjectiveTarget>().objectiveId = GrabObjective;

            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 2; y++)
                RollModel(root.transform, new Vector3((x - 1) * RollDiameter, y * RollHeight, 0f)).name = "Roll";
            for (int x = 0; x < 3; x++)
                RollModel(root.transform, new Vector3((x - 1) * RollDiameter, 0f, RollDiameter)).name = "Roll";

            Vector3 size = new Vector3(RollDiameter * 3f + 0.01f, RollHeight * 2f + 0.01f, RollDiameter * 2f + 0.01f);
            Vector3 center = new Vector3(0f, size.y * 0.5f - 0.005f, RollDiameter * 0.5f);
            GameObject wrap = Prim(root.transform, PrimitiveType.Cube, "Plastic wrap", center, size,
                GetMaterial("TP_Wrap", new Color(0.75f, 0.85f, 1f), 0.85f), false);
            wrap.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Prim(root.transform, PrimitiveType.Cube, "Label", center + new Vector3(0f, 0.02f, -size.z * 0.5f - 0.002f),
                new Vector3(size.x * 0.7f, 0.08f, 0.003f), GetMaterial("TP_Label", new Color(0.2f, 0.45f, 0.85f), 0.3f), false);

            BoxCollider c = root.AddComponent<BoxCollider>();
            c.center = center;
            c.size = size + Vector3.one * 0.04f;

            PrefabUtility.SaveAsPrefabAsset(root, PackPath);
            Object.DestroyImmediate(root);
        }

        /// <summary>A mounted (fake) donkey head on a plaque, facing +Z. The main TP target.</summary>
        private static void BuildDonkeyHead()
        {
            Material wood = GetMaterial("TP_Plaque", new Color(0.28f, 0.17f, 0.09f), 0.45f);
            Material fur = GetMaterial("TP_DonkeyFur", new Color(0.45f, 0.4f, 0.36f), 0.1f);
            Material muzzle = GetMaterial("TP_DonkeyMuzzle", new Color(0.78f, 0.74f, 0.68f), 0.1f);
            Material dark = GetMaterial("TP_DonkeyDark", new Color(0.06f, 0.05f, 0.05f), 0.7f);
            Material gold = GetMaterial("TP_Brass", new Color(0.75f, 0.6f, 0.25f), 0.6f, metallic: 0.8f);

            var root = new GameObject("TP Target - Donkey Head");
            Transform t = root.transform;
            Prim(t, PrimitiveType.Cube, "Plaque", new Vector3(0f, 0f, 0.025f), new Vector3(0.55f, 0.7f, 0.05f), wood, false);
            Prim(t, PrimitiveType.Cube, "Name plate", new Vector3(0f, -0.27f, 0.052f), new Vector3(0.28f, 0.07f, 0.006f), gold, false);
            Prim(t, PrimitiveType.Sphere, "Neck", new Vector3(0f, -0.06f, 0.14f), new Vector3(0.3f, 0.38f, 0.26f), fur, false);
            Transform head = Prim(t, PrimitiveType.Sphere, "Head", new Vector3(0f, 0.02f, 0.3f), new Vector3(0.28f, 0.3f, 0.42f), fur, false).transform;
            head.localRotation = Quaternion.Euler(18f, 0f, 0f); // nose tipped down a bit
            Prim(t, PrimitiveType.Sphere, "Muzzle", new Vector3(0f, -0.08f, 0.48f), new Vector3(0.22f, 0.2f, 0.22f), muzzle, false);
            foreach (float x in new[] { -0.045f, 0.045f })
            {
                Prim(t, PrimitiveType.Sphere, "Nostril", new Vector3(x, -0.07f, 0.585f), new Vector3(0.035f, 0.05f, 0.02f), dark, false);
                Prim(t, PrimitiveType.Sphere, "Eye", new Vector3(x * 2.6f, 0.1f, 0.38f), Vector3.one * 0.045f, dark, false);
                GameObject ear = Prim(t, PrimitiveType.Capsule, "Ear", new Vector3(x * 2.2f, 0.33f, 0.24f), new Vector3(0.07f, 0.17f, 0.05f), fur, false);
                ear.transform.localRotation = Quaternion.Euler(-12f, 0f, x > 0 ? -22f : 22f);
            }
            Prim(t, PrimitiveType.Cube, "Mane", new Vector3(0f, 0.17f, 0.17f), new Vector3(0.05f, 0.08f, 0.22f), dark, false)
                .transform.localRotation = Quaternion.Euler(-25f, 0f, 0f);

            // colliders: FitDonkeyHeadColliders (shaped like the head, so TP drapes on it, not on an invisible box)

            TPTarget target = root.AddComponent<TPTarget>();
            target.targetId = "donkey_head";
            target.hitRadius = 0.9f; // generous: anywhere near it counts
            target.hitMessage = ""; // no pop-up: the objective ticks off on the list
            root.AddComponent<ObjectiveTarget>().objectiveId = DonkeyHeadObjective;

            PrefabUtility.SaveAsPrefabAsset(root, DonkeyHeadPath);
            Object.DestroyImmediate(root);
        }

        /// <summary>
        /// Gives the donkey head colliders that follow its shape (plaque, neck, head, muzzle) instead of one big box,
        /// so paper caught on it lies on the head itself. Also fixes heads made by older versions of this menu.
        /// The hit area for the objective is separate (TPTarget.hitRadius), so it's still easy to hit.
        /// </summary>
        private static void FitDonkeyHeadColliders()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(DonkeyHeadPath);
            if (root == null) return;
            try
            {
                foreach (Collider old in root.GetComponents<Collider>()) Object.DestroyImmediate(old, true);
                Transform oldHead = root.transform.Find("Head collider");
                if (oldHead != null) Object.DestroyImmediate(oldHead.gameObject, true);

                BoxCollider plaque = root.AddComponent<BoxCollider>();
                plaque.center = new Vector3(0f, 0f, 0.025f);
                plaque.size = new Vector3(0.55f, 0.7f, 0.05f);

                CapsuleCollider neck = root.AddComponent<CapsuleCollider>(); // a tall egg, like the neck model
                neck.direction = 1; // along Y
                neck.center = new Vector3(0f, -0.06f, 0.14f);
                neck.radius = 0.13f;
                neck.height = 0.38f;

                SphereCollider muzzle = root.AddComponent<SphereCollider>();
                muzzle.center = new Vector3(0f, -0.08f, 0.48f);
                muzzle.radius = 0.1f;

                // the head is a long egg tipped nose-down: a capsule turned the same way
                var headGo = new GameObject("Head collider");
                headGo.transform.SetParent(root.transform, false);
                headGo.transform.localPosition = new Vector3(0f, 0.02f, 0.3f);
                headGo.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
                CapsuleCollider head = headGo.AddComponent<CapsuleCollider>();
                head.direction = 2; // along Z
                head.radius = 0.135f;
                head.height = 0.42f;

                // the ears and mane stick up off the head: paper should catch on them, not pass through
                foreach (Transform child in root.transform)
                {
                    if (child.name != "Ear" && child.name != "Mane") continue;
                    foreach (Collider old in child.GetComponents<Collider>()) Object.DestroyImmediate(old, true);
                    if (child.name == "Ear") child.gameObject.AddComponent<CapsuleCollider>(); // fits the capsule model
                    else child.gameObject.AddComponent<BoxCollider>();
                }

                PrefabUtility.SaveAsPrefabAsset(root, DonkeyHeadPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>No pop-up text when a target is hit (also fixes targets made by older versions of this menu).</summary>
        private static void ClearHitMessage(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null) return;
            try
            {
                TPTarget target = root.GetComponent<TPTarget>();
                if (target == null || string.IsNullOrEmpty(target.hitMessage)) return;
                target.hitMessage = "";
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>A cheap ceiling fan; pivot at the ceiling mount (hangs down). Bonus target.</summary>
        private static void BuildCeilingFan()
        {
            Material metal = GetMaterial("TP_FanMetal", new Color(0.55f, 0.5f, 0.42f), 0.6f, metallic: 0.6f);
            Material blade = GetMaterial("TP_FanBlade", new Color(0.35f, 0.22f, 0.12f), 0.35f);
            var root = new GameObject("TP Target - Ceiling Fan");
            Transform t = root.transform;
            Prim(t, PrimitiveType.Cylinder, "Rod", new Vector3(0f, -0.15f, 0f), new Vector3(0.03f, 0.15f, 0.03f), metal, false);
            Prim(t, PrimitiveType.Cylinder, "Motor", new Vector3(0f, -0.36f, 0f), new Vector3(0.22f, 0.07f, 0.22f), metal, false);
            for (int i = 0; i < 4; i++)
            {
                GameObject b = Prim(t, PrimitiveType.Cube, "Blade", Vector3.zero, new Vector3(0.14f, 0.012f, 0.55f), blade, false);
                b.transform.localRotation = Quaternion.Euler(0f, i * 90f + 20f, 6f);
                b.transform.localPosition = b.transform.localRotation * new Vector3(0f, 0f, 0.38f) + new Vector3(0f, -0.38f, 0f);
            }
            BoxCollider c = root.AddComponent<BoxCollider>();
            c.center = new Vector3(0f, -0.33f, 0f);
            c.size = new Vector3(1.3f, 0.12f, 1.3f);

            TPTarget target = root.AddComponent<TPTarget>();
            target.targetId = "ceiling_fan";
            target.bonus = true;
            target.hitRadius = 0.45f;
            target.hitMessage = ""; // no pop-up: the objective ticks off on the list

            PrefabUtility.SaveAsPrefabAsset(root, FanPath);
            Object.DestroyImmediate(root);
        }

        /// <summary>A pledge class composite in a frame, facing +Z. Bonus target.</summary>
        private static void BuildComposite()
        {
            var root = new GameObject("TP Target - Composite");
            Transform t = root.transform;
            Prim(t, PrimitiveType.Cube, "Frame", new Vector3(0f, 0f, 0.02f), new Vector3(0.7f, 0.9f, 0.04f),
                GetMaterial("TP_Plaque", new Color(0.28f, 0.17f, 0.09f), 0.45f), false);
            Prim(t, PrimitiveType.Cube, "Photo", new Vector3(0f, 0f, 0.041f), new Vector3(0.6f, 0.78f, 0.003f),
                GetMaterial("TP_Composite", new Color(0.62f, 0.58f, 0.5f), 0.4f), false);
            for (int row = 0; row < 4; row++) // rows of little faces
            for (int col = 0; col < 4; col++)
                Prim(t, PrimitiveType.Sphere, "Face", new Vector3(-0.21f + col * 0.14f, 0.24f - row * 0.17f, 0.044f),
                    new Vector3(0.06f, 0.08f, 0.004f), GetMaterial("TP_Face", new Color(0.82f, 0.68f, 0.55f), 0.2f), false);
            BoxCollider c = root.AddComponent<BoxCollider>();
            c.center = new Vector3(0f, 0f, 0.03f);
            c.size = new Vector3(0.7f, 0.9f, 0.08f);

            TPTarget target = root.AddComponent<TPTarget>();
            target.targetId = "composite";
            target.bonus = true;
            target.hitRadius = 0.4f;
            target.hitMessage = ""; // no pop-up: the objective ticks off on the list

            PrefabUtility.SaveAsPrefabAsset(root, CompositePath);
            Object.DestroyImmediate(root);
        }

        /// <summary>One roll standing on end, its bottom at <paramref name="bottom"/>: white paper with the cardboard tube showing.</summary>
        private static GameObject RollModel(Transform parent, Vector3 bottom)
        {
            var roll = new GameObject("TP roll");
            roll.transform.SetParent(parent, false);
            roll.transform.localPosition = bottom;
            Prim(roll.transform, PrimitiveType.Cylinder, "Paper", new Vector3(0f, RollHeight * 0.5f, 0f),
                new Vector3(RollDiameter, RollHeight * 0.5f, RollDiameter), GetMaterial("TP_Paper", new Color(0.93f, 0.92f, 0.88f), 0.05f, twoSided: true), false);
            Prim(roll.transform, PrimitiveType.Cylinder, "Tube", new Vector3(0f, RollHeight * 0.5f, 0f),
                new Vector3(RollDiameter * 0.4f, RollHeight * 0.505f, RollDiameter * 0.4f), GetMaterial("TP_Tube", new Color(0.55f, 0.42f, 0.28f), 0.1f), false);
            Prim(roll.transform, PrimitiveType.Cylinder, "Hole", new Vector3(0f, RollHeight * 0.5f, 0f),
                new Vector3(RollDiameter * 0.34f, RollHeight * 0.51f, RollDiameter * 0.34f), GetMaterial("TP_Hole", new Color(0.08f, 0.06f, 0.05f), 0f), false);
            return roll;
        }

        // =====================================================================
        // Frat house
        // =====================================================================

        /// <summary>
        /// Puts the kitchen TP setup under <paramref name="tutorial"/> (house-local coordinates, like the rest of the
        /// frat house builder). Replaces an older copy. Returns the new group.
        /// </summary>
        public static Transform PlaceInFratHouse(Transform tutorial)
        {
            Transform old = tutorial.Find("TP tutorial");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var group = new GameObject("TP tutorial").transform;
            group.SetParent(tutorial, false);

            // kitchen = x 13-20, z 0-12. Pack on the counter (right wall), head on the foyer wall across from it
            Place(group, PackPath, new Vector3(19.5f, 0.94f, 8.4f), -90f);
            Place(group, DonkeyHeadPath, new Vector3(13.08f, 1.85f, 7.6f), 90f);
            Place(group, FanPath, new Vector3(15.4f, 3.0f, 9.2f), 0f);
            Place(group, CompositePath, new Vector3(14.4f, 1.75f, 0.13f), 0f);

            // the back rooms stay locked until the donkey head is TP'd: the laundry room next to the bathroom
            // (its door off the foyer hallway) and the pantry behind the kitchen (connects to the laundry)
            LockedDoor(group, "Laundry door (opens after TP)", new Vector3(10f, 0f, 12f), 1.0f);
            LockedDoor(group, "Pantry door from kitchen (opens after TP)", new Vector3(15f, 0f, 12f), 1.2f);

            // walking into the laundry room completes "Sneak through the laundry room" (x 9-13, z 12-18)...
            var laundry = new GameObject("Laundry room reached").transform;
            laundry.SetParent(group, false);
            laundry.localPosition = new Vector3(11f, 1.2f, 15.05f);
            var area = laundry.gameObject.AddComponent<DonkaPhiPisa.Objectives.AreaObjectiveTrigger>();
            area.areaId = "laundry";
            area.size = new Vector3(3.6f, 2.4f, 5.5f);

            // ...which makes the frat brother blocking the main stairs step aside: upstairs is off limits until then
            StairGate(group);
            return group;
        }

        public const string LaundryObjective = "through_laundry";
        private static readonly Rect MainStairs = Rect.MinMaxRect(11.2f, 3.5f, 12.8f, 7.98f); // FratHouseBuilder.MainStairHole

        /// <summary>
        /// A frat brother standing at the foot of the main stairs (foyer), blocking the way up, with an invisible wall
        /// across the stairs. Once someone has been through the laundry room, the wall goes and he walks off to the
        /// foyer's corner: you can go up. He never scares or hazes anyone. Also an invisible wall along the stairs' open
        /// side, so nobody hops on halfway up.
        /// </summary>
        private static void StairGate(Transform parent)
        {
            var root = new GameObject("Stair bouncer (moves after the laundry room)").transform;
            root.SetParent(parent, false);

            // the invisible wall across the bottom of the stairs (turned off when he steps aside)
            var front = new GameObject("Stair blocker (invisible)");
            front.transform.SetParent(root, false);
            front.transform.localPosition = new Vector3(MainStairs.center.x, 1.6f, MainStairs.yMin - 0.15f);
            BoxCollider wall = front.AddComponent<BoxCollider>();
            wall.size = new Vector3(MainStairs.width + 0.2f, 3.2f, 0.1f);
            front.AddComponent<DonkaPhiPisa.NPC.NavMeshIgnore>();

            // the stairs' left side is open to the foyer: an invisible wall there (stays; the way up is the front)
            var side = new GameObject("Stair side blocker (invisible)");
            side.transform.SetParent(root, false);
            side.transform.localPosition = new Vector3(MainStairs.xMin - 0.05f, 1.6f, MainStairs.center.y);
            side.AddComponent<BoxCollider>().size = new Vector3(0.1f, 3.2f, MainStairs.height + 0.2f);
            side.AddComponent<DonkaPhiPisa.NPC.NavMeshIgnore>();

            // him: right in front of the stairs, facing the foyer
            var brother = (GameObject)PrefabUtility.InstantiatePrefab(DonkaPhiPisa.NPC.EditorTools.FratBrotherSetupMenu.CreatePrefab(), parent.gameObject.scene);
            brother.name = "Frat brother (stairs bouncer)";
            brother.transform.SetParent(root, false);
            brother.transform.localPosition = new Vector3(MainStairs.center.x, 0f, MainStairs.yMin - 0.6f);
            brother.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            DonkaPhiPisa.NPC.FratBrotherNPC npc = brother.GetComponent<DonkaPhiPisa.NPC.FratBrotherNPC>();
            npc.scriptedOnly = true;
            npc.appearBehindPlayer = false;

            // where he goes: the foyer's front-left corner, looking back into the room
            var corner = new GameObject("Stairs bouncer corner (foyer)").transform;
            corner.SetParent(root, false);
            corner.localPosition = new Vector3(7.6f, 0f, 0.7f);
            corner.localRotation = Quaternion.Euler(0f, 45f, 0f);
            npc.restSpot = corner;
            EditorUtility.SetDirty(npc);

            StairBouncer bouncer = root.gameObject.AddComponent<StairBouncer>();
            bouncer.brother = npc;
            bouncer.restSpot = corner;
            bouncer.requiredObjective = LaundryObjective;
            bouncer.blocker = wall;
        }

        private const float DoorHeight = 2.2f; // same as the frat house doorways

        /// <summary>
        /// A shut door filling a doorway in the wall between the front rooms and the back rooms (z = 12), hinged at
        /// <paramref name="hingeSide"/> (house-local, the doorway's left edge). It swings open into the back room
        /// once the donkey head objective is done (TutorialGate).
        /// </summary>
        private static void LockedDoor(Transform parent, string name, Vector3 hingeSide, float width)
        {
            Material wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/SourceFiles/Materials/FratHouse/DarkWood.mat")
                            ?? GetMaterial("TP_Plaque", new Color(0.28f, 0.17f, 0.09f), 0.45f);
            Material metal = AssetDatabase.LoadAssetAtPath<Material>("Assets/SourceFiles/Materials/FratHouse/Metal.mat")
                             ?? GetMaterial("TP_FanMetal", new Color(0.55f, 0.5f, 0.42f), 0.6f, metallic: 0.6f);

            var gate = new GameObject(name).transform;
            gate.SetParent(parent, false);
            gate.localPosition = hingeSide;
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(gate, false);

            Prim(hinge, PrimitiveType.Cube, "Door", new Vector3(width * 0.5f, DoorHeight * 0.5f, 0f),
                new Vector3(width - 0.02f, DoorHeight, 0.05f), wood, true);
            foreach (float z in new[] { -0.05f, 0.05f })
                Prim(hinge, PrimitiveType.Sphere, "Knob", new Vector3(width - 0.15f, 1.0f, z), Vector3.one * 0.07f, metal, false);

            TutorialGate door = gate.gameObject.AddComponent<TutorialGate>(); // also adds NavMeshIgnore
            door.hinge = hinge;
            SetUpGate(door);
        }

        /// <summary>Drops an instance of a prefab under <paramref name="parent"/> at a house-local spot, turned by <paramref name="yaw"/>.</summary>
        private static void Place(Transform parent, string prefabPath, Vector3 localPos, float yaw)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) { Debug.LogWarning($"[TP] Missing {prefabPath}; run Set Up TP Roll."); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>The stairwell door opens once the donkey head is TP'd (instead of after the donkey juice).</summary>
        public static void UseTPGate(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (TutorialGate gate in root.GetComponentsInChildren<TutorialGate>(true))
                if (gate.name.EndsWith("(opens after TP)")) // only the laundry + pantry doors (basement: key, stairs: laundry)
                    SetUpGate(gate);
        }

        public static void SetUpGate(TutorialGate gate)
        {
            Undo.RecordObject(gate, "TP gate");
            gate.requiredObjective = DonkeyHeadObjective;
            gate.lockedMessage = "Locked. TP the donkey head in the kitchen first.";
            EditorUtility.SetDirty(gate);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        /// <summary>A named Unity primitive placed and scaled under <paramref name="parent"/>; its collider is removed unless asked for.</summary>
        private static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Loads or creates a plain lit material by name and sets its colour and shine (two-sided for the paper).</summary>
        private static Material GetMaterial(string name, Color color, float smoothness, float metallic = 0f, bool twoSided = false)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (twoSided)
            {
                m.SetFloat("_Cull", 0f); // both sides (the unrolled ribbon is seen from above and below)
                m.doubleSidedGI = true;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
