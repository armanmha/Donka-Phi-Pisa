using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Title Screen > Set Up Scare Loop: adds the idle scare loop to the open title scene.
    /// Makes a "Title Scare Loop" object holding the frat bro, his walk (from just off the right of TitleCamera's view
    /// to behind the house), his spot in the forest on the left, the jumpscare spot right in front of the camera,
    /// a light for his face, a full-screen black overlay and a black silhouette material.
    /// Run it again to rebuild from scratch (moved markers are reset). Move the markers afterwards to taste.
    /// </summary>
    public static class TitleScareSetup
    {
        private const string RootName = "Title Scare Loop";
        private const string CameraName = "TitleCamera";
        private const string HouseName = "LPAmericansHouseMobile";
        private const string FigurePath = "Assets/SourceFiles/Characters/NPC/FratBro1/fratguynpc1rigged.fbx";
        private const string WalkPath = "Assets/SourceFiles/Characters/Animations/Walk.fbx";
        private const string IdlePath = "Assets/SourceFiles/Characters/Animations/Idle.fbx";
        private const string RunPath = "Assets/SourceFiles/Characters/Animations/Run.fbx";
        private const string SilhouettePath = "Assets/SourceFiles/TitleScreen/Materials/ScareSilhouette.mat";

        /// <summary>
        /// Throws away any old "Title Scare Loop" and builds a new one, placing every marker from TitleCamera's view and the
        /// house's size, and hooking up the lights, the camera to shake and the title music.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Set Up Scare Loop", priority = 44)]
        public static void SetUp()
        {
            Camera cam = FindCamera();
            if (cam == null)
            {
                EditorUtility.DisplayDialog("Scare Loop", $"Open the TitleScreen scene first (no camera named \"{CameraName}\").", "OK");
                return;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FigurePath);
            if (model == null)
            {
                EditorUtility.DisplayDialog("Scare Loop", $"Couldn't find the frat bro model at\n{FigurePath}", "OK");
                return;
            }

            GameObject old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Set Up Scare Loop");
            var loop = root.AddComponent<TitleScareLoop>();

            // the frat bro (his animations are played directly by the scare loop, no controller)
            var figure = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            figure.name = "Scare Figure";
            Animator animator = figure.GetComponent<Animator>();
            if (animator == null) animator = figure.AddComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            loop.figure = figure.transform;
            loop.walkClip = FirstClip(WalkPath);
            loop.runClip = FirstClip(RunPath);
            loop.idleClip = FirstClip(IdlePath);

            // measure where the house is, to walk him behind it
            Vector3 camPos = cam.transform.position;
            Vector3 forward = Flat(cam.transform.forward);
            float houseDepth = 25f, behindDepth = 32f;
            Vector3 houseCentre = camPos + forward * houseDepth;
            GameObject house = GameObject.Find(HouseName);
            if (house != null && TryBounds(house, out Bounds b))
            {
                houseCentre = b.center;
                houseDepth = Vector3.Dot(b.center - camPos, forward);
                behindDepth = houseDepth + Mathf.Max(b.extents.x, b.extents.z) + 10f;
            }
            else Debug.LogWarning($"[Scare Loop] No \"{HouseName}\" in the scene: the walk is placed at a guessed distance.");

            // the walk: from just off the right edge of the view, to straight behind the house
            Vector3 start = Ground(AtDepth(cam, cam.ViewportPointToRay(new Vector3(1.06f, 0.42f, 0f)).direction, behindDepth));
            Vector3 end = Ground(AtDepth(cam, Flat(houseCentre - camPos), behindDepth));
            loop.walkStart = Marker("Walk Start (off right)", root.transform, start, Quaternion.LookRotation(Flat(end - start)));
            loop.walkEnd = Marker("Walk End (behind house)", root.transform, end, Quaternion.LookRotation(Flat(end - start)));
            figure.transform.SetPositionAndRotation(start, loop.walkStart.rotation);

            // the forest on the left, a bit further off than the house
            Vector3 left = Ground(AtDepth(cam, cam.ViewportPointToRay(new Vector3(0.14f, 0.42f, 0f)).direction, houseDepth + 14f));
            loop.leftSpot = Marker("Forest Spot (left)", root.transform, left, FacingCamera(left, cam));

            // he walks in from just past the left edge, and leaves straight away from the camera, deeper into the trees
            Vector3 entry = Ground(AtDepth(cam, cam.ViewportPointToRay(new Vector3(-0.04f, 0.42f, 0f)).direction, houseDepth + 14f));
            loop.leftEntry = Marker("Forest Entry (off left)", root.transform, entry, Quaternion.LookRotation(Flat(left - entry)));
            loop.leftEntry.SetSiblingIndex(loop.leftSpot.GetSiblingIndex());
            Vector3 away = Flat(left - camPos);
            Vector3 exit = Ground(left + away * 18f);
            loop.leftExit = Marker("Forest Exit (deeper)", root.transform, exit, Quaternion.LookRotation(away));

            // the jumpscare: just in front of the lens, his eyes at camera height
            Vector3 scarePos = camPos + forward * 0.75f;
            scarePos.y = camPos.y - EyeHeight(figure);
            loop.jumpscareSpot = Marker("Jumpscare Spot", root.transform, scarePos, FacingCamera(scarePos, cam));

            // a light on his face for the jumpscare only
            var lightGo = new GameObject("Jumpscare Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.position = camPos + forward * 0.2f + Vector3.down * 0.25f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.85f, 0.9f, 1f);
            light.intensity = 4f;
            light.range = 3f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            loop.jumpscareLight = light;

            // full-screen black, over everything including the menu
            var canvasGo = new GameObject("Scare Overlay");
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var black = new GameObject("Blackout", typeof(RectTransform), typeof(Image));
            black.transform.SetParent(canvasGo.transform, false);
            var rect = (RectTransform)black.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = black.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = false;
            image.enabled = false;
            loop.blackout = image;

            loop.silhouetteMaterial = SilhouetteMaterial();
            loop.flickerGroups = FlickerGroups();
            loop.shakeCamera = cam.transform;
            GameObject ambience = GameObject.Find("Title Ambience");
            if (ambience != null) loop.music = ambience.GetComponent<AudioSource>();

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log($"[Scare Loop] Set up with {loop.flickerGroups.Length} light groups. Move the markers under \"{RootName}\" to taste, then save the scene." +
                      (loop.walkClip == null ? $" (No walk animation found in {WalkPath}.)" : "") +
                      (loop.idleClip == null ? $" (No idle animation found in {IdlePath}.)" : "") +
                      (loop.music == null ? " (No \"Title Ambience\" found: the music warble is off until you assign it.)" : ""));
        }

        /// <summary>
        /// Tools > Donka Phi Pisa > Title Screen > Add Forest Entry Marker: for a scare loop set up before the forest
        /// walk-in existed. Adds "Forest Entry (off left)" just past the left edge of the view, level with his forest
        /// spot, and moves the forest exit deeper into the trees. Every other marker is left exactly where it is.
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Title Screen/Add Forest Entry Marker", priority = 45)]
        public static void AddForestEntry()
        {
            Camera cam = FindCamera();
            GameObject root = GameObject.Find(RootName);
            TitleScareLoop loop = root != null ? root.GetComponent<TitleScareLoop>() : null;
            if (cam == null || loop == null || loop.leftSpot == null)
            {
                EditorUtility.DisplayDialog("Scare Loop", "Open the TitleScreen scene with its \"Title Scare Loop\" (and its Forest Spot) first.", "OK");
                return;
            }
            Undo.RecordObject(loop, "Add Forest Entry Marker");

            Vector3 spot = loop.leftSpot.position;
            float depth = Vector3.Dot(spot - cam.transform.position, Flat(cam.transform.forward));

            // just past the left edge, about level with his spot, so he walks into view from the left
            if (loop.leftEntry == null)
            {
                Vector3 entry = Ground(AtDepth(cam, cam.ViewportPointToRay(new Vector3(-0.04f, 0.42f, 0f)).direction, depth));
                loop.leftEntry = Marker("Forest Entry (off left)", root.transform, entry, Quaternion.LookRotation(Flat(spot - entry)));
                Undo.RegisterCreatedObjectUndo(loop.leftEntry.gameObject, "Add Forest Entry Marker");
                loop.leftEntry.SetSiblingIndex(loop.leftSpot.GetSiblingIndex());
            }

            // the exit: straight away from the camera, deeper into the trees
            Vector3 away = Flat(spot - cam.transform.position);
            Vector3 exit = Ground(spot + away * 18f);
            if (loop.leftExit == null)
            {
                loop.leftExit = Marker("Forest Exit (deeper)", root.transform, exit, Quaternion.LookRotation(away));
                Undo.RegisterCreatedObjectUndo(loop.leftExit.gameObject, "Add Forest Entry Marker");
            }
            else
            {
                Undo.RecordObject(loop.leftExit, "Add Forest Entry Marker");
                Undo.RecordObject(loop.leftExit.gameObject, "Add Forest Entry Marker");
                loop.leftExit.SetPositionAndRotation(exit, Quaternion.LookRotation(away));
                loop.leftExit.name = "Forest Exit (deeper)";
            }

            EditorUtility.SetDirty(loop);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = loop.leftEntry.gameObject;
            Debug.Log("[Scare Loop] Added Forest Entry and moved Forest Exit deeper into the forest. Drag them to taste, then save the scene.");
        }

        private static Camera FindCamera()
        {
            foreach (Camera cam in Object.FindObjectsByType<Camera>())
                if (cam.name == CameraName) return cam;
            return null;
        }

        private static AnimationClip FirstClip(string path)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
            return null;
        }

        // the box around everything drawn under an object (false if nothing is drawn)
        private static bool TryBounds(GameObject go, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        // the point along a direction from the camera that is 'depth' metres in front of it
        private static Vector3 AtDepth(Camera cam, Vector3 direction, float depth)
        {
            Vector3 forward = Flat(cam.transform.forward);
            float along = Vector3.Dot(direction.normalized, forward);
            return cam.transform.position + direction.normalized * (depth / Mathf.Max(0.1f, along));
        }

        private static Transform Marker(string name, Transform parent, Vector3 position, Quaternion rotation)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            return go.transform;
        }

        private static Quaternion FacingCamera(Vector3 from, Camera cam) => Quaternion.LookRotation(Flat(cam.transform.position - from));

        // drop a point onto the terrain (or whatever collider is under it)
        private static Vector3 Ground(Vector3 p)
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null) p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
            Physics.SyncTransforms();
            if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                p.y = Mathf.Max(p.y, hit.point.y);
            return p;
        }

        // how far above his feet his eyes are, from the head bone
        private static float EyeHeight(GameObject figure)
        {
            Animator animator = figure.GetComponent<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return 1.6f;
            return head.position.y - figure.transform.position.y + 0.08f;
        }

        // the lights that glitch: the ΔΦΠ letters as one group, the porch light with the lights that go with it as
        // another. Everything else (tree fill, roof moon light, the moon) never changes.
        private static readonly string[] PorchGroup = { "PorchLight", "SideLight", "SideLightLeft", "StepsLight" }; // not FireLight: it only goes out with the fire

        private static TitleScareLoop.FlickerGroup[] FlickerGroups()
        {
            var letters = new List<Light>();
            var porch = new List<Light>();
            foreach (Light l in Object.FindObjectsByType<Light>())
            {
                if (l.name.StartsWith("dpp_letters")) letters.Add(l);
                else if (System.Array.IndexOf(PorchGroup, l.name) >= 0) porch.Add(l);
            }
            var groups = new List<TitleScareLoop.FlickerGroup>();
            if (letters.Count > 0) groups.Add(new TitleScareLoop.FlickerGroup { name = "ΔΦΠ letters", lights = letters.ToArray() });
            if (porch.Count > 0) groups.Add(new TitleScareLoop.FlickerGroup { name = "Porch (with side and steps lights)", lights = porch.ToArray() });
            return groups.ToArray();
        }

        // a plain black unlit material for his silhouette, made once and saved as an asset
        private static Material SilhouetteMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SilhouettePath);
            if (mat != null) return mat;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            mat = new Material(shader) { name = "ScareSilhouette" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.black);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.black);
            AssetDatabase.CreateAsset(mat, SilhouettePath);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
