using System.IO;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Objectives.OldPaddle.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Set Up Ritual (Were-Donkey + Smoke)
    ///
    /// Makes what the altar's ritual needs, in Resources/OldPaddle (so the game can load them):
    ///   - Were-Donkey.prefab: networked, wears one of the four scary player models (Prefabs/Players/PlayerN_SCARY)
    ///   - RitualSmoke.mat: the thick black smoke that pours out of the paddle
    /// </summary>
    public static class RitualSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Objectives/Broken Paddle Pieces/";
        private const string Folder = "Assets/SourceFiles/Resources/OldPaddle";
        private const string TextureFolder = "Assets/Prefabs/Altar/Textures";
        private const string DonkeyPath = Folder + "/Were-Donkey.prefab";
        private const string SmokePath = Folder + "/RitualSmoke.mat";

        /// <summary>Menu: makes (or refreshes) the smoke material and the Were-Donkey prefab in Resources/OldPaddle.</summary>
        [MenuItem(Menu + "Set Up Ritual (Were-Donkey + Smoke)", priority = 90)]
        public static void SetUp()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Ritual] Leave Play mode first."); return; }
            EnsureFolder(Folder);
            EnsureFolder(TextureFolder);
            MakeSmokeMaterial();
            MakeWereDonkey();
            AssetDatabase.SaveAssets();
            Debug.Log("[Ritual] Ready: Resources/OldPaddle/Were-Donkey.prefab and RitualSmoke.mat. Place all 4 pieces and " +
                      "light all 4 candles to start the ritual.");
        }

        /// <summary>
        /// Play mode, host only: fills the altar with every piece and lights every candle, so the ritual starts right away.
        /// </summary>
        [MenuItem(Menu + "Play Mode: Place All Pieces + Light Candles (starts the ritual)", priority = 91)]
        public static void StartRitualNow()
        {
            if (!Application.isPlaying || !NetworkServer.active)
            {
                Debug.LogWarning("[Ritual] Enter Play mode and host a game first.");
                return;
            }
            StoneAltar altar = Object.FindAnyObjectByType<StoneAltar>();
            if (altar == null)
            {
                Debug.LogWarning("[Ritual] No Stone Altar yet. Use Play Mode: Force Broken Paddle Pieces + Respawn first.");
                return;
            }
            altar.ServerDebugCompleteAltar();
        }

        /// <summary>
        /// Play mode, host only: tells every Pledge Van on the map to arrive (it still waits if an objective is unfinished).
        /// </summary>
        [MenuItem("Tools/Donka Phi Pisa/Props/Play Mode: Make The Pledge Van Arrive", priority = 40)]
        public static void VanArrive()
        {
            if (!Application.isPlaying || !NetworkServer.active)
            {
                Debug.LogWarning("[Van] Enter Play mode and host a game first.");
                return;
            }
            DonkaPhiPisa.Props.PledgeVan.ServerArriveAll();
        }

        /// <summary>
        /// The Were-Donkey prefab: networked (server moves it), wearing the scary player models it can pick from,
        /// with a body collider and a test marker. Keeps an existing prefab's other settings.
        /// </summary>
        private static void MakeWereDonkey()
        {
            var models = new GameObject[4];
            int found = 0;
            for (int i = 0; i < 4; i++)
            {
                models[i] = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Players/Player{i + 1}_SCARY.prefab");
                if (models[i] != null) found++;
            }
            if (found == 0) Debug.LogWarning("[Ritual] No Player1_SCARY ... Player4_SCARY prefabs found in Assets/Prefabs/Players.");

            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(DonkeyPath);
            GameObject root = existing != null ? PrefabUtility.LoadPrefabContents(DonkeyPath) : new GameObject("Were-Donkey");
            try
            {
                if (!root.TryGetComponent(out NetworkIdentity _)) root.AddComponent<NetworkIdentity>();
                if (!root.TryGetComponent(out NetworkTransformReliable nt))
                {
                    nt = root.AddComponent<NetworkTransformReliable>();
                    nt.target = root.transform;
                }
                nt.syncDirection = SyncDirection.ServerToClient;
                if (!root.TryGetComponent(out WereDonkey donkey)) donkey = root.AddComponent<WereDonkey>();
                donkey.scaryModels = System.Array.FindAll(models, m => m != null);

                if (!root.TryGetComponent(out CapsuleCollider body)) body = root.AddComponent<CapsuleCollider>();
                body.height = 2.3f;
                body.radius = 0.4f;
                body.center = new Vector3(0f, 1.15f, 0f);

                if (!root.TryGetComponent(out ObjectiveTestMarker marker)) marker = root.AddComponent<ObjectiveTestMarker>();
                marker.label = "Were-Donkey";
                marker.color = new Color(0.8f, 0.55f, 1f);
                marker.height = 2.7f;

                PrefabUtility.SaveAsPrefabAsset(root, DonkeyPath);
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Paints a soft, ragged smoke puff texture, saves it as a PNG and makes the transparent particle material that uses it.
        /// </summary>
        private static void MakeSmokeMaterial()
        {
            // a soft, ragged puff
            const int size = 256;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float ang = Mathf.Atan2(v, u);
                float edge = 0.78f + 0.14f * Mathf.PerlinNoise(Mathf.Cos(ang) * 2f + 5f, Mathf.Sin(ang) * 2f + 5f)
                                    + 0.06f * Mathf.PerlinNoise(Mathf.Cos(ang) * 6f + 9f, Mathf.Sin(ang) * 6f + 9f);
                float d = new Vector2(u, v).magnitude / edge;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                float inner = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.04f + 3f, y * 0.04f + 7f); // lumpy inside
                byte g = (byte)(255 * inner);
                px[y * size + x] = new Color32(g, g, g, (byte)(a * inner * 255f));
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            string texPath = $"{TextureFolder}/Ritual_SmokePuff.png";
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            Texture2D puff = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(SmokePath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, SmokePath);
            }
            else if (shader != null) mat.shader = shader;
            mat.SetTexture("_BaseMap", puff);
            mat.SetColor("_BaseColor", Color.white); // the particles bring their own near-black colour
            // transparent, normal alpha blending (it hides what's behind it), no depth writes
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(mat);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
