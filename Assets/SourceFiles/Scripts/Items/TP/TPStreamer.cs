using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>One bit of the paper trail: where it left the roll, where it comes to rest, and when it left.</summary>
    public struct TPTrailPoint
    {
        public Vector3 from;
        public Vector3 rest;
        public double time; // NetworkTime.time when it left the roll
    }

    /// <summary>
    /// The paper trail a thrown TP roll leaves. Every few centimetres of travel the server adds a point: where the
    /// roll is, and where that bit of paper will land (straight down onto the level; where the roll hit a TP target,
    /// over the top of the target, see ServerCatchOn). Every game then animates each bit falling from where it left the roll to where it rests, so
    /// the paper falls as it comes off the roll instead of hanging in the air. Same data for everyone, late joiners too.
    ///
    /// To keep the paper from cutting through things, the server adds extra points where the trail goes over an
    /// edge (it drapes over the counter's edge instead of slicing through the corner) or over something small
    /// in between, keeps it off walls, and lifts it a hair above every surface.
    /// It stays for the rest of the game. Only the newest <see cref="MaxInScene"/> are kept.
    /// </summary>
    public class TPStreamer : NetworkBehaviour
    {
        public const int MaxInScene = 60;

        public readonly SyncList<TPTrailPoint> points = new SyncList<TPTrailPoint>();
        /// <summary>The roll has stopped paying out paper.</summary>
        [SyncVar] public bool settled;
        [SyncVar] public GameObject roll; // the roll still paying out paper (the ribbon reaches up to it)
        [SyncVar] public int seed = 1;

        [Tooltip("Paper material (two-sided). Set by the TP Roll setup menu.")]
        public Material paper;
        [Tooltip("Width of the paper ribbon (m). A real roll is ~0.1.")]
        public float width = 0.1f;

        [Header("Falling")]
        [Tooltip("How fast paper falls at most (m/s). Paper is floaty: lower = drifts down slower.")]
        public float fallSpeed = 3.5f;
        public float fallGravity = 9.8f;

        /// <summary>How far above a surface the paper lies, so it never sinks into or flickers with the floor.</summary>
        private const float Lift = 0.012f;

        private static readonly Queue<TPStreamer> ServerSpawned = new Queue<TPStreamer>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private System.Random _rng;

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>Server only: start a trail at <paramref name="start"/> that follows <paramref name="rollObject"/>.</summary>
        public static TPStreamer ServerBegin(GameObject prefab, Vector3 start, GameObject rollObject)
        {
            GameObject go = Instantiate(prefab, start, Quaternion.identity);
            if (!go.TryGetComponent(out TPStreamer s)) { Destroy(go); return null; }
            s.seed = Random.Range(1, int.MaxValue);
            s.roll = rollObject;
            s._rng = new System.Random(s.seed);
            s.AddPoint(start);
            NetworkServer.Spawn(go);

            ServerSpawned.Enqueue(s);
            while (ServerSpawned.Count > MaxInScene)
            {
                TPStreamer old = ServerSpawned.Dequeue();
                if (old != null) NetworkServer.Destroy(old.gameObject);
            }
            return s;
        }

        /// <summary>Server: paper leaves the roll at <paramref name="p"/>.</summary>
        [Server]
        public void ServerAddPoint(Vector3 p) => AddPoint(p);

        /// <summary>
        /// Server: the roll hit <paramref name="target"/> at <paramref name="contact"/>. The paper there gets caught
        /// over the target's top (the donkey head, the fan blades) and hangs down from it, instead of falling to the floor.
        /// </summary>
        [Server]
        public void ServerCatchOn(Vector3 contact, Collider target)
        {
            if (settled || target == null) return;
            Bounds b = target.bounds;
            // straight above where it hit, kept a bit inside the edges so the ray lands on the top, not past it
            float x = Mathf.Clamp(contact.x, b.min.x + 0.05f, b.max.x - 0.05f);
            float z = Mathf.Clamp(contact.z, b.min.z + 0.05f, b.max.z - 0.05f);
            AddPoint(contact, new Vector3(x, b.max.y + 0.05f, z));
        }

        /// <summary>Adds a bit of paper that leaves the roll at <paramref name="p"/> and falls from <paramref name="dropFrom"/> (default: straight down from p).</summary>
        private void AddPoint(Vector3 p, Vector3? dropFrom = null)
        {
            if (settled) return;
            if (_rng == null) _rng = new System.Random(seed);
            var next = new TPTrailPoint { from = p, rest = RestPoint(dropFrom ?? p), time = NetworkTime.time };
            if (points.Count > 0) AddDrapePoints(points[points.Count - 1], next);
            points.Add(next);
        }

        /// <summary>Server: the roll stopped (or was picked up). The trail is complete.</summary>
        [Server]
        public void ServerSettle()
        {
            if (settled) return;
            roll = null;
            settled = true;
        }

        /// <summary>Where paper dropped at <paramref name="p"/> ends up: on the first solid thing below, off walls.</summary>
        private Vector3 RestPoint(Vector3 p)
        {
            Vector3 rest = CastStatic(p + Vector3.up * 0.05f, Vector3.down, 12f, out RaycastHit hit) ? hit.point : p;
            rest = KeepOffWalls(rest);
            return rest + Vector3.up * (Lift + (float)_rng.NextDouble() * 0.006f); // a little crumpled
        }

        /// <summary>Pushes a resting point away from walls/objects beside it, so the ribbon's edges don't poke into them.</summary>
        private Vector3 KeepOffWalls(Vector3 rest)
        {
            float need = width * 0.6f;
            Vector3 probe = rest + Vector3.up * 0.03f;
            foreach (Vector3 dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                if (CastStatic(probe, dir, need, out RaycastHit hit) && Mathf.Abs(hit.normal.y) < 0.5f)
                    rest += hit.normal * (need - hit.distance);
            return rest;
        }

        /// <summary>
        /// Server: between two resting points, add what the paper needs to lie over the level without cutting through it:
        /// over an edge (counter -> floor) it bends at the edge and hangs down; over something small (a cup) it goes over the top.
        /// </summary>
        private void AddDrapePoints(TPTrailPoint a, TPTrailPoint b)
        {
            float dy = b.rest.y - a.rest.y;
            if (Mathf.Abs(dy) >= 0.05f)
            {
                // a step: find the edge between the high surface and the low one
                bool aHigh = dy < 0f;
                Vector3 high = aHigh ? a.rest : b.rest, low = aHigh ? b.rest : a.rest;
                float onHigh = 0f, offHigh = 1f; // fraction of the way from high to low
                for (int i = 0; i < 7; i++)
                {
                    float t = (onHigh + offHigh) * 0.5f;
                    Vector3 s = Vector3.Lerp(high, low, t);
                    s.y = high.y + 0.03f;
                    if (CastStatic(s, Vector3.down, 0.1f, out _)) onHigh = t; else offHigh = t;
                }
                Vector3 flat = low - high;
                flat.y = 0f;
                Vector3 outward = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.zero;
                Vector3 edge = Vector3.Lerp(high, low, onHigh);
                Vector3 top = new Vector3(edge.x, high.y, edge.z);
                Vector3 bend = top + outward * 0.02f;                                   // just past the edge, still at the top
                Vector3 bottom = new Vector3(bend.x, low.y, bend.z) + outward * 0.02f;  // hangs straight down
                if (CastStatic(bend + Vector3.up * 0.02f, Vector3.down, bend.y - low.y - 0.01f, out _))
                    bottom = RestPoint(bend + outward * 0.02f); // something under the edge (a stool, a box): land on that
                Vector3[] drape = aHigh ? new[] { top, bend, bottom } : new[] { bottom, bend, top };
                foreach (Vector3 d in drape) points.Add(new TPTrailPoint { from = FallFrom(d, b), rest = d, time = b.time });
                return;
            }

            // level: if something small sits between them, go over the top of it
            Vector3 lift = Vector3.up * 0.01f;
            float gap = Vector3.Distance(a.rest, b.rest);
            if (gap > 1e-4f && CastStatic(a.rest + lift, (b.rest - a.rest) / gap, gap, out _))
            {
                Vector3 mid = (a.rest + b.rest) * 0.5f;
                Vector3 over = RestPoint(new Vector3(mid.x, Mathf.Max(a.from.y, b.from.y, mid.y + 0.5f), mid.z));
                points.Add(new TPTrailPoint { from = FallFrom(over, b), rest = over, time = b.time });
            }
        }

        /// <summary>Extra points start falling from the height the roll was at, like the rest of the paper.</summary>
        private static Vector3 FallFrom(Vector3 rest, TPTrailPoint like) => new Vector3(rest.x, Mathf.Max(rest.y, like.from.y), rest.z);

        private void Update()
        {
            // the roll vanished without finishing (someone picked it up): the trail is what's there
            if (isServer && !settled && roll == null && points.Count > 0) ServerSettle();
            if (isClient) UpdateRibbon();
        }

        // =====================================================================
        // Client: drawing
        // =====================================================================

        private Mesh _mesh;
        private readonly List<Vector3> _shown = new List<Vector3>();
        private bool _done;

        /// <summary>How far paper has fallen <paramref name="t"/> seconds after leaving the roll (speeds up, then drifts).</summary>
        private float Fallen(float t)
        {
            if (t <= 0f) return 0f;
            float g = Mathf.Max(0.1f, fallGravity), vMax = Mathf.Max(0.1f, fallSpeed);
            float tMax = vMax / g;
            return t < tMax ? 0.5f * g * t * t : 0.5f * g * tMax * tMax + vMax * (t - tMax);
        }

        private void UpdateRibbon()
        {
            if (_done) return;
            double now = NetworkTime.time;
            bool falling = false;

            _shown.Clear();
            for (int i = 0; i < points.Count; i++)
            {
                TPTrailPoint p = points[i];
                float drop = p.from.y - p.rest.y;
                float fallen = Fallen((float)(now - p.time));
                if (fallen >= drop) { _shown.Add(p.rest); continue; }
                falling = true;
                float k = drop > 1e-4f ? fallen / drop : 1f;
                _shown.Add(new Vector3(Mathf.Lerp(p.from.x, p.rest.x, k), p.from.y - fallen, Mathf.Lerp(p.from.z, p.rest.z, k)));
            }
            if (!settled && roll != null) _shown.Add(roll.transform.position); // the bit still coming off the roll

            BuildMesh(_shown);
            if (settled && roll == null && !falling) _done = true; // final shape: stop rebuilding
        }

        private void BuildMesh(List<Vector3> pts)
        {
            if (pts.Count < 2) return;
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "TP ribbon" };
                _mesh.MarkDynamic();
                var go = new GameObject("Paper");
                go.transform.SetParent(transform, false); // vertices below are in this object's space
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                MeshRenderer r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = paper;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            int n = pts.Count;
            var verts = new Vector3[n * 2];
            var uvs = new Vector2[n * 2];
            var tris = new int[(n - 1) * 6];
            var rng = new System.Random(seed); // same twist every rebuild, so it doesn't flicker
            Vector3 lastSide = Vector3.right;
            float along = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 fwd = i < n - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1];
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                // hanging straight down: keep the previous width direction so the ribbon doesn't flip
                side = side.sqrMagnitude < 1e-5f ? lastSide : side.normalized;
                if (i > 0 && Vector3.Dot(side, lastSide) < 0f) side = -side;
                lastSide = side;
                // lying flat it stays flat (a twist would dip an edge into the floor); hanging it can turn a little
                bool flat = fwd.sqrMagnitude > 1e-6f && Mathf.Abs(fwd.normalized.y) < 0.3f;
                float twist = ((float)rng.NextDouble() - 0.5f) * (flat ? 0f : 30f);
                if (twist != 0f) side = Quaternion.AngleAxis(twist, fwd.normalized) * side;

                Vector3 local = transform.InverseTransformPoint(pts[i]);
                Vector3 half = transform.InverseTransformVector(side * (width * 0.5f));
                verts[i * 2] = local - half;
                verts[i * 2 + 1] = local + half;
                if (i > 0) along += Vector3.Distance(pts[i], pts[i - 1]);
                uvs[i * 2] = new Vector2(0f, along / width);
                uvs[i * 2 + 1] = new Vector2(1f, along / width);
            }
            for (int i = 0; i < n - 1; i++)
            {
                int v = i * 2, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }

            _mesh.Clear();
            _mesh.vertices = verts;
            _mesh.uv = uvs;
            _mesh.triangles = tris;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        // =====================================================================
        // Raycasts against solid things only (not players, NPCs, items or rolls, which move)
        // =====================================================================

        private bool CastStatic(Vector3 from, Vector3 dir, float distance, out RaycastHit best)
        {
            best = default;
            if (distance <= 0f) return false;
            int count = Physics.RaycastNonAlloc(from, dir, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider c = _hits[i].collider;
                if (c.attachedRigidbody != null || c is CharacterController) continue; // items, rolls, players
                if (c.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null) continue; // frat brothers
                if (_hits[i].distance < bestDistance) { bestDistance = _hits[i].distance; best = _hits[i]; }
            }
            return bestDistance < float.MaxValue;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
