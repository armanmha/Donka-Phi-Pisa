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
    /// On a tree (TPTreeCollision) the paper doesn't drape like that: it falls from where the roll went onto the branches
    /// and leaves below, and hangs between them, like real TP in a tree.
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
        private bool _lastOnTree; // server: the last bit of paper came to rest on a tree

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
            // the whole target (all its colliders: plaque, head, muzzle...), not just the piece it touched
            Bounds b = target.bounds;
            TPTarget owner = target.GetComponentInParent<TPTarget>();
            if (owner != null)
                foreach (Collider c in owner.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger) b.Encapsulate(c.bounds);
            // straight above where it hit, kept a bit inside the edges so the ray lands on the top, not past it
            float x = ClampInside(contact.x, b.min.x, b.max.x, 0.05f);
            float z = ClampInside(contact.z, b.min.z, b.max.z, 0.05f);
            AddPoint(contact, new Vector3(x, b.max.y + 0.05f, z));
        }

        private static float ClampInside(float v, float min, float max, float margin) =>
            max - min > margin * 2f ? Mathf.Clamp(v, min + margin, max - margin) : (min + max) * 0.5f;

        /// <summary>Adds a bit of paper that leaves the roll at <paramref name="p"/> and falls from <paramref name="dropFrom"/> (default: straight down from p).</summary>
        private void AddPoint(Vector3 p, Vector3? dropFrom = null)
        {
            if (settled) return;
            if (_rng == null) _rng = new System.Random(seed);
            var next = new TPTrailPoint { from = p, rest = RestPoint(dropFrom ?? p, out bool onTree), time = NetworkTime.time };
            // on a tree it just hangs between the branches it fell on (draping looks down from above, which on a tree is
            // the crown, and would pull the paper up to the top)
            if (points.Count > 0 && !onTree && !_lastOnTree) AddDrapePoints(points[points.Count - 1], next);
            points.Add(next);
            _lastOnTree = onTree;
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
        private Vector3 RestPoint(Vector3 p) => RestPoint(p, out _);

        /// <summary>Same, and also says whether it came to rest on a tree's branches or leaves (where it's left as is, not pushed off walls).</summary>
        private Vector3 RestPoint(Vector3 p, out bool onTree)
        {
            bool landed = CastStatic(p + Vector3.up * 0.05f, Vector3.down, 12f, out RaycastHit hit);
            onTree = landed && TPTreeCollision.IsTreeShape(hit.collider);
            Vector3 rest = landed ? hit.point : p;
            if (!onTree) rest = KeepOffWalls(rest); // on a branch it's fine where it is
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
                AddFoldOver(a, b, dy < 0f);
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

        private const float ProfileStep = 0.025f;
        private readonly List<Vector3> _drape = new List<Vector3>();

        /// <summary>
        /// Paper going from a higher surface (the counter, the top of the donkey head) down to a lower one (the floor).
        /// Walks outward from the high point in small steps, looking straight down each time: while there's still
        /// something up there, the paper lies on it (following curves like the head, not cutting through them); at the
        /// first spot where nothing is in the way all the way down, it folds over and hangs straight down from there.
        /// That spot is the object's outline seen from above, so the hanging part never goes through the object.
        /// </summary>
        private void AddFoldOver(TPTrailPoint a, TPTrailPoint b, bool aHigh)
        {
            Vector3 high = aHigh ? a.rest : b.rest, low = aHigh ? b.rest : a.rest;
            Vector3 flat = low - high;
            flat.y = 0f;
            float distance = flat.magnitude;
            // the low point is right under the high one: pick the way it was travelling
            Vector3 dir = distance > 0.01f ? flat / distance : Flat(b.from - a.from);
            float castFrom = high.y + 0.45f; // above, to see surfaces that rise (the head curves up, the ears stick up)

            _drape.Clear();
            Vector3 lastOn = high;
            bool hangs = false;
            Vector3 dropAt = default, floor = default;
            // keep walking past the low point if needed (low point tucked under the object): up to 0.8 m further
            for (float d = ProfileStep; d <= distance + 0.8f; d += ProfileStep)
            {
                Vector3 s = high + dir * d;
                if (!CastStatic(new Vector3(s.x, castFrom, s.z), Vector3.down, 12f, out RaycastHit hit)) return; // a hole: leave it
                if (hit.point.y > low.y + 0.04f)
                {
                    // still on the object: the paper lies on its surface
                    Vector3 on = hit.point + Vector3.up * Lift;
                    if (_drape.Count == 0 || Vector3.Distance(on, _drape[_drape.Count - 1]) > 0.05f) _drape.Add(on);
                    lastOn = on;
                    continue;
                }
                hangs = true;
                dropAt = s;
                floor = hit.point + Vector3.up * Lift;
                break;
            }
            if (!hangs) return;
            // the drop spot must be out in the open, not inside a wall the walk went into
            Vector3 edgeAir = lastOn + Vector3.up * 0.02f;
            Vector3 toDrop = new Vector3(dropAt.x, edgeAir.y, dropAt.z) - edgeAir;
            if (toDrop.sqrMagnitude > 1e-6f && CastStatic(edgeAir, toDrop.normalized, toDrop.magnitude + 0.02f, out _)) return;

            if (_drape.Count == 0 || _drape[_drape.Count - 1] != lastOn) _drape.Add(lastOn);
            _drape.Add(new Vector3(dropAt.x, lastOn.y, dropAt.z)); // folds over the outline...
            _drape.Add(floor);                                       // ...and hangs straight down
            if (!aHigh) _drape.Reverse();
            foreach (Vector3 d in _drape) points.Add(new TPTrailPoint { from = FallFrom(d, b), rest = d, time = b.time });
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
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

        /// <summary>
        /// Client: works out where each bit of paper is right now (falling from the roll to where it rests, plus the bit
        /// still coming off the roll) and rebuilds the ribbon, until the trail is settled and everything has landed.
        /// </summary>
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

        /// <summary>
        /// Builds the flat paper ribbon mesh through <paramref name="pts"/> (making its child object the first time). It lies
        /// flat on surfaces and twists a little where it hangs, the same way every rebuild so it doesn't flicker.
        /// </summary>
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

        /// <summary>
        /// The nearest hit along a ray that paper can rest on, seeing both faces; skips anything that moves and trees' trunk capsules.
        /// </summary>
        private bool CastStatic(Vector3 from, Vector3 dir, float distance, out RaycastHit best)
        {
            best = default;
            if (distance <= 0f) return false;
            // see both faces (tree leaves and thin branches are single-sided), just for these casts
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            int count = Physics.RaycastNonAlloc(from, dir, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            Physics.queriesHitBackfaces = backfaces;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider c = _hits[i].collider;
                if (c.attachedRigidbody != null || c is CharacterController) continue; // items, rolls, players
                if (TPTreeCollision.IsSimpleTreeCollider(c, _hits[i].point)) continue; // a tree's tall trunk capsule: TP uses its real shape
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
