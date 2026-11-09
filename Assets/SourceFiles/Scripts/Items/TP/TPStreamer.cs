using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// The paper trail a thrown TP roll leaves. While the roll is moving, the server adds a point along its path
    /// every few centimetres (synced to everyone), and each game draws a paper ribbon through them up to where the
    /// roll is right now, so you see a tail streaming behind it. When the roll stops, the server works out where
    /// each bit of paper comes to rest (straight down onto whatever is under it, except bits that touched a TP
    /// target, which stay hanging on it) and everyone animates the strip falling into place.
    /// It stays for the rest of the game (later: trail markers in the forest). Only the newest
    /// <see cref="MaxInScene"/> are kept so a TP war can't tank the frame rate.
    /// </summary>
    public class TPStreamer : NetworkBehaviour
    {
        public const int MaxInScene = 60;

        /// <summary>World-space path: where the roll went while flying/rolling; after settling, where the paper rests.</summary>
        public readonly SyncList<Vector3> points = new SyncList<Vector3>();
        [SyncVar] public bool settled;
        [SyncVar] public GameObject roll; // the roll still paying out paper (the ribbon reaches up to it)
        [SyncVar] public int seed = 1;

        [Tooltip("Paper material (two-sided). Set by the TP Roll setup menu.")]
        public Material paper;
        [Tooltip("Width of the paper ribbon (m). A real roll is ~0.1.")]
        public float width = 0.1f;
        [Tooltip("Seconds the strip takes to fall into place once the roll stops.")]
        public float settleTime = 0.6f;

        private static readonly Queue<TPStreamer> ServerSpawned = new Queue<TPStreamer>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        // ---------------- server ----------------

        /// <summary>Server: start a trail at <paramref name="start"/> that follows <paramref name="rollObject"/>.</summary>
        public static TPStreamer ServerBegin(GameObject prefab, Vector3 start, GameObject rollObject)
        {
            GameObject go = Instantiate(prefab, start, Quaternion.identity);
            if (!go.TryGetComponent(out TPStreamer s)) { Destroy(go); return null; }
            s.seed = Random.Range(1, int.MaxValue);
            s.roll = rollObject;
            s.points.Add(start);
            NetworkServer.Spawn(go);

            ServerSpawned.Enqueue(s);
            while (ServerSpawned.Count > MaxInScene)
            {
                TPStreamer old = ServerSpawned.Dequeue();
                if (old != null) NetworkServer.Destroy(old.gameObject);
            }
            return s;
        }

        [Server]
        public void ServerAddPoint(Vector3 p)
        {
            if (!settled) points.Add(p);
        }

        /// <summary>Server: the roll stopped. Drop every point onto what's under it (or leave it on a TP target).</summary>
        [Server]
        public void ServerSettle()
        {
            if (settled) return;
            var rng = new System.Random(seed);
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i];
                if (TPTarget.IsOn(p, 0.3f)) continue; // caught on the donkey head / fan / photo: hangs there
                if (CastStatic(p + Vector3.up * 0.05f, Vector3.down, 12f, out RaycastHit hit))
                    points[i] = hit.point + Vector3.up * (0.004f + (float)rng.NextDouble() * 0.008f); // a little crumpled
            }
            roll = null;
            settled = true;
        }

        private void Update()
        {
            // the roll vanished without finishing (someone picked it up): settle what's there
            if (isServer && !settled && roll == null && points.Count > 0) ServerSettle();
            if (isClient) UpdateRibbon();
        }

        // ---------------- client: drawing ----------------

        private Mesh _mesh;
        private readonly List<Vector3> _shown = new List<Vector3>();
        private Vector3[] _fallFrom;
        private float _settleStart = -1f;
        private bool _drawnSettled, _done;

        public override void OnStartClient()
        {
            _drawnSettled = settled; // joined late: already lying where it landed, no falling animation
            _done = false;
        }

        private void UpdateRibbon()
        {
            if (_done) return;

            if (settled && !_drawnSettled)
            {
                // just settled: animate from where it was drawn to where it rests
                _drawnSettled = true;
                _fallFrom = _shown.ToArray();
                _settleStart = Time.time;
            }

            _shown.Clear();
            if (settled && _settleStart >= 0f && _fallFrom != null && _fallFrom.Length >= points.Count)
            {
                float t = Mathf.Clamp01((Time.time - _settleStart) / Mathf.Max(0.01f, settleTime));
                float fall = t * t; // speeds up like it's falling
                for (int i = 0; i < points.Count; i++) _shown.Add(Vector3.Lerp(_fallFrom[i], points[i], fall));
                if (t >= 1f) _settleStart = -1f;
            }
            else
            {
                for (int i = 0; i < points.Count; i++) _shown.Add(points[i]);
                if (!settled && roll != null) _shown.Add(roll.transform.position); // reaches the roll, live
            }

            BuildMesh(_shown);
            if (settled && _settleStart < 0f) _done = true; // final shape: stop rebuilding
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
                if (Vector3.Dot(side, lastSide) < 0f && i > 0) side = -side;
                lastSide = side;
                float twist = ((float)rng.NextDouble() - 0.5f) * (settled ? 15f : 50f); // flutters more in the air
                if (fwd.sqrMagnitude > 1e-6f) side = Quaternion.AngleAxis(twist, fwd.normalized) * side;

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

        // ---------------- raycasts against the level only (not players, items or rolls) ----------------

        private bool CastStatic(Vector3 from, Vector3 dir, float distance, out RaycastHit best)
        {
            best = default;
            int count = Physics.RaycastNonAlloc(from, dir, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider.GetComponentInParent<NetworkIdentity>() != null) continue;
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
