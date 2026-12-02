using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Flashlight.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Flashlight.
    /// Open the game scene to set up (FratHouse_Tutorial or Forest1) first, and don't be in Play mode. Safe to run more than once.
    /// </summary>
    public static class FlashlightSetupMenu
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Flashlight";
        private const string ModelPath = "Assets/SourceFiles/Models/Flashlight/Flashlight.glb";
        private const string HeldPrefabPath = "Assets/Prefabs/Flashlight/HeldFlashlight.prefab";
        private const string Menu = "Tools/Donka Phi Pisa/Flashlight/";

        [MenuItem(Menu + "Set Up Everything", priority = 0)]
        public static void SetUpEverything()
        {
            AddFlashlightToPlayerPrefab();
            AddRechargeStation();
        }

        /// <summary>Adds PlayerFlashlight next to PlayerInventory in the PlayerRobot prefab. Needs the inventory set up first.</summary>
        [MenuItem(Menu + "1. Add Flashlight To PlayerRobot Prefab", priority = 20)]
        public static void AddFlashlightToPlayerPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null)
            {
                Debug.LogError($"[Flashlight] Couldn't open {PlayerPrefabPath}");
                return;
            }

            try
            {
                PlayerInventory inventory = root.GetComponentInChildren<PlayerInventory>(true);
                if (inventory == null)
                {
                    Debug.LogError("[Flashlight] PlayerRobot has no PlayerInventory. Run Tools > Donka Phi Pisa > Inventory first.");
                    return;
                }

                if (inventory.GetComponent<PlayerFlashlight>() != null)
                {
                    Debug.Log("[Flashlight] PlayerRobot already has a PlayerFlashlight.");
                    return;
                }

                inventory.gameObject.AddComponent<PlayerFlashlight>();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log($"[Flashlight] Added PlayerFlashlight to '{inventory.gameObject.name}' in PlayerRobot.prefab");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Builds a simple recharge station (dark pedestal, glowing amber panel, a light) about 5 m in front of the spawn.
        /// If the scene already has stations, it only adds the NetworkIdentity older ones are missing.
        /// </summary>
        [MenuItem(Menu + "2. Add Recharge Station To Open Scene", priority = 21)]
        public static void AddRechargeStation()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Flashlight] Leave Play mode first: anything added during Play is thrown away when it stops.");
                return;
            }
            RechargeStation[] existing = Object.FindObjectsByType<RechargeStation>(FindObjectsSortMode.None);
            if (existing.Length > 0)
            {
                // stations made before charging needed E: they're missing the NetworkIdentity that lets E target them
                int upgraded = 0;
                foreach (RechargeStation old in existing)
                {
                    if (old.GetComponent<NetworkIdentity>() != null) continue;
                    Undo.AddComponent<NetworkIdentity>(old.gameObject);
                    EditorSceneManager.MarkSceneDirty(old.gameObject.scene);
                    upgraded++;
                }
                Selection.activeGameObject = existing[0].gameObject;
                Debug.Log(upgraded > 0
                    ? $"[Flashlight] Upgraded {upgraded} Recharge Station(s) so players press E to charge. Save the scene (Ctrl+S)."
                    : "[Flashlight] The scene already has a RechargeStation; skipping. Duplicate it to add more.");
                return;
            }

            // a few metres from where players start, so it's easy to test
            Vector3 position = Vector3.zero;
            NetworkStartPosition start = Object.FindFirstObjectByType<NetworkStartPosition>();
            GameObject spawn = start != null ? start.gameObject : GameObject.Find("SpawnPoint_1");
            if (spawn != null)
            {
                Vector3 forward = spawn.transform.forward;
                forward.y = 0f;
                position = spawn.transform.position + forward.normalized * 5f;
            }
            else if (SceneView.lastActiveSceneView != null)
            {
                position = SceneView.lastActiveSceneView.pivot;
            }
            if (Physics.Raycast(position + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                position = hit.point;

            GameObject station = new GameObject("Recharge Station");
            station.transform.position = position;
            station.AddComponent<RechargeStation>(); // also adds the NetworkIdentity E needs to target it

            // a dark pedestal with a glowing amber panel, so it's findable in the dark
            GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pedestal.name = "Pedestal";
            pedestal.transform.SetParent(station.transform, false);
            pedestal.transform.localScale = new Vector3(0.6f, 1.1f, 0.4f);
            pedestal.transform.localPosition = Vector3.up * 0.55f;
            Material body = GetOrCreateMaterial("RechargeStation_Body", new Color(0.12f, 0.12f, 0.13f), 0f);
            if (body != null) pedestal.GetComponent<Renderer>().sharedMaterial = body;

            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Panel";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(station.transform, false);
            panel.transform.localScale = new Vector3(0.45f, 0.3f, 0.02f);
            panel.transform.localPosition = new Vector3(0f, 0.85f, -0.205f);
            Material glow = GetOrCreateMaterial("RechargeStation_Glow", new Color(1f, 0.7f, 0.2f), 2f);
            if (glow != null) panel.GetComponent<Renderer>().sharedMaterial = glow;

            GameObject lightObject = new GameObject("Light");
            lightObject.transform.SetParent(station.transform, false);
            lightObject.transform.localPosition = new Vector3(0f, 1.4f, -0.4f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.35f);
            light.range = 5f;
            light.intensity = 1.5f;

            Undo.RegisterCreatedObjectUndo(station, "Create Recharge Station");
            EditorSceneManager.MarkSceneDirty(station.scene);
            Selection.activeGameObject = station;
            Debug.Log("[Flashlight] Added 'Recharge Station'. Move it where you like, then save the scene (Ctrl+S).");
        }

        /// <summary>
        /// Wraps the imported flashlight model (Sketchfab, CC-BY 4.0, by Oskar "K1TT3N" Adamczyk) in a prefab
        /// that PlayerFlashlight can hold: pivot in the middle, pointing along +Z, 20 cm long.
        /// Needs the glTFast package (in Packages/manifest.json) so Unity can read .glb files.
        /// </summary>
        [MenuItem(Menu + "3. Use Imported Flashlight Model", priority = 22)]
        public static void UseImportedModel()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[Flashlight] Couldn't load {ModelPath} as a model. " +
                               "Check the glTFast package finished installing (Window > Package Manager), then try again.");
                return;
            }

            GameObject root = new GameObject("HeldFlashlight");
            GameObject child = PrefabUtility.InstantiatePrefab(model, root.transform) as GameObject;
            if (child == null) child = Object.Instantiate(model, root.transform);
            child.transform.localPosition = Vector3.zero;
            child.transform.localRotation = Quaternion.identity;
            child.transform.localScale = Vector3.one;

            // the model lies along X and is 2 units long; the button sits near the lens end, so use it to tell which way is forward
            Bounds all = RendererBounds(child.transform, null);
            Bounds button = RendererBounds(child.transform, "Button");
            float lensSide = button.size != Vector3.zero && button.center.x < all.center.x ? -1f : 1f;
            float length = Mathf.Max(all.size.x, 0.001f);

            const float targetLength = 0.2f;
            float scale = targetLength / length;
            child.transform.localScale = Vector3.one * scale;
            child.transform.localRotation = Quaternion.Euler(0f, lensSide > 0f ? -90f : 90f, 0f); // lens end -> +Z
            child.transform.localPosition = -(child.transform.localRotation * (all.center * scale)); // centre the pivot

            EnsureFolder(System.IO.Path.GetDirectoryName(HeldPrefabPath).Replace('\\', '/'));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, HeldPrefabPath);
            Object.DestroyImmediate(root);
            if (prefab == null) return;

            GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                PlayerFlashlight flashlight = player.GetComponentInChildren<PlayerFlashlight>(true);
                if (flashlight == null)
                {
                    Debug.LogError("[Flashlight] PlayerRobot has no PlayerFlashlight. Run '1. Add Flashlight To PlayerRobot Prefab' first.");
                    return;
                }
                flashlight.heldModelPrefab = prefab;
                flashlight.beamStart = targetLength / 2f + 0.01f; // just in front of the lens
                PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(player);
            }

            Debug.Log($"[Flashlight] Made {HeldPrefabPath} and set it as PlayerRobot's held flashlight.");
        }

        /// <summary>Combined bounds (local to `root`) of the renderers under it, optionally only under objects whose name contains `nameFilter`.</summary>
        private static Bounds RendererBounds(Transform root, string nameFilter)
        {
            bool any = false;
            Bounds bounds = default;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (nameFilter != null && !HasAncestorNamed(r.transform, root, nameFilter)) continue;
                Bounds b = r.bounds;
                // the wrapper root sits at the origin with no rotation, so world bounds = local bounds here
                if (!any) { bounds = b; any = true; }
                else bounds.Encapsulate(b);
            }
            return bounds;
        }

        private static bool HasAncestorNamed(Transform t, Transform stopAt, string part)
        {
            for (; t != null && t != stopAt; t = t.parent)
                if (t.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>A URP Lit material of that colour (glowing if <paramref name="emission"/> &gt; 0), made the first time. Null without URP.</summary>
        private static Material GetOrCreateMaterial(string name, Color color, float emission)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            if (emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emission);
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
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
