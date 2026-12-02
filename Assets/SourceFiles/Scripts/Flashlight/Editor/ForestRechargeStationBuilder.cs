using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Flashlight.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Flashlight > 4. Build Forest Recharge Station: makes the recharge station that
    /// RechargeStationSpawner puts out in the forest maps (Resources/Flashlight/Recharge Station.prefab): a dark
    /// charging box with a glowing blue panel on a lamp post, a lamp on top (RechargeBeacon adds its light and the beam
    /// into the sky when the game runs). Builds itself when the editor opens if it's missing. Safe to run again.
    /// </summary>
    public static class ForestRechargeStationBuilder
    {
        private const string PrefabPath = "Assets/SourceFiles/Resources/" + RechargeStationSpawner.PrefabResource + ".prefab";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Flashlight";
        private static readonly Color Blue = new Color(0.35f, 0.8f, 1f);

        /// <summary>When the editor loads (not playing or compiling), builds the prefab if it doesn't exist yet.</summary>
        [InitializeOnLoadMethod]
        private static void BuildIfMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying || EditorApplication.isUpdating || EditorApplication.isCompiling) return;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) Build();
            };
        }

        /// <summary>Builds (or rebuilds) the forest recharge station prefab out of primitives, with RechargeStation and RechargeBeacon on it.</summary>
        [MenuItem("Tools/Donka Phi Pisa/Flashlight/4. Build Forest Recharge Station", priority = 23)]
        public static void Build()
        {
            Material body = Mat("RechargeStation_Body", new Color(0.12f, 0.12f, 0.13f), 0f);
            Material metal = Mat("RechargeStation_Post", new Color(0.2f, 0.21f, 0.22f), 0f, smooth: 0.55f, metallic: 0.8f);
            Material panel = Mat("RechargeStation_BluePanel", Blue, 2.5f);
            Material lamp = Mat("RechargeStation_BlueLamp", Blue, 4f);

            var root = new GameObject("Recharge Station");
            root.AddComponent<RechargeStation>(); // brings its NetworkIdentity (E needs it to target the station)
            RechargeBeacon beacon = root.AddComponent<RechargeBeacon>();
            beacon.colour = Blue;
            beacon.lampHeight = 2.5f;

            // the charging box (the part you look at to press E: it keeps its collider)
            Part(root, PrimitiveType.Cube, "Box", new Vector3(0f, 0.55f, 0f), new Vector3(0.6f, 1.1f, 0.4f), body, keepCollider: true);
            Part(root, PrimitiveType.Cube, "Panel", new Vector3(0f, 0.85f, -0.205f), new Vector3(0.45f, 0.3f, 0.02f), panel);
            Part(root, PrimitiveType.Cube, "Plug", new Vector3(0f, 0.55f, -0.21f), new Vector3(0.12f, 0.08f, 0.03f), lamp);
            // the lamp post behind it, the arm and the lamp
            Part(root, PrimitiveType.Cylinder, "Post", new Vector3(0f, 1.25f, 0.28f), new Vector3(0.09f, 1.25f, 0.09f), metal, keepCollider: true);
            Part(root, PrimitiveType.Cube, "Arm", new Vector3(0f, 2.5f, 0.14f), new Vector3(0.06f, 0.06f, 0.34f), metal);
            Part(root, PrimitiveType.Cylinder, "Shade", new Vector3(0f, 2.5f, 0f), new Vector3(0.3f, 0.04f, 0.3f), metal);
            Part(root, PrimitiveType.Sphere, "Lamp", new Vector3(0f, 2.44f, 0f), new Vector3(0.18f, 0.12f, 0.18f), lamp);

            EnsureFolder(System.IO.Path.GetDirectoryName(PrefabPath).Replace('\\', '/'));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Flashlight] Built the forest recharge station ({PrefabPath}). The forest maps put 3 out each match.");
        }

        /// <summary>Adds one primitive piece under the station; its collider is removed unless <paramref name="keepCollider"/>.</summary>
        private static void Part(GameObject root, PrimitiveType shape, string name, Vector3 at, Vector3 size, Material mat, bool keepCollider = false)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            go.name = name;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>A URP Lit material (glowing if <paramref name="emission"/> &gt; 0), loaded if it exists, otherwise made. Null without URP.</summary>
        private static Material Mat(string name, Color colour, float emission, float smooth = 0.2f, float metallic = 0f)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            mat = new Material(shader);
            mat.SetColor("_BaseColor", colour);
            mat.SetFloat("_Smoothness", smooth);
            mat.SetFloat("_Metallic", metallic);
            if (emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", colour * emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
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
