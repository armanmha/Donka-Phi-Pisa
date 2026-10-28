using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Items.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Items > Ping Pong Ball. Step 1: just the model (no item / pickup yet).
    /// A real-size 40 mm ball: matte off-white plastic with the faint seam around its middle that real balls have.
    /// Safe to run again: it rebuilds the model prefab in place, so anything using it picks up the change.
    /// </summary>
    public static class PingPongBallSetupMenu
    {
        public const string ModelPath = "Assets/Prefabs/Items/Models/PingPongBall_Model.prefab";
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/Items";
        private const string Menu = "Tools/Donka Phi Pisa/Items/Ping Pong Ball/";

        /// <summary>A regulation ping pong ball is 40 mm across.</summary>
        public const float Diameter = 0.04f;

        private static readonly Color Plastic = new Color(0.95f, 0.94f, 0.9f);   // slightly warm white, not pure
        private static readonly Color Seam = new Color(0.82f, 0.81f, 0.77f);     // a hair darker

        [MenuItem(Menu + "Create Model", priority = 0)]
        public static GameObject CreateModel()
        {
            EnsureFolder("Assets/Prefabs/Items/Models");
            EnsureFolder(MaterialsFolder);

            // root at the bottom of the ball, so it sits on whatever it's placed on
            var root = new GameObject("Ping Pong Ball");

            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Ball";
            ball.transform.SetParent(root.transform, false);
            ball.transform.localPosition = new Vector3(0f, Diameter * 0.5f, 0f);
            ball.transform.localScale = Vector3.one * Diameter;
            ball.GetComponent<Renderer>().sharedMaterial = GetMaterial("PingPongBall_Plastic", Plastic, 0.35f);

            // the seam where the two halves are joined: a paper-thin ring just proud of the surface
            GameObject seam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            seam.name = "Seam";
            seam.transform.SetParent(ball.transform, false);
            seam.transform.localScale = new Vector3(1.006f, 0.004f, 1.006f); // relative to the ball: ~0.3 mm thick
            Object.DestroyImmediate(seam.GetComponent<Collider>());
            Renderer seamRenderer = seam.GetComponent<Renderer>();
            seamRenderer.sharedMaterial = GetMaterial("PingPongBall_Seam", Seam, 0.2f);
            seamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ModelPath);
            Object.DestroyImmediate(root);
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log($"[PingPongBall] Created the model at {ModelPath} (40 mm). Drag it into a scene to look at it.");
            return prefab;
        }

        private static Material GetMaterial(string name, Color color, float smoothness)
        {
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
            m.SetFloat("_Metallic", 0f);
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
