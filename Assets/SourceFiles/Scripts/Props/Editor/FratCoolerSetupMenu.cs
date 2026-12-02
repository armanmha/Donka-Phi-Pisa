using System;
using System.Collections.Generic;
using System.IO;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace DonkaPhiPisa.Props.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Props > Build Frat Cooler
    ///
    /// Builds the beat-up frat cooler in code (no model files), saved to Resources/Props/Frat Cooler.prefab:
    ///   - a red 48-quart body, a little narrower at the bottom, with a white rim band, white base trim and feet,
    ///     molded ribs on the ends, swing handles and a drain plug
    ///   - a white lid with a raised panel, four cup holders, a hinge bar and a latch
    ///   - generated plastic textures: sun-faded patches, scuffs and scratches, dirt creeping up from the bottom,
    ///     a fine moulded grain (normal map); ΔΦΠ and doodles in Sharpie on the front; silver duct tape on a corner
    ///   - a camping lantern beside it (warm light) and a few crushed beer cans
    ///   - four slots on the lid where the host sets the night's items
    /// </summary>
    public static class FratCoolerSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Props/";
        private const string PrefabFolder = "Assets/SourceFiles/Resources/Props";
        private const string PrefabPath = PrefabFolder + "/Frat Cooler.prefab";
        private const string Folder = "Assets/Prefabs/Props/FratCooler";
        private const string MeshFolder = Folder + "/Meshes";
        private const string TextureFolder = Folder + "/Textures";
        private const string MaterialFolder = Folder + "/Materials";

        // body: 0.66 m wide, 0.34 m tall, 0.40 m deep; lid 0.07 m on top
        private const float BodyW = 0.66f, BodyH = 0.34f, BodyD = 0.40f, LidH = 0.07f;
        private static readonly Color Red = new Color(0.72f, 0.12f, 0.09f);
        private static readonly Color White = new Color(0.9f, 0.88f, 0.83f);

        /// <summary>The menu item: makes the materials, builds the cooler, two lanterns and the cans, and saves the prefab.
        /// Returns it (null in Play mode).</summary>
        [MenuItem(Menu + "Build Frat Cooler", priority = 0)]
        public static GameObject Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Cooler] Leave Play mode first."); return null; }
            foreach (string f in new[] { PrefabFolder, MeshFolder, TextureFolder, MaterialFolder }) EnsureFolder(f);

            try
            {
                EditorUtility.DisplayProgressBar("Frat Cooler", "Making the plastic...", 0.2f);
                Material red = Plastic("Cooler_Red", Red, 7, faded: true);
                Material white = Plastic("Cooler_White", White, 11, faded: false);
                Material grey = Lit("Cooler_Grey", new Color(0.42f, 0.43f, 0.45f), 0f, 0.35f);
                Material dark = Lit("Cooler_Dark", new Color(0.1f, 0.1f, 0.11f), 0f, 0.3f);
                Material metal = Lit("Cooler_Metal", new Color(0.7f, 0.71f, 0.73f), 1f, 0.6f);
                Material marker = Sharpie();
                Material tape = Tape();
                EditorUtility.DisplayProgressBar("Frat Cooler", "Building it...", 0.6f);

                var root = new GameObject("Frat Cooler");
                try
                {
                    root.AddComponent<NetworkIdentity>();
                    FratCooler cooler = root.AddComponent<FratCooler>();
                    BuildCooler(root.transform, red, white, grey, dark, marker, tape, cooler);
                    BuildLantern(root.transform, "Lantern", new Vector3(-BodyW * 0.5f - 0.24f, 0f, -0.08f), 23f, 20f, grey, dark, metal);
                    BuildLantern(root.transform, "Lantern2", new Vector3(BodyW * 0.5f + 0.24f, 0f, 0.22f), -40f, -15f, grey, dark, metal);
                    BuildCans(root.transform, metal);

                    BoxCollider box = root.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, (BodyH + LidH) * 0.5f, 0f);
                    box.size = new Vector3(BodyW + 0.06f, BodyH + LidH, BodyD + 0.02f);

                    ObjectiveTestMarker m = root.AddComponent<ObjectiveTestMarker>();
                    m.label = "Frat Cooler";
                    m.color = new Color(0.95f, 0.95f, 0.95f);
                    m.height = 0.9f;

                    GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[Cooler] Frat Cooler built at {PrefabPath}. It appears at the team's spawn on the forest maps.");
                    return prefab;
                }
                finally
                {
                    Object.DestroyImmediate(root);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // =====================================================================
        // The cooler
        // =====================================================================

        /// <summary>The cooler itself: body, ribs, handles, drain plug, lid, Sharpie and tape, and the four item slots on top.</summary>

        private static void BuildCooler(Transform root, Material red, Material white, Material grey, Material dark,
            Material marker, Material tape, FratCooler cooler)
        {
            var model = new GameObject("Cooler").transform;
            model.SetParent(root, false);

            // body: red, narrower toward the bottom (as moulded coolers are)
            float footH = 0.012f;
            Mesh body = RoundedBox("Cooler_Body", new Vector3(BodyW, BodyH, BodyD), 0.04f, new Vector3Int(14, 8, 10),
                (p, n) =>
                {
                    float t = Mathf.InverseLerp(BodyH * 0.5f, -BodyH * 0.5f, p.y); // 0 top .. 1 bottom
                    p.x *= Mathf.Lerp(1f, 0.95f, t);
                    p.z *= Mathf.Lerp(1f, 0.93f, t);
                    return p;
                }, 1.6f, 0f);
            Part(model, "Body", body, red, new Vector3(0f, footH + BodyH * 0.5f, 0f));

            // white rim band round the top of the body, and the white base trim with four feet
            Part(model, "RimBand", RoundedBox("Cooler_Rim", new Vector3(BodyW + 0.008f, 0.03f, BodyD + 0.008f), 0.035f, new Vector3Int(12, 2, 8), null, 1f),
                white, new Vector3(0f, footH + BodyH - 0.012f, 0f));
            Part(model, "BaseTrim", RoundedBox("Cooler_Base", new Vector3(BodyW * 0.955f, 0.03f, BodyD * 0.935f), 0.03f, new Vector3Int(12, 2, 8), null, 1f, 0f),
                white, new Vector3(0f, footH + 0.014f, 0f));
            Mesh foot = RoundedBox("Cooler_Foot", new Vector3(0.07f, footH + 0.004f, 0.05f), 0.006f, new Vector3Int(3, 1, 2), null, 1f);
            foreach (Vector2 c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
                Part(model, "Foot", foot, grey, new Vector3(c.x * (BodyW * 0.42f), (footH + 0.004f) * 0.5f, c.y * (BodyD * 0.36f)));

            // moulded ribs on the two ends
            Mesh rib = RoundedBox("Cooler_Rib", new Vector3(0.012f, 0.012f, BodyD * 0.62f), 0.005f, new Vector3Int(1, 1, 6), null, 1f);
            foreach (int side in new[] { -1, 1 })
                for (int i = 0; i < 3; i++)
                {
                    float y = 0.07f + i * 0.035f;                                  // above the bottom of the body
                    float halfW = BodyW * 0.5f * Mathf.Lerp(1f, 0.95f, 1f - y / BodyH); // the body's width at that height
                    Part(model, "Rib", rib, red, new Vector3(side * (halfW + 0.002f), footH + y, 0f));
                }

            // swing handles on the ends: two pivots and a grey grip, hanging slightly out
            foreach (int side in new[] { -1, 1 })
            {
                var handle = new GameObject(side < 0 ? "HandleLeft" : "HandleRight").transform;
                handle.SetParent(model, false);
                handle.localPosition = new Vector3(side * (BodyW * 0.5f + 0.012f), footH + BodyH - 0.06f, 0f);
                handle.localRotation = Quaternion.Euler(0f, 0f, side * -12f);
                Mesh pivot = Cylinder("Cooler_Pivot", 0.012f, 0.02f, 12);
                Part(handle, "PivotA", pivot, grey, new Vector3(0f, 0f, -0.075f), Quaternion.Euler(0f, 0f, 90f));
                Part(handle, "PivotB", pivot, grey, new Vector3(0f, 0f, 0.075f), Quaternion.Euler(0f, 0f, 90f));
                Mesh arm = RoundedBox("Cooler_HandleArm", new Vector3(0.01f, 0.05f, 0.012f), 0.004f, new Vector3Int(1, 3, 1), null, 1f);
                Part(handle, "ArmA", arm, grey, new Vector3(side * 0.006f, -0.025f, -0.075f));
                Part(handle, "ArmB", arm, grey, new Vector3(side * 0.006f, -0.025f, 0.075f));
                Part(handle, "Grip", RoundedBox("Cooler_Grip", new Vector3(0.026f, 0.022f, 0.17f), 0.01f, new Vector3Int(2, 2, 8), null, 1f),
                    white, new Vector3(side * 0.008f, -0.055f, 0f));
            }

            // drain plug, low on the front-left
            Part(model, "DrainPlug", Cylinder("Cooler_Plug", 0.018f, 0.012f, 16), white,
                new Vector3(-BodyW * 0.36f, footH + 0.045f, -BodyD * 0.5f * 0.95f), Quaternion.Euler(90f, 0f, 0f));
            Part(model, "DrainCap", Cylinder("Cooler_PlugCap", 0.009f, 0.016f, 12), grey,
                new Vector3(-BodyW * 0.36f, footH + 0.045f, -BodyD * 0.5f * 0.95f - 0.004f), Quaternion.Euler(90f, 0f, 0f));

            // the lid: white, with a raised panel, cup holders, a hinge bar at the back and a latch at the front
            float lidY = footH + BodyH + LidH * 0.5f;
            Part(model, "Lid", RoundedBox("Cooler_Lid", new Vector3(BodyW + 0.02f, LidH, BodyD + 0.02f), 0.028f, new Vector3Int(16, 3, 10), null, 1.6f),
                white, new Vector3(0f, lidY, 0f));
            Part(model, "LidPanel", RoundedBox("Cooler_LidPanel", new Vector3(BodyW * 0.72f, 0.012f, BodyD * 0.62f), 0.01f, new Vector3Int(10, 1, 8), null, 1.6f),
                white, new Vector3(-0.04f, lidY + LidH * 0.5f + 0.004f, 0.01f));
            Mesh cupRim = Lathe("Cooler_CupHolder", new[]
            {
                new Vector2(0f, -0.016f), new Vector2(0.03f, -0.016f), new Vector2(0.034f, -0.002f), new Vector2(0.042f, 0.002f),
                new Vector2(0.044f, 0f), new Vector2(0.044f, -0.004f),
            }, 24, null);
            Mesh cupHole = Cylinder("Cooler_CupHole", 0.031f, 0.001f, 24);
            foreach (Vector2 c in new[] { new Vector2(0.27f, -0.13f), new Vector2(0.27f, 0.13f) })
            {
                Part(model, "CupHolder", cupRim, grey, new Vector3(c.x, lidY + LidH * 0.5f + 0.001f, c.y));
                Part(model, "CupHole", cupHole, dark, new Vector3(c.x, lidY + LidH * 0.5f + 0.0012f, c.y), shadows: false);
            }
            Part(model, "Hinge", Cylinder("Cooler_Hinge", 0.011f, BodyW * 0.8f, 14), grey,
                new Vector3(0f, footH + BodyH + 0.006f, BodyD * 0.5f + 0.012f), Quaternion.Euler(0f, 0f, 90f));
            Part(model, "Latch", RoundedBox("Cooler_Latch", new Vector3(0.07f, 0.045f, 0.014f), 0.006f, new Vector3Int(4, 3, 1), null, 1f),
                dark, new Vector3(0f, footH + BodyH + 0.01f, -BodyD * 0.5f - 0.016f));

            // Sharpie on the front, following the body's slant
            float frontZ = -BodyD * 0.5f * Mathf.Lerp(1f, 0.93f, 0.45f) - 0.003f;
            float slant = Mathf.Atan2(BodyD * 0.5f * 0.07f, BodyH) * Mathf.Rad2Deg; // the front leans in toward the bottom
            Mesh sheet = Quad("Cooler_Sharpie", 0.5f, 0.2f);
            Part(model, "Sharpie", sheet, marker, new Vector3(-0.02f, footH + BodyH * 0.55f, frontZ),
                Quaternion.Euler(-slant, 0f, -3f), shadows: false);

            // silver duct tape over the front-right corner of the lid (top piece and a piece folded down the front)
            Part(model, "TapeTop", RoundedBox("Cooler_TapeTop", new Vector3(0.05f, 0.0015f, 0.13f), 0.0007f, new Vector3Int(3, 1, 6), null, 6f),
                tape, new Vector3(BodyW * 0.38f, footH + BodyH + LidH + 0.001f, -BodyD * 0.38f), Quaternion.Euler(0f, 28f, 0f), shadows: false);
            Part(model, "TapeFront", RoundedBox("Cooler_TapeFront", new Vector3(0.05f, 0.075f, 0.0015f), 0.0007f, new Vector3Int(3, 4, 1), null, 6f),
                tape, new Vector3(BodyW * 0.36f, footH + BodyH + LidH - 0.034f, -BodyD * 0.5f - 0.011f), Quaternion.Euler(0f, 0f, 6f), shadows: false);

            // four slots on the lid for the night's items
            var slots = new List<Transform>();
            Vector3[] spots = { new Vector3(-0.2f, 0f, -0.06f), new Vector3(0.0f, 0f, 0.05f), new Vector3(0.17f, 0f, -0.07f), new Vector3(-0.1f, 0f, 0.1f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var s = new GameObject($"LidSlot_{i}").transform;
                s.SetParent(root, false);
                s.localPosition = spots[i] + Vector3.up * (footH + BodyH + LidH + 0.05f);
                slots.Add(s);
            }
            cooler.lidSlots = slots.ToArray();
        }

        // =====================================================================
        // The lantern and the cans
        // =====================================================================

        /// <summary>A camping lantern on the ground at <paramref name="at"/>: base, glowing globe in a cage, cap, tipped wire
        /// handle and a warm light.</summary>
        private static void BuildLantern(Transform root, string name, Vector3 at, float yaw, float handleTilt,
            Material grey, Material dark, Material metal)
        {
            Material green = Lit("Lantern_Green", new Color(0.13f, 0.25f, 0.16f), 0f, 0.45f);
            Material glow = Lit("Lantern_Globe", new Color(1f, 0.95f, 0.85f), 0f, 0.8f);
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor", new Color(1.8f, 1.35f, 0.8f));
            glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(glow);

            var lantern = new GameObject(name).transform;
            lantern.SetParent(root, false);
            lantern.localPosition = at;
            lantern.localRotation = Quaternion.Euler(0f, yaw, 0f);

            Part(lantern, "Base", Lathe("Lantern_Base", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.07f, 0f), new Vector2(0.075f, 0.01f), new Vector2(0.072f, 0.06f), new Vector2(0.06f, 0.07f),
                new Vector2(0f, 0.07f),
            }, 24, null), green, Vector3.zero);
            Part(lantern, "Globe", Lathe("Lantern_Globe", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.055f, 0f), new Vector2(0.062f, 0.04f), new Vector2(0.06f, 0.11f), new Vector2(0.05f, 0.13f),
                new Vector2(0f, 0.13f),
            }, 24, null), glow, new Vector3(0f, 0.07f, 0f), shadows: false);
            // cage bars round the globe
            Mesh bar = Cylinder("Lantern_Bar", 0.004f, 0.13f, 6);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + 0.4f;
                Part(lantern, "Bar", bar, dark, new Vector3(Mathf.Cos(a) * 0.064f, 0.135f, Mathf.Sin(a) * 0.064f));
            }
            Part(lantern, "Cap", Lathe("Lantern_Cap", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.066f, 0f), new Vector2(0.07f, 0.012f), new Vector2(0.05f, 0.03f), new Vector2(0f, 0.034f),
            }, 24, null), green, new Vector3(0f, 0.2f, 0f));
            // wire handle: an arch over the top, hooked into a lug on each side of the cap and tipped over a little
            // (turned about the line between the two lugs, so its ends stay in them)
            const float lugY = 0.222f, lugX = 0.056f;
            Mesh lug = Cylinder("Lantern_Lug", 0.007f, 0.01f, 10);
            Part(lantern, "LugLeft", lug, green, new Vector3(-lugX, lugY, 0f), Quaternion.Euler(0f, 0f, 90f));
            Part(lantern, "LugRight", lug, green, new Vector3(lugX, lugY, 0f), Quaternion.Euler(0f, 0f, 90f));
            var arch = new List<Vector3>();
            var pivot = new Vector3(0f, lugY, 0f);
            Quaternion tip = Quaternion.Euler(handleTilt, 0f, 0f);
            for (int i = 0; i <= 20; i++)
            {
                float a = Mathf.PI * i / 20f;
                var p = new Vector3(Mathf.Cos(a) * (lugX + 0.004f), lugY + Mathf.Sin(a) * 0.065f, 0f);
                arch.Add(pivot + tip * (p - pivot));
            }
            Part(lantern, "Handle", Tube("Lantern_Handle_" + name, arch, 0.0028f, 6), metal, Vector3.zero);

            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(lantern, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.83f, 0.58f);
            light.range = 8f;
            light.intensity = 1.3f;
            light.shadows = LightShadows.None;
        }

        /// <summary>A few beer cans round the cooler, one standing and the rest crushed, in three label colours.</summary>
        private static void BuildCans(Transform root, Material metal)
        {
            (string name, Color label)[] brands = { ("Blue", new Color(0.16f, 0.32f, 0.62f)), ("Gold", new Color(0.78f, 0.62f, 0.16f)), ("Red", new Color(0.72f, 0.15f, 0.12f)) };
            var labels = new Material[brands.Length];
            for (int i = 0; i < brands.Length; i++) labels[i] = Lit($"Can_{brands[i].name}", brands[i].label, 0.6f, 0.55f);

            Mesh can = CanMesh("Can_Upright", 0f, 1);
            Mesh crushedA = CanMesh("Can_CrushedA", 0.55f, 2);
            Mesh crushedB = CanMesh("Can_CrushedB", 0.7f, 3);
            // (mesh, label, position, rotation, lying?)
            var cans = new (Mesh mesh, int label, Vector3 pos, Vector3 rot)[]
            {
                (crushedA, 0, new Vector3(BodyW * 0.5f + 0.18f, 0.033f, -0.25f), new Vector3(90f, 0f, 35f)),
                (can, 1, new Vector3(BodyW * 0.5f + 0.32f, 0f, 0.05f), new Vector3(0f, 40f, 0f)),
                (crushedB, 2, new Vector3(-BodyW * 0.5f - 0.15f, 0.028f, -0.36f), new Vector3(90f, 0f, -70f)),
                (crushedA, 1, new Vector3(0.12f, 0f, -BodyD * 0.5f - 0.42f), new Vector3(0f, 120f, 0f)),
            };
            for (int i = 0; i < cans.Length; i++)
            {
                var go = new GameObject($"Can{i}");
                go.transform.SetParent(root, false);
                go.transform.localPosition = cans[i].pos;
                go.transform.localRotation = Quaternion.Euler(cans[i].rot);
                go.AddComponent<MeshFilter>().sharedMesh = cans[i].mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { metal, labels[cans[i].label] };
            }
        }

        /// <summary>A beer can: metal top and bottom (sub-mesh 0), label round the middle (sub-mesh 1); crush squashes and crumples it.</summary>
        private static Mesh CanMesh(string name, float crush, int seed)
        {
            const float r = 0.033f, h = 0.122f;
            float squash = 1f - crush * 0.7f;
            Vector2[] profile =
            {
                new Vector2(0f, 0f), new Vector2(r * 0.8f, 0f), new Vector2(r, h * 0.08f), new Vector2(r, h * 0.85f),
                new Vector2(r * 0.82f, h * 0.95f), new Vector2(r * 0.8f, h), new Vector2(0f, h * 0.99f),
            };
            int segments = 20;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var metalTris = new List<int>();
            var labelTris = new List<int>();
            var rng = new Random(seed);
            float[] dent = new float[segments];
            for (int i = 0; i < segments; i++) dent[i] = 1f - crush * 0.35f * (float)rng.NextDouble();
            for (int j = 0; j < profile.Length; j++)
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float y = profile[j].y * squash;
                // crumple: the middle bulges out and pinches in at random around the can
                float mid = Mathf.Sin(Mathf.Clamp01(profile[j].y / h) * Mathf.PI);
                float rr = profile[j].x * Mathf.Lerp(1f, dent[i] * (1f + crush * 0.25f), mid);
                verts.Add(new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr));
                uvs.Add(new Vector2(i / (float)segments, j / (float)(profile.Length - 1)));
            }
            for (int j = 0; j < profile.Length - 1; j++)
            for (int i = 0; i < segments; i++)
            {
                int i2 = (i + 1) % segments;
                int a = j * segments + i, b = j * segments + i2, c = (j + 1) * segments + i, d = (j + 1) * segments + i2;
                List<int> tris = j == 2 ? labelTris : metalTris; // the straight wall is the label
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(metalTris, 0);
            mesh.SetTriangles(labelTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        // =====================================================================
        // Materials and textures
        // =====================================================================

        /// <summary>Moulded plastic: base colour with sun-faded patches, scuffs, scratches and dirt from the bottom up.</summary>
        private static Material Plastic(string name, Color baseColor, int seed, bool faded)
        {
            const int size = 512;
            var albedo = new Color32[size * size];
            var height = new float[size * size];
            var rng = new Random(seed);
            // scratches: short random line segments
            var scratches = new List<(Vector2 a, Vector2 b)>();
            for (int i = 0; i < 90; i++)
            {
                var a = new Vector2((float)rng.NextDouble() * size, (float)rng.NextDouble() * size);
                float ang = (float)rng.NextDouble() * Mathf.PI, len = 6f + (float)rng.NextDouble() * 40f;
                scratches.Add((a, a + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * len));
            }
            var scratchMask = new float[size * size];
            foreach ((Vector2 a, Vector2 b) in scratches)
            {
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b));
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, s / (float)Mathf.Max(1, steps));
                    int x = ((int)p.x % size + size) % size, y = ((int)p.y % size + size) % size;
                    scratchMask[y * size + x] = 1f;
                }
            }
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float fade = TileNoise(u, v, 3f, 3, seed);
                float scuff = TileNoise(u, v, 14f, 2, seed + 5);
                float grain = Hash(x, y, seed);
                Color c = baseColor * (0.95f + grain * 0.06f);
                if (faded) c = Color.Lerp(c, new Color(0.85f, 0.55f, 0.5f), Mathf.InverseLerp(0.55f, 0.75f, fade) * 0.35f);
                else c = Color.Lerp(c, new Color(0.78f, 0.74f, 0.64f), Mathf.InverseLerp(0.55f, 0.75f, fade) * 0.3f); // yellowed
                // grubby dirt: more toward the bottom of the texture (the UVs run up the sides)
                float dirt = Mathf.Clamp01((0.35f - v) * 2.2f) * TileNoise(u, v, 6f, 3, seed + 9);
                c = Color.Lerp(c, new Color(0.24f, 0.19f, 0.13f), dirt * 0.8f);
                // scuffs: matte lighter smudges
                c = Color.Lerp(c, new Color(0.86f, 0.84f, 0.8f), Mathf.InverseLerp(0.68f, 0.8f, scuff) * 0.35f);
                if (scratchMask[y * size + x] > 0f) c = Color.Lerp(c, new Color(0.92f, 0.9f, 0.86f), 0.55f);
                c.a = 1f;
                albedo[y * size + x] = c;
                height[y * size + x] = grain * 0.15f + (scratchMask[y * size + x] > 0f ? -0.6f : 0f) + scuff * 0.1f;
            }
            Texture2D albedoTex = SaveTexture(name + "_Albedo", size, albedo, false);
            Texture2D normalTex = SaveTexture(name + "_Normal", size, HeightToNormal(height, size, 2.5f), true);
            Material mat = Lit(name, Color.white, 0f, 0.48f);
            mat.SetTexture("_BaseMap", albedoTex);
            mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Black marker on the front: ΔΦΠ, an underline swoosh, tally marks and a star. Cut out, so only the ink shows.</summary>
        private static Material Sharpie()
        {
            const int w = 1024, h = 410;
            var px = new Color32[w * h];
            var strokes = new List<(Vector2 a, Vector2 b, float width)>();
            void S(float ax, float ay, float bx, float by, float width = 9f) => strokes.Add((new Vector2(ax, ay), new Vector2(bx, by), width));
            // Δ (with the paddle's crossed-over top)
            S(90, 110, 260, 110, 12); S(90, 110, 186, 330, 12); S(260, 110, 166, 330, 12);
            // Φ
            for (int i = 0; i < 28; i++)
            {
                float a0 = i / 28f * Mathf.PI * 2f, a1 = (i + 1) / 28f * Mathf.PI * 2f;
                S(400 + Mathf.Cos(a0) * 68, 215 + Mathf.Sin(a0) * 76, 400 + Mathf.Cos(a1) * 68, 215 + Mathf.Sin(a1) * 76, 12);
            }
            S(400, 95, 403, 345, 12);
            // Π (double top bar, leaning legs)
            S(530, 120, 720, 112, 12); S(548, 150, 700, 146, 9); S(580, 150, 566, 335, 12); S(670, 148, 656, 332, 12);
            // swoosh underline
            for (int i = 0; i < 30; i++)
            {
                float t0 = i / 30f, t1 = (i + 1) / 30f;
                S(80 + t0 * 660, 365 + Mathf.Sin(t0 * 3.2f) * 12, 80 + t1 * 660, 365 + Mathf.Sin(t1 * 3.2f) * 12, 7);
            }
            // tally marks (pledges who didn't make it?)
            for (int i = 0; i < 4; i++) S(800 + i * 26, 120, 806 + i * 26, 220, 7);
            S(788, 200, 900, 135, 7);
            S(800, 250, 830, 340, 7);
            // a star
            for (int i = 0; i < 5; i++)
            {
                float a0 = -Mathf.PI / 2f + i * Mathf.PI * 4f / 5f, a1 = -Mathf.PI / 2f + (i + 1) * Mathf.PI * 4f / 5f;
                S(940 + Mathf.Cos(a0) * 40, 300 + Mathf.Sin(a0) * 40, 940 + Mathf.Cos(a1) * 40, 300 + Mathf.Sin(a1) * 40, 6);
            }
            var rng = new Random(4);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float best = float.MaxValue, width = 9f;
                var p = new Vector2(x, h - 1 - y); // strokes drawn with y going down
                foreach ((Vector2 a, Vector2 b, float sw) in strokes)
                {
                    Vector2 ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
                    float d = Vector2.Distance(p, a + ab * t);
                    if (d - sw < best - width) { best = d; width = sw; }
                }
                // marker ink: slightly ragged edge, a little streaky
                float edge = width * (0.85f + 0.3f * Mathf.PerlinNoise(x * 0.08f, y * 0.08f));
                float ink = Mathf.Clamp01((edge - best) / 2f);
                float streak = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.02f, y * 0.3f);
                byte g = (byte)(18 * streak);
                px[y * w + x] = new Color32(g, g, (byte)(g + 4), (byte)(ink * 255));
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            string path = $"{TextureFolder}/Cooler_Sharpie.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();

            Material mat = Lit("Cooler_SharpieInk", Color.white, 0f, 0.6f);
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Duct tape: silver, slightly shiny, with the woven threads and crinkles in the normal map.</summary>
        private static Material Tape()
        {
            const int size = 256;
            var albedo = new Color32[size * size];
            var height = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float weave = ((x % 6) < 1 ? 0.5f : 0f) + ((y % 4) < 1 ? 0.3f : 0f);
                float crinkle = TileNoise(x / (float)size, y / (float)size, 9f, 3, 17);
                float g = 0.58f + crinkle * 0.12f - weave * 0.05f;
                albedo[y * size + x] = new Color(g, g, g * 1.02f, 1f);
                height[y * size + x] = weave * 0.3f + crinkle;
            }
            Texture2D albedoTex = SaveTexture("Cooler_Tape_Albedo", size, albedo, false);
            Texture2D normalTex = SaveTexture("Cooler_Tape_Normal", size, HeightToNormal(height, size, 3f), true);
            Material mat = Lit("Cooler_Tape", Color.white, 0.55f, 0.55f);
            mat.SetTexture("_BaseMap", albedoTex);
            mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Loads or makes a URP Lit material in the materials folder and sets its colour, metallic and smoothness.</summary>
        private static Material Lit(string name, Color color, float metallic, float smoothness)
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

        /// <summary>Layered Perlin noise (0..1) that tiles seamlessly across the 0..1 UV square.</summary>
        private static float TileNoise(float u, float v, float freq, int octaves, int seed)
        {
            float Sample(float x, float y)
            {
                float s = 0f, amp = 1f, norm = 0f, f = freq;
                for (int i = 0; i < octaves; i++)
                {
                    s += Mathf.PerlinNoise(x * f + seed * 13.1f + i * 7.7f, y * f + seed * 5.3f) * amp;
                    norm += amp; amp *= 0.5f; f *= 2f;
                }
                return s / norm;
            }
            float a00 = Sample(u, v), a10 = Sample(u - 1f, v), a01 = Sample(u, v - 1f), a11 = Sample(u - 1f, v - 1f);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, u), Mathf.Lerp(a01, a11, u), v);
        }

        private static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
        }

        /// <summary>Turns a tiling height map into normal map pixels (steeper with a higher strength).</summary>
        private static Color32[] HeightToNormal(float[] height, int size, float strength)
        {
            var result = new Color32[size * size];
            float H(int x, int y) => height[((y + size) % size) * size + (x + size) % size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var n = new Vector3(-(H(x + 1, y) - H(x - 1, y)) * strength, -(H(x, y + 1) - H(x, y - 1)) * strength, 1f).normalized;
                result[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            return result;
        }

        /// <summary>Saves the pixels as a PNG in the textures folder, imports it (as a normal map if asked) and returns it.</summary>
        private static Texture2D SaveTexture(string name, int size, Color32[] pixels, bool isNormal)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            string path = $"{TextureFolder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !isNormal;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // =====================================================================
        // Mesh helpers
        // =====================================================================

        private static readonly (int axis, int sign, int u, int v)[] Faces =
        {
            (0, 1, 1, 2), (0, -1, 2, 1), (1, 1, 2, 0), (1, -1, 0, 2), (2, 1, 0, 1), (2, -1, 1, 0),
        };

        /// <summary>A box with rounded edges (smooth normals), optionally reshaped; UVs in metres x uvScale.</summary>
        private static Mesh RoundedBox(string name, Vector3 size, float bevel, Vector3Int seg, Func<Vector3, Vector3, Vector3> shape, float uvScale, float vOffset = 0.6f)
        {
            Vector3 h = size * 0.5f;
            bevel = Mathf.Min(bevel, h.x, h.y, h.z);
            Vector3 inner = new Vector3(h.x - bevel, h.y - bevel, h.z - bevel);
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int f = 0; f < 6; f++)
            {
                (int axis, int sign, int ua, int va) = Faces[f];
                int su = seg[ua] + 4, sv = seg[va] + 4;
                int start = verts.Count;
                for (int j = 0; j <= sv; j++)
                for (int i = 0; i <= su; i++)
                {
                    var p = Vector3.zero;
                    p[axis] = sign * h[axis];
                    p[ua] = Mathf.Lerp(-h[ua], h[ua], Edge(i / (float)su));
                    p[va] = Mathf.Lerp(-h[va], h[va], Edge(j / (float)sv));
                    var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 d = p - q;
                    Vector3 n;
                    if (d.sqrMagnitude < 1e-12f) { n = Vector3.zero; n[axis] = sign; } else n = d.normalized;
                    Vector3 pos = q + n * bevel;
                    if (shape != null) pos = shape(pos, n);
                    verts.Add(pos);
                    normals.Add(n);
                    // UVs: the side faces run up the height (v) so the dirt sits at the bottom
                    // (the dirt is painted into the bottom of the texture: only parts built with vOffset 0 get it, on their sides)
                    uvs.Add(axis == 1 ? new Vector2(p.x * uvScale, p.z * uvScale + 1.6f)
                                      : new Vector2((axis == 0 ? p.z : p.x) * uvScale, (p.y + h.y) * uvScale + vOffset));
                }
                for (int j = 0; j < sv; j++)
                for (int i = 0; i < su; i++)
                {
                    int a = start + j * (su + 1) + i, b = a + 1, c = a + su + 1, dd = c + 1;
                    tris.AddRange(new[] { a, b, c, b, dd, c });
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.SetNormals(normals); // smooth across the rounded edges (the body's slight taper barely changes them)
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        private static float Edge(float t) => 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);

        private static Mesh Cylinder(string name, float radius, float height, int sides) =>
            Lathe(name, new[]
            {
                new Vector2(0f, -height * 0.5f), new Vector2(radius, -height * 0.5f), new Vector2(radius, height * 0.5f), new Vector2(0f, height * 0.5f),
            }, sides, null);

        /// <summary>A round mesh made by spinning a (radius, height) profile round the Y axis; radiusAt can squash it by angle.</summary>
        private static Mesh Lathe(string name, Vector2[] profile, int segments, Func<float, float> radiusAt)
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
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>A thin tube along a path (the lantern's wire handle).</summary>
        private static Mesh Tube(string name, List<Vector3> path, float radius, int sides)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 dir = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(dir, Vector3.forward).normalized;
                if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(dir, Vector3.up).normalized;
                Vector3 up = Vector3.Cross(side, dir);
                for (int k = 0; k < sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2f;
                    verts.Add(path[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
                }
            }
            for (int i = 0; i < path.Count - 1; i++)
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                int a = i * sides + k, b = i * sides + k2, c = (i + 1) * sides + k, d = (i + 1) * sides + k2;
                tris.AddRange(new[] { a, b, c, b, d, c });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>A flat sheet facing -Z (for the Sharpie), centred on its origin.</summary>
        private static Mesh Quad(string name, float w, float h)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(new List<Vector3> { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(-w / 2, h / 2, 0), new Vector3(w / 2, h / 2, 0) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            mesh.SetTriangles(new List<int> { 0, 2, 3, 0, 3, 1 }, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>A child object showing <paramref name="mesh"/> with <paramref name="mat"/> at a local position and rotation.</summary>
        private static void Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion? rot = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>Saves the mesh as an asset, or copies it over the existing one so prefabs keep pointing at it.</summary>
        private static Mesh SaveMesh(Mesh mesh)
        {
            string path = $"{MeshFolder}/{mesh.name}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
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
