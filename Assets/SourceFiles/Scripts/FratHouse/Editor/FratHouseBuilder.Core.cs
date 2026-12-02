using System.Collections.Generic;
using System.Linq;
using Mirror;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.FratHouse.EditorTools
{
    /// <summary>
    /// Building blocks for FratHouseBuilder: materials, boxes, walls with doors/windows, floors with holes,
    /// stairs, railings, lights, signs and the frat letters. Everything is placed in the house's local space
    /// (x = 0..20 left to right, z = 0..18 front to back, ground floor at y = 0).
    /// </summary>
    public static partial class FratHouseBuilder
    {
        private const string MaterialsFolder = "Assets/SourceFiles/Materials/FratHouse";
        private const string MeshFolder = "Assets/SourceFiles/Models/FratHouse";

        private static Dictionary<string, Material> _mats;

        // ---------------- materials ----------------

        /// <summary>Makes (or updates) every material the house uses, so the other builders can ask for them by name.</summary>
        private static void CreateMaterials()
        {
            EnsureFolder(MaterialsFolder);
            _mats = new Dictionary<string, Material>();
            Mat("Siding", new Color(0.50f, 0.53f, 0.57f), 0.15f);
            Mat("Trim", new Color(0.80f, 0.78f, 0.72f), 0.2f);
            Mat("Roof", new Color(0.13f, 0.12f, 0.12f), 0.1f);
            Mat("Brick", new Color(0.33f, 0.17f, 0.14f), 0.05f);
            Mat("WallPaint", new Color(0.58f, 0.52f, 0.42f), 0.1f);
            Mat("WallUp", new Color(0.40f, 0.43f, 0.48f), 0.1f);
            Mat("WoodFloor", new Color(0.30f, 0.20f, 0.12f), 0.35f);
            Mat("Carpet", new Color(0.28f, 0.08f, 0.08f), 0f);
            Mat("Tile", new Color(0.66f, 0.66f, 0.62f), 0.5f);
            Mat("Concrete", new Color(0.29f, 0.29f, 0.29f), 0.05f);
            Mat("Ceiling", new Color(0.56f, 0.54f, 0.49f), 0.05f);
            Mat("Grass", new Color(0.11f, 0.15f, 0.08f), 0f);
            Mat("Dirt", new Color(0.20f, 0.15f, 0.10f), 0f);
            Mat("Wood", new Color(0.40f, 0.27f, 0.16f), 0.25f);
            Mat("DarkWood", new Color(0.20f, 0.12f, 0.07f), 0.3f);
            Mat("Fabric", new Color(0.20f, 0.22f, 0.28f), 0f);
            Mat("FabricRed", new Color(0.42f, 0.10f, 0.10f), 0f);
            Mat("Mattress", new Color(0.72f, 0.70f, 0.63f), 0f);
            Mat("Metal", new Color(0.55f, 0.56f, 0.58f), 0.7f, 0.8f);
            Mat("Black", new Color(0.04f, 0.04f, 0.04f), 0.4f);
            Mat("Porcelain", new Color(0.88f, 0.88f, 0.86f), 0.8f);
            Mat("Cardboard", new Color(0.53f, 0.40f, 0.25f), 0.05f);
            Mat("RedCup", new Color(0.80f, 0.08f, 0.08f), 0.6f);
            Mat("Felt", new Color(0.13f, 0.36f, 0.18f), 0.2f);
            Mat("Gold", new Color(0.85f, 0.65f, 0.20f), 0.6f, 0.5f, 0.35f);
            Mat("Maroon", new Color(0.40f, 0.05f, 0.08f), 0.3f);
            Mat("Screen", new Color(0.30f, 0.45f, 0.70f), 0.9f, 0f, 1.2f);
            Mat("Bulb", new Color(1.00f, 0.85f, 0.60f), 0.5f, 0f, 3f);
            Mat("Lampshade", new Color(0.95f, 0.82f, 0.62f), 0.1f, 0f, 0.9f);
            Mat("SignBoard", new Color(0.12f, 0.10f, 0.08f), 0.2f);
            Mat("Paper", new Color(0.84f, 0.80f, 0.68f), 0.05f);
            Mat("Plank", new Color(0.35f, 0.25f, 0.15f), 0.1f);
            Mat("Bark", new Color(0.11f, 0.09f, 0.07f), 0f);
            Mat("Speaker", new Color(0.08f, 0.08f, 0.09f), 0.2f);
            // party lights: "LED" is recolored at runtime by PartyLight, the rest are fixed string-light colors
            Mat("LED", new Color(1f, 1f, 1f), 0.5f, 0f, 3f);
            Mat("LED_Red", new Color(1f, 0.12f, 0.15f), 0.5f, 0f, 4f);
            Mat("LED_Green", new Color(0.15f, 1f, 0.3f), 0.5f, 0f, 4f);
            Mat("LED_Blue", new Color(0.2f, 0.35f, 1f), 0.5f, 0f, 4f);
            Mat("LED_Yellow", new Color(1f, 0.8f, 0.15f), 0.5f, 0f, 4f);
            Mat("LED_Pink", new Color(1f, 0.25f, 0.75f), 0.5f, 0f, 4f);
            Mat("Blacklight", new Color(0.45f, 0.15f, 1f), 0.5f, 0f, 4f);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Loads or creates one material asset, sets its colour, shine and glow, and remembers it under <paramref name="name"/>.</summary>
        private static void Mat(string name, Color color, float smoothness, float metallic = 0f, float emission = 0f)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else m.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            _mats[name] = m;
        }

        // ---------------- primitives ----------------

        private static Transform Group(Transform parent, string name, Vector3 pos, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go.transform;
        }

        /// <summary>A cube centred at <paramref name="center"/> with one of the house materials; its collider is removed if <paramref name="collider"/> is false.</summary>
        private static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, string mat,
            bool collider = true, Quaternion? rotation = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = _mats[mat];
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Cylinder standing on <paramref name="bottom"/>.</summary>
        private static GameObject Cyl(Transform parent, string name, Vector3 bottom, float radius, float height, string mat, bool collider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = bottom + Vector3.up * height * 0.5f;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = _mats[mat];
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>A sphere centred at <paramref name="center"/>; no collider unless asked for.</summary>
        private static GameObject Ball(Transform parent, string name, Vector3 center, float diameter, string mat, bool collider = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = Vector3.one * diameter;
            go.GetComponent<Renderer>().sharedMaterial = _mats[mat];
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>An invisible wall (railings, fences, the crouch beam's gap stays open).</summary>
        private static void Blocker(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.AddComponent<BoxCollider>().size = size;
        }

        // ---------------- walls ----------------

        private struct Gap
        {
            public float a, b, bottom, top;
            public bool boarded;
            public Gap(float a, float b, float bottom, float top, bool boarded = false)
            { this.a = a; this.b = b; this.bottom = bottom; this.top = top; this.boarded = boarded; }
        }

        private const float DoorHeight = 2.2f;

        private static Gap Door(float from, float width, float height = DoorHeight) => new Gap(from, from + width, 0f, height);
        private static Gap Arch(float from, float to, float height = 2.6f) => new Gap(from, to, 0f, height);
        private static Gap Window(float from, float width, float sill = 0.9f, float top = 2.1f, bool boarded = true) =>
            new Gap(from, from + width, sill, top, boarded);

        /// <summary>Wall running along X at z, from x0 to x1. outside = -1/+1 for an exterior wall's outside side (0 = interior).</summary>
        private static void WallX(Transform p, string name, float z, float x0, float x1, float y, float h, float t,
            string inner, string outer, int outside, params Gap[] gaps) => BuildWall(p, name, true, z, x0, x1, y, h, t, inner, outer, outside, gaps);

        /// <summary>Wall running along Z at x, from z0 to z1.</summary>
        private static void WallZ(Transform p, string name, float x, float z0, float z1, float y, float h, float t,
            string inner, string outer, int outside, params Gap[] gaps) => BuildWall(p, name, false, x, z0, z1, y, h, t, inner, outer, outside, gaps);

        /// <summary>
        /// Builds a wall for <see cref="WallX"/> / <see cref="WallZ"/> out of boxes around the gaps (doors, windows), in pieces of
        /// at most a few metres for lighting. Windows get invisible glass and boards if asked; exterior walls get a separate outside skin.
        /// </summary>
        private static void BuildWall(Transform p, string name, bool alongX, float at, float s0, float s1, float y, float h, float t,
            string inner, string outer, int outside, Gap[] gaps)
        {
            Transform wall = Group(p, name, Vector3.zero);
            float cur = s0;
            foreach (Gap g in gaps.OrderBy(g => g.a))
            {
                if (g.a > cur) Segment(cur, g.a, 0f, h);
                if (g.bottom > 0f) Segment(g.a, g.b, 0f, g.bottom);
                if (g.top < h) Segment(g.a, g.b, g.top, h);
                if (g.boarded) Boards(g);
                if (g.bottom > 0f) Glass(g); // windows: you can see out but not climb out
                cur = Mathf.Max(cur, g.b);
            }
            if (cur < s1) Segment(cur, s1, 0f, h);

            void Segment(float a, float b, float lo, float hi)
            {
                float len = b - a, ht = hi - lo;
                if (len < 0.001f || ht < 0.001f) return;
                if (len > MaxTile * 1.5f)
                {
                    // long walls in pieces too, for the same lighting reason
                    int n = Mathf.CeilToInt(len / MaxTile);
                    for (int i = 0; i < n; i++) Segment(a + len * i / n, a + len * (i + 1) / n, lo, hi);
                    return;
                }
                float mid = (a + b) * 0.5f, cy = y + (lo + hi) * 0.5f;
                if (outside == 0)
                {
                    Box(wall, "Wall", Pos(mid, cy, 0f), Size(len, ht, t), inner);
                    return;
                }
                // exterior: paint on the inside, siding (or concrete) on the outside
                float tin = t * 0.6f, tout = t - tin;
                Box(wall, "Wall", Pos(mid, cy, -outside * (t * 0.5f - tin * 0.5f)), Size(len, ht, tin), inner);
                Box(wall, "Wall (outside)", Pos(mid, cy, outside * (t * 0.5f - tout * 0.5f)), Size(len, ht, tout), outer);
            }

            void Glass(Gap g)
            {
                float mid = (g.a + g.b) * 0.5f, cy = y + (g.bottom + g.top) * 0.5f;
                Blocker(wall, "Window glass (invisible)", Pos(mid, cy, 0f), Size(g.b - g.a, g.top - g.bottom, 0.05f));
            }

            void Boards(Gap g)
            {
                // a few planks nailed across the window
                float w = g.b - g.a, mid = (g.a + g.b) * 0.5f;
                int n = 3;
                for (int i = 0; i < n; i++)
                {
                    float hy = y + Mathf.Lerp(g.bottom + 0.2f, g.top - 0.2f, i / (float)(n - 1));
                    float tilt = (i % 2 == 0 ? 7f : -9f) + i * 2f;
                    Quaternion r = alongX ? Quaternion.Euler(0f, 0f, tilt) : Quaternion.Euler(tilt, 0f, 0f);
                    Box(wall, "Board", Pos(mid, hy, 0f), Size(w + 0.25f, 0.14f, 0.04f), "Plank", true, r);
                }
            }

            Vector3 Pos(float along, float cy, float across) => alongX ? new Vector3(along, cy, at + across) : new Vector3(at + across, cy, along);
            Vector3 Size(float len, float ht, float thick) => alongX ? new Vector3(len, ht, thick) : new Vector3(thick, ht, len);
        }

        // ---------------- floors ----------------

        /// <summary>A floor/ceiling slab over the rectangle, with rectangular holes cut out (for stairs).</summary>
        private static void Slab(Transform p, string name, float x0, float z0, float x1, float z1, float topY, float thick,
            string mat, bool collider, params Rect[] holes)
        {
            var pieces = new List<Rect> { Rect.MinMaxRect(x0, z0, x1, z1) };
            foreach (Rect hole in holes)
            {
                var next = new List<Rect>();
                foreach (Rect r in pieces) Subtract(r, hole, next);
                pieces = next;
            }
            Transform g = Group(p, name, Vector3.zero);
            foreach (Rect r in pieces)
            {
                if (r.width < 0.001f || r.height < 0.001f) continue;
                // split big pieces into tiles: URP lights each object with only its few nearest lights,
                // so one house-sized floor would only be lit by 4 lamps in total
                int nx = Mathf.CeilToInt(r.width / MaxTile), nz = Mathf.CeilToInt(r.height / MaxTile);
                float tw = r.width / nx, td = r.height / nz;
                for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    Vector2 c = new Vector2(r.xMin + (ix + 0.5f) * tw, r.yMin + (iz + 0.5f) * td);
                    Box(g, name, new Vector3(c.x, topY - thick * 0.5f, c.y), new Vector3(tw, thick, td), mat, collider);
                }
            }
        }

        private const float MaxTile = 3.5f;

        /// <summary>Adds to <paramref name="result"/> the rectangles that cover <paramref name="r"/> minus the hole <paramref name="h"/> (just r if they don't overlap).</summary>
        private static void Subtract(Rect r, Rect h, List<Rect> result)
        {
            if (h.xMax <= r.xMin || h.xMin >= r.xMax || h.yMax <= r.yMin || h.yMin >= r.yMax) { result.Add(r); return; }
            if (h.yMin > r.yMin) result.Add(Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, h.yMin));
            if (h.yMax < r.yMax) result.Add(Rect.MinMaxRect(r.xMin, h.yMax, r.xMax, r.yMax));
            float zLo = Mathf.Max(r.yMin, h.yMin), zHi = Mathf.Min(r.yMax, h.yMax);
            if (h.xMin > r.xMin) result.Add(Rect.MinMaxRect(r.xMin, zLo, h.xMin, zHi));
            if (h.xMax < r.xMax) result.Add(Rect.MinMaxRect(h.xMax, zLo, r.xMax, zHi));
        }

        /// <summary>Thin finish (tile, carpet) laid on top of a floor, no collider.</summary>
        private static void Finish(Transform p, string name, float x0, float z0, float x1, float z1, float floorY, string mat, params Rect[] holes) =>
            Slab(p, name, x0, z0, x1, z1, floorY + 0.012f, 0.01f, mat, false, holes);

        // ---------------- stairs + railings ----------------

        /// <summary>Solid steps from baseY, climbing toward +z starting at zStart.</summary>
        private static void Stairs(Transform p, string name, float x0, float x1, float zStart, float baseY, int steps, float rise, float tread, string mat)
        {
            Transform g = Group(p, name, Vector3.zero);
            for (int i = 0; i < steps; i++)
            {
                float z0 = zStart + i * tread, z1 = z0 + tread, top = baseY + (i + 1) * rise;
                Box(g, $"Step {i + 1}", new Vector3((x0 + x1) * 0.5f, (baseY + top) * 0.5f, (z0 + z1) * 0.5f),
                    new Vector3(x1 - x0, top - baseY, tread), mat);
            }
        }

        /// <summary>Railing between two points on the same floor (straight along x or z): posts + rail, one invisible collider.</summary>
        private static void Railing(Transform p, string name, Vector3 a, Vector3 b, float height = 1f)
        {
            Transform g = Group(p, name, Vector3.zero);
            Vector3 d = b - a;
            float len = d.magnitude;
            bool alongX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
            Vector3 mid = (a + b) * 0.5f;
            Vector3 railSize = alongX ? new Vector3(len, 0.06f, 0.08f) : new Vector3(0.08f, 0.06f, len);
            Box(g, "Rail", mid + Vector3.up * height, railSize, "DarkWood", false);
            int posts = Mathf.Max(2, Mathf.RoundToInt(len / 0.35f) + 1);
            for (int i = 0; i < posts; i++)
                Box(g, "Post", Vector3.Lerp(a, b, i / (float)(posts - 1)) + Vector3.up * height * 0.5f, new Vector3(0.04f, height, 0.04f), "DarkWood", false);
            Blocker(g, "Railing collider", mid + Vector3.up * height * 0.55f, alongX ? new Vector3(len, height * 1.1f, 0.1f) : new Vector3(0.1f, height * 1.1f, len));
        }

        // ---------------- lights ----------------

        private static readonly Color Warm = new Color(1f, 0.78f, 0.52f);

        /// <summary>Scales every house lamp (not the basement's). Raise it if the house feels too dark.</summary>
        private const float HouseBrightness = 1.6f;
        private const float HouseRangeBoost = 1.5f;

        /// <summary>
        /// A realtime point light (made brighter and wider by the house boost unless <paramref name="boost"/> is false),
        /// optionally flickering, with a hanging bulb and cord.
        /// </summary>
        private static Light Lamp(Transform p, string name, Vector3 pos, Color color, float intensity, float range,
            bool shadows = false, bool flicker = false, bool bulb = true, bool boost = true)
        {
            if (boost) { intensity *= HouseBrightness; range += HouseRangeBoost; }
            var go = new GameObject(name);
            go.transform.SetParent(p, false);
            go.transform.localPosition = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            if (flicker) go.AddComponent<FlickerLight>();
            if (bulb)
            {
                Ball(go.transform, "Bulb", Vector3.zero, 0.12f, "Bulb");
                Cyl(go.transform, "Cord", new Vector3(0f, 0.05f, 0f), 0.01f, 0.3f, "Black", false);
            }
            return l;
        }

        // ---------------- mirrors ----------------

        /// <summary>
        /// A working mirror hung on a wall: a wooden frame and live glass (PlanarMirror).
        /// <paramref name="pos"/> = the centre on the wall's surface; <paramref name="facing"/> = the way the glass faces.
        /// </summary>
        private static void WallMirror(Transform p, string name, Vector3 pos, Vector3 facing, float width, float height)
        {
            Transform g = Group(p, name, pos);
            g.localRotation = Quaternion.LookRotation(facing);
            Box(g, "Frame", new Vector3(0f, 0f, 0.015f), new Vector3(width + 0.08f, height + 0.08f, 0.03f), "DarkWood", false);

            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Glass";
            glass.transform.SetParent(g, false);
            glass.transform.localPosition = new Vector3(0f, 0f, 0.032f);
            glass.transform.localRotation = Quaternion.LookRotation(Vector3.back); // a quad shows its -Z side: face the room
            glass.transform.localScale = new Vector3(width, height, 1f);
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            Renderer r = glass.GetComponent<Renderer>();
            r.sharedMaterial = MirrorMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glass.AddComponent<PlanarMirror>();
        }

        /// <summary>The mirror glass material, made the first time; uses plain URP Unlit (with a warning) if the mirror shader isn't imported yet.</summary>
        private static Material MirrorMaterial()
        {
            string path = $"{MaterialsFolder}/Mirror.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            Shader shader = Shader.Find("DonkaPhiPisa/PlanarMirror");
            if (shader == null)
            {
                Debug.LogWarning("[FratHouse] Mirror shader not found yet (let Unity finish importing, then Rebuild).");
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ---------------- signs ----------------

        /// <summary>A dark board with text, facing <paramref name="facing"/> (the direction the reader stands in).</summary>
        private static void Sign(Transform p, string name, Vector3 pos, Vector3 facing, float w, float h, string text)
        {
            var g = new GameObject(name).transform;
            g.SetParent(p, false);
            g.localPosition = pos;
            g.localRotation = Quaternion.LookRotation(-facing);
            Box(g, "Board", new Vector3(0f, 0f, 0.025f), new Vector3(w, h, 0.03f), "SignBoard", false);

            var tGo = new GameObject("Text");
            tGo.transform.SetParent(g, false);
            tGo.transform.localPosition = new Vector3(0f, 0f, -0.004f);
            TextMeshPro tmp = tGo.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.rectTransform.sizeDelta = new Vector2(w * 0.88f, h * 0.82f);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.3f;
            tmp.fontSizeMax = 3f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.92f, 0.88f, 0.76f);
        }

        // ---------------- the frat's letters ----------------

        /// <summary>
        /// Donka Phi Pisa: a Delta with donkey ears, a real Phi, and Pi as a leaning two-tier tower.
        /// Built facing the reader at -Z of the group (rotate the group to face into a room).
        /// </summary>
        private static Transform Letters(Transform p, string name, Vector3 pos, Vector3 facing, float scale, string mat)
        {
            var g = new GameObject(name).transform;
            g.SetParent(p, false);
            g.localPosition = pos;
            g.localRotation = Quaternion.LookRotation(-facing);
            g.localScale = Vector3.one * scale;
            const float th = 0.11f;

            Transform delta = Group(g, "Delta (donkey ears)", new Vector3(-1.25f, 0f, 0f));
            Bar(delta, new Vector2(-0.5f, 0f), new Vector2(0.5f, 0f), th, mat);
            Bar(delta, new Vector2(-0.5f, 0f), new Vector2(0f, 0.95f), th, mat);
            Bar(delta, new Vector2(0.5f, 0f), new Vector2(0f, 0.95f), th, mat);
            Bar(delta, new Vector2(-0.06f, 0.9f), new Vector2(-0.3f, 1.4f), th * 1.3f, mat);
            Bar(delta, new Vector2(0.06f, 0.9f), new Vector2(0.3f, 1.4f), th * 1.3f, mat);

            Transform phi = Group(g, "Phi", Vector3.zero);
            Vector2 c = new Vector2(0f, 0.55f);
            const int seg = 16;
            for (int k = 0; k < seg; k++)
            {
                float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
                Bar(phi, c + 0.34f * new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)), c + 0.34f * new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)), th * 0.9f, mat);
            }
            Bar(phi, new Vector2(0f, 0f), new Vector2(0f, 1.12f), th, mat);

            Transform pi = Group(g, "Pi (leaning tower)", new Vector3(1.25f, 0f, 0f));
            pi.localRotation = Quaternion.Euler(0f, 0f, -9f);
            Bar(pi, new Vector2(-0.32f, 0f), new Vector2(-0.32f, 0.72f), th, mat);
            Bar(pi, new Vector2(0.32f, 0f), new Vector2(0.32f, 0.72f), th, mat);
            Bar(pi, new Vector2(-0.5f, 0.77f), new Vector2(0.5f, 0.77f), th, mat);
            Bar(pi, new Vector2(-0.2f, 0.82f), new Vector2(-0.2f, 1.12f), th * 0.85f, mat);
            Bar(pi, new Vector2(0.2f, 0.82f), new Vector2(0.2f, 1.12f), th * 0.85f, mat);
            Bar(pi, new Vector2(-0.34f, 1.16f), new Vector2(0.34f, 1.16f), th * 0.85f, mat);
            return g;
        }

        private static void Bar(Transform p, Vector2 a, Vector2 b, float thick, string mat)
        {
            Vector2 d = b - a;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Box(p, "Stroke", new Vector3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, 0f), new Vector3(d.magnitude + thick * 0.6f, thick, 0.08f),
                mat, false, Quaternion.Euler(0f, 0f, angle));
        }

        // ---------------- misc ----------------

        /// <summary>Triangular gable end, saved as a mesh asset so the scene keeps it.</summary>
        private static Mesh GableMesh(float depth, float rise, float thick)
        {
            EnsureFolder(MeshFolder);
            string path = MeshFolder + "/GableEnd.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh { name = "GableEnd" };
            mesh.Clear();

            float h = thick * 0.5f;
            Vector3[] tri = { new Vector3(0f, 0f, 0f), new Vector3(0f, rise, depth * 0.5f), new Vector3(0f, 0f, depth) };
            var v = new List<Vector3>();
            var t = new List<int>();
            void Face(Vector3 a, Vector3 b, Vector3 c2) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c2); t.Add(i); t.Add(i + 1); t.Add(i + 2); }
            Vector3 L = new Vector3(-h, 0f, 0f), R = new Vector3(h, 0f, 0f);
            Face(tri[0] + L, tri[1] + L, tri[2] + L);
            Face(tri[2] + R, tri[1] + R, tri[0] + R);
            for (int k = 0; k < 3; k++)
            {
                Vector3 a = tri[k], b = tri[(k + 1) % 3];
                Face(a + L, a + R, b + R);
                Face(a + L, b + R, b + L);
            }
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        /// <summary>Marks the level geometry static (faster rendering), skipping anything networked or lit.</summary>
        private static void MarkStatic(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.GetComponentInParent<NetworkIdentity>() != null) continue;
                if (t.GetComponentInParent<Light>() != null) continue;
                if (t.GetComponentInParent<TutorialGate>() != null) continue; // it swings open, so it can't be static
                if (t.GetComponentInParent<PartyLight>() != null) continue;  // spins, sweeps or gets recolored
                if (t.GetComponentInParent<PlanarMirror>() != null) continue; // renders a live reflection
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }
        }
    }
}
