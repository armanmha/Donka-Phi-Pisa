using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DonkaPhiPisa.Junk.EditorTools
{
    /// <summary>
    /// Real models for the items (from Asset Store packs), used by Build Party Junk in place of the made-from-shapes ones.
    /// Each model is copied in as looks only (no colliders or scripts from the pack), sized to the item's real size,
    /// stood on the ground, and given URP copies of its materials: the packs were made for Unity's old built-in renderer,
    /// whose materials show up pink in this URP project. The packs' own files are left as they are.
    /// An item whose model is missing falls back to its shapes, so nothing breaks if a pack is removed.
    /// </summary>
    public static class ItemModels
    {
        private const string Converted = "Assets/SourceFiles/Materials/Items/Junk/URP";

        private struct Look
        {
            public string path;    // the pack's prefab (or model file)
            public float size;     // the longest side, in metres
            public string tint;    // only tint this material (by name), e.g. the bottle's plastic, not its cap
            public Color colour;   // its tint
            public System.Action<Transform> dress; // anything added on top, once it's placed (the energy drink's label)
            public string child;    // only this part of the source (the wallet, out of the tabletop pack's display)
            public bool copyMeshes; // keep copies of its meshes, so the (big) source file can go
            public bool longAlongZ; // turn it so its longest side runs along Z (a rocket, flying forward)
        }

        // item id -> model
        private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            { "beer_can", new Look { path = "Assets/Cans pack/Prefabs/soda can.prefab", size = 0.122f } },
            { "energy_drink", new Look { path = "Assets/Cans pack/Prefabs/soda can.prefab", size = 0.135f, dress = DppLabel } },
            { "red_cup", new Look { path = "Assets/SourceFiles/TitleScreen/Props/RedCup/RedCup.fbx", size = 0.12f } },
            { "gatorade", new Look { path = "Assets/Survival Tools/Prefabs/waterbottle.prefab", size = 0.24f,
                tint = "WaterBottle", colour = new Color(1f, 0.55f, 0.15f) } },   // a water bottle, gone orange
            { "disposable_camera", new Look { path = "Assets/AK STUDIO ART/Digital Camera/Prefabs/Digital Camera 1.prefab", size = 0.12f } },
            { "trophy", new Look { path = "Assets/TrophyCups/Prefabs/Gold/Gold Cup (Low Poly).prefab", size = 0.34f } },
            { JunkCatalog.PaddleTapeId, new Look { path = "Assets/Survival Tools/Prefabs/tape.prefab", size = 0.11f } },
            { JunkCatalog.WalkieTalkieId, new Look { path = "Assets/Survival Tools/Prefabs/walkie.prefab", size = 0.2f } },
            { "someones_wallet", new Look { path = "Assets/Smiley's Low Poly Tabletop Items/DemoScene/DisplayPrefab/Display.prefab",
                child = "Wallet", copyMeshes = true, size = 0.11f } },
            { JunkCatalog.FireworkId, new Look { path = "Assets/Marpa Studio/Built-In/Prefab/RPGDONE.prefab", size = 1f } }, // the launcher
        };

        // items that were made before the party junk (by hand): their "Model" gets the real model too
        private static readonly (string prefab, Look look)[] Existing =
        {
            ("Assets/Prefabs/Items/Battery_Dropped.prefab", new Look { path = "Assets/Survival Tools/Prefabs/battery.prefab", size = 0.07f }),
            ("Assets/Prefabs/Items/Flashlight_Dropped.prefab", new Look { path = "Assets/Survival Tools/Prefabs/flashlight.prefab", size = 0.22f }),
            ("Assets/Prefabs/Items/TP Roll_Dropped.prefab", new Look { path = "Assets/Bitgem/Toilet Paper - Proto Series/Prefabs/tp_roll_01.prefab", size = 0.12f }),
            ("Assets/Prefabs/Items/Basketball_Dropped.prefab", new Look { path = "Assets/TierrasDeRol/Basketball/URP/Prefabs/URPOrange.prefab", size = 0.24f }),
            ("Assets/Prefabs/Items/Flare_Dropped.prefab", new Look { path = "Assets/MOQAM - Flares/Prefabs/Flare.prefab", size = 0.3f }),
            ("Assets/Prefabs/Items/Basement Key_Dropped.prefab", new Look { path = "Assets/Smiley's Low Poly Tabletop Items/Prefabs/KeyRing.prefab", size = 0.09f }),
            ("Assets/Prefabs/Items/Fermented Donkey Juice_Dropped.prefab", new Look { path = "Assets/GPVFX_POTIONS PACK/3D/3D PREFABS/GPVFX_POTION A.prefab", size = 0.2f }),
        };

        /// <summary>Builds the item's model under <paramref name="model"/> from its pack model. False if it has none.</summary>
        public static bool TryBuild(string itemId, Transform model)
        {
            return Looks.TryGetValue(itemId, out Look look) && Place(look, model);
        }

        /// <summary>Gives the older items (the battery, the flashlight) their real models.</summary>
        public static void UpgradeExistingItems()
        {
            foreach ((string prefabPath, Look look) in Existing)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null) continue;
                try
                {
                    Transform model = root.transform.Find("Model") ?? root.transform.Find("Model (placeholder)");
                    if (model == null) { Debug.LogWarning($"[Junk] {prefabPath} has no Model to replace."); continue; }
                    model.name = "Model";
                    // the old look: a Unity shape on "Model" itself, plus anything already under it
                    foreach (Transform child in model) Object.DestroyImmediate(child.gameObject);
                    foreach (Collider c in model.GetComponents<Collider>()) Object.DestroyImmediate(c);
                    if (model.GetComponent<MeshRenderer>() is MeshRenderer mr) Object.DestroyImmediate(mr);
                    if (model.GetComponent<MeshFilter>() is MeshFilter mf) Object.DestroyImmediate(mf);
                    model.localScale = Vector3.one;
                    model.localRotation = Quaternion.identity;
                    if (!Place(look, model)) continue;
                    // a box around the new look for physics, unless the item has its own (the basketball's ball rolls)
                    bool hasOwn = false;
                    foreach (Collider c in root.GetComponents<Collider>()) if (!c.isTrigger) hasOwn = true;
                    if (!hasOwn)
                    {
                        Bounds b = LocalBounds(model);
                        var box = model.gameObject.AddComponent<BoxCollider>();
                        box.center = b.center;
                        box.size = b.size;
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    Debug.Log($"[Junk] {System.IO.Path.GetFileNameWithoutExtension(prefabPath)} now uses {System.IO.Path.GetFileNameWithoutExtension(look.path)}.");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        /// <summary>
        /// Copies the pack model (or just its <c>child</c> part) under <paramref name="model"/> as looks only, with URP materials,
        /// scaled to the item's real size and stood on the ground. False (with a warning) if the model or part is missing.
        /// </summary>
        private static bool Place(Look look, Transform model)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(look.path);
            if (source == null)
            {
                Debug.LogWarning($"[Junk] No model at {look.path}: using the made-from-shapes one.");
                return false;
            }
            GameObject copy = (GameObject)Object.Instantiate(source, model, false);
            copy.name = "Mesh";
            if (look.child != null)
            {
                // just one part of it (the wallet out of the tabletop display)
                Transform part = FindDeep(copy.transform, look.child);
                if (part == null)
                {
                    Object.DestroyImmediate(copy);
                    Debug.LogWarning($"[Junk] No '{look.child}' in {look.path}: using the made-from-shapes one.");
                    return false;
                }
                part.SetParent(model, true);
                Object.DestroyImmediate(copy);
                copy = part.gameObject;
                copy.name = "Mesh";
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
            }
            LooksOnly(copy);
            if (look.copyMeshes) KeepMeshCopies(copy, look.child ?? source.name);
            if (look.longAlongZ)
            {
                Bounds lb = LocalBounds(model);
                if (lb.size.x >= lb.size.y && lb.size.x >= lb.size.z) copy.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * copy.transform.localRotation;
                else if (lb.size.y >= lb.size.z) copy.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * copy.transform.localRotation;
            }
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null) mats[i] = Urp(mats[i], look.tint != null && mats[i].name == look.tint ? look.colour : (Color?)null);
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
            }

            // its real size (the longest side), stood on the ground, centred
            Bounds b = LocalBounds(model);
            float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (longest > 0.0001f) copy.transform.localScale *= look.size / longest;
            b = LocalBounds(model);
            copy.transform.localPosition += new Vector3(-b.center.x, -b.min.y, -b.center.z);
            look.dress?.Invoke(model);
            return true;
        }

        // =====================================================================
        // The energy drink's label: Donka Phi Pisa's own brand, printed on a sleeve around the can
        // =====================================================================

        private const string LabelPath = Converted + "/DPP Energy Label.png";

        /// <summary>
        /// A printed label around the middle of the can: black, lime bands with gold pinstripes, and the frat's letters
        /// (ΔΦΠ) on both sides. The texture is drawn here (no font needed) and saved next to the converted materials.
        /// </summary>
        private static void DppLabel(Transform model)
        {
            Bounds b = LocalBounds(model);
            float radius = Mathf.Max(b.extents.x, b.extents.z) * 1.012f;   // just proud of the metal
            float y0 = b.min.y + b.size.y * 0.16f, y1 = b.max.y - b.size.y * 0.2f; // clear of the tapered top and bottom
            var sleeve = new GameObject("DPP Label");
            sleeve.transform.SetParent(model, false);
            sleeve.transform.localPosition = new Vector3(b.center.x, 0f, b.center.z);
            sleeve.AddComponent<MeshFilter>().sharedMesh = SleeveMesh(radius, y0, y1);
            var r = sleeve.AddComponent<MeshRenderer>();
            r.sharedMaterial = LabelMaterial();
        }

        /// <summary>An open tube (no ends), u around it and v up it, saved as an asset so the prefab can keep it.</summary>
        private static Mesh SleeveMesh(float radius, float y0, float y1)
        {
            const int sides = 32;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                // round the other way from Unity's usual: from outside, the text reads left to right and the faces point out
                var dir = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                verts.Add(dir * radius + Vector3.up * y0);
                verts.Add(dir * radius + Vector3.up * y1);
                uvs.Add(new Vector2(i / (float)sides, 0f));
                uvs.Add(new Vector2(i / (float)sides, 1f));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2;
                tris.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
            }
            var mesh = new Mesh { name = "DPP Energy Label Sleeve" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EnsureFolder(Converted);
            string path = $"{Converted}/DPP Energy Label Sleeve.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        /// <summary>The energy drink label's material: redraws and saves the label texture, on glossy, slightly metallic URP Lit.</summary>
        private static Material LabelMaterial()
        {
            EnsureFolder(Converted);
            System.IO.File.WriteAllBytes(LabelPath, DrawLabel().EncodeToPNG());
            AssetDatabase.ImportAsset(LabelPath);
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(LabelPath);
            string path = $"{Converted}/DPP Energy Label.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0.65f); // printed metal: glossy
            m.SetFloat("_Metallic", 0.35f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The label, wrapped round the can: x goes around it, y up it.</summary>
        private static Texture2D DrawLabel()
        {
            const int w = 1024, h = 256;
            Color black = new Color(0.04f, 0.04f, 0.05f), lime = new Color(0.47f, 0.92f, 0.16f),
                gold = new Color(0.86f, 0.68f, 0.24f), outline = new Color(0.01f, 0.01f, 0.01f);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = black;
                // lime bands top and bottom, each with a gold pinstripe inside it
                if (y < 30 || y >= h - 30) c = lime;
                if ((y >= 34 && y < 38) || (y >= h - 38 && y < h - 34)) c = gold;
                // the letters, on both sides of the can (each half of the label is one side)
                float letter = Letters((x % (w / 2)) - w / 4f, y - h / 2f);
                if (letter < 9f) c = outline;   // a dark rim so they read on the black
                if (letter < 6f) c = lime;
                px[y * w + x] = c;
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>How far a point is from the strokes of ΔΦΠ, centred on (0, 0), each letter about 100 px tall.</summary>
        private static float Letters(float x, float y)
        {
            const float gap = 92f, hh = 52f; // letter spacing and half height
            float d = float.MaxValue;
            // Δ: a triangle
            Vector2 a = new Vector2(-gap, hh), bl = new Vector2(-gap - 38f, -hh), br = new Vector2(-gap + 38f, -hh);
            var p = new Vector2(x, y);
            d = Mathf.Min(d, Segment(p, a, bl), Segment(p, a, br), Segment(p, bl, br));
            // Φ: a ring with a stroke through it
            Vector2 c = new Vector2(0f, 0f);
            float ring = Mathf.Abs(new Vector2((x - c.x) / 34f, (y - c.y) / 30f).magnitude - 1f) * 30f;
            d = Mathf.Min(d, ring, Segment(p, new Vector2(0f, -hh), new Vector2(0f, hh)));
            // Π: a bar with two legs
            Vector2 tl = new Vector2(gap - 34f, hh), tr = new Vector2(gap + 34f, hh);
            d = Mathf.Min(d, Segment(p, new Vector2(gap - 42f, hh), new Vector2(gap + 42f, hh)),
                Segment(p, tl, new Vector2(tl.x, -hh)), Segment(p, tr, new Vector2(tr.x, -hh)));
            return d;
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        // =====================================================================
        // The firework launcher's rocket and bursts (Resources/Items/Visuals, loaded when one's fired)
        // =====================================================================

        public const string VisualsFolder = "Assets/SourceFiles/Resources/Items/Visuals";

        private static readonly string[] BurstSources =
        {
            "Assets/NamuFX/Simiple Firework/Prefabs/SF_Rainbow.prefab",
            "Assets/NamuFX/Simiple Firework/Prefabs/SF_Basic.prefab",
            "Assets/NamuFX/Simiple Firework/Prefabs/SF_1.prefab",
        };

        /// <summary>
        /// The rocket that flies out of the launcher (Marpa's Bullet, pointing along Z) and three firework bursts made from
        /// NamuFX's shows: each show launches its own spark and bursts at the top, so here the launch is cut to nothing
        /// (one spark that dies on the spot) and the burst happens right where it's put. URP particle materials.
        /// </summary>
        public static void BuildFireworkVisuals()
        {
            EnsureFolder(VisualsFolder);
            var rocket = new GameObject("Firework Rocket");
            try
            {
                if (Place(new Look { path = "Assets/Marpa Studio/Built-In/Prefab/Bullet.prefab", size = 0.45f, longAlongZ = true }, rocket.transform))
                {
                    // centred on its middle, not stood on the ground: it flies
                    Bounds b = LocalBounds(rocket.transform);
                    foreach (Transform c in rocket.transform) c.localPosition -= b.center;
                    PrefabUtility.SaveAsPrefabAsset(rocket, $"{VisualsFolder}/Firework Rocket.prefab");
                }
            }
            finally { Object.DestroyImmediate(rocket); }

            for (int i = 0; i < BurstSources.Length; i++)
            {
                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(BurstSources[i]);
                if (source == null) continue;
                GameObject burst = (GameObject)Object.Instantiate(source);
                try
                {
                    burst.name = $"Firework Burst {i + 1}";
                    burst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    // the show's own launch: one spark that dies at once, so its bursts go off right here, once
                    if (burst.TryGetComponent(out ParticleSystem launch))
                    {
                        ParticleSystem.MainModule main = launch.main;
                        main.loop = false;
                        main.startSpeed = 0f;
                        main.startLifetime = 0.02f;
                        main.duration = 0.1f;
                        ParticleSystem.EmissionModule em = launch.emission;
                        em.rateOverTime = 0f;
                        em.rateOverDistance = 0f;
                        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
                    }
                    foreach (ParticleSystem ps in burst.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        ParticleSystem.MainModule m = ps.main;
                        m.loop = false;
                        m.playOnAwake = ps.gameObject == burst; // the rest go off as its sub-emitters
                        var r = ps.GetComponent<ParticleSystemRenderer>();
                        if (r == null) continue;
                        r.sharedMaterial = UrpParticle(r.sharedMaterial);
                        if (r.trailMaterial != null) r.trailMaterial = UrpParticle(r.trailMaterial);
                    }
                    PrefabUtility.SaveAsPrefabAsset(burst, $"{VisualsFolder}/Firework Burst {i + 1}.prefab");
                }
                finally { Object.DestroyImmediate(burst); }
            }
            Debug.Log("[Junk] Built the firework rocket and bursts (Resources/Items/Visuals).");
        }

        /// <summary>A URP particle copy of an old particle material (its texture, colour and how it blends: glowing or see-through).</summary>
        private static Material UrpParticle(Material source)
        {
            if (source == null) return null;
            if (source.shader != null && source.shader.name.StartsWith("Universal Render Pipeline")) return source;
            EnsureFolder(Converted);
            string path = $"{Converted}/{source.name}_Particle.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shaderKeywords = new string[0];
            Texture tex = source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
            m.SetTexture("_BaseMap", tex);
            Color c = source.HasProperty("_TintColor") ? source.GetColor("_TintColor") * 2f
                    : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
            m.SetColor("_BaseColor", c);
            // the old Standard Particle shader: _Mode 4 = additive (glowing); legacy "Additive" shaders by name
            bool additive = (source.HasProperty("_Mode") && Mathf.RoundToInt(source.GetFloat("_Mode")) == 4) ||
                            (source.shader != null && source.shader.name.Contains("Additive"));
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", additive ? (float)BlendMode.SrcAlpha : (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) m.EnableKeyword("_BLENDMODE_ADD");
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
                if (FindDeep(c, name) is Transform found) return found;
            return null;
        }

        /// <summary>Saves copies of its meshes as the project's own assets, so the big file they came from can be deleted.</summary>
        private static void KeepMeshCopies(GameObject go, string label)
        {
            string folder = Converted + "/Meshes";
            EnsureFolder(folder);
            int i = 0;
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string path = $"{folder}/{label}_{i++}_{mf.sharedMesh.name}.asset".Replace(":", "_");
                Mesh copy = Object.Instantiate(mf.sharedMesh);
                copy.name = mf.sharedMesh.name;
                Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing == null) { AssetDatabase.CreateAsset(copy, path); mf.sharedMesh = copy; }
                else { EditorUtility.CopySerialized(copy, existing); Object.DestroyImmediate(copy); mf.sharedMesh = existing; }
            }
        }

        /// <summary>Keeps only what it looks like: the pack's colliders, scripts, lights and LODs go.</summary>
        private static void LooksOnly(GameObject go)
        {
            for (int pass = 0; pass < 3; pass++) // a component can't go while another needs it, so a few rounds
                foreach (Component c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer) continue;
                    Object.DestroyImmediate(c);
                }
        }

        /// <summary>The bounds of everything drawn under <paramref name="t"/>, in its own space (from the meshes).</summary>
        private static Bounds LocalBounds(Transform t)
        {
            bool any = false;
            var b = new Bounds();
            foreach (MeshFilter mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = t.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return any ? b : new Bounds(Vector3.up * 0.05f, Vector3.one * 0.1f);
        }

        // =====================================================================
        // The material fix: a URP Lit copy of a built-in Standard material
        // =====================================================================

        /// <summary>
        /// A URP Lit copy of <paramref name="source"/> (its textures, colour, shine, normal map, glow, see-through-ness),
        /// saved under SourceFiles/Materials/Items/Junk/URP. A material that's already URP is used as it is (or tinted).
        /// </summary>
        public static Material Urp(Material source, Color? tint)
        {
            bool isUrp = source.shader != null && (source.shader.name.StartsWith("Universal Render Pipeline") ||
                                                   source.shader.name.StartsWith("Shader Graphs/"));
            if (source.shader != null && source.shader.name.StartsWith("Shader Graphs/") && tint == null) return source;
            if (isUrp && tint == null) return source;
            EnsureFolder(Converted);
            string path = $"{Converted}/{source.name}{(tint != null ? "_Tinted" : "")}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            if (isUrp) m.CopyPropertiesFromMaterial(source);
            else CopyStandard(source, m);
            if (tint != null) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint.Value);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Turns an old built-in Standard material's settings into URP Lit ones on <paramref name="m"/>: colour, shine (metallic
        /// or specular), bumps, creases, glow, and see-through modes.
        /// </summary>
        private static void CopyStandard(Material s, Material m)
        {
            Texture Tex(string n) => s.HasProperty(n) ? s.GetTexture(n) : null;
            float Num(string n, float fallback) => s.HasProperty(n) ? s.GetFloat(n) : fallback;
            m.shaderKeywords = new string[0];

            // colour and texture
            m.SetTexture("_BaseMap", Tex("_MainTex"));
            m.SetTextureScale("_BaseMap", s.HasProperty("_MainTex") ? s.GetTextureScale("_MainTex") : Vector2.one);
            m.SetColor("_BaseColor", s.HasProperty("_Color") ? s.GetColor("_Color") : Color.white);

            // shine: the metallic workflow, or the specular one
            bool specular = s.shader != null && s.shader.name.Contains("Specular");
            m.SetFloat("_WorkflowMode", specular ? 0f : 1f);
            Texture gloss = specular ? Tex("_SpecGlossMap") : Tex("_MetallicGlossMap");
            if (specular)
            {
                m.EnableKeyword("_SPECULAR_SETUP");
                m.SetTexture("_SpecGlossMap", gloss);
                if (s.HasProperty("_SpecColor")) m.SetColor("_SpecColor", s.GetColor("_SpecColor"));
            }
            else
            {
                m.SetTexture("_MetallicGlossMap", gloss);
                m.SetFloat("_Metallic", Num("_Metallic", 0f));
            }
            if (gloss != null) m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", gloss != null ? Num("_GlossMapScale", 1f) : Num("_Glossiness", 0.5f));

            // bumps, shadowed creases, glow
            if (Tex("_BumpMap") is Texture bump)
            {
                m.SetTexture("_BumpMap", bump);
                m.SetFloat("_BumpScale", Num("_BumpScale", 1f));
                m.EnableKeyword("_NORMALMAP");
            }
            if (Tex("_OcclusionMap") is Texture ao)
            {
                m.SetTexture("_OcclusionMap", ao);
                m.SetFloat("_OcclusionStrength", Num("_OcclusionStrength", 1f));
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            if (s.IsKeywordEnabled("_EMISSION"))
            {
                m.SetTexture("_EmissionMap", Tex("_EmissionMap"));
                m.SetColor("_EmissionColor", s.HasProperty("_EmissionColor") ? s.GetColor("_EmissionColor") : Color.black);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }

            // see-through: the Standard shader's Cutout (1), Fade (2) and Transparent (3) modes
            int mode = Mathf.RoundToInt(Num("_Mode", 0f));
            m.SetFloat("_AlphaClip", mode == 1 ? 1f : 0f);
            if (mode == 1)
            {
                m.SetFloat("_Cutoff", Num("_Cutoff", 0.5f));
                m.EnableKeyword("_ALPHATEST_ON");
            }
            bool clear = mode >= 2;
            m.SetFloat("_Surface", clear ? 1f : 0f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", clear ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
            m.SetFloat("_DstBlend", clear ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
            m.SetFloat("_ZWrite", clear ? 0f : 1f);
            m.SetOverrideTag("RenderType", clear ? "Transparent" : "Opaque");
            m.renderQueue = clear ? (int)RenderQueue.Transparent : mode == 1 ? (int)RenderQueue.AlphaTest : -1;
            if (clear) m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster", !clear);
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
