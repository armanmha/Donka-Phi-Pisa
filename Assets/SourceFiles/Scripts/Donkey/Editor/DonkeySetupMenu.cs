using System.Collections.Generic;
using System.Linq;
using DonkaPhiPisa.Networking;
using kcp2k;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Donkey.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Donkey.
    /// Open the game scene to set up (FratHouse_Tutorial or Forest1) first, and don't be in Play mode. Safe to run more than once.
    /// Model: Models/Donkey/NewDonkey/Donkey.fbx (imported as Legacy animation, which RidableDonkey plays).
    /// The first donkey (Quaternius, Models/Donkey/Donkey.glb) is no longer used.
    ///
    /// To change the model of donkeys that are already placed, use "Swap Model In Existing Prefab": it edits the
    /// prefab in place, so every scene's donkeys update and nothing in the scenes changes. "Create Donkey Prefab"
    /// rebuilds the prefab from scratch instead, which can lose placed donkeys' positions in scenes.
    /// </summary>
    public static class DonkeySetupMenu
    {
        private const string ModelPath = "Assets/SourceFiles/Models/Donkey/NewDonkey/Donkey.fbx";

        // the model's animation names (RidableDonkey matches them with or without the "Armature|" prefix)
        private const string IdleClip = "idle", WalkClip = "walk", TrotClip = "trot", GallopClip = "run", EatClip = "grazing";
        private const string PrefabPath = "Assets/Prefabs/Donkey/RidableDonkey.prefab";
        private const string Menu = "Tools/Donka Phi Pisa/Donkey/";
        private const string TestScenePath = "Assets/Scenes/Test/DonkeyTest.unity";
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";

        private const float TargetLength = 2.0f; // nose to tail, metres (first guess; then sized by WithersHeight)

        /// <summary>Height of the base of the neck (the shoulders) above the ground, metres: about the first donkey's size.</summary>
        private const float WithersHeight = 0.95f;

        [MenuItem(Menu + "Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            if (CreatePrefab() != null) AddDonkeysToScene();
        }

        /// <summary>
        /// Builds RidableDonkey.prefab from scratch (model, body, seat, rider-to-server NetworkTransform) and adds it to the open
        /// scene's NetworkManager spawn list. Returns the prefab, or null in Play mode or if the model won't load.
        /// </summary>
        [MenuItem(Menu + "1. Create Donkey Prefab + Register With NetworkManager", priority = 20)]
        public static GameObject CreatePrefab()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Donkey] Leave Play mode first.");
                return null;
            }

            GameObject model = LoadModel();
            if (model == null) return null;

            GameObject root = new GameObject("RidableDonkey");
            try
            {
                // networking: the rider's computer steers (authority is handed over on mount)
                RidableDonkey donkey = root.AddComponent<RidableDonkey>(); // also adds NetworkIdentity + CharacterController
                Bounds b = PutModelOn(root, donkey, model);

                NetworkTransformReliable sync = root.AddComponent<NetworkTransformReliable>();
                sync.target = root.transform;
                sync.syncDirection = SyncDirection.ClientToServer;
                sync.syncScale = false;

                EnsureFolder(System.IO.Path.GetDirectoryName(PrefabPath).Replace('\\', '/'));
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);

                // Mirror needs to know the prefab to create it on every computer
                NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
                if (manager != null && prefab != null && !manager.spawnPrefabs.Contains(prefab))
                {
                    Undo.RecordObject(manager, "Register Donkey");
                    manager.spawnPrefabs.Add(prefab);
                    EditorUtility.SetDirty(manager);
                    EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
                }

                Debug.Log($"[Donkey] Made {PrefabPath} ({b.size.z:0.0} m long, {b.size.y:0.0} m tall).");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Replaces the model inside the existing donkey prefab and re-fits its body, seat and look-at box to it.
        /// Edits the prefab in place, so the donkeys already placed in scenes keep their spots and just change
        /// look; scenes themselves don't change. The prefab's other settings (speeds, wandering, NetworkManager
        /// registration...) are kept.
        /// </summary>
        [MenuItem(Menu + "Swap Model In Existing Prefab (keeps scenes)", priority = 19)]
        public static void SwapModel()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Donkey] Leave Play mode first.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                Debug.LogError($"[Donkey] {PrefabPath} doesn't exist yet: use Create Donkey Prefab instead.");
                return;
            }
            GameObject model = LoadModel();
            if (model == null) return;

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                RidableDonkey donkey = root.GetComponent<RidableDonkey>();
                Transform old = root.transform.Find("Model");
                int index = old != null ? old.GetSiblingIndex() : 0;
                if (old != null) Object.DestroyImmediate(old.gameObject);

                Bounds b = PutModelOn(root, donkey, model);
                root.transform.Find("Model").SetSiblingIndex(index);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[Donkey] Swapped {ModelPath} into {PrefabPath} ({b.size.z:0.0} m long, {b.size.y:0.0} m tall). " +
                          "Placed donkeys in every scene now use it. Check riding in Tools > Donka Phi Pisa > Donkey > 3. Create Donkey Test Scene's scene.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Loads the donkey model, making sure its animations import the way RidableDonkey plays them (Legacy).</summary>
        private static GameObject LoadModel()
        {
            if (AssetImporter.GetAtPath(ModelPath) is ModelImporter importer &&
                importer.animationType != ModelImporterAnimationType.Legacy)
            {
                importer.animationType = ModelImporterAnimationType.Legacy;
                importer.SaveAndReimport();
                Debug.Log($"[Donkey] Set {ModelPath} to import Legacy animations (RidableDonkey plays them with an Animation component).");
            }

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) Debug.LogError($"[Donkey] Couldn't load {ModelPath} as a model.");
            return model;
        }

        /// <summary>
        /// Adds the model to the donkey as its "Model" child (facing +Z, ~2 m long, standing at the root), then sizes
        /// the body (CharacterController), the look-at box and the seat to it, and points the animation names at its
        /// clips. Returns the model's bounds (the root is at the origin while this runs).
        /// </summary>
        private static Bounds PutModelOn(GameObject root, RidableDonkey donkey, GameObject model)
        {
            // the model, turned to face +Z, scaled to ~2 m long, standing on the ground at the root
            GameObject visual = PrefabUtility.InstantiatePrefab(model, root.transform) as GameObject;
            if (visual == null) visual = Object.Instantiate(model, root.transform);
            visual.name = "Model";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            Bounds b = WorldBounds(visual);
            float yaw = b.size.x > b.size.z ? 90f : 0f;
            visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            b = WorldBounds(visual);
            Transform head = FindChild(visual.transform, "head");
            if (head != null && head.position.z < b.center.z) yaw += 180f; // head should point forward (+Z)
            visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

            b = WorldBounds(visual);
            float scale = TargetLength / Mathf.Max(0.001f, b.size.z);
            visual.transform.localScale = Vector3.one * scale;
            b = WorldBounds(visual);
            visual.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);

            // then size it by the height of its shoulders (the base of the neck, standing idle), so a player sits on
            // it like on the first donkey; nose-to-tail length misleads, since the neck and tail stretch it out
            Animation clips = visual.GetComponentInChildren<Animation>();
            Transform withers = visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "NeckBase");
            AnimationClip standing = clips != null ? FindClip(clips.gameObject, IdleClip) : null;
            if (withers != null && standing != null)
            {
                standing.SampleAnimation(clips.gameObject, 0f);
                float withersNow = withers.position.y - visual.transform.position.y;
                if (withersNow > 0.05f)
                {
                    visual.transform.localScale *= WithersHeight / withersNow;
                    b = WorldBounds(visual);
                    visual.transform.localPosition += new Vector3(0f, -b.min.y, 0f);
                }
            }
            b = WorldBounds(visual);

            // the animations play from code (idle / walk / gallop / grazing)
            Animation animation = visual.GetComponentInChildren<Animation>();
            if (animation != null) animation.playAutomatically = false;
            else Debug.LogWarning("[Donkey] The model has no Animation component; it won't animate. " +
                                  "Its import settings should use Legacy animation (Rig > Animation Type).");
            donkey.idleAnimation = IdleClip;
            donkey.walkAnimation = WalkClip;
            donkey.trotAnimation = TrotClip;
            donkey.gallopAnimation = GallopClip;
            donkey.eatAnimation = EatClip;

            // measure the real pose and gait from the animations (ground, centre, seat, how fast the hooves move)
            Vector3 seatPoint = FitToAnimations(visual, animation, donkey);
            b = WorldBounds(visual);

            // body for moving and bumping into things (upright capsule around the middle)
            CharacterController controller = root.GetComponent<CharacterController>();
            if (controller == null) controller = root.AddComponent<CharacterController>();
            float height = Mathf.Clamp(b.size.y * 0.85f, 1f, 2f);
            controller.height = height;
            controller.radius = Mathf.Clamp(b.size.x * 0.5f, 0.3f, 0.6f);
            controller.center = new Vector3(0f, height / 2f + controller.skinWidth, 0f);
            controller.stepOffset = 0.4f;
            controller.slopeLimit = 45f;

            // a trigger covering the whole donkey so "look at it and press E" works from nose to tail
            Transform volume = root.transform.Find("Interact Volume");
            if (volume == null)
            {
                volume = new GameObject("Interact Volume").transform;
                volume.SetParent(root.transform, false);
            }
            BoxCollider box = volume.GetComponent<BoxCollider>();
            if (box == null) box = volume.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = b.center;
            box.size = b.size;

            // where the rider sits
            Transform seat = donkey.seat != null ? donkey.seat : root.transform.Find("Seat");
            if (seat == null)
            {
                seat = new GameObject("Seat").transform;
                seat.SetParent(root.transform, false);
            }
            seat.localPosition = seatPoint != Vector3.zero ? seatPoint : new Vector3(0f, b.size.y * 0.62f, -b.size.z * 0.05f);
            donkey.seat = seat;

            return b;
        }

        // ---------------- fitting to the animations ----------------

        /// <summary>How far above the seat (the donkey's back) a seated rider's eyes are, in metres.</summary>
        private const float SeatedEyeHeight = 0.8f;

        /// <summary>Where along the back the rider sits: 0 = over the hips, 1 = at the base of the neck.</summary>
        private const float SeatAlongBack = 0.3f;

        /// <summary>
        /// Plays the model's own animations in the editor and measures them, so the donkey fits its gait instead of
        /// guesses: stands it with its hooves on the ground while idle, centres it side to side, finds the top of
        /// its back for the seat (and how far below that the rider's feet go so their eyes end up at a seated
        /// height), and measures how fast the hooves sweep back in the walk and run clips (the speed each clip
        /// looks right at, which RidableDonkey uses to match leg speed to real speed). Logs what it found.
        /// Returns the seat position (root space), or zero if it couldn't tell.
        /// </summary>
        private static Vector3 FitToAnimations(GameObject visual, Animation animation, RidableDonkey donkey)
        {
            if (animation == null) return Vector3.zero;
            GameObject animated = animation.gameObject;
            AnimationClip idle = FindClip(animated, donkey.idleAnimation);
            AnimationClip walk = FindClip(animated, donkey.walkAnimation);
            AnimationClip run = FindClip(animated, donkey.gallopAnimation);
            var report = new System.Text.StringBuilder("[Donkey] Measured from the animations:");

            // 1. standing pose: hooves on the ground, centred side to side. Measured from the skeleton (hoof and
            //    pelvis bones): reading the skinned mesh's baked vertices gave heights about double the real ones.
            if (idle != null) idle.SampleAnimation(animated, 0f);
            Transform pelvis = Bone(visual, "Pelvis"), neck = Bone(visual, "NeckBase") ?? Bone(visual, "Neck");
            Transform[] hooves = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("Hoof_end")).ToArray();
            if (hooves.Length > 0)
            {
                float lowest = hooves.Min(h => h.position.y);
                float centreX = pelvis != null ? pelvis.position.x : 0f;
                visual.transform.position -= new Vector3(centreX, lowest, 0f);
                report.Append($"\n  ground: moved the model {-lowest:+0.00;-0.00} m up, {-centreX:+0.00;-0.00} m sideways");
            }

            // 2. the seat (only a fallback now: RidableDonkey finds the back from the spine bones while playing)
            Vector3 seatPoint = Vector3.zero;
            if (pelvis != null && neck != null)
            {
                seatPoint = Vector3.Lerp(pelvis.position, neck.position, donkey.seatAlongBack) + Vector3.up * 0.25f;
                seatPoint.x = 0f;
                report.Append($"\n  shoulders {neck.position.y:0.00} m up; seat about {seatPoint.y:0.00} m up");
            }

            // 3. how fast each gait's hooves move along the ground
            float walkSpeed = HoofSpeed(visual, animated, walk, report, "walk");
            float trotSpeed = HoofSpeed(visual, animated, FindClip(animated, donkey.trotAnimation), report, "trot");
            float runSpeed = HoofSpeed(visual, animated, run, report, "run (gallop)");
            if (walkSpeed > 0.2f) donkey.walkClipSpeed = walkSpeed;
            if (trotSpeed > 0.2f) donkey.trotClipSpeed = trotSpeed;
            if (runSpeed > 0.2f) donkey.gallopClipSpeed = runSpeed;

            if (idle != null) idle.SampleAnimation(animated, 0f); // leave it standing
            Debug.Log(report.ToString());
            return seatPoint;
        }

        /// <summary>
        /// The ground speed a gait clip looks right at: while a hoof is planted it should sweep backwards at exactly
        /// the speed the donkey travels. Also warns if the clip moves the whole body forward by itself ("root
        /// motion"), which RidableDonkey can't use and which would look like sliding and snapping back.
        /// </summary>
        private static float HoofSpeed(GameObject visual, GameObject animated, AnimationClip clip,
                                       System.Text.StringBuilder report, string label)
        {
            if (clip == null) { report.Append($"\n  {label}: no clip"); return 0f; }
            Transform[] hooves = visual.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.EndsWith("Hoof_end")).ToArray();
            if (hooves.Length == 0)
                hooves = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("Hoof")).ToArray();
            Transform pelvis = Bone(visual, "Pelvis");
            if (hooves.Length == 0) { report.Append($"\n  {label}: no hoof bones found"); return 0f; }

            const int samples = 120;
            float dt = clip.length / samples;
            var y = new float[hooves.Length, samples + 1];
            var z = new float[hooves.Length, samples + 1];
            float pelvisStart = 0f, pelvisEnd = 0f;
            for (int i = 0; i <= samples; i++)
            {
                clip.SampleAnimation(animated, i * dt);
                for (int h = 0; h < hooves.Length; h++)
                {
                    y[h, i] = hooves[h].position.y;
                    z[h, i] = hooves[h].position.z;
                }
                if (pelvis != null)
                {
                    if (i == 0) pelvisStart = pelvis.position.z;
                    if (i == samples) pelvisEnd = pelvis.position.z;
                }
            }

            var sweep = new List<float>();
            for (int h = 0; h < hooves.Length; h++)
            {
                float low = float.MaxValue;
                for (int i = 0; i <= samples; i++) low = Mathf.Min(low, y[h, i]);
                for (int i = 0; i < samples; i++)
                    if (y[h, i] < low + 0.03f && y[h, i + 1] < low + 0.03f) // planted
                        sweep.Add(-(z[h, i + 1] - z[h, i]) / dt);
            }
            float stance = Median(sweep.Where(v => v > 0f).ToList());
            float rootMotion = clip.length > 0f ? (pelvisEnd - pelvisStart) / clip.length : 0f;
            float speed = stance + Mathf.Max(0f, rootMotion);

            report.Append($"\n  {label}: {clip.length:0.00} s loop, hooves sweep at {stance:0.00} m/s → plays at normal speed when moving {speed:0.00} m/s");
            if (Mathf.Abs(rootMotion) > 0.1f)
                report.Append($"  ⚠ the clip itself moves the body {rootMotion:0.00} m/s (root motion): expect sliding that snaps back each loop");
            return speed;
        }

        /// <summary>
        /// Every vertex of the model in world space, skinned meshes baked in their current pose. No longer used for fitting:
        /// the baked heights came out about double (see <see cref="FitToAnimations"/>).
        /// </summary>
        private static List<Vector3> BakedVertices(GameObject visual)
        {
            var points = new List<Vector3>();
            var mesh = new Mesh();
            foreach (SkinnedMeshRenderer skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.BakeMesh(mesh, true);
                Matrix4x4 m = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                foreach (Vector3 v in mesh.vertices) points.Add(m.MultiplyPoint3x4(v));
            }
            Object.DestroyImmediate(mesh);
            foreach (MeshFilter filter in visual.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null)
                    foreach (Vector3 v in filter.sharedMesh.vertices) points.Add(filter.transform.TransformPoint(v));
            return points;
        }

        /// <summary>The model's clip called <paramref name="name"/>, ignoring case and any "Armature|" style prefix. Null if there isn't one.</summary>
        private static AnimationClip FindClip(GameObject animated, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (AnimationClip clip in AnimationUtility.GetAnimationClips(animated))
            {
                if (clip == null) continue;
                int bar = clip.name.LastIndexOf('|');
                string bare = bar >= 0 ? clip.name.Substring(bar + 1) : clip.name;
                if (string.Equals(bare, name, System.StringComparison.OrdinalIgnoreCase)) return clip;
            }
            return null;
        }

        private static Transform Bone(GameObject visual, string name) =>
            visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        /// <summary>The player's eye height above their feet (PlayerCameraRoot in the player prefab).</summary>
        private static float PlayerEyeHeight()
        {
            GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Transform eyes = player != null
                ? player.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlayerCameraRoot")
                : null;
            return eyes != null ? eyes.localPosition.y : 1.375f;
        }

        private static float Median(List<float> values)
        {
            if (values.Count == 0) return 0f;
            values.Sort();
            return values[values.Count / 2];
        }

        /// <summary>
        /// Drops 3 donkeys on the ground a short walk ahead of the scene's spawn point, under a "Donkeys" object.
        /// Skips it if the scene already has any donkeys.
        /// </summary>
        [MenuItem(Menu + "2. Add Donkeys To Open Scene", priority = 21)]
        public static void AddDonkeysToScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Donkey] Leave Play mode first."); return; }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[Donkey] Make the prefab first (step 1)."); return; }
            if (Object.FindFirstObjectByType<RidableDonkey>() != null)
            {
                Debug.Log("[Donkey] The scene already has donkeys; skipping. Drag more in from " + PrefabPath + ".");
                return;
            }

            // a few, spread out a short walk from where players spawn
            NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
            Vector3 origin = start != null ? start.transform.position : Vector3.zero;
            Vector3 forward = start != null ? Vector3.ProjectOnPlane(start.transform.forward, Vector3.up).normalized : Vector3.forward;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            Vector3[] spots = { forward * 8f + right * 3f, forward * 9f - right * 2f, forward * 12f + right * 6f };
            GameObject parent = new GameObject("Donkeys");
            Undo.RegisterCreatedObjectUndo(parent, "Add Donkeys");
            foreach (Vector3 offset in spots)
            {
                Vector3 position = origin + offset;
                if (Physics.Raycast(position + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
                    position = hit.point;
                GameObject donkey = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.scene);
                donkey.transform.SetParent(parent.transform, true);
                donkey.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            }

            EditorSceneManager.MarkSceneDirty(parent.scene);
            Selection.activeGameObject = parent;
            Debug.Log("[Donkey] Added 3 donkeys near the spawn. Move them where you like, then save the scene (Ctrl+S).");
        }

        /// <summary>
        /// Builds Scenes/Test/DonkeyTest: a flat field with a ramp and some boxes, a NetworkManager set up like the
        /// open scene's (same player and spawnable prefabs), two spawn points and three donkeys. Doesn't touch any
        /// other scene. Press Play, Host, and ride.
        /// </summary>
        [MenuItem(Menu + "3. Create Donkey Test Scene", priority = 40)]
        public static void CreateTestScene()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Donkey] Leave Play mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            GameObject donkeyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (donkeyPrefab == null) donkeyPrefab = CreatePrefab();
            if (donkeyPrefab == null) return;

            // copy the network setup from the scene that's open now (forest or frat house), before switching
            NetworkManager source = Object.FindFirstObjectByType<NetworkManager>();
            GameObject playerPrefab = source != null && source.playerPrefab != null
                ? source.playerPrefab
                : AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var spawnables = new List<GameObject>();
            if (source != null) spawnables.AddRange(source.spawnPrefabs);
            if (!spawnables.Contains(donkeyPrefab)) spawnables.Add(donkeyPrefab);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // light and ground
            GameObject sun = new GameObject("Directional Light");
            Light light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(15f, 1f, 15f); // 150 x 150 m

            // something to ride over and into
            GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "Ramp";
            ramp.transform.position = new Vector3(0f, 0.9f, 25f);
            ramp.transform.rotation = Quaternion.Euler(-12f, 0f, 0f);
            ramp.transform.localScale = new Vector3(6f, 0.4f, 10f);
            for (int i = 0; i < 4; i++)
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = "Box " + (i + 1);
                box.transform.position = new Vector3(-12f + i * 3.5f, 0.75f, 14f + (i % 2) * 4f);
                box.transform.localScale = Vector3.one * 1.5f;
            }

            // networking: same player and prefabs as the real scene, the scaled-up Host / Client board
            GameObject managerObject = new GameObject("NetworkManager");
            KcpTransport transport = managerObject.AddComponent<KcpTransport>();
            NetworkManager manager = managerObject.AddComponent<NetworkManager>();
            manager.transport = transport;
            manager.playerPrefab = playerPrefab;
            manager.spawnPrefabs = spawnables;
            manager.playerSpawnMethod = PlayerSpawnMethod.RoundRobin;
            managerObject.AddComponent<BigNetworkManagerHUD>();

            for (int i = 0; i < 2; i++)
            {
                GameObject spawn = new GameObject("Player Spawn " + (i + 1));
                spawn.transform.position = new Vector3(-2f + i * 4f, 0f, 0f);
                spawn.AddComponent<NetworkStartPosition>();
            }

            // three donkeys a few steps ahead
            Vector3[] spots = { new Vector3(-4f, 0f, 7f), new Vector3(1f, 0f, 9f), new Vector3(6f, 0f, 7f) };
            foreach (Vector3 spot in spots)
            {
                GameObject donkey = (GameObject)PrefabUtility.InstantiatePrefab(donkeyPrefab, scene);
                donkey.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, Random.Range(150f, 210f), 0f));
            }

            EnsureFolder(System.IO.Path.GetDirectoryName(TestScenePath).Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, TestScenePath);
            Debug.Log($"[Donkey] Made {TestScenePath}. Press Play, click Host, walk up to a donkey and press E.");
        }

        // ------------------------------------------------------------------

        /// <summary>The world-space box around every renderer under <paramref name="go"/>, hidden ones too (a 1 m box if it has none).</summary>
        private static Bounds WorldBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static Transform FindChild(Transform root, string part)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.ToLowerInvariant().Contains(part) && !t.name.ToLowerInvariant().Contains("headlow")) return t;
            return null;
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
