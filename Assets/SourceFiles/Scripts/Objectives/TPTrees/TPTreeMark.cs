using System;
using DonkaPhiPisa.Items;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.TPTrees
{
    /// <summary>
    /// One of the trees the brothers marked for TP the Trees:
    ///   - a big maroon satin ribbon tied round the trunk above head height, with a bow and two tails that sway a little
    ///   - the frat's letters spray-painted round the trunk under it (twice, so they read from any side), with drips
    ///   - spray cans dropped at the roots (one standing, one on its side, its cap rolled away) and a puddle of red paint
    ///   - a TPTarget round the trunk, so a TP roll that hits the tree counts (and its paper catches on it)
    ///
    /// The forest's trees are terrain trees (not objects), so TPTreeSpawner puts one of these on each picked tree. Which
    /// tree model it is and how it's scaled are synced. Every client swaps that terrain tree for a real copy of the model
    /// at the same spot (TerrainTreeSwap), fits the ribbon and the paint to that copy's trunk (measured from the model by
    /// the builder, at every height and in 48 directions round it), and sets the cans and puddle on the ground.
    /// Built by Tools > Donka Phi Pisa > Objectives > TP the Trees > Build Tree Mark.
    /// </summary>
    [RequireComponent(typeof(TPTarget))]
    public class TPTreeMark : NetworkBehaviour
    {
        public const string PrefabResource = "Objectives/TP Tree Mark";

        /// <summary>How many directions round the trunk the bark is measured in.</summary>
        public const int Bins = 48;

        /// <summary>
        /// A tree model's trunk, measured every <see cref="step"/> metres up (model size, before the terrain scales it): the
        /// middle of its outline, and how far the bark is from that middle in <see cref="bins"/> directions (direction b
        /// points at angle b / bins x 360 degrees, x = sin, z = cos).
        /// </summary>
        [Serializable]
        public class TrunkShape
        {
            public string prototype;       // the tree prefab's name, e.g. "Birch3"
            public float step = 0.1f;
            public int bins = Bins;
            public float[] radius = Array.Empty<float>();      // [height step * bins + direction]
            public Vector2[] centre = Array.Empty<Vector2>();  // the outline's middle (x, z) from the tree's pivot
            public int Heights => centre != null ? centre.Length : 0;
        }

        [Header("Parts (set by the builder)")]
        public MeshFilter spray;
        public MeshFilter ribbon;
        public Transform bow;
        public Transform tailLeft, tailRight;
        public Transform canStanding, canLying, cap;
        public MeshFilter puddle;
        public CapsuleCollider trunkArea;

        [Header("Look")]
        [Tooltip("How many times the letters go round the trunk.")]
        [Min(1)] public int sprayCopies = 2;
        [Tooltip("The spray texture's width / height, so the letters aren't stretched.")]
        public float sprayAspect = 2f;
        [Tooltip("Height of the middle of the paint, above the ground (m).")]
        public float sprayHeight = 1.05f;
        [Tooltip("Height of the middle of the ribbon, above the ground (m).")]
        public float ribbonHeight = 1.8f;
        [Tooltip("How wide the ribbon is (m).")]
        public float ribbonWidth = 0.17f;

        [Tooltip("Measured from the forest's tree models by the builder.")]
        public TrunkShape[] trunkShapes = Array.Empty<TrunkShape>();

        // which tree it's on (synced: every client fits the parts to it)
        [SyncVar(hook = nameof(OnPrototypeChanged))] public string prototype = "";
        [SyncVar(hook = nameof(OnSizeChanged))] public float widthScale = 1f;
        [SyncVar(hook = nameof(OnSizeChanged))] public float heightScale = 1f;
        [SyncVar(hook = nameof(OnSizeChanged))] public float frontAngle;
        /// <summary>
        /// True when TP the Trees is this map's objective: the tree gets the ribbon and bow that say "TP this one".
        /// False on other maps: just the brothers' tag (paint, cans, puddle), for atmosphere.
        /// </summary>
        [SyncVar(hook = nameof(OnObjectiveChanged))] public bool objective = true;

        private TrunkShape _shape;
        private Mesh _sprayMesh, _ribbonMesh, _puddleMesh;
        private Quaternion _tailLeftRest, _tailRightRest;
        private float _phase;

        // the real copy of the tree standing in for the terrain's one (see SwapTree)
        private GameObject _tree;
        private Terrain _swappedFrom;
        private TreeInstance _swappedTree;

        public override void OnStartServer() { SwapTree(); Layout(); }
        public override void OnStartClient() { SwapTree(); Layout(); }

        /// <summary>
        /// Takes this tree out of the terrain (on this machine) and puts a real copy of the same model in its place, with
        /// this object's position, turn and the tree's scale. Everything here is fitted to that copy, so the ribbon and the
        /// paint sit exactly on the bark you see (the terrain's own way of drawing trees can't be matched from outside).
        /// </summary>
        private void SwapTree()
        {
            if (_tree != null || string.IsNullOrEmpty(prototype)) return;
            if (!TerrainTreeSwap.Remove(transform.position, prototype, out Terrain terrain, out TreeInstance removed, out GameObject prefab)) return;
            _swappedFrom = terrain;
            _swappedTree = removed;
            _tree = Instantiate(prefab, transform);
            _tree.name = "Tree (" + prototype + ")";
            _tree.transform.localPosition = Vector3.zero;
            _tree.transform.localRotation = Quaternion.identity;
            _tree.transform.localScale = new Vector3(widthScale, heightScale, widthScale);
            _tree.isStatic = false;
            // TP rolls and their paper hit its branches and leaves, not just the trunk (like every other tree near a throw)
            DonkaPhiPisa.Items.TPTreeCollision.AttachTo(_tree.transform, prototype);
        }
        private void OnPrototypeChanged(string before, string after) => Layout();
        private void OnSizeChanged(float before, float after) => Layout();
        private void OnObjectiveChanged(bool before, bool after) => Layout();

        private void Awake()
        {
            if (tailLeft != null) _tailLeftRest = tailLeft.localRotation;
            if (tailRight != null) _tailRightRest = tailRight.localRotation;
        }

        // =====================================================================
        // The trunk
        // =====================================================================

        public TrunkShape FindShape(string prefabName)
        {
            foreach (TrunkShape s in trunkShapes)
                if (s != null && s.prototype == prefabName) return s;
            return null;
        }

        /// <summary>How far the bark is from the trunk's middle at a model height, in one direction (radians; model size).</summary>
        public static float RadiusAt(TrunkShape s, float modelY, float angle)
        {
            if (s == null || s.radius == null || s.Heights == 0 || s.bins <= 0 || s.radius.Length < s.Heights * s.bins) return 0.12f;
            float f = Mathf.Max(0f, modelY) / Mathf.Max(0.01f, s.step);
            int i = Mathf.Min(Mathf.FloorToInt(f), s.Heights - 1), j = Mathf.Min(i + 1, s.Heights - 1);
            float fy = Mathf.Clamp01(f - i);
            float fb = Mathf.Repeat(angle / (Mathf.PI * 2f), 1f) * s.bins;
            int b0 = Mathf.FloorToInt(fb) % s.bins, b1 = (b0 + 1) % s.bins;
            float fa = fb - Mathf.Floor(fb);
            float low = Mathf.Lerp(s.radius[i * s.bins + b0], s.radius[i * s.bins + b1], fa);
            float high = Mathf.Lerp(s.radius[j * s.bins + b0], s.radius[j * s.bins + b1], fa);
            return Mathf.Lerp(low, high, fy);
        }

        /// <summary>How thick the trunk is on average at a model height (model size).</summary>
        public static float MeanRadiusAt(TrunkShape s, float modelY)
        {
            if (s == null || s.bins <= 0) return 0.12f;
            float sum = 0f;
            for (int b = 0; b < s.bins; b++) sum += RadiusAt(s, modelY, (b + 0.5f) / s.bins * Mathf.PI * 2f);
            return sum / s.bins;
        }

        public static Vector2 CentreAt(TrunkShape s, float modelY)
        {
            if (s == null || s.centre == null || s.centre.Length == 0) return Vector2.zero;
            float f = Mathf.Max(0f, modelY) / Mathf.Max(0.01f, s.step);
            int i = Mathf.Min(Mathf.FloorToInt(f), s.centre.Length - 1), j = Mathf.Min(i + 1, s.centre.Length - 1);
            return Vector2.Lerp(s.centre[i], s.centre[j], Mathf.Clamp01(f - i));
        }

        /// <summary>How thick the trunk is on average at a height above the ground, on this (scaled) tree.</summary>
        public float Radius(float y) => MeanRadiusAt(_shape, y / Mathf.Max(0.1f, heightScale)) * widthScale;

        /// <summary>The bark's distance from the trunk's middle at a height above the ground, in one direction (radians).</summary>
        public float Radius(float y, float angle) => RadiusAt(_shape, y / Mathf.Max(0.1f, heightScale), angle) * widthScale;

        /// <summary>The trunk's middle at a height above the ground, in this object's space.</summary>
        public Vector3 Centre(float y)
        {
            Vector2 c = CentreAt(_shape, y / Mathf.Max(0.1f, heightScale)) * widthScale;
            return new Vector3(c.x, y, c.y);
        }

        private static Vector3 Dir(float degrees) => new Vector3(Mathf.Sin(degrees * Mathf.Deg2Rad), 0f, Mathf.Cos(degrees * Mathf.Deg2Rad));

        // =====================================================================
        // Fitting everything to the tree
        // =====================================================================

        /// <summary>Every game: fits the paint, ribbon, bow, cans, puddle and hit area to this tree's measured trunk.
        /// Runs on spawn and again whenever the synced tree model, size or objective flag changes.</summary>
        public void Layout()
        {
            _shape = FindShape(prototype);
            _phase = (transform.position.x * 0.37f + transform.position.z * 0.11f) % 10f;

            // the paint: as tall as one copy of the letters needs for the trunk's thickness (so they aren't stretched)
            if (spray != null)
            {
                float r = Radius(sprayHeight);
                float h = Mathf.Min(0.6f, 2f * Mathf.PI * r / Mathf.Max(1, sprayCopies) / Mathf.Max(0.1f, sprayAspect));
                Replace(ref _sprayMesh, Band("TPTreeMark_Spray", sprayHeight - h * 0.5f, sprayHeight + h * 0.5f, 8, 0.0015f, sprayCopies, 0f));
                spray.sharedMesh = _sprayMesh;
            }

            // the ribbon and its bow only on the objective's trees (the test label shows on every tagged tree)
            if (ribbon != null) ribbon.gameObject.SetActive(objective);
            if (bow != null) bow.gameObject.SetActive(objective);

            // the ribbon: hugs the trunk, with soft folds; the bow sits on it at the front
            if (ribbon != null && objective)
            {
                Replace(ref _ribbonMesh, Band("TPTreeMark_Ribbon", ribbonHeight - ribbonWidth * 0.5f, ribbonHeight + ribbonWidth * 0.5f, 6, 0.006f, 0, 0.005f));
                ribbon.sharedMesh = _ribbonMesh;
            }
            Vector3 front = Dir(frontAngle);
            if (bow != null)
            {
                bow.localPosition = Centre(ribbonHeight) + front * (Radius(ribbonHeight, frontAngle * Mathf.Deg2Rad) + 0.02f);
                bow.localRotation = Quaternion.LookRotation(front, Vector3.up);
            }
            // the cans and the puddle round the roots
            float rootRadius = Radius(0.25f);
            if (canStanding != null) PlaceOnGround(canStanding, frontAngle + 38f, rootRadius + 0.22f, frontAngle + 140f, false);
            if (canLying != null) PlaceOnGround(canLying, frontAngle - 47f, rootRadius + 0.42f, frontAngle + 65f, true);
            if (cap != null) PlaceOnGround(cap, frontAngle + 78f, rootRadius + 0.55f, frontAngle, false, upsideDown: true);
            if (puddle != null)
            {
                Replace(ref _puddleMesh, Puddle(frontAngle - 8f, rootRadius + 0.2f, 1.15f, 0.85f));
                puddle.sharedMesh = _puddleMesh;
            }

            // what counts as hitting the tree (and catches the paper)
            if (trunkArea != null)
            {
                Vector3 mid = Centre(1.7f);
                trunkArea.direction = 1;
                trunkArea.radius = Radius(1.0f) + 0.08f;
                trunkArea.height = 3.4f;
                trunkArea.center = new Vector3(mid.x, 0.3f + 1.7f, mid.z);
            }
        }

        private void Replace(ref Mesh field, Mesh mesh)
        {
            if (field != null) DestroyMesh(field);
            field = mesh;
        }

        private static void DestroyMesh(Mesh m)
        {
            if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
        }

        private void OnDestroy()
        {
            // the terrain gets its tree back (e.g. the objective was reset); a map change throws the terrain away anyway
            if (_tree != null && _swappedFrom != null) TerrainTreeSwap.Restore(_swappedFrom, _swappedTree);
            if (_sprayMesh != null) DestroyMesh(_sprayMesh);
            if (_ribbonMesh != null) DestroyMesh(_ribbonMesh);
            if (_puddleMesh != null) DestroyMesh(_puddleMesh);
        }

        // ---------------- the ground ----------------

        /// <summary>The ground's height under a point (world), from the terrain (the same on every client).</summary>
        private static float GroundY(Vector3 world, out Vector3 normal)
        {
            normal = Vector3.up;
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (world.x < o.x || world.x > o.x + s.x || world.z < o.z || world.z > o.z + s.z) continue;
                normal = t.terrainData.GetInterpolatedNormal((world.x - o.x) / s.x, (world.z - o.z) / s.z);
                return t.SampleHeight(world) + o.y;
            }
            return world.y;
        }

        /// <summary>Sets a part on the ground round the trunk: <paramref name="angle"/> and <paramref name="distance"/> from its middle.</summary>
        private void PlaceOnGround(Transform part, float angle, float distance, float facing, bool lying, bool upsideDown = false)
        {
            Vector3 local = Centre(0.3f) + Dir(angle) * distance;
            local.y = 0f;
            Vector3 world = transform.TransformPoint(local);
            float ground = GroundY(world, out Vector3 normal);
            Vector3 n = transform.InverseTransformDirection(normal);
            local.y = ground - transform.position.y;
            Quaternion onSlope = Quaternion.FromToRotation(Vector3.up, n);
            Quaternion turn = Quaternion.Euler(0f, facing, 0f);
            if (lying)
            {
                // on its side: lifted by its radius (0.033 m), turned to roll a little downhill
                part.localPosition = local + n * 0.033f;
                part.localRotation = onSlope * turn * Quaternion.Euler(0f, 0f, 90f);
            }
            else if (upsideDown)
            {
                part.localPosition = local + n * 0.061f;
                part.localRotation = onSlope * turn * Quaternion.Euler(180f, 0f, 0f);
            }
            else
            {
                part.localPosition = local - n * 0.004f; // pressed into the dirt a touch
                part.localRotation = onSlope * turn * Quaternion.Euler(Mathf.Sin(_phase * 3.1f) * 4f, 0f, Mathf.Sin(_phase * 1.7f) * 4f); // a little crooked (the same on every client)
            }
        }

        // ---------------- meshes fitted to the trunk ----------------

        /// <summary>
        /// A band round the trunk from <paramref name="y0"/> to <paramref name="y1"/>, following the bark's real shape
        /// (thicker low, thinner high, the trunk's lean), <paramref name="offset"/> out from it. <paramref name="copies"/> &gt; 0:
        /// u wraps that many times round (paint); 0: u runs in metres (ribbon). <paramref name="folds"/> adds soft fabric folds.
        /// </summary>
        private Mesh Band(string name, float y0, float y1, int rows, float offset, int copies, float folds)
        {
            const int seg = Bins * 2;
            int cols = seg + 1;
            var verts = new Vector3[(rows + 1) * cols];
            var uvs = new Vector2[verts.Length];
            float circumference = 2f * Mathf.PI * Radius((y0 + y1) * 0.5f);
            for (int j = 0; j <= rows; j++)
            {
                float v = j / (float)rows, y = Mathf.Lerp(y0, y1, v);
                Vector3 c = Centre(y);
                float edge = Mathf.Abs(v - 0.5f) * 2f; // 0 in the middle, 1 at the edges
                for (int i = 0; i <= seg; i++)
                {
                    float t = i / (float)seg, a = t * Mathf.PI * 2f;
                    // right on the bark in this direction (it follows every flat face of the trunk), never into it
                    float r = Radius(y, a) + offset;
                    float fold = folds * (0.5f + 0.3f * Mathf.Sin(a * 9f + _phase) + 0.2f * Mathf.Sin(a * 23f + _phase * 2f)) * (0.3f + 0.7f * edge * edge);
                    float curl = folds * 0.6f * edge * edge * edge; // the edges lift off the bark a little
                    var n = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    verts[j * cols + i] = c + n * (r + fold + curl);
                    // u runs right-to-left round the angle, which is left-to-right for someone looking at the trunk
                    uvs[j * cols + i] = copies > 0 ? new Vector2((1f - t) * copies, v) : new Vector2((1f - t) * circumference / 0.5f, v);
                }
            }
            var tris = new int[rows * seg * 6];
            int k = 0;
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < seg; i++)
            {
                int a = j * cols + i, b = a + 1, c = a + cols, d = c + 1;
                // facing out (angle increases clockwise seen from above, so this winding faces outward)
                tris[k++] = a; tris[k++] = c; tris[k++] = b;
                tris[k++] = b; tris[k++] = c; tris[k++] = d;
            }
            var mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            FixFacing(mesh, (verts[0] - Centre(y0)).normalized, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Flips the triangles if the first one doesn't face <paramref name="outward"/>.</summary>
        private static void FixFacing(Mesh mesh, Vector3 outward, int firstTri)
        {
            int[] t = mesh.triangles;
            Vector3[] v = mesh.vertices;
            Vector3 n = Vector3.Cross(v[t[firstTri + 1]] - v[t[firstTri]], v[t[firstTri + 2]] - v[t[firstTri]]);
            if (Vector3.Dot(n, outward) >= 0f) return;
            for (int i = 0; i < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
            mesh.triangles = t;
        }

        /// <summary>A puddle of spray paint lying on the ground (following its bumps), next to the roots.</summary>
        private Mesh Puddle(float angle, float distance, float length, float width)
        {
            const int n = 14;
            Vector3 dir = Dir(angle), side = Vector3.Cross(Vector3.up, dir);
            Vector3 middle = Centre(0.3f) + dir * (distance + length * 0.3f);
            middle.y = 0f;
            var verts = new Vector3[(n + 1) * (n + 1)];
            var uvs = new Vector2[verts.Length];
            for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, v = j / (float)n;
                Vector3 local = middle + side * ((u - 0.5f) * width) + dir * ((v - 0.5f) * length);
                Vector3 world = transform.TransformPoint(new Vector3(local.x, 0f, local.z));
                local.y = GroundY(world, out _) - transform.position.y + 0.012f;
                verts[j * (n + 1) + i] = local;
                uvs[j * (n + 1) + i] = new Vector2(u, v);
            }
            var tris = new int[n * n * 6];
            int k = 0;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                tris[k++] = a; tris[k++] = c; tris[k++] = b;
                tris[k++] = b; tris[k++] = c; tris[k++] = d;
            }
            var mesh = new Mesh { name = "TPTreeMark_Puddle" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            FixFacing(mesh, Vector3.up, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------- the ribbon's tails move a little in the wind ----------------

        private void Update()
        {
            if (tailLeft == null || tailRight == null) return;
            float t = Time.time + _phase;
            tailLeft.localRotation = _tailLeftRest * Quaternion.Euler(Mathf.Sin(t * 1.3f) * 4f, 0f, Mathf.Sin(t * 0.83f + 1f) * 5f);
            tailRight.localRotation = _tailRightRest * Quaternion.Euler(Mathf.Sin(t * 1.1f + 2f) * 4f, 0f, Mathf.Sin(t * 0.91f) * 5f);
        }
    }
}
