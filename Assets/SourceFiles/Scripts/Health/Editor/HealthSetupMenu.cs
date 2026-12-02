using StarterAssets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DonkaPhiPisa.Health.EditorTools
{
    /// <summary>
    /// One-click setup under  Tools > Donka Phi Pisa > Health.
    /// Safe to run more than once.
    /// </summary>
    public static class HealthSetupMenu
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/PlayerRobot.prefab";
        private const string Menu = "Tools/Donka Phi Pisa/Health/";

        /// <summary>
        /// Menu: adds PlayerHealth and PlayerHealthHUD to the Robot in PlayerRobot.prefab (if missing) and fixes the HUD
        /// image import settings. Warns if there's no RespawnPlayer.
        /// </summary>
        [MenuItem(Menu + "1. Add Health To PlayerRobot Prefab", priority = 20)]
        public static void AddHealthToPlayerPrefab()
        {
            HudTextureImporter.ReimportHudTextures();

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null)
            {
                Debug.LogError($"[Health] Couldn't open {PlayerPrefabPath}");
                return;
            }

            try
            {
                FirstPersonController controller = root.GetComponentInChildren<FirstPersonController>(true);
                if (controller == null)
                {
                    Debug.LogError("[Health] No FirstPersonController found in PlayerRobot prefab.");
                    return;
                }

                GameObject robot = controller.gameObject;
                bool changed = false;
                if (robot.GetComponent<PlayerHealth>() == null) { robot.AddComponent<PlayerHealth>(); changed = true; }
                if (robot.GetComponent<PlayerHealthHUD>() == null) { robot.AddComponent<PlayerHealthHUD>(); changed = true; }
                if (robot.GetComponent<RespawnPlayer>() == null)
                    Debug.LogWarning("[Health] PlayerRobot has no RespawnPlayer, so dead players will respawn where they died.");

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                    Debug.Log($"[Health] Added PlayerHealth and PlayerHealthHUD to '{robot.name}' in PlayerRobot.prefab");
                }
                else
                {
                    Debug.Log("[Health] PlayerRobot prefab already has health.");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Menu: drops a red trigger cube with a DamageZone on the ground next to SpawnPoint_1 (or the scene view's centre)
        /// for testing damage. Does nothing if the scene already has one.
        /// </summary>
        [MenuItem(Menu + "2. Add Test Damage Zone To Open Scene", priority = 21)]
        public static void AddTestDamageZone()
        {
            if (Object.FindFirstObjectByType<DamageZone>() != null)
            {
                Debug.Log("[Health] The scene already has a DamageZone; skipping.");
                return;
            }

            Vector3 position = Vector3.zero;
            GameObject spawn = GameObject.Find("SpawnPoint_1");
            if (spawn != null)
            {
                Vector3 right = spawn.transform.right;
                right.y = 0f;
                position = spawn.transform.position + right.normalized * 4f;
            }
            else if (SceneView.lastActiveSceneView != null)
            {
                position = SceneView.lastActiveSceneView.pivot;
            }

            GameObject zone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            zone.name = "Test Damage Zone";
            zone.transform.localScale = new Vector3(2f, 1.5f, 2f);

            // sit it on the ground
            if (Physics.Raycast(position + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                position = hit.point;
            zone.transform.position = position + Vector3.up * 0.75f;

            zone.GetComponent<Collider>().isTrigger = true; // walk into it
            Material mat = GetOrCreateZoneMaterial();
            if (mat != null) zone.GetComponent<Renderer>().sharedMaterial = mat;
            zone.AddComponent<DamageZone>();

            Undo.RegisterCreatedObjectUndo(zone, "Create Test Damage Zone");
            EditorSceneManager.MarkSceneDirty(zone.scene);
            Selection.activeGameObject = zone;
            Debug.Log("[Health] Added 'Test Damage Zone' (10 damage per second). Save the scene (Ctrl+S).");
        }

        /// <summary>Loads (or makes) the glowing dark-red damage zone material. Null if URP Lit or the folder is missing.</summary>
        private static Material GetOrCreateZoneMaterial()
        {
            const string folder = "Assets/SourceFiles/Materials";
            string path = folder + "/DamageZone_Mat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null || !AssetDatabase.IsValidFolder(folder)) return null;

            mat = new Material(shader);
            Color red = new Color(0.55f, 0.05f, 0.07f);
            mat.SetColor("_BaseColor", red);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", red * 0.6f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
