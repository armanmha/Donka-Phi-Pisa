using System.Collections.Generic;
using System.IO;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Objectives.OldPaddle.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Set Up Lighter
    ///
    /// Builds the red lighter (the tool for lighting the altar's candles), all in code:
    /// a glossy red Bic-style body, a chrome hood, a ridged steel spark wheel, a black thumb lever and a gas nozzle.
    /// Creates the item (Resources/Items/Lighter.asset), its world prefab (a physics pickup with a test marker) and
    /// registers it. When a map rolls the Broken Paddle Pieces objective, PaddlePieceSpawner drops one at a random spot.
    /// </summary>
    public static class LighterSetupMenu
    {
        public const string ItemName = "Lighter";
        private const string Menu = "Tools/Donka Phi Pisa/Objectives/Broken Paddle Pieces/";
        private const string ItemsFolder = "Assets/SourceFiles/Resources/Items";
        private const string PrefabFolder = "Assets/Prefabs/Items";
        private const string ModelFolder = "Assets/Prefabs/Items/Models";
        private const string MaterialFolder = "Assets/SourceFiles/Materials/Items";
        private static string PrefabPath => $"{PrefabFolder}/{ItemName}_Dropped.prefab";

        // a real lighter is ~8 cm: made a little bigger so it can be found in the dark
        private const float Scale = 1.35f;

        /// <summary>
        /// Menu: makes (or updates) the lighter's materials, item asset and world prefab, and registers the prefab with the scene's
        /// NetworkManager.
        /// </summary>
        [MenuItem(Menu + "Set Up Lighter", priority = 80)]
        public static void SetUp()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Lighter] Leave Play mode first."); return; }
            EnsureFolder(ItemsFolder);
            EnsureFolder(PrefabFolder);
            EnsureFolder(ModelFolder);
            EnsureFolder(MaterialFolder);

            Material red = Mat("Lighter_Red", new Color(0.78f, 0.05f, 0.04f), 0f, 0.82f);
            Material chrome = Mat("Lighter_Chrome", new Color(0.78f, 0.78f, 0.8f), 1f, 0.72f);
            Material steel = Mat("Lighter_Steel", new Color(0.28f, 0.28f, 0.3f), 1f, 0.45f);
            Material black = Mat("Lighter_Black", new Color(0.04f, 0.04f, 0.045f), 0f, 0.5f);

            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ItemsFolder}/{ItemName}.asset");
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, $"{ItemsFolder}/{ItemName}.asset");
            }
            item.itemId = PaddlePieceSpawner.LighterItemId;
            item.displayName = ItemName;
            item.maxStack = 1;
            item.weight = 0.15f;
            item.throwable = false;
            item.consumable = false;
            item.description = "A red lighter. Lights the candles around the stone altar.";
            item.worldPrefab = BuildPrefab(item, red, chrome, steel, black);
            EditorUtility.SetDirty(item);

            DonkaPhiPisa.Inventory.EditorTools.ItemPhysicsSetupMenu.AddPhysics(PrefabPath, null);

            NetworkManager manager = Object.FindFirstObjectByType<NetworkManager>();
            if (manager != null && item.worldPrefab != null && !manager.spawnPrefabs.Contains(item.worldPrefab))
            {
                Undo.RecordObject(manager, "Register Lighter");
                manager.spawnPrefabs.Add(item.worldPrefab);
                EditorUtility.SetDirty(manager);
                EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Lighter] The Lighter is set up (Resources/Items/Lighter.asset). It spawns at a random spot when a map rolls " +
                      "the Broken Paddle Pieces objective.");
        }

        /// <summary>
        /// Builds the lighter model piece by piece into the world prefab (replacing its old Model), with a solid collider,
        /// a bigger grab trigger, the WorldItem and a test marker. Keeps an existing prefab's other settings.
        /// </summary>
        private static GameObject BuildPrefab(ItemData item, Material red, Material chrome, Material steel, Material black)
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject root = existing != null ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject(ItemName);
            try
            {
                Transform old = root.transform.Find("Model");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var model = new GameObject("Model").transform;
                model.SetParent(root.transform, false);
                model.localScale = Vector3.one * Scale;

                // body: an oval-edged red block, bottom at y = 0 (in model space, metres before Scale)
                const float bw = 0.026f, bh = 0.066f, bd = 0.0145f;
                Part(model, "Body", RoundedBox("Lighter_Body", new Vector3(bw, bh, bd), 0.0068f, new Vector3Int(8, 16, 6)), red,
                    new Vector3(0f, bh * 0.5f, 0f));
                // a slightly darker ring where the body meets the hood
                Part(model, "Collar", RoundedBox("Lighter_Collar", new Vector3(bw * 0.96f, 0.0022f, bd * 0.96f), 0.0009f, new Vector3Int(6, 2, 4)),
                    steel, new Vector3(0f, bh + 0.0011f, 0f));

                // chrome hood: two side plates on the wide faces, joined by a curved guard over the nozzle side
                float hoodY = bh + 0.0022f + 0.0085f;
                Mesh plate = RoundedBox("Lighter_HoodPlate", new Vector3(bw * 0.98f, 0.017f, 0.0011f), 0.0005f, new Vector3Int(6, 4, 1));
                Part(model, "HoodFront", plate, chrome, new Vector3(0f, hoodY, -bd * 0.5f + 0.0006f));
                Part(model, "HoodBack", plate, chrome, new Vector3(0f, hoodY, bd * 0.5f - 0.0006f));
                Part(model, "HoodGuard", RoundedBox("Lighter_HoodGuard", new Vector3(0.0011f, 0.012f, bd * 0.96f), 0.0005f, new Vector3Int(1, 4, 4)),
                    chrome, new Vector3(-bw * 0.5f + 0.0012f, hoodY + 0.002f, 0f));
                // the windshield's little holes: dark dimples on each plate
                Mesh dimple = Cylinder("Lighter_Dimple", 0.0012f, 0.0004f, 8);
                for (int i = 0; i < 3; i++)
                {
                    float x = -0.008f + i * 0.0032f;
                    Part(model, $"HoleF{i}", dimple, black, new Vector3(x, hoodY + 0.003f, -bd * 0.5f - 0.0001f), Quaternion.Euler(90f, 0f, 0f));
                    Part(model, $"HoleB{i}", dimple, black, new Vector3(x, hoodY + 0.003f, bd * 0.5f + 0.0001f), Quaternion.Euler(90f, 0f, 0f));
                }

                // spark wheel: a ridged steel drum across the lighter, at the back
                Mesh wheel = Wheel("Lighter_Wheel", 0.0058f, 0.0115f, 18);
                Part(model, "Wheel", wheel, steel, new Vector3(0.0045f, hoodY + 0.0025f, 0f), Quaternion.Euler(90f, 0f, 0f));
                // black thumb lever in front of the wheel, and the gas nozzle poking up through it
                Part(model, "Lever", RoundedBox("Lighter_Lever", new Vector3(0.0105f, 0.0042f, bd * 0.8f), 0.0012f, new Vector3Int(4, 2, 4)),
                    black, new Vector3(-0.0062f, hoodY - 0.003f, 0f));
                Part(model, "Nozzle", Cylinder("Lighter_Nozzle", 0.0013f, 0.004f, 10), chrome, new Vector3(-0.0068f, hoodY - 0.0008f, 0f));

                // physics: a solid box for the body, a bigger trigger so it's easy to aim at with E
                float total = (hoodY + 0.0095f) * Scale;
                BoxCollider solid = null, grab = null;
                foreach (BoxCollider c in root.GetComponents<BoxCollider>()) { if (c.isTrigger) grab = c; else solid = c; }
                if (solid == null) solid = root.AddComponent<BoxCollider>();
                solid.center = new Vector3(0f, total * 0.5f, 0f);
                solid.size = new Vector3(bw * Scale, total, bd * Scale);
                if (grab == null) { grab = root.AddComponent<BoxCollider>(); grab.isTrigger = true; }
                grab.center = new Vector3(0f, total * 0.5f, 0f);
                grab.size = new Vector3(0.22f, Mathf.Max(total, 0.2f), 0.22f);

                if (!root.TryGetComponent(out WorldItem worldItem)) worldItem = root.AddComponent<WorldItem>(); // adds NetworkIdentity
                worldItem.item = item;
                worldItem.amount = 1;

                if (!root.TryGetComponent(out ObjectiveTestMarker marker)) marker = root.AddComponent<ObjectiveTestMarker>();
                marker.label = ItemName;
                marker.color = new Color(1f, 0.3f, 0.28f);
                marker.height = 0.35f;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                if (existing != null) PrefabUtility.UnloadPrefabContents(root);
                else Object.DestroyImmediate(root);
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }

        // =====================================================================
        // Meshes
        // =====================================================================

        private static readonly (int axis, int sign, int u, int v)[] Faces =
        {
            (0, 1, 1, 2), (0, -1, 2, 1), (1, 1, 2, 0), (1, -1, 0, 2), (2, 1, 0, 1), (2, -1, 1, 0),
        };

        /// <summary>A box with rounded edges and smooth normals.</summary>
        private static Mesh RoundedBox(string name, Vector3 size, float bevel, Vector3Int seg)
        {
            Vector3 h = size * 0.5f;
            Vector3 inner = new Vector3(Mathf.Max(0f, h.x - bevel), Mathf.Max(0f, h.y - bevel), Mathf.Max(0f, h.z - bevel));
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int f = 0; f < 6; f++)
            {
                (int axis, int sign, int ua, int va) = Faces[f];
                // extra rows near the edges so the rounding is smooth
                int su = seg[ua] + 4, sv = seg[va] + 4;
                int start = verts.Count;
                for (int j = 0; j <= sv; j++)
                for (int i = 0; i <= su; i++)
                {
                    var p = Vector3.zero;
                    p[axis] = sign * h[axis];
                    p[ua] = Mathf.Lerp(-h[ua], h[ua], Edge(i / (float)su));
                    p[va] = Mathf.Lerp(-h[va], h[va], Edge(j / (float)sv));
                    Vector3 q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 d = p - q;
                    Vector3 n;
                    if (d.sqrMagnitude < 1e-12f) { n = Vector3.zero; n[axis] = sign; } else n = d.normalized;
                    verts.Add(q + n * bevel);
                    normals.Add(n);
                    uvs.Add(new Vector2(i / (float)su, j / (float)sv));
                }
                for (int j = 0; j < sv; j++)
                for (int i = 0; i < su; i++)
                {
                    int a = start + j * (su + 1) + i, b = a + 1, c = a + su + 1, dd = c + 1;
                    tris.AddRange(new[] { a, b, c, b, dd, c });
                }
            }
            return Save(name, verts, normals, uvs, tris);
        }

        // spaces grid lines closer together near 0 and 1, where the rounded edges are
        private static float Edge(float t) => 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);

        /// <summary>A closed cylinder along Y, centred on the origin.</summary>
        private static Mesh Cylinder(string name, float radius, float height, int sides) =>
            Lathe(name, new[]
            {
                new Vector2(0f, -height * 0.5f), new Vector2(radius, -height * 0.5f), new Vector2(radius, height * 0.5f), new Vector2(0f, height * 0.5f),
            }, sides, null);

        /// <summary>The spark wheel: a drum along Y with fine ridges round its edge.</summary>
        private static Mesh Wheel(string name, float radius, float width, int ridges)
        {
            return Lathe(name, new[]
            {
                new Vector2(0f, -width * 0.5f), new Vector2(radius * 0.85f, -width * 0.5f), new Vector2(radius, -width * 0.42f),
                new Vector2(radius, width * 0.42f), new Vector2(radius * 0.85f, width * 0.5f), new Vector2(0f, width * 0.5f),
            }, ridges * 2, a => (Mathf.FloorToInt(a / (Mathf.PI * 2f) * ridges * 2f) & 1) == 0 ? 1f : 0.88f);
        }

        /// <summary>
        /// Spins a profile (x = radius, y = height) around Y into a mesh; radiusAt can bump the radius by angle (the wheel's ridges).
        /// </summary>
        private static Mesh Lathe(string name, Vector2[] profile, int segments, System.Func<float, float> radiusAt)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j < profile.Length; j++)
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float r = profile[j].x * (radiusAt != null ? radiusAt(a) : 1f);
                verts.Add(new Vector3(Mathf.Cos(a) * r, profile[j].y, Mathf.Sin(a) * r));
                uvs.Add(new Vector2(i / (float)segments, j / (float)(profile.Length - 1)));
            }
            for (int j = 0; j < profile.Length - 1; j++)
            for (int i = 0; i < segments; i++)
            {
                int i2 = (i + 1) % segments;
                int a = j * segments + i, b = j * segments + i2, c = (j + 1) * segments + i, d = (j + 1) * segments + i2;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
            return Save(name, verts, null, uvs, tris);
        }

        /// <summary>
        /// Turns the lists into a mesh and saves it under the models folder, updating the existing asset in place so prefabs keep their
        /// link.
        /// </summary>
        private static Mesh Save(string name, List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            if (normals != null) mesh.SetNormals(normals); else mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            string path = $"{ModelFolder}/{name}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>One piece of the model: a child with this mesh and material, casting shadows.</summary>
        private static void Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion? rot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
        }

        /// <summary>
        /// A URP Lit material saved in the materials folder (made if missing), with its colour, metallic and smoothness set.
        /// </summary>
        private static Material Mat(string name, Color color, float metallic, float smoothness)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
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
