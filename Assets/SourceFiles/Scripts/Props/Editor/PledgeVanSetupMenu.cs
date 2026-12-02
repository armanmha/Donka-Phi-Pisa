using System;
using System.Collections.Generic;
using System.IO;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace DonkaPhiPisa.Props.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Props > Build Pledge Van
    ///
    /// Builds the brothers' Pledge Van in code (no model files), saved to Resources/Props/Pledge Van.prefab.
    /// An old full-size 15-passenger van (about 5.7 m long, 2.3 m wide, modelled on an '80s-'90s Chevy G-series).
    /// The body is one smooth lofted shell: a flat roof, a raked windshield, a long nearly flat hood, rounded roof edges, sides that lean in above the belt line, body creases, and real wheel
    /// arches. Off-white paint that's chipped and rusting, mud thrown up the sides, a faded maroon and gold stripe,
    /// black rub molding, dark tinted passenger windows, the frat's letters (Donka Phi Pisa) spray-painted on the left side and on the sliding door.
    /// Chrome bumpers, rectangular headlights, a chrome grille, steel wheels with lug nuts, roof rails, big van mirrors,
    /// tall tail lights, an exhaust and a frame underneath. The cab can be seen into through the windshield and front
    /// side glass: two hooded brothers sit perfectly still in the front seats. It has a raised roof, and behind the
    /// sliding door a real passenger area you step up into: to leave, the whole team gets inside.
    /// Its headlights, tail lights and a dim red dash light only come on when it arrives (PledgeVan).
    /// </summary>
    public static class PledgeVanSetupMenu
    {
        private const string Menu = "Tools/Donka Phi Pisa/Props/";
        private const string PrefabFolder = "Assets/SourceFiles/Resources/Props";
        private const string PrefabPath = PrefabFolder + "/Pledge Van.prefab";
        private const string Folder = "Assets/Prefabs/Props/PledgeVan";
        private const string MeshFolder = Folder + "/Meshes";
        private const string TextureFolder = Folder + "/Textures";
        private const string MaterialFolder = Folder + "/Materials";

        // the van, in its own space: +Z is the front, +X the right (sliding door) side, y = 0 the ground
        private const float HalfW = 1.0f, Bottom = 0.40f, Roof = 2.28f, Rear = -2.95f, Nose = 2.72f, CabBack = 0.55f, Belt = 1.36f;
        private const float WheelY = 0.38f, ArchR = 0.47f, FrontAxle = 1.92f, RearAxle = -1.85f, WheelX = 0.86f;
        private const float ShieldTopZ = 1.42f, ShieldTopY = 2.12f, ShieldBotZ = 1.97f, ShieldBotY = 1.42f; // a short, wide windshield
        private const float HoodFrontY = 1.18f; // short hood that slopes down to the grille // the hood runs nearly flat out to the grille (about a metre of hood, like a real van)
        private const float DoorZ0 = -1.16f, DoorZ1 = -0.04f, DoorY0 = 0.41f, DoorY1 = 2.17f;
        private const float FloorY = 0.30f, WindowCap = 2.10f; // passenger floor; side windows stop here (the raised roof is solid above)
        // the back doors open on the brothers' shop (the Pledge Commissary): a doorway in the back, shelves behind it,
        // and a wall between the shop and the seats
        private const float BackX = 0.74f, BackY0 = 0.62f, BackY1 = 2.06f; // the doorway: half width, bottom, top
        private const float ShopWallZ = Rear + 0.70f;                       // the wall between the shop and the seats
        private const float CounterY = 0.95f;                                // the top of the counter the goods sit on
        private const float TexMetres = 3f; // the paint texture covers 3 x 3 m; on the sides v = height above the ground / 3 m

        /// <summary>
        /// The whole van is built at 2 m wide and then stretched sideways by this much (on the prefab's root), so it reads as
        /// a wide, squat van rather than a narrow, tall bus. 1.15 = 2.3 m wide. Everything (wheels, cab, colliders, the
        /// team's "get in" zone) stretches with it.
        /// </summary>
        private const float Widen = 1.15f;

        // body shell submeshes
        private const int SubPaint = 0, SubCabGlass = 1, SubDarkGlass = 2, SubTrim = 3, SubDoorway = 4;
        private const int TagBottom = 0, TagSide = 1, TagCorner = 2, TagRoof = 3;

        // passenger windows along each side (z from, z to)
        private static readonly float[] LeftWindows = { -2.78f, -1.88f, -1.78f, -0.88f, -0.78f, 0.30f }; // three big windows, like the real van
        private static readonly float[] RightWindows = { -2.78f, -1.98f, -1.88f, -1.26f, 0.06f, 0.30f };
        private const float CabDoorGlassZ0 = 0.42f, CabDoorGlassZ1 = 1.27f; // the front doors' windows (straight edges, behind the pillar)

        private struct Mats
        {
            public Material Paint, Stripe, Stripe2, CabGlass, DarkGlass, Chrome, Rubber, Trim, Underbody, Interior, Seat, Robe,
                SteelRim, Plate, Amber, LensOff, LensOn, TailOff, TailOn, Spray, MirrorGlass;
        }

        private static readonly HashSet<string> UsedMeshNames = new HashSet<string>();

        /// <summary>The menu item: makes the materials, builds every part of the van and its colliders, widens it and saves the prefab.
        /// Returns it (null in Play mode).</summary>
        [MenuItem(Menu + "Build Pledge Van", priority = 1)]
        public static GameObject Build()
        {
            if (Application.isPlaying) { Debug.LogWarning("[Van] Leave Play mode first."); return null; }
            // start the meshes clean, so nothing left over from an older version of the van hangs around
            if (AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.DeleteAsset(MeshFolder);
            foreach (string f in new[] { PrefabFolder, MeshFolder, TextureFolder, MaterialFolder }) EnsureFolder(f);
            UsedMeshNames.Clear();
            try
            {
                EditorUtility.DisplayProgressBar("Pledge Van", "Rusting the paint...", 0.2f);
                Mats m = MakeMaterials();
                EditorUtility.DisplayProgressBar("Pledge Van", "Building the van...", 0.6f);
                var root = new GameObject("Pledge Van");
                try
                {
                    root.AddComponent<NetworkIdentity>();
                    PledgeVan van = root.AddComponent<PledgeVan>();
                    var onWhenArrived = new List<GameObject>();
                    BuildBody(root.transform, m);
                    van.slidingDoor = BuildSlidingDoor(root.transform, m);
                    BuildFront(root.transform, m, onWhenArrived);
                    BuildRear(root.transform, m, onWhenArrived, out van.backDoorLeft, out van.backDoorRight);
                    BuildWheels(root.transform, m);
                    BuildUnderside(root.transform, m);
                    BuildCab(root.transform, m, onWhenArrived);
                    BuildPassengerArea(root.transform, m, onWhenArrived);
                    BuildShop(root.transform, m, onWhenArrived);
                    van.zoneCentre = ZoneCentre;
                    van.zoneSize = ZoneSize;
                    van.onWhenArrived = onWhenArrived.ToArray();
                    BuildColliders(root.transform);

                    DonkaPhiPisa.Objectives.OldPaddle.ObjectiveTestMarker marker = root.AddComponent<DonkaPhiPisa.Objectives.OldPaddle.ObjectiveTestMarker>();
                    marker.label = "Pledge Van";
                    marker.color = new Color(0.95f, 0.85f, 0.4f);
                    marker.height = 2.7f;

                    root.transform.localScale = new Vector3(Widen, 1f, 1f); // wider and squatter: a van, not a bus

                    GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[Van] Pledge Van built at {PrefabPath}.");
                    return prefab;
                }
                finally { Object.DestroyImmediate(root); }
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        // =====================================================================
        // The body's shape
        // =====================================================================

        private static float Sq(float v) => v * v;

        /// <summary>Roof line along the van: flat roof, rounded into a raked windshield, a short sloping hood.</summary>
        private static float RawTop(float z)
        {
            // flat roof the whole way back, rounding down over a short header into the windshield
            const float header = 0.22f;
            if (z <= ShieldTopZ - header) return Roof;
            if (z <= ShieldTopZ)
            {
                float t = (z - (ShieldTopZ - header)) / header;
                return Mathf.Lerp(Roof, ShieldTopY, t * t);
            }
            // the windshield, raked back
            if (z <= ShieldBotZ) return Mathf.Lerp(ShieldTopY, ShieldBotY, (z - ShieldTopZ) / (ShieldBotZ - ShieldTopZ));
            // a long hood, sloping gently down to the grille, then rounded over the nose
            if (z <= Nose - NoseRound) return Mathf.Lerp(ShieldBotY, HoodFrontY, (z - ShieldBotZ) / (Nose - NoseRound - ShieldBotZ));
            return Mathf.Lerp(HoodFrontY, HoodFrontY - 0.10f, (z - (Nose - NoseRound)) / NoseRound);
        }

        private const float NoseRound = 0.09f; // a squarer, blunter nose (it used to come to a point)

        private static float TopAt(float z)
        {
            float s = 0f;
            for (int i = -4; i <= 4; i++) s += RawTop(z + i * 0.018f);
            return s / 9f;
        }

        /// <summary>The bottom edge of the body, cut up into arches over the wheels.</summary>
        private static float BottomAt(float z)
        {
            float b = Bottom;
            foreach (float axle in new[] { FrontAxle, RearAxle })
            {
                float d = Mathf.Abs(z - axle);
                if (d < ArchR) b = Mathf.Max(b, WheelY + Mathf.Sqrt(ArchR * ArchR - d * d));
            }
            return b;
        }

        private static float HalfWidthAt(float z) => z > 2.35f ? HalfW - 0.03f * Sq((z - 2.35f) / (Nose - 2.35f)) : HalfW; // full-width hood

        private static float CornerAt(float z) => Mathf.Lerp(0.12f, 0.08f, Mathf.InverseLerp(ShieldTopZ, ShieldBotZ, z));

        /// <summary>How far out the side is at height y: a crease at the belt line and one lower down; leaning in above the belt.</summary>
        private static float SideX(float y, float hw) =>
            hw + 0.010f * Mathf.Exp(-Sq((y - Belt) / 0.025f)) + 0.007f * Mathf.Exp(-Sq((y - 0.80f) / 0.03f))
               - Mathf.Max(0f, y - Belt - 0.03f) * 0.05f;

        private static float WindshieldZ(float y) => ShieldTopZ + (ShieldTopY - y) * (ShieldBotZ - ShieldTopZ) / (ShieldTopY - ShieldBotY);

        private static float WindowTop(float z) => Mathf.Min(WindowCap, TopAt(z) - CornerAt(z) - 0.035f);

        /// <summary>Rounds off the front and back ends of the shell.</summary>
        private static float EndInset(float z)
        {
            float Round(float d, float r) => d >= r ? 0f : r - Mathf.Sqrt(Mathf.Max(0f, r * r - Sq(r - d)));
            return Mathf.Max(Round(z - Rear, 0.06f), Round(Nose - z, NoseRound));
        }

        private static readonly float[] SideYs =
            { 0.44f, 0.52f, 0.62f, 0.71f, 0.76f, 0.79f, 0.81f, 0.84f, 0.92f, 1.02f, 1.12f, 1.22f, 1.28f, 1.31f, 1.33f, 1.36f, 1.42f, 1.55f, 1.68f, 1.81f, 1.92f, 2.0f, 2.2f, 99f };
        private const int HalfCount = 4 + 2 + 24 + 4 + 4;
        private const int RingCount = HalfCount * 2 - 2;

        /// <summary>One cross-section of the body at z: right half from the bottom centre up to the roof centre, then mirrored.</summary>
        private static void Ring(float z, float extraInset, Vector2[] pts, int[] tags, out float centreY)
        {
            float inset = EndInset(z) + extraInset;
            float b = BottomAt(z) + inset, t = TopAt(z) - inset, hw = HalfWidthAt(z) - inset;
            const float rb = 0.05f;
            float rt = Mathf.Max(0.03f, CornerAt(z) - inset);
            centreY = (b + t) * 0.5f;
            var half = new List<(Vector2 p, int tag)>(HalfCount);
            for (int i = 0; i < 4; i++) half.Add((new Vector2((hw - rb) * i / 3f, b), TagBottom));
            for (int i = 1; i <= 2; i++)
            {
                float a = (-90f + 30f * i) * Mathf.Deg2Rad;
                half.Add((new Vector2(hw - rb + Mathf.Cos(a) * rb, b + rb + Mathf.Sin(a) * rb), TagBottom));
            }
            float lo = b + rb, hi = Mathf.Max(lo + 0.01f, t - rt);
            foreach (float sy in SideYs)
            {
                float y = Mathf.Clamp(sy, lo, hi);
                half.Add((new Vector2(SideX(y, hw), y), TagSide));
            }
            var c = new Vector2(SideX(hi, hw) - rt, hi);
            for (int i = 1; i <= 4; i++)
            {
                float a = 22.5f * i * Mathf.Deg2Rad;
                half.Add((new Vector2(c.x + Mathf.Cos(a) * rt, c.y + Mathf.Sin(a) * rt), i == 4 ? TagRoof : TagCorner));
            }
            for (int i = 1; i <= 4; i++)
            {
                float f = i / 4f;
                float x = c.x * (1f - f);
                half.Add((new Vector2(x, hi + rt + 0.025f * (1f - Sq(1f - f))), TagRoof));
            }
            for (int i = 0; i < HalfCount; i++) { pts[i] = half[i].p; tags[i] = half[i].tag; }
            for (int i = 1; i < HalfCount - 1; i++)
            {
                int src = HalfCount - 1 - i;
                pts[HalfCount - 1 + i] = new Vector2(-half[src].p.x, half[src].p.y);
                tags[HalfCount - 1 + i] = half[src].tag;
            }
        }

        /// <summary>Where along the van (z) the body shell's rings go: every 2 cm, and every 6 mm near the front and back ends.</summary>
        private static List<float> RingZs(float z0, float z1)
        {
            var zs = new List<float>();
            float z = z0;
            while (z < z1 - 1e-4f)
            {
                zs.Add(z);
                float near = Mathf.Min(z - Rear, Nose - z);
                z += near < 0.14f ? 0.006f : 0.02f;
            }
            zs.Add(z1);
            return zs;
        }

        /// <summary>Which material a face of the shell gets: paint, cab glass, dark passenger glass, black rubber, or the doorway.</summary>
        private static int Region(Vector3 p, int tag)
        {
            if (tag == TagBottom) return SubTrim;
            float x = p.x, y = p.y, z = p.z, ax = Mathf.Abs(x);
            if (tag == TagRoof)
            {
                if (z > ShieldTopZ + 0.05f && z < ShieldBotZ - 0.04f && ax < 0.80f) return SubCabGlass; // windshield: one wide rectangle
                if (z > ShieldTopZ + 0.02f && z < ShieldBotZ - 0.01f && ax < 0.835f) return SubTrim;      // its black rubber surround
                return SubPaint;
            }
            if (tag != TagSide) return SubPaint;
            bool right = x > 0f;
            if (right && z > DoorZ0 + 0.01f && z < DoorZ1 - 0.01f && y > DoorY0 && y < DoorY1 - 0.01f) return SubDoorway;
            float top = WindowTop(z);
            int Window(float z0, float z1, int glass)
            {
                const float g = 0.03f;
                if (y > Belt + 0.07f && y < top && z > z0 && z < z1) return glass;
                if (y > Belt + 0.07f - g && y < top + g && z > z0 - g && z < z1 + g) return SubTrim;
                return -1;
            }
            int r = Window(CabDoorGlassZ0, CabDoorGlassZ1, SubCabGlass);
            if (r >= 0) return r;
            float[] wins = right ? RightWindows : LeftWindows;
            for (int i = 0; i < wins.Length; i += 2)
            {
                r = Window(wins[i], wins[i + 1], SubDarkGlass);
                if (r >= 0) return r;
            }
            return SubPaint;
        }

        /// <summary>
        /// The body shell as one lofted mesh. With <paramref name="lining"/> it is instead the inside of the cab:
        /// inset, facing inward, with the cab glass left open.
        /// </summary>
        private static Mesh BodyShell(string name, float z0, float z1, float inset, bool lining)
        {
            List<float> zs = RingZs(z0, z1);
            int n = zs.Count;
            var verts = new List<Vector3>(n * RingCount + 2);
            int subCount = lining ? 1 : 5;
            var subs = new List<int>[subCount];
            for (int s = 0; s < subCount; s++) subs[s] = new List<int>();
            var outer = new Vector2[n][];
            var tags = new int[n][];
            var centres = new float[n];
            for (int k = 0; k < n; k++)
            {
                outer[k] = new Vector2[RingCount];
                tags[k] = new int[RingCount];
                Ring(zs[k], 0f, outer[k], tags[k], out centres[k]);
                var pts = outer[k];
                if (inset > 0f)
                {
                    pts = new Vector2[RingCount];
                    Ring(zs[k], inset, pts, new int[RingCount], out centres[k]);
                }
                foreach (Vector2 p in pts) verts.Add(new Vector3(p.x, p.y, zs[k]));
            }
            for (int k = 0; k < n - 1; k++)
            for (int i = 0; i < RingCount; i++)
            {
                int i2 = (i + 1) % RingCount;
                int a = k * RingCount + i, b = k * RingCount + i2, c = (k + 1) * RingCount + i2, d = (k + 1) * RingCount + i;
                int ta = tags[k][i], tb = tags[k][i2];
                int tag = ta == TagBottom || tb == TagBottom ? TagBottom
                        : ta == TagRoof && tb == TagRoof ? TagRoof
                        : ta == TagSide && tb == TagSide ? TagSide : TagCorner;
                Vector2 mid = (outer[k][i] + outer[k][i2] + outer[k + 1][i] + outer[k + 1][i2]) * 0.25f;
                int region = Region(new Vector3(mid.x, mid.y, (zs[k] + zs[k + 1]) * 0.5f), tag);
                Vector3 centroid = (verts[a] + verts[b] + verts[c] + verts[d]) * 0.25f;
                var outward = new Vector3(centroid.x, centroid.y - (centres[k] + centres[k + 1]) * 0.5f, 0f);
                if (region == SubDoorway) continue; // the open doorway: a real hole you can step through
                if (lining)
                {
                    if (region == SubCabGlass || region == SubDarkGlass) continue; // see out through the windows
                    Quad(subs[0], verts, a, b, c, d, -outward);
                }
                else Quad(subs[region], verts, a, b, c, d, outward);
            }
            if (!lining)
            {
                // flat end caps (the shell is already rounded into them)
                foreach ((int k, float dir) in new[] { (0, -1f), (n - 1, 1f) })
                {
                    // the back has the shop's doorway in it (the back doors close it)
                    if (k == 0 && zs[0] <= Rear + 1e-4f)
                    {
                        CapAroundBackDoorway(subs[SubPaint], verts, 0, centres[0], zs[0]);
                        continue;
                    }
                    int centre = verts.Count;
                    verts.Add(new Vector3(0f, centres[k], zs[k]));
                    for (int i = 0; i < RingCount; i++)
                        Tri(subs[SubPaint], verts, centre, k * RingCount + i, k * RingCount + (i + 1) % RingCount, new Vector3(0f, 0f, dir));
                }
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateNormals();
            Vector3[] normals = mesh.normals;
            var uvs = new List<Vector2>(verts.Count);
            for (int i = 0; i < verts.Count; i++) uvs.Add(PaintUV(verts[i], normals[i]));
            mesh.SetUVs(0, uvs);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>
        /// The back end cap with the shop's doorway left open: a ring of faces from the body's outline in to the doorway's
        /// rectangle (with its corners kept square).
        /// </summary>
        private static void CapAroundBackDoorway(List<int> tris, List<Vector3> verts, int ring, float cy, float z)
        {
            var normal = new Vector3(0f, 0f, -1f);
            var corners = new[] { new Vector3(BackX, BackY1, z), new Vector3(-BackX, BackY1, z), new Vector3(-BackX, BackY0, z), new Vector3(BackX, BackY0, z) };
            // straight out from the middle of the doorway to its edge: 0 right, 1 top, 2 left, 3 bottom
            Vector3 OnDoorway(Vector3 p, out int edge)
            {
                float dx = p.x, dy = p.y - cy, s = float.MaxValue;
                edge = 0;
                if (Mathf.Abs(dx) > 1e-6f) { s = BackX / Mathf.Abs(dx); edge = dx > 0f ? 0 : 2; }
                if (dy > 1e-6f && (BackY1 - cy) / dy < s) { s = (BackY1 - cy) / dy; edge = 1; }
                if (dy < -1e-6f && (cy - BackY0) / -dy < s) { s = (cy - BackY0) / -dy; edge = 3; }
                return new Vector3(dx * s, cy + dy * s, z);
            }
            int start = verts.Count;
            var edges = new int[RingCount];
            for (int i = 0; i < RingCount; i++) verts.Add(OnDoorway(verts[ring + i], out edges[i]));
            for (int i = 0; i < RingCount; i++)
            {
                int i2 = (i + 1) % RingCount;
                int a = ring + i, b = ring + i2, ra = start + i, rb = start + i2;
                int ea = edges[i], eb = edges[i2];
                if (ea == eb || (ea - eb + 4) % 4 == 2) { Quad(tris, verts, a, b, rb, ra, normal); continue; }
                // the outline turns a corner of the doorway between these two: keep the corner square
                int corner = verts.Count;
                verts.Add(corners[eb == (ea + 1) % 4 ? ea : eb]);
                Tri(tris, verts, a, b, corner, normal);
                Tri(tris, verts, a, corner, ra, normal);
                Tri(tris, verts, b, rb, corner, normal);
            }
        }

        /// <summary>Sides: u along the van, v = height / 3 m (so mud and rust sit low). Roof: a clean band of the texture.</summary>
        private static Vector2 PaintUV(Vector3 p, Vector3 n)
        {
            if (Mathf.Abs(n.y) > 0.65f) return new Vector2(p.z / TexMetres, 0.55f + p.x / (TexMetres * 6f));
            float along = Mathf.Abs(n.z) > 0.7f ? p.x : p.z;
            return new Vector2(along / TexMetres, p.y / TexMetres);
        }

        /// <summary>
        /// A piece that follows the van's side (z0..z1 along it, y0..y1 up it), <paramref name="outOff"/> out from the paint.
        /// With <paramref name="inOff"/> >= 0 it's a plate with a back and edges; otherwise a single sheet (stripes, decals).
        /// Built relative to <paramref name="origin"/>.
        /// </summary>
        private static Mesh SidePatch(string name, int side, float z0, float z1, float y0, float y1, float outOff, float inOff,
            Vector3 origin, bool decalUV, Func<float, float, int> region = null, int subCount = 1)
        {
            int nz = Mathf.Max(2, Mathf.CeilToInt((z1 - z0) / 0.05f)), ny = Mathf.Max(2, Mathf.CeilToInt((y1 - y0) / 0.03f));
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var subs = new List<int>[subCount];
            for (int s = 0; s < subCount; s++) subs[s] = new List<int>();
            Vector3 P(float z, float y, float off) => new Vector3(side * (SideX(y, HalfWidthAt(z)) + off), y, z) - origin;
            Vector2 UV(float z, float y) => decalUV
                ? new Vector2(side > 0 ? (z - z0) / (z1 - z0) : (z1 - z) / (z1 - z0), (y - y0) / (y1 - y0))
                : new Vector2(z / TexMetres, y / TexMetres);
            float Z(int i) => Mathf.Lerp(z0, z1, i / (float)nz);
            float Y(int j) => Mathf.Lerp(y0, y1, j / (float)ny);
            int Grid(float off)
            {
                int start = verts.Count;
                for (int j = 0; j <= ny; j++)
                for (int i = 0; i <= nz; i++) { verts.Add(P(Z(i), Y(j), off)); uvs.Add(UV(Z(i), Y(j))); }
                return start;
            }
            int At(int start, int i, int j) => start + j * (nz + 1) + i;
            var outward = new Vector3(side, 0f, 0f);
            int outer = Grid(outOff);
            for (int j = 0; j < ny; j++)
            for (int i = 0; i < nz; i++)
            {
                int s = region == null ? 0 : region((Z(i) + Z(i + 1)) * 0.5f, (Y(j) + Y(j + 1)) * 0.5f);
                Quad(subs[s], verts, At(outer, i, j), At(outer, i + 1, j), At(outer, i + 1, j + 1), At(outer, i, j + 1), outward);
            }
            if (inOff >= 0f)
            {
                int inner = Grid(inOff);
                for (int j = 0; j < ny; j++)
                for (int i = 0; i < nz; i++)
                    Quad(subs[0], verts, At(inner, i, j), At(inner, i + 1, j), At(inner, i + 1, j + 1), At(inner, i, j + 1), -outward);
                void Rim(int i0, int j0, int i1, int j1, Vector3 dir)
                {
                    int a = verts.Count;
                    verts.Add(verts[At(outer, i0, j0)]); verts.Add(verts[At(outer, i1, j1)]);
                    verts.Add(verts[At(inner, i1, j1)]); verts.Add(verts[At(inner, i0, j0)]);
                    Vector2 uv = uvs[At(outer, i0, j0)];
                    for (int q = 0; q < 4; q++) uvs.Add(uv);
                    Quad(subs[0], verts, a, a + 1, a + 2, a + 3, dir);
                }
                for (int i = 0; i < nz; i++) { Rim(i, 0, i + 1, 0, Vector3.down); Rim(i, ny, i + 1, ny, Vector3.up); }
                for (int j = 0; j < ny; j++) { Rim(0, j, 0, j + 1, Vector3.back); Rim(nz, j, nz, j + 1, Vector3.forward); }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        /// <summary>A point on the van's side, <paramref name="off"/> out from the paint.</summary>
        private static Vector3 OnSide(int side, float z, float y, float off) => new Vector3(side * (SideX(y, HalfWidthAt(z)) + off), y, z);

        // =====================================================================
        // Body
        // =====================================================================

        /// <summary>The outside of the body: the shell, stripes, molding, handles, marker lights, mirrors, spray paint, roof rails
        /// and wipers.</summary>
        private static void BuildBody(Transform root, Mats m)
        {
            var body = new GameObject("Body").transform;
            body.SetParent(root, false);
            Part(body, "Shell", BodyShell("Van_BodyShell", Rear, Nose, 0f, false),
                new[] { m.Paint, m.CabGlass, m.DarkGlass, m.Trim, m.Interior }, Vector3.zero);

            int count = 0;
            foreach (int side in new[] { -1, 1 })
            {
                string s = side < 0 ? "L" : "R";
                // faded maroon stripe with a thin gold one under it (not across the doorway: the door has its own)
                var stripeRuns = side < 0
                    ? new[] { (Rear + 0.07f, 1.70f) }
                    : new[] { (Rear + 0.07f, DoorZ0 - 0.012f), (DoorZ1 + 0.012f, 1.70f) };
                foreach ((float a, float b) in stripeRuns)
                {
                    count++;
                    Part(body, "Stripe", SidePatch($"Van_Stripe_{s}{count}", side, a, b, 1.10f, 1.22f, 0.004f, -1f, Vector3.zero, false), m.Stripe, Vector3.zero, shadows: false);
                    Part(body, "StripeGold", SidePatch($"Van_StripeGold_{s}{count}", side, a, b, 1.055f, 1.08f, 0.004f, -1f, Vector3.zero, false), m.Stripe2, Vector3.zero, shadows: false);
                }
                // black rub molding, broken by the wheel arches (and the doorway)
                var moldRuns = side < 0
                    ? new[] { (Rear + 0.08f, RearAxle - ArchR - 0.04f), (RearAxle + ArchR + 0.04f, FrontAxle - ArchR - 0.04f), (FrontAxle + ArchR + 0.04f, Nose - 0.14f) }
                    : new[] { (Rear + 0.08f, RearAxle - ArchR - 0.04f), (RearAxle + ArchR + 0.04f, DoorZ0 - 0.012f), (DoorZ1 + 0.012f, FrontAxle - ArchR - 0.04f), (FrontAxle + ArchR + 0.04f, Nose - 0.14f) };
                foreach ((float a, float b) in moldRuns)
                {
                    count++;
                    Part(body, "Molding", SidePatch($"Van_Molding_{s}{count}", side, a, b, 0.93f, 0.99f, 0.016f, 0.0f, Vector3.zero, false), m.Trim, Vector3.zero);
                }
                // door shut lines on the cab doors
                foreach ((float z, float y0, float y1) in new[] { (1.65f, 0.47f, Belt + 0.05f), (CabDoorGlassZ0 - 0.06f, 0.47f, WindowCap + 0.02f) })
                    Part(body, "Seam", SidePatch($"Van_Seam_{s}{z:0.00}", side, z - 0.004f, z + 0.004f, y0, y1, 0.0048f, -1f, Vector3.zero, false), m.Trim, Vector3.zero, shadows: false);
                // cab door handle
                Part(body, "CabDoorHandle", Box($"Van_CabHandle_{s}", new Vector3(0.025f, 0.035f, 0.15f), 0.01f, new Vector3Int(1, 1, 2), 0f), m.Chrome,
                    OnSide(side, CabDoorGlassZ0 + 0.08f, 1.25f, 0.012f));
                // side marker lights: amber at the front, red at the back
                Part(body, "MarkerFront", SidePatch($"Van_MarkerF_{s}", side, 2.38f, 2.50f, 0.84f, 0.89f, 0.009f, 0f, Vector3.zero, false), m.Amber, Vector3.zero, shadows: false);
                Part(body, "MarkerRear", SidePatch($"Van_MarkerR_{s}", side, -2.86f, -2.74f, 0.84f, 0.89f, 0.009f, 0f, Vector3.zero, false), m.TailOff, Vector3.zero, shadows: false);
                // a chrome van mirror on a short bracket at the front top corner of the cab door
                float mz = WindshieldZ(1.5f) - 0.2f, my = 1.52f;
                Vector3 doorPoint = OnSide(side, mz, my, 0f);
                Part(body, "MirrorBase", Box($"Van_MirrorBase_{s}", new Vector3(0.03f, 0.09f, 0.07f), 0.01f, new Vector3Int(1, 1, 1), 0f), m.Chrome,
                    doorPoint + new Vector3(side * 0.015f, 0f, 0f));
                Part(body, "MirrorArm", Box($"Van_MirrorArm_{s}", new Vector3(0.11f, 0.025f, 0.025f), 0.008f, new Vector3Int(2, 1, 1), 0f), m.Chrome,
                    doorPoint + new Vector3(side * 0.07f, 0f, 0f));
                Vector3 head = doorPoint + new Vector3(side * 0.2f, 0.04f, 0f);
                Part(body, "Mirror", Box($"Van_Mirror_{s}", new Vector3(0.24f, 0.17f, 0.07f), 0.03f, new Vector3Int(2, 2, 1), 0f), m.Chrome, head);
                Part(body, "MirrorGlass", Box($"Van_MirrorGlass_{s}", new Vector3(0.21f, 0.14f, 0.006f), 0.02f, new Vector3Int(2, 2, 1), 0f), m.MirrorGlass,
                    head + new Vector3(0f, 0f, -0.037f), shadows: false);
            }
            // the track the sliding door runs back along
            Part(body, "DoorTrack", SidePatch("Van_DoorTrack", 1, -2.55f, DoorZ0 - 0.02f, 1.36f, 1.39f, 0.012f, 0f, Vector3.zero, false), m.Trim, Vector3.zero);

            // Donka Phi Pisa's letters sprayed along the left side between the rear wheel and the cab door, over the molding (the right one is on the sliding door)
            Part(body, "SprayLeft", SidePatch("Van_SprayLeft", -1, -1.30f, 0.28f, 0.46f, 1.05f, 0.024f, -1f, Vector3.zero, true), m.Spray, Vector3.zero, shadows: false);

            // roof rails with two cross bars, and an antenna
            foreach (int side in new[] { -1, 1 })
            {
                Part(body, "RoofRail", Box($"Van_RoofRail_{(side < 0 ? "L" : "R")}", new Vector3(0.045f, 0.035f, 2.7f), 0.012f, new Vector3Int(1, 1, 12), 0f), m.Trim,
                    new Vector3(side * 0.62f, Roof + 0.075f, -1.1f));
                foreach (float z in new[] { -2.35f, -1.1f, 0.15f })
                    Part(body, "RailFoot", Box("Van_RailFoot", new Vector3(0.06f, 0.07f, 0.1f), 0.015f, new Vector3Int(1, 1, 1), 0f), m.Trim,
                        new Vector3(side * 0.62f, Roof + 0.035f, z));
            }
            foreach (float z in new[] { -2.1f, -0.2f })
                Part(body, "CrossBar", Box("Van_CrossBar", new Vector3(1.3f, 0.025f, 0.05f), 0.01f, new Vector3Int(6, 1, 1), 0f), m.Trim,
                    new Vector3(0f, Roof + 0.105f, z));
            Part(body, "Antenna", Cylinder("Van_Antenna", 0.004f, 0.8f, 6), m.Chrome, new Vector3(-0.85f, TopAt(2.3f) + 0.4f, 2.3f), Quaternion.Euler(-10f, 0f, 0f));

            // wipers and the cowl vent at the base of the windshield
            Part(body, "Cowl", Box("Van_Cowl", new Vector3(1.6f, 0.02f, 0.1f), 0.008f, new Vector3Int(6, 1, 1), 0f), m.Trim,
                new Vector3(0f, TopAt(ShieldBotZ + 0.07f) + 0.02f, ShieldBotZ + 0.07f));
            foreach (int side in new[] { -1, 1 })
                Part(body, "Wiper", Box("Van_Wiper", new Vector3(0.55f, 0.014f, 0.02f), 0.005f, new Vector3Int(3, 1, 1), 0f), m.Trim,
                    new Vector3(side * 0.3f, TopAt(ShieldBotZ - 0.08f) + 0.03f, ShieldBotZ - 0.08f), Quaternion.Euler(52f, 0f, side * 6f)); // lying on the glass
        }

        /// <summary>The sliding door (with its window, stripes, letters, handle and a collider while shut). Returns it so
        /// PledgeVan can slide it.</summary>
        private static Transform BuildSlidingDoor(Transform root, Mats m)
        {
            var origin = new Vector3(HalfW, (DoorY0 + DoorY1) * 0.5f, (DoorZ0 + DoorZ1) * 0.5f);
            var door = new GameObject("SlidingDoor").transform;
            door.SetParent(root, false);
            door.localPosition = origin;
            int DoorRegion(float z, float y)
            {
                const float g = 0.03f;
                float z0 = DoorZ0 + 0.08f, z1 = DoorZ1 - 0.08f, y0 = Belt + 0.07f, y1 = WindowCap;
                if (y > y0 && y < y1 && z > z0 && z < z1) return 1;
                if (y > y0 - g && y < y1 + g && z > z0 - g && z < z1 + g) return 2;
                return 0;
            }
            Part(door, "Panel", SidePatch("Van_SlideDoor", 1, DoorZ0, DoorZ1, DoorY0, DoorY1, 0.024f, 0.008f, origin, false, DoorRegion, 3),
                new[] { m.Paint, m.DarkGlass, m.Trim }, Vector3.zero);
            Part(door, "Stripe", SidePatch("Van_DoorStripe", 1, DoorZ0 + 0.004f, DoorZ1 - 0.004f, 1.10f, 1.22f, 0.0285f, -1f, origin, false), m.Stripe, Vector3.zero, shadows: false);
            Part(door, "StripeGold", SidePatch("Van_DoorStripeGold", 1, DoorZ0 + 0.004f, DoorZ1 - 0.004f, 1.055f, 1.08f, 0.0285f, -1f, origin, false), m.Stripe2, Vector3.zero, shadows: false);
            Part(door, "Molding", SidePatch("Van_DoorMolding", 1, DoorZ0 + 0.01f, DoorZ1 - 0.01f, 0.93f, 0.99f, 0.040f, 0.024f, origin, false), m.Trim, Vector3.zero);
            Part(door, "Spray", SidePatch("Van_DoorSpray", 1, DoorZ0 + 0.06f, DoorZ1 - 0.06f, 0.54f, 0.91f, 0.031f, -1f, origin, true), m.Spray, Vector3.zero, shadows: false);
            Part(door, "Handle", Box("Van_DoorHandle", new Vector3(0.03f, 0.04f, 0.16f), 0.01f, new Vector3Int(1, 1, 2), 0f), m.Chrome,
                OnSide(1, DoorZ1 - 0.16f, 1.26f, 0.04f) - origin);
            var col = door.gameObject.AddComponent<BoxCollider>(); // shut, it keeps everyone out
            col.center = new Vector3(0.0f, 0f, 0f);
            col.size = new Vector3(0.06f, DoorY1 - DoorY0, DoorZ1 - DoorZ0);
            return door;
        }

        /// <summary>Bumper, plate, grille and headlights; the lit lenses and beams are added to <paramref name="onWhenArrived"/>.</summary>
        private static void BuildFront(Transform root, Mats m, List<GameObject> onWhenArrived)
        {
            var front = new GameObject("Front").transform;
            front.SetParent(root, false);
            float face = Nose;
            Part(front, "Bumper", Box("Van_BumperFront", new Vector3(2.02f, 0.2f, 0.17f), 0.05f, new Vector3Int(10, 2, 1), 0f), m.Chrome,
                new Vector3(0f, 0.5f, Nose + 0.04f));
            Part(front, "Plate", Box("Van_PlateFront", new Vector3(0.3f, 0.15f, 0.01f), 0.005f, new Vector3Int(2, 1, 1), 0f), m.Plate,
                new Vector3(0f, 0.5f, Nose + 0.13f), shadows: false);
            // chrome grille surround with dark slats behind chrome bars, and a badge
            Part(front, "GrilleBack", Box("Van_GrilleBack", new Vector3(0.82f, 0.25f, 0.02f), 0.01f, new Vector3Int(4, 2, 1), 0f), m.Trim,
                new Vector3(0f, 0.81f, face + 0.005f));
            Part(front, "GrilleFrame", Box("Van_GrilleFrame", new Vector3(0.88f, 0.31f, 0.012f), 0.015f, new Vector3Int(4, 2, 1), 0f), m.Chrome,
                new Vector3(0f, 0.81f, face - 0.001f));
            Mesh bar = Box("Van_GrilleBar", new Vector3(0.8f, 0.018f, 0.025f), 0.006f, new Vector3Int(4, 1, 1), 0f);
            for (int i = 0; i < 4; i++) Part(front, "GrilleBar", bar, m.Chrome, new Vector3(0f, 0.725f + i * 0.057f, face + 0.018f));
            Part(front, "Badge", Box("Van_Badge", new Vector3(0.12f, 0.05f, 0.012f), 0.008f, new Vector3Int(1, 1, 1), 0f), m.Chrome,
                new Vector3(0f, 0.81f, face + 0.034f), shadows: false);

            Mesh bezel = Box("Van_HeadlightBezel", new Vector3(0.34f, 0.22f, 0.03f), 0.02f, new Vector3Int(2, 2, 1), 0f);
            Mesh lens = Box("Van_HeadlightLens", new Vector3(0.3f, 0.18f, 0.03f), 0.025f, new Vector3Int(2, 2, 1), 0f);
            Mesh signal = Box("Van_TurnSignal", new Vector3(0.3f, 0.06f, 0.025f), 0.012f, new Vector3Int(2, 1, 1), 0f);
            foreach (int side in new[] { -1, 1 })
            {
                Part(front, "TurnSignal", signal, m.Amber, new Vector3(side * 0.6f, 0.665f, face + 0.008f), shadows: false);
                var hl = new GameObject(side < 0 ? "HeadlightLeft" : "HeadlightRight").transform;
                hl.SetParent(front, false);
                hl.localPosition = new Vector3(side * 0.6f, 0.83f, face + 0.01f);
                Part(hl, "Bezel", bezel, m.Chrome, Vector3.zero);
                Part(hl, "Lens", lens, m.LensOff, new Vector3(0f, 0f, 0.008f), shadows: false);
                // on: a glowing lens and a beam that lights up the trees ahead
                var on = new GameObject("On");
                on.transform.SetParent(hl, false);
                Part(on.transform, "LensGlow", lens, m.LensOn, new Vector3(0f, 0f, 0.011f), shadows: false);
                var beam = new GameObject("Beam");
                beam.transform.SetParent(on.transform, false);
                beam.transform.localPosition = new Vector3(0f, 0f, 0.12f);
                beam.transform.localRotation = Quaternion.Euler(5f, side * 5f, 0f); // forward, a little down and out
                Light l = beam.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 60f;
                l.spotAngle = 70f;
                l.innerSpotAngle = 36f;
                l.intensity = 28f;
                l.color = new Color(1f, 0.93f, 0.78f);
                l.shadows = LightShadows.Soft;
                var glow = new GameObject("Glow");
                glow.transform.SetParent(on.transform, false);
                glow.transform.localPosition = new Vector3(0f, 0f, 0.3f);
                Light gl = glow.AddComponent<Light>();
                gl.type = LightType.Point;
                gl.range = 5f;
                gl.intensity = 2.5f;
                gl.color = new Color(1f, 0.93f, 0.78f);
                gl.shadows = LightShadows.None;
                onWhenArrived.Add(on);
            }
        }

        /// <summary>Bumper, plate, the shop's doorway frame, the two hinged back doors (handed back for PledgeVan) and the tail
        /// lights.</summary>
        private static void BuildRear(Transform root, Mats m, List<GameObject> onWhenArrived, out Transform doorLeft, out Transform doorRight)
        {
            var rear = new GameObject("Rear").transform;
            rear.SetParent(root, false);
            float face = Rear;
            Part(rear, "Bumper", Box("Van_BumperRear", new Vector3(2.02f, 0.17f, 0.2f), 0.05f, new Vector3Int(10, 1, 2), 0f), m.Chrome,
                new Vector3(0f, 0.5f, Rear - 0.06f));
            Part(rear, "Step", Box("Van_RearStep", new Vector3(0.6f, 0.025f, 0.12f), 0.008f, new Vector3Int(3, 1, 1), 0f), m.Trim,
                new Vector3(0f, 0.59f, Rear - 0.08f));
            Part(rear, "Plate", Box("Van_PlateRear", new Vector3(0.3f, 0.15f, 0.01f), 0.005f, new Vector3Int(2, 1, 1), 0f), m.Plate,
                new Vector3(0f, 0.5f, Rear - 0.165f), shadows: false); // on the bumper (the doors open)
            foreach (int side in new[] { -1, 1 })
                foreach (float y in new[] { 0.78f, 1.72f })
                    Part(rear, "Hinge", Box("Van_Hinge", new Vector3(0.05f, 0.1f, 0.025f), 0.01f, new Vector3Int(1, 1, 1), 0f), m.Trim,
                        new Vector3(side * (BackX + 0.04f), y, face - 0.01f));
            // the doorway's frame, so the opening has thickness
            Mesh frameSide = Box("Van_BackJambSide", new Vector3(0.03f, BackY1 - BackY0 + 0.06f, 0.09f), 0.005f, new Vector3Int(1, 4, 1), 0f);
            Mesh frameTop = Box("Van_BackJambTop", new Vector3(BackX * 2f + 0.06f, 0.03f, 0.09f), 0.005f, new Vector3Int(4, 1, 1), 0f);
            foreach (int side in new[] { -1, 1 })
                Part(rear, "Jamb", frameSide, m.Trim, new Vector3(side * (BackX + 0.015f), (BackY0 + BackY1) * 0.5f, face + 0.045f));
            Part(rear, "JambTop", frameTop, m.Trim, new Vector3(0f, BackY1 + 0.015f, face + 0.045f));
            Part(rear, "JambBottom", frameTop, m.Trim, new Vector3(0f, BackY0 - 0.015f, face + 0.045f));
            Part(rear, "BrakeLight", Box("Van_ThirdBrake", new Vector3(0.32f, 0.05f, 0.02f), 0.01f, new Vector3Int(2, 1, 1), 0f), m.TailOff,
                new Vector3(0f, Roof - 0.12f, face - 0.008f), shadows: false);

            // two back doors on hinges at the sides (PledgeVan swings them open on the shop when it arrives):
            // dark windows in black rubber, handles, the seam between them
            Transform Door(int side)
            {
                float hinge = side * (BackX + 0.012f), width = BackX + 0.012f - 0.003f;
                var pivot = new GameObject(side < 0 ? "BackDoorLeft" : "BackDoorRight").transform;
                pivot.SetParent(rear, false);
                pivot.localPosition = new Vector3(hinge, 0f, face - 0.025f);
                Vector3 L(float x, float y, float dz) => new Vector3(x - hinge, y, dz);
                float midY = (BackY0 + BackY1) * 0.5f, h = BackY1 - BackY0 + 0.03f;
                Part(pivot, "Panel", Box("Van_BackDoor", new Vector3(width, h, 0.04f), 0.012f, new Vector3Int(4, 6, 1), BackY0), m.Paint,
                    L(side * (BackX + 0.012f - width * 0.5f), midY, 0f));
                Part(pivot, "WindowGasket", Box("Van_RearWindowGasket", new Vector3(0.6f, 0.52f, 0.012f), 0.04f, new Vector3Int(3, 2, 1), 0f), m.Trim,
                    L(side * 0.39f, 1.66f, -0.022f), shadows: false);
                Part(pivot, "Window", Box("Van_RearWindow", new Vector3(0.54f, 0.46f, 0.012f), 0.04f, new Vector3Int(3, 2, 1), 0f), m.DarkGlass,
                    L(side * 0.39f, 1.66f, -0.026f), shadows: false);
                Part(pivot, "Handle", Box("Van_RearHandle", new Vector3(0.14f, 0.035f, 0.025f), 0.01f, new Vector3Int(2, 1, 1), 0f), m.Chrome,
                    L(side * 0.12f, 1.2f, -0.035f));
                if (side > 0)
                    Part(pivot, "Seam", Box("Van_RearSeam", new Vector3(0.012f, h, 0.006f), 0.003f, new Vector3Int(1, 4, 1), 0f), m.Trim,
                        L(0.003f, midY, -0.022f), shadows: false);
                var col = pivot.gameObject.AddComponent<BoxCollider>(); // shut, it closes the back
                col.center = L(side * (BackX + 0.012f - width * 0.5f), midY, 0f);
                col.size = new Vector3(width, h, 0.06f);
                return pivot;
            }
            doorLeft = Door(-1);
            doorRight = Door(1);

            // tall tail lights in the rear corners
            Mesh tail = Box("Van_Taillight", new Vector3(0.12f, 0.5f, 0.03f), 0.015f, new Vector3Int(1, 3, 1), 0f);
            foreach (int side in new[] { -1, 1 })
            {
                Part(rear, "Taillight", tail, m.TailOff, new Vector3(side * 0.84f, 1.08f, face - 0.01f), shadows: false);
                var on = new GameObject(side < 0 ? "TailOnLeft" : "TailOnRight");
                on.transform.SetParent(rear, false);
                on.transform.localPosition = new Vector3(side * 0.84f, 1.08f, face - 0.013f);
                Part(on.transform, "Glow", tail, m.TailOn, Vector3.zero, shadows: false);
                var lg = new GameObject("Light");
                lg.transform.SetParent(on.transform, false);
                lg.transform.localPosition = new Vector3(0f, 0f, -0.2f);
                Light l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 8f;
                l.intensity = 3f;
                l.color = new Color(1f, 0.1f, 0.08f);
                l.shadows = LightShadows.None;
                onWhenArrived.Add(on);
            }
        }

        /// <summary>The four wheels (plain steel rims with a cap and lug nuts) and the mud flaps behind the back ones.</summary>
        private static void BuildWheels(Transform root, Mats m)
        {
            Mesh tire = Lathe("Van_Tire", new[]
            {
                new Vector2(0f, -0.12f), new Vector2(0.24f, -0.12f), new Vector2(0.32f, -0.126f), new Vector2(0.365f, -0.105f), new Vector2(0.38f, -0.06f),
                new Vector2(0.383f, 0f), new Vector2(0.38f, 0.06f), new Vector2(0.365f, 0.105f), new Vector2(0.32f, 0.126f), new Vector2(0.24f, 0.12f), new Vector2(0f, 0.12f),
            }, 36);
            // a plain steel wheel, dished in, with a small chrome cap and five lug nuts
            Mesh rim = Lathe("Van_SteelWheel", new[]
            {
                new Vector2(0f, 0.08f), new Vector2(0.235f, 0.08f), new Vector2(0.24f, 0.118f), new Vector2(0.225f, 0.124f), new Vector2(0.2f, 0.11f),
                new Vector2(0.16f, 0.112f), new Vector2(0.15f, 0.125f), new Vector2(0.1f, 0.132f), new Vector2(0f, 0.132f),
            }, 32);
            Mesh cap = Lathe("Van_HubCap", new[] { new Vector2(0f, 0.13f), new Vector2(0.065f, 0.13f), new Vector2(0.06f, 0.15f), new Vector2(0.035f, 0.165f), new Vector2(0f, 0.17f) }, 20);
            Mesh lug = Cylinder("Van_LugNut", 0.012f, 0.022f, 6);
            foreach (float z in new[] { FrontAxle, RearAxle })
                foreach (int side in new[] { -1, 1 })
                {
                    var wheel = new GameObject("Wheel").transform;
                    wheel.SetParent(root, false);
                    wheel.localPosition = new Vector3(side * WheelX, WheelY, z);
                    wheel.localRotation = Quaternion.Euler(0f, 0f, side * -90f) * Quaternion.Euler(0f, side * 17f + z * 40f, 0f); // lathe axis (Y) out to the side
                    Part(wheel, "Tire", tire, m.Rubber, Vector3.zero);
                    Part(wheel, "Rim", rim, m.SteelRim, Vector3.zero);
                    Part(wheel, "HubCap", cap, m.Chrome, Vector3.zero);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i / 5f * Mathf.PI * 2f;
                        Part(wheel, "Lug", lug, m.Chrome, new Vector3(Mathf.Cos(a) * 0.095f, 0.14f, Mathf.Sin(a) * 0.095f), shadows: false);
                    }
                }
            // mud flaps behind the back wheels
            foreach (int side in new[] { -1, 1 })
                Part(root, "MudFlap", Box("Van_MudFlap", new Vector3(0.24f, 0.3f, 0.012f), 0.01f, new Vector3Int(2, 2, 1), 0f), m.Rubber,
                    new Vector3(side * WheelX, 0.33f, RearAxle - ArchR - 0.03f));
        }

        /// <summary>What's under the van: frame rails, axles, the differential, fuel tank, exhaust and tailpipe.</summary>
        private static void BuildUnderside(Transform root, Mats m)
        {
            var under = new GameObject("Underside").transform;
            under.SetParent(root, false);
            foreach (int side in new[] { -1, 1 })
                Part(under, "FrameRail", Box("Van_FrameRail", new Vector3(0.08f, 0.14f, 5.3f), 0.02f, new Vector3Int(1, 1, 12), 0f), m.Underbody,
                    new Vector3(side * 0.45f, 0.35f, -0.1f));
            Mesh axle = Cylinder("Van_Axle", 0.05f, 1.66f, 10);
            foreach (float z in new[] { FrontAxle, RearAxle })
                Part(under, "Axle", axle, m.Underbody, new Vector3(0f, WheelY, z), Quaternion.Euler(0f, 0f, 90f));
            Part(under, "DiffHousing", Lathe("Van_Diff", new[] { new Vector2(0f, -0.1f), new Vector2(0.11f, -0.08f), new Vector2(0.14f, 0f), new Vector2(0.11f, 0.08f), new Vector2(0f, 0.1f) }, 14),
                m.Underbody, new Vector3(0f, WheelY, RearAxle), Quaternion.Euler(90f, 0f, 0f));
            Part(under, "FuelTank", Box("Van_FuelTank", new Vector3(0.6f, 0.24f, 0.75f), 0.06f, new Vector3Int(2, 1, 2), 0f), m.Underbody,
                new Vector3(0.32f, 0.3f, -0.9f));
            Part(under, "Exhaust", Cylinder("Van_Exhaust", 0.035f, 4.05f, 10), m.Underbody, new Vector3(-0.62f, 0.27f, Rear + 2.0f - 0.08f), Quaternion.Euler(90f, 0f, 0f));
            Part(under, "Tailpipe", Lathe("Van_Tailpipe", new[] { new Vector2(0.03f, -0.06f), new Vector2(0.038f, -0.06f), new Vector2(0.038f, 0.06f), new Vector2(0.03f, 0.06f), new Vector2(0.03f, -0.06f) }, 12),
                m.Chrome, new Vector3(-0.62f, 0.27f, Rear - 0.06f), Quaternion.Euler(90f, 0f, 0f));
        }

        /// <summary>The cab, seen through the windshield and front side glass: lining, dash, wheel, seats, and two hooded brothers.</summary>
        private static void BuildCab(Transform root, Mats m, List<GameObject> onWhenArrived)
        {
            var cab = new GameObject("Cab").transform;
            cab.SetParent(root, false);
            Part(cab, "BackWall", Box("Van_CabBackWall", new Vector3(1.92f, Roof - 0.5f, 0.04f), 0.01f, new Vector3Int(4, 4, 1), 0f), m.Interior,
                new Vector3(0f, (0.45f + Roof - 0.05f) * 0.5f, CabBack));
            Part(cab, "Dash", Box("Van_Dash", new Vector3(1.7f, 0.36f, 0.4f), 0.06f, new Vector3Int(6, 2, 2), 0f), m.Interior,
                new Vector3(0f, 1.03f, 1.70f));
            Part(cab, "DashTop", Box("Van_DashTop", new Vector3(1.66f, 0.04f, 0.32f), 0.02f, new Vector3Int(6, 1, 2), 0f), m.Trim,
                new Vector3(0f, 1.22f, 1.68f));
            Part(cab, "EngineCover", Box("Van_EngineCover", new Vector3(0.42f, 0.36f, 0.7f), 0.08f, new Vector3Int(2, 2, 3), 0f), m.Seat,
                new Vector3(0f, 0.66f, 1.5f));
            Part(cab, "RearViewMirror", Box("Van_RearView", new Vector3(0.24f, 0.07f, 0.03f), 0.015f, new Vector3Int(2, 1, 1), 0f), m.Trim,
                new Vector3(0f, 1.95f, 1.25f));
            foreach (int side in new[] { -1, 1 })
                Part(cab, "SunVisor", Box("Van_SunVisor", new Vector3(0.6f, 0.025f, 0.2f), 0.01f, new Vector3Int(3, 1, 1), 0f), m.Seat,
                    new Vector3(side * 0.45f, 2.02f, 1.18f), Quaternion.Euler(12f, 0f, 0f));

            // steering wheel (driver on the left) on its column
            var wheelRot = Quaternion.Euler(-65f, 0f, 0f);
            var wheelPos = new Vector3(-0.44f, 1.36f, 1.55f);
            var ring = new List<Vector2>();
            for (int i = 0; i <= 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2f;
                ring.Add(new Vector2(0.19f + Mathf.Cos(a) * 0.017f, Mathf.Sin(a) * 0.017f));
            }
            Part(cab, "SteeringWheel", Lathe("Van_SteeringWheel", ring.ToArray(), 28), m.Trim, wheelPos, wheelRot);
            Part(cab, "Column", Cylinder("Van_Column", 0.03f, 0.45f, 10), m.Trim, wheelPos + wheelRot * new Vector3(0f, -0.23f, 0f), wheelRot);

            // two seats, and two hooded brothers in them, facing ahead, perfectly still
            Mesh cushion = Box("Van_SeatCushion", new Vector3(0.52f, 0.14f, 0.5f), 0.05f, new Vector3Int(2, 1, 2), 0f);
            Mesh back = Box("Van_SeatBack", new Vector3(0.52f, 0.72f, 0.13f), 0.05f, new Vector3Int(2, 3, 1), 0f);
            Mesh rest = Box("Van_HeadRest", new Vector3(0.28f, 0.2f, 0.1f), 0.04f, new Vector3Int(1, 1, 1), 0f);
            Mesh torso = Lathe("Van_BrotherRobe", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.24f, 0f), new Vector2(0.25f, 0.2f), new Vector2(0.22f, 0.45f), new Vector2(0.17f, 0.58f),
                new Vector2(0.09f, 0.62f), new Vector2(0f, 0.63f),
            }, 16);
            Mesh hood = Lathe("Van_BrotherHood", new[]
            {
                new Vector2(0f, 0f), new Vector2(0.15f, 0.02f), new Vector2(0.16f, 0.14f), new Vector2(0.13f, 0.26f), new Vector2(0.06f, 0.36f),
                new Vector2(0f, 0.42f),
            }, 16);
            Mesh face = Box("Van_BrotherFace", new Vector3(0.16f, 0.2f, 0.02f), 0.06f, new Vector3Int(2, 2, 1), 0f);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 0.46f;
                Part(cab, "SeatCushion", cushion, m.Seat, new Vector3(x, 0.92f, 1.1f));
                Part(cab, "SeatBack", back, m.Seat, new Vector3(x, 1.33f, 0.88f), Quaternion.Euler(-10f, 0f, 0f));
                Part(cab, "HeadRest", rest, m.Seat, new Vector3(x, 1.78f, 0.83f), Quaternion.Euler(-10f, 0f, 0f));
                var brother = new GameObject("Brother").transform;
                brother.SetParent(cab, false);
                brother.localPosition = new Vector3(x, 0.98f, 1.04f);
                brother.localRotation = Quaternion.Euler(0f, side * 4f, 0f);
                Part(brother, "Robe", torso, m.Robe, Vector3.zero);
                Part(brother, "Hood", hood, m.Robe, new Vector3(0f, 0.55f, 0.02f), Quaternion.Euler(-8f, 0f, 0f));
                // the hood's opening: just darkness
                Part(brother, "Face", face, m.Interior, new Vector3(0f, 0.7f, 0.15f), shadows: false);
            }

            // a dim red dash light, only once it arrives: it barely shows the two of them
            var dash = new GameObject("DashLight");
            dash.transform.SetParent(cab, false);
            dash.transform.localPosition = new Vector3(0f, 1.32f, 1.60f);
            Light dl = dash.AddComponent<Light>();
            dl.type = LightType.Point;
            dl.range = 2.6f;
            dl.intensity = 1.8f;
            dl.color = new Color(1f, 0.15f, 0.1f);
            dl.shadows = LightShadows.None;
            onWhenArrived.Add(dash);
        }

        // where the team has to be to leave: inside, behind the sliding door (PledgeVan.zoneCentre / zoneSize)
        private static readonly Vector3 ZoneCentre = new Vector3(0f, FloorY + 0.95f, (ShopWallZ + 0.04f + CabBack) * 0.5f);
        private static readonly Vector3 ZoneSize = new Vector3(1.8f, 1.9f, CabBack - ShopWallZ - 0.04f);

        /// <summary>Behind the sliding door: a floor to stand on, a step up, a bench at the back, a dome light.</summary>
        private static void BuildPassengerArea(Transform root, Mats m, List<GameObject> onWhenArrived)
        {
            var area = new GameObject("PassengerArea").transform;
            area.SetParent(root, false);
            // the inside of the whole van (cab and back), open at the windows and the doorway
            Part(area, "Lining", BodyShell("Van_Lining", Rear + 0.07f, 1.88f, 0.03f, true), m.Interior, Vector3.zero, shadows: false);
            float len = CabBack - Rear - 0.1f, mid = (Rear + 0.08f + CabBack) * 0.5f;
            Part(area, "Floor", Box("Van_Floor", new Vector3(1.9f, 0.06f, len), 0.01f, new Vector3Int(4, 1, 8), 0f), m.Rubber,
                new Vector3(0f, FloorY - 0.03f, mid));
            Part(area, "RearWall", Box("Van_InnerRearWall", new Vector3(1.86f, Roof - 0.6f, 0.03f), 0.01f, new Vector3Int(4, 4, 1), 0f), m.Interior,
                new Vector3(0f, (FloorY + Roof - 0.1f) * 0.5f, ShopWallZ), shadows: false); // the shop is behind it
            // door jambs, so the opening has thickness
            Part(area, "JambBack", SidePatch("Van_JambBack", 1, DoorZ0 - 0.04f, DoorZ0, DoorY0, DoorY1, -0.002f, -0.045f, Vector3.zero, false), m.Trim, Vector3.zero);
            Part(area, "JambFront", SidePatch("Van_JambFront", 1, DoorZ1, DoorZ1 + 0.04f, DoorY0, DoorY1, -0.002f, -0.045f, Vector3.zero, false), m.Trim, Vector3.zero);
            Part(area, "JambTop", SidePatch("Van_JambTop", 1, DoorZ0 - 0.04f, DoorZ1 + 0.04f, DoorY1, DoorY1 + 0.04f, -0.002f, -0.045f, Vector3.zero, false), m.Trim, Vector3.zero);
            // a step plate at the doorway (an invisible ramp under it makes the step up easy)
            Part(area, "Step", Box("Van_DoorStep", new Vector3(0.32f, 0.04f, DoorZ1 - DoorZ0), 0.01f, new Vector3Int(1, 1, 6), 0f), m.Chrome,
                new Vector3(HalfW + 0.12f, 0.27f, (DoorZ0 + DoorZ1) * 0.5f));
            // a bench seat across the back
            float benchZ = ShopWallZ + 0.37f; // against the wall between the seats and the shop
            Part(area, "BenchSeat", Box("Van_BenchSeat", new Vector3(1.8f, 0.14f, 0.5f), 0.05f, new Vector3Int(6, 1, 2), 0f), m.Seat,
                new Vector3(0f, FloorY + 0.4f, benchZ + 0.1f));
            Part(area, "BenchBack", Box("Van_BenchBack", new Vector3(1.8f, 0.7f, 0.13f), 0.05f, new Vector3Int(6, 3, 1), 0f), m.Seat,
                new Vector3(0f, FloorY + 0.82f, benchZ - 0.17f), Quaternion.Euler(-8f, 0f, 0f));
            foreach (int side in new[] { -1, 1 })
                Part(area, "BenchLeg", Box("Van_BenchLeg", new Vector3(0.05f, 0.33f, 0.4f), 0.01f, new Vector3Int(1, 1, 1), 0f), m.Trim,
                    new Vector3(side * 0.8f, FloorY + 0.165f, benchZ + 0.1f));
            // a weak dome light, on when it arrives
            Part(area, "DomeLens", Box("Van_DomeLens", new Vector3(0.3f, 0.03f, 0.15f), 0.01f, new Vector3Int(2, 1, 1), 0f), m.LensOff,
                new Vector3(0f, Roof - 0.05f, -1.2f), shadows: false);
            var dome = new GameObject("DomeLight");
            dome.transform.SetParent(area, false);
            dome.transform.localPosition = new Vector3(0f, Roof - 0.2f, -1.2f);
            Light dl = dome.AddComponent<Light>();
            dl.type = LightType.Point;
            dl.range = 4f;
            dl.intensity = 1.2f;
            dl.color = new Color(1f, 0.78f, 0.5f);
            dl.shadows = LightShadows.None;
            onWhenArrived.Add(dome);
        }

        /// <summary>
        /// The brothers' shop behind the back doors (open from the start of the map): a counter and a shelf, pegs for a paddle on the wall, a crate for the
        /// haul with a robed arm resting on it, and a bulb. The goods themselves are set out on the "ShopSlot:..." spots
        /// when the game runs (VanShopShelves, from each item's own model), so new prices or items need no rebuild.
        /// </summary>
        private static void BuildShop(Transform root, Mats m, List<GameObject> onWhenArrived)
        {
            var shop = new GameObject("Shop").transform;
            shop.SetParent(root, false);
            Material wood = Lit("Van_ShopWood", new Color(0.26f, 0.16f, 0.09f), 0f, 0.25f);
            Material darkWood = Lit("Van_ShopCrate", new Color(0.18f, 0.11f, 0.06f), 0f, 0.2f);
            Material skin = Lit("Van_BrotherHand", new Color(0.62f, 0.5f, 0.42f), 0f, 0.3f);
            float back = Rear + 0.08f, depth = 0.54f;
            Part(shop, "Cabinet", Box("Van_ShopCabinet", new Vector3(1.66f, CounterY - FloorY - 0.03f, depth - 0.04f), 0.01f, new Vector3Int(6, 3, 2), FloorY), wood,
                new Vector3(0f, (FloorY + CounterY - 0.03f) * 0.5f, back + depth * 0.5f));
            Part(shop, "Counter", Box("Van_ShopCounter", new Vector3(1.72f, 0.03f, depth), 0.008f, new Vector3Int(6, 1, 2), CounterY), wood,
                new Vector3(0f, CounterY - 0.015f, back + depth * 0.5f));
            float shelfY = 1.42f, shelfZ = ShopWallZ - 0.15f;
            Part(shop, "Shelf", Box("Van_ShopShelf", new Vector3(1.7f, 0.03f, 0.28f), 0.006f, new Vector3Int(6, 1, 1), shelfY), wood,
                new Vector3(0f, shelfY - 0.015f, shelfZ));
            foreach (int side in new[] { -1, 1 })
                Part(shop, "ShelfBracket", Box("Van_ShopBracket", new Vector3(0.03f, 0.12f, 0.24f), 0.004f, new Vector3Int(1, 1, 1), shelfY), m.Trim,
                    new Vector3(side * 0.7f, shelfY - 0.09f, shelfZ + 0.01f));
            foreach (int side in new[] { -1, 1 })
                Part(shop, "Peg", Box("Van_ShopPeg", new Vector3(0.025f, 0.025f, 0.08f), 0.005f, new Vector3Int(1, 1, 1), 1.75f), m.Trim,
                    new Vector3(side * 0.25f, 1.75f, ShopWallZ - 0.06f));

            // the haul goes in the crate; a hooded brother's arm rests on it (he's crouched out of sight)
            float crateX = -0.62f, crateZ = back + 0.3f;
            Part(shop, "HaulCrate", Box("Van_ShopCrate", new Vector3(0.32f, 0.22f, 0.3f), 0.01f, new Vector3Int(2, 2, 2), CounterY), darkWood,
                new Vector3(crateX, CounterY + 0.11f, crateZ));
            Part(shop, "Sleeve", Box("Van_BrotherSleeve", new Vector3(0.34f, 0.11f, 0.12f), 0.04f, new Vector3Int(2, 1, 1), CounterY), m.Robe,
                new Vector3(crateX - 0.2f, CounterY + 0.27f, crateZ + 0.02f), Quaternion.Euler(0f, 0f, -8f));
            Part(shop, "Hand", Box("Van_BrotherHand", new Vector3(0.1f, 0.035f, 0.085f), 0.015f, new Vector3Int(1, 1, 1), CounterY), skin,
                new Vector3(crateX + 0.01f, CounterY + 0.24f, crateZ + 0.02f));
            for (int i = 0; i < 4; i++)
                Part(shop, "Finger", Box("Van_BrotherFinger", new Vector3(0.07f, 0.018f, 0.016f), 0.007f, new Vector3Int(1, 1, 1), CounterY), skin,
                    new Vector3(crateX + 0.09f, CounterY + 0.232f, crateZ - 0.012f + i * 0.019f), Quaternion.Euler(0f, 0f, -20f));

            // where the goods go (VanShopShelves fills them in): the front of the counter, the shelf, the pegs
            void Slot(string id, Vector3 at)
            {
                var t = new GameObject("ShopSlot:" + id).transform;
                t.SetParent(shop, false);
                t.localPosition = at;
            }
            float frontZ = back + 0.32f;
            Slot("battery", new Vector3(-0.27f, CounterY, frontZ));
            Slot("gatorade", new Vector3(0.0f, CounterY, frontZ));
            Slot("energy_drink", new Vector3(0.27f, CounterY, frontZ));
            Slot("tp_roll", new Vector3(0.56f, CounterY, frontZ));
            Slot("flare", new Vector3(-0.4f, shelfY, shelfZ));
            Slot("pledge_rope", new Vector3(0.3f, shelfY, shelfZ));
            Slot(DonkaPhiPisa.Junk.JunkCatalog.SparePaddleId, new Vector3(0f, 1.78f, ShopWallZ - 0.07f));
            var haul = new GameObject("ShopHaul").transform;
            haul.SetParent(shop, false);
            haul.localPosition = new Vector3(crateX, CounterY + 0.11f, crateZ);
            var sign = new GameObject("ShopSign").transform;
            sign.SetParent(shop, false);
            sign.localPosition = new Vector3(0f, 1.98f, ShopWallZ - 0.035f);

            // a bare bulb, on from the start of the map (the shop is open the whole time)
            var bulb = new GameObject("ShopLight");
            bulb.transform.SetParent(shop, false);
            bulb.transform.localPosition = new Vector3(0f, Roof - 0.25f, back + 0.3f);
            Light l = bulb.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 3.2f;
            l.intensity = 1.8f;
            l.color = new Color(1f, 0.72f, 0.42f);
            l.shadows = LightShadows.Soft;
        }

        /// <summary>The van's box colliders: a hollow passenger area you can walk into, a solid cab and front, the shop counter,
        /// nothing to crawl under, and an invisible ramp up to the sliding doorway.</summary>
        private static void BuildColliders(Transform root)
        {
            void Box(string name, Vector3 centre, Vector3 size, Quaternion? rot = null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.localPosition = centre;
                go.transform.localRotation = rot ?? Quaternion.identity;
                go.AddComponent<BoxCollider>().size = size;
            }
            const float wall = 0.1f;
            float backZ = ShopWallZ;
            // the passenger area is hollow: floor, roof, walls, with the doorway left open (the door has its own collider)
            Box("Collider_Floor", new Vector3(0f, FloorY - 0.06f, (Rear + CabBack) * 0.5f), new Vector3(HalfW * 2f, 0.12f, CabBack - Rear));
            Box("Collider_Roof", new Vector3(0f, Roof - wall * 0.5f, (Rear + CabBack) * 0.5f), new Vector3(HalfW * 2f, wall, CabBack - Rear));
            // the back, round the shop's doorway (the back doors have their own colliders), the shop's counter, and the wall
            // between the shop and the seats
            Box("Collider_BackBelow", new Vector3(0f, (Bottom + BackY0) * 0.5f, Rear + wall * 0.5f), new Vector3(HalfW * 2f, BackY0 - Bottom, wall));
            Box("Collider_BackAbove", new Vector3(0f, (BackY1 + Roof) * 0.5f, Rear + wall * 0.5f), new Vector3(HalfW * 2f, Roof - BackY1, wall));
            foreach (int side in new[] { -1, 1 })
                Box(side < 0 ? "Collider_BackLeft" : "Collider_BackRight", new Vector3(side * (BackX + HalfW) * 0.5f, (BackY0 + BackY1) * 0.5f, Rear + wall * 0.5f),
                    new Vector3(HalfW - BackX, BackY1 - BackY0, wall));
            Box("Collider_ShopCounter", new Vector3(0f, (FloorY + CounterY) * 0.5f, Rear + 0.08f + 0.27f), new Vector3(HalfW * 2f - 0.2f, CounterY - FloorY, 0.54f));
            Box("Collider_ShopWall", new Vector3(0f, (Bottom + Roof) * 0.5f, ShopWallZ), new Vector3(HalfW * 2f, Roof - Bottom, 0.06f));
            Box("Collider_Left", new Vector3(-HalfW + wall * 0.5f, (Bottom + Roof) * 0.5f, (Rear + CabBack) * 0.5f), new Vector3(wall, Roof - Bottom, CabBack - Rear));
            Box("Collider_RightRear", new Vector3(HalfW - wall * 0.5f, (Bottom + Roof) * 0.5f, (Rear + DoorZ0) * 0.5f), new Vector3(wall, Roof - Bottom, DoorZ0 - Rear));
            Box("Collider_RightFront", new Vector3(HalfW - wall * 0.5f, (Bottom + Roof) * 0.5f, (DoorZ1 + CabBack) * 0.5f), new Vector3(wall, Roof - Bottom, CabBack - DoorZ1));
            Box("Collider_AboveDoor", new Vector3(HalfW - wall * 0.5f, (DoorY1 + Roof) * 0.5f, (DoorZ0 + DoorZ1) * 0.5f), new Vector3(wall, Roof - DoorY1, DoorZ1 - DoorZ0));
            Box("Collider_Bench", new Vector3(0f, FloorY + 0.45f, backZ + 0.3f), new Vector3(1.8f, 0.9f, 0.55f));
            // the cab and the front are solid
            Box("Collider_Cab", new Vector3(0f, (Bottom + Roof) * 0.5f, (CabBack + ShieldTopZ) * 0.5f), new Vector3(HalfW * 2f, Roof - Bottom, ShieldTopZ - CabBack));
            Box("Collider_Front", new Vector3(0f, (Bottom + ShieldBotY) * 0.5f, (ShieldTopZ + Nose) * 0.5f), new Vector3(HalfW * 2f, ShieldBotY - Bottom, Nose - ShieldTopZ));
            float under = FloorY - 0.12f; // below the passenger floor
            Box("Collider_Under", new Vector3(0f, under * 0.5f, (Rear + Nose) * 0.5f), new Vector3(HalfW * 2f - 0.2f, under, Nose - Rear)); // no crawling under it
            // an invisible ramp from the ground up to the doorway floor (a 0.5 m step is too high to walk up)
            float run = 1.0f, rise = FloorY + 0.12f;
            float ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            float rampLen = Mathf.Sqrt(run * run + rise * rise);
            Box("Collider_DoorRamp", new Vector3(HalfW + run * 0.5f, FloorY - rise * 0.5f - 0.05f, (DoorZ0 + DoorZ1) * 0.5f),
                new Vector3(rampLen, 0.1f, DoorZ1 - DoorZ0 - 0.02f), Quaternion.Euler(0f, 0f, -ang)); // high end at the van
        }

        // =====================================================================
        // Materials
        // =====================================================================

        /// <summary>Makes (or updates) every material the van uses.</summary>
        private static Mats MakeMaterials()
        {
            var m = new Mats
            {
                Paint = Paint(),
                Stripe = Lit("Van_StripePaint", new Color(0.36f, 0.08f, 0.09f), 0f, 0.3f),
                Stripe2 = Lit("Van_StripeGold", new Color(0.62f, 0.5f, 0.24f), 0f, 0.3f),
                CabGlass = Glass(),
                DarkGlass = Lit("Van_DarkGlass", new Color(0.015f, 0.017f, 0.02f), 0f, 0.93f),
                Chrome = Lit("Van_Chrome", new Color(0.78f, 0.78f, 0.8f), 1f, 0.8f),
                MirrorGlass = Lit("Van_MirrorGlass", new Color(0.12f, 0.13f, 0.14f), 1f, 0.97f),
                Rubber = Lit("Van_Rubber", new Color(0.045f, 0.045f, 0.045f), 0f, 0.18f),
                Trim = Lit("Van_Trim", new Color(0.035f, 0.035f, 0.038f), 0f, 0.3f),
                Underbody = Lit("Van_Underbody", new Color(0.06f, 0.05f, 0.045f), 0.2f, 0.12f),
                Interior = Lit("Van_Interior", new Color(0.02f, 0.02f, 0.025f), 0f, 0.1f),
                Seat = Lit("Van_SeatVinyl", new Color(0.09f, 0.07f, 0.06f), 0f, 0.35f),
                Robe = Lit("Van_Robe", new Color(0.015f, 0.012f, 0.014f), 0f, 0.05f),
                SteelRim = Lit("Van_SteelRim", new Color(0.7f, 0.69f, 0.66f), 0.4f, 0.45f),
                Plate = Lit("Van_Plate", new Color(0.82f, 0.8f, 0.68f), 0.2f, 0.4f),
                Amber = Lit("Van_Amber", new Color(0.75f, 0.42f, 0.05f), 0f, 0.85f),
                LensOff = Lit("Van_LensOff", new Color(0.55f, 0.55f, 0.5f), 0f, 0.92f),
                LensOn = Emissive("Van_LensOn", new Color(1f, 0.97f, 0.88f), new Color(16f, 15f, 12.5f)),
                TailOff = Lit("Van_TailOff", new Color(0.28f, 0.02f, 0.02f), 0f, 0.8f),
                TailOn = Emissive("Van_TailOn", new Color(0.9f, 0.05f, 0.04f), new Color(12f, 0.6f, 0.45f)),
                Spray = Spray(),
            };
            return m;
        }

        /// <summary>
        /// Off-white paint gone old: rust creeping up from the rockers and blooming in patches, stone chips everywhere,
        /// mud thrown up the lower body with flecks above it, grime running down; shiny paint, dull rust and mud.
        /// </summary>
        private static Material Paint()
        {
            const int size = 1024;
            var albedo = new Color32[size * size];
            var gloss = new Color32[size * size];
            var height = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float hM = v * TexMetres; // metres above the ground, on the sides
                float blotch = TileNoise(u, v, 4f, 4, 3);
                float fine = TileNoise(u, v, 24f, 3, 7);
                float chips = TileNoise(u, v, 40f, 2, 21);
                float grain = Hash(x, y, 5);
                float lowBias = Mathf.Clamp01((1.0f - hM) / 0.6f) * 0.16f;
                float rust = Mathf.InverseLerp(0.64f - lowBias, 0.72f - lowBias, blotch * 0.75f + fine * 0.25f);
                rust = Mathf.Max(rust, Mathf.InverseLerp(0.78f, 0.82f, chips) * 0.9f);
                float mudLine = 0.62f + 0.14f * TileNoise(u, 0f, 7f, 3, 11);
                float mud = Mathf.Clamp01((mudLine - hM) / 0.25f) * (0.55f + 0.45f * TileNoise(u, v, 10f, 3, 12));
                float splat = Hash(x / 3, y / 3, 17) > 0.992f && hM < 1.05f ? 0.8f : 0f;
                float streak = Hash(x / 6, 0, 31) > 0.82f ? TileNoise(u, v, 6f, 2, 33) * 0.9f : 0f;

                Color c = new Color(0.86f, 0.83f, 0.74f) * (0.965f + grain * 0.05f);
                c *= 1f - streak * 0.13f;
                Color rustColor = Color.Lerp(new Color(0.52f, 0.25f, 0.10f), new Color(0.28f, 0.13f, 0.06f), fine);
                c = Color.Lerp(c, rustColor, rust);
                Color mudColor = Color.Lerp(new Color(0.30f, 0.24f, 0.16f), new Color(0.22f, 0.17f, 0.11f), fine);
                float dirt = Mathf.Max(mud, splat);
                c = Color.Lerp(c, mudColor, dirt * 0.9f);
                c.a = 1f;
                albedo[y * size + x] = c;
                float smooth = Mathf.Lerp(0.55f, 0.15f, rust);
                smooth = Mathf.Lerp(smooth, 0.05f, dirt) * (1f - streak * 0.3f);
                gloss[y * size + x] = new Color(0f, 0f, 0f, smooth);
                height[y * size + x] = rust * (0.5f + fine) + dirt * 0.35f + grain * 0.04f;
            }
            Texture2D a = SaveTexture("Van_Paint_Albedo", size, size, albedo, false, false);
            Texture2D n = SaveTexture("Van_Paint_Normal", size, size, HeightToNormal(height, size, 3f), true, false);
            Texture2D g = SaveTexture("Van_Paint_Gloss", size, size, gloss, false, false, linear: true);
            Material mat = Lit("Van_Paint", Color.white, 0f, 1f);
            mat.SetTexture("_BaseMap", a);
            mat.SetTexture("_BumpMap", n);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", g);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>The paddle art the frat's letters are traced from, so the van's paint matches the paddle exactly.</summary>
        private const string PaddleArtPath = "Assets/SourceFiles/Resources/HUD/Paddle_Stage0_Full_Clean.png";

        /// <summary>
        /// Donka Phi Pisa's letters in spray paint: the letters are read straight off the paddle art (the Delta with ears,
        /// the Phi, the two-bar leaning Pi), then given a soft overspray halo and paint drips that end in round drops.
        /// </summary>
        private static Material Spray()
        {
            const int w = 1024, h = 384; // worked in image rows (y going down), flipped when written
            float[] ink = PaddleLetters(w, h, 24, 96);
            ink = BoxBlur(ink, w, h, 2); // soften the paddle art's small, stepped edges
            float[] halo = BoxBlur(BoxBlur(ink, w, h, 6), w, h, 6);
            var alpha = new float[w * h];
            for (int i = 0; i < alpha.Length; i++)
                alpha[i] = Mathf.Max(Mathf.Clamp01((ink[i] - 0.42f) / 0.16f), Mathf.Clamp01(halo[i] * 1.6f) * 0.35f);

            // drips: start on the bottom edge of a letter, run straight down, thin out, and end in a round drop
            var edges = new List<Vector2Int>();
            for (int y = 0; y < h - 1; y++)
            for (int x = 0; x < w; x += 2)
                if (ink[y * w + x] > 0.5f && ink[(y + 1) * w + x] < 0.5f) edges.Add(new Vector2Int(x, y));
            var rng = new Random(9);
            for (int i = 0; i < 22 && edges.Count > 0; i++)
            {
                Vector2Int e = edges[rng.Next(edges.Count)];
                float len = 18f + (float)rng.NextDouble() * 70f, dw = 2.5f + (float)rng.NextDouble() * 3.5f, bead = dw * 1.35f;
                int xa = Mathf.Max(0, Mathf.FloorToInt(e.x - bead - 2)), xb = Mathf.Min(w - 1, Mathf.CeilToInt(e.x + bead + 2));
                int ya = Mathf.Max(0, e.y - 2), yb = Mathf.Min(h - 1, Mathf.CeilToInt(e.y + len + bead + 2));
                for (int y = ya; y <= yb; y++)
                for (int x = xa; x <= xb; x++)
                {
                    float below = y - e.y, dx = Mathf.Abs(x - e.x);
                    float stem = below <= len ? Mathf.Clamp01((dw * (1f - Mathf.Clamp01(below / len) * 0.45f) - dx) / 1.2f) : 0f;
                    float drop = Mathf.Clamp01((bead - Mathf.Sqrt(dx * dx + Sq(below - len))) / 1.2f);
                    int k = y * w + x;
                    alpha[k] = Mathf.Max(alpha[k], Mathf.Max(stem, drop));
                }
            }

            var px = new Color32[w * h];
            var paint = new Color(0.55f, 0.06f, 0.07f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[(h - 1 - y) * w + x] = new Color(paint.r, paint.g, paint.b, Mathf.Clamp01(alpha[y * w + x]) * 0.95f);
            Texture2D tex = SaveTexture("Van_Spray", w, h, px, false, true);
            Material mat = Lit("Van_SprayPaint", Color.white, 0f, 0.25f);
            mat.SetTexture("_BaseMap", tex);
            MakeTransparent(mat);
            return mat;
        }

        /// <summary>
        /// How much letter ink covers each pixel of a w x h image (rows going down): the maroon letters cut out of the paddle
        /// art (the wood and the letters' drop shadow are left out) and scaled to fit, with room under them for drips.
        /// </summary>
        private static float[] PaddleLetters(int w, int h, int pad, int dripRoom)
        {
            var ink = new float[w * h];
            if (!File.Exists(PaddleArtPath))
            {
                Debug.LogWarning($"[Van] {PaddleArtPath} is missing, so the van gets no spray paint.");
                return ink;
            }
            var art = new Texture2D(2, 2);
            art.LoadImage(File.ReadAllBytes(PaddleArtPath));
            int sw = art.width, sh = art.height;
            Color32[] src = art.GetPixels32();
            Object.DestroyImmediate(art);
            float Cover(int x, int y) // x, y in image coordinates (y going down)
            {
                x = Mathf.Clamp(x, 0, sw - 1); y = Mathf.Clamp(y, 0, sh - 1);
                Color32 c = src[(sh - 1 - y) * sw + x];
                if (c.a < 128 || c.r < 77) return 0f;
                return Mathf.Clamp01((56f - c.g) / 30f); // the ink is deep maroon (green ~22); wood and shadow are far greener
            }
            // the three letters sit in this box on the 800 x 284 paddle art
            float x0 = 300f * sw / 800f, x1 = 642f * sw / 800f, y0 = 74f * sh / 284f, y1 = 182f * sh / 284f;
            float scale = Mathf.Min((w - 2f * pad) / (x1 - x0), (h - pad - dripRoom) / (y1 - y0));
            float ox = (w - (x1 - x0) * scale) * 0.5f, oy = pad;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x0 + (x + 0.5f - ox) / scale, v = y0 + (y + 0.5f - oy) / scale;
                if (u < x0 || u > x1 || v < y0 || v > y1) continue;
                int iu = Mathf.FloorToInt(u), iv = Mathf.FloorToInt(v);
                float fu = u - iu, fv = v - iv;
                ink[y * w + x] = Mathf.Lerp(Mathf.Lerp(Cover(iu, iv), Cover(iu + 1, iv), fu), Mathf.Lerp(Cover(iu, iv + 1), Cover(iu + 1, iv + 1), fu), fv);
            }
            return ink;
        }

        /// <summary>A separable box blur of radius r (edges clamped).</summary>
        private static float[] BoxBlur(float[] a, int w, int h, int r)
        {
            var tmp = new float[a.Length];
            var outp = new float[a.Length];
            float n = 2 * r + 1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += a[y * w + Mathf.Clamp(x + k, 0, w - 1)];
                tmp[y * w + x] = sum / n;
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += tmp[Mathf.Clamp(y + k, 0, h - 1) * w + x];
                outp[y * w + x] = sum / n;
            }
            return outp;
        }

        private static Material Glass()
        {
            Material mat = Lit("Van_Glass", new Color(0.04f, 0.05f, 0.06f, 0.5f), 0f, 0.95f);
            MakeTransparent(mat);
            return mat;
        }

        /// <summary>A glossy Lit material that glows with <paramref name="emission"/> (lights that are on).</summary>
        private static Material Emissive(string name, Color color, Color emission)
        {
            Material mat = Lit(name, color, 0f, 0.9f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Switches a URP Lit material to see-through (alpha blended, no depth writes).</summary>
        private static void MakeTransparent(Material mat)
        {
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

        // =====================================================================
        // Textures
        // =====================================================================

        /// <summary>Layered Perlin noise (0..1) that tiles seamlessly (any u, v: it wraps every 1).</summary>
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
            float fu = u - Mathf.Floor(u), fv = v - Mathf.Floor(v);
            float a00 = Sample(fu, fv), a10 = Sample(fu - 1f, fv), a01 = Sample(fu, fv - 1f), a11 = Sample(fu - 1f, fv - 1f);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, fu), Mathf.Lerp(a01, a11, fu), fv);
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

        /// <summary>Saves the pixels as a PNG in the textures folder, sets its import settings (normal map, clamped, linear) and
        /// returns it.</summary>
        private static Texture2D SaveTexture(string name, int w, int h, Color32[] pixels, bool isNormal, bool clamp, bool linear = false)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            string path = $"{TextureFolder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !isNormal && !linear;
            imp.alphaIsTransparency = !isNormal && clamp;
            imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // =====================================================================
        // Meshes
        // =====================================================================

        /// <summary>Adds quad a-b-c-d, wound so it faces <paramref name="expected"/> (Unity culls the back).</summary>
        private static void Quad(List<int> tris, List<Vector3> v, int a, int b, int c, int d, Vector3 expected)
        {
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]) + Vector3.Cross(v[c] - v[a], v[d] - v[a]);
            if (Vector3.Dot(n, expected) >= 0f) tris.AddRange(new[] { a, b, c, a, c, d });
            else tris.AddRange(new[] { a, c, b, a, d, c });
        }

        private static void Tri(List<int> tris, List<Vector3> v, int a, int b, int c, Vector3 expected)
        {
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(n, expected) >= 0f) tris.AddRange(new[] { a, b, c });
            else tris.AddRange(new[] { a, c, b });
        }

        private static readonly (int axis, int sign, int u, int v)[] Faces =
        {
            (0, 1, 1, 2), (0, -1, 2, 1), (1, 1, 2, 0), (1, -1, 0, 2), (2, 1, 0, 1), (2, -1, 1, 0),
        };

        /// <summary>A rounded box with smooth normals. <paramref name="baseY"/> is how high its bottom sits above the ground (for the paint's mud line).</summary>
        private static Mesh Box(string name, Vector3 size, float bevel, Vector3Int seg, float baseY)
        {
            Vector3 h = size * 0.5f;
            bevel = Mathf.Min(bevel, h.x, h.y, h.z);
            var inner = new Vector3(h.x - bevel, h.y - bevel, h.z - bevel);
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
                    verts.Add(q + n * bevel);
                    normals.Add(n);
                    float along = axis == 0 ? p.z : p.x;
                    uvs.Add(axis == 1 ? new Vector2(p.x / TexMetres, p.z / TexMetres + 0.6f)
                                      : new Vector2(along / TexMetres, (p.y + h.y + baseY) / TexMetres));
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
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveMesh(mesh);
        }

        private static float Edge(float t) => 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);

        private static Mesh Cylinder(string name, float radius, float height, int sides) =>
            Lathe(name, new[] { new Vector2(0f, -height * 0.5f), new Vector2(radius, -height * 0.5f), new Vector2(radius, height * 0.5f), new Vector2(0f, height * 0.5f) }, sides);

        /// <summary>A round mesh made by spinning a (radius, height) profile round the Y axis.</summary>
        private static Mesh Lathe(string name, Vector2[] profile, int segments)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j < profile.Length; j++)
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * profile[j].x, profile[j].y, Mathf.Sin(a) * profile[j].x));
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

        private static void Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion? rot = null, bool shadows = true) =>
            Part(parent, name, mesh, new[] { mat }, pos, rot, shadows);

        /// <summary>A child object showing <paramref name="mesh"/> with one material per sub-mesh, at a local position and
        /// rotation.</summary>
        private static void Part(Transform parent, string name, Mesh mesh, Material[] mats, Vector3 pos, Quaternion? rot = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>Saves a mesh asset. Every mesh gets its own file: a repeated name gets a number, so nothing overwrites another part.</summary>
        private static Mesh SaveMesh(Mesh mesh)
        {
            string baseName = mesh.name;
            for (int i = 2; UsedMeshNames.Contains(mesh.name); i++) mesh.name = $"{baseName}_{i}";
            UsedMeshNames.Add(mesh.name);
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
