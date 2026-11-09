using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// The unrolled TP a thrown roll leaves behind: a paper ribbon that hangs from whatever it hit and trails along
    /// the floor in the direction it was flying. The server spawns it; every game builds the same ribbon from the
    /// synced numbers (same seed = same wiggles), so it matches for everyone, including late joiners.
    /// It stays for the rest of the game (later: trail markers in the forest). Only the newest
    /// <see cref="MaxInScene"/> are kept so a TP war can't tank the frame rate.
    /// </summary>
    public class TPStreamer : NetworkBehaviour
    {
        public const int MaxInScene = 60;

        [SyncVar] public Vector3 direction = Vector3.forward;
        [SyncVar] public Vector3 surfaceNormal = Vector3.up;
        [SyncVar] public float length = 2.5f;
        [SyncVar] public int seed = 1;

        [Tooltip("Paper material (two-sided). Set by the TP Roll setup menu.")]
        public Material paper;
        [Tooltip("Width of the paper ribbon (m). A real roll is ~0.1.")]
        public float width = 0.1f;

        private const float Step = 0.18f;
        private static readonly Queue<TPStreamer> ServerSpawned = new Queue<TPStreamer>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>Server: leave unrolled TP at <paramref name="point"/>.</summary>
        [Server]
        public static void ServerSpawn(GameObject prefab, Vector3 point, Vector3 normal, Vector3 velocity, bool onTarget)
        {
            GameObject go = Instantiate(prefab, point + normal * 0.02f, Quaternion.identity);
            if (!go.TryGetComponent(out TPStreamer s)) { Destroy(go); return; }
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            s.direction = flat.sqrMagnitude > 0.0001f ? flat.normalized : Random.insideUnitCircle.normalized.ToXZ();
            s.surfaceNormal = normal;
            s.length = onTarget ? 3.4f : Random.Range(1.6f, 3f); // TPing the target leaves a good long drape
            s.seed = Random.Range(1, int.MaxValue);
            NetworkServer.Spawn(go);

            ServerSpawned.Enqueue(s);
            while (ServerSpawned.Count > MaxInScene)
            {
                TPStreamer old = ServerSpawned.Dequeue();
                if (old != null) NetworkServer.Destroy(old.gameObject);
            }
        }

        public override void OnStartClient() => Build();

        private void Build()
        {
            var rng = new System.Random(seed);
            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            var points = new List<Vector3>();
            Vector3 p = transform.position;
            float budget = length;

            // hit a wall or something up high: hang down from it first (pushed off a wall so it doesn't clip in)
            bool wall = Mathf.Abs(surfaceNormal.y) < 0.5f;
            if (wall) p += surfaceNormal.normalized * 0.03f;
            float ground = CastDown(p + Vector3.up * 0.05f, 8f, out float g) ? g : p.y;
            points.Add(p);
            if (p.y - ground > 0.2f)
            {
                float phase = (float)rng.NextDouble() * 6.28f;
                Vector3 drift = wall ? surfaceNormal.normalized : dir; // swings out a little as it falls
                while (p.y - ground > Step && budget > 0f)
                {
                    float sway = Mathf.Sin(phase + points.Count * 0.9f) * 0.03f;
                    p += Vector3.down * Step + drift * 0.015f + Vector3.Cross(Vector3.up, dir) * sway * 0.3f;
                    points.Add(p);
                    budget -= Step;
                }
                p.y = ground + 0.004f;
                points.Add(p);
                if (wall) dir = Vector3.ProjectOnPlane(surfaceNormal, Vector3.up).sqrMagnitude > 0.01f
                    ? Vector3.ProjectOnPlane(surfaceNormal, Vector3.up).normalized : dir; // spills away from the wall
            }
            else
            {
                p.y = ground + 0.004f;
                points[0] = p;
            }

            // then trail along the floor, following bumps, stopping at walls
            budget = Mathf.Max(budget, 0.8f);
            float wiggle = (float)rng.NextDouble() * 6.28f;
            while (budget > 0f)
            {
                float turn = Mathf.Sin(wiggle + points.Count * 0.7f) * 0.25f;
                Vector3 stepDir = Quaternion.Euler(0f, turn * Mathf.Rad2Deg * 0.5f, 0f) * dir;
                if (CastStatic(p + Vector3.up * 0.05f, stepDir, Step, out _)) break; // wall
                Vector3 next = p + stepDir * Step;
                if (!CastDown(next + Vector3.up * 0.4f, 1.2f, out float y)) break; // edge of something: stop
                next.y = y + 0.004f + (float)rng.NextDouble() * 0.006f; // a little crumpled
                points.Add(next);
                p = next;
                budget -= Step;
            }

            if (points.Count >= 2) MakeRibbon(points, dir, rng);
        }

        private void MakeRibbon(List<Vector3> points, Vector3 dir, System.Random rng)
        {
            var go = new GameObject("Paper");
            go.transform.SetParent(transform, false); // local identity: vertices below are in this object's space

            int n = points.Count;
            var verts = new Vector3[n * 2];
            var uvs = new Vector2[n * 2];
            var tris = new int[(n - 1) * 6];
            float along = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 fwd = (i < n - 1 ? points[i + 1] - points[i] : points[i] - points[i - 1]);
                if (fwd.sqrMagnitude < 1e-6f) fwd = dir;
                Vector3 side = Vector3.Cross(Vector3.up, fwd);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(Vector3.up, dir); // hanging straight down
                side = Quaternion.AngleAxis(((float)rng.NextDouble() - 0.5f) * 20f, fwd.normalized) * side.normalized;
                Vector3 local = transform.InverseTransformPoint(points[i]);
                Vector3 half = transform.InverseTransformVector(side * (width * 0.5f));
                verts[i * 2] = local - half;
                verts[i * 2 + 1] = local + half;
                if (i > 0) along += Vector3.Distance(points[i], points[i - 1]);
                uvs[i * 2] = new Vector2(0f, along / width);
                uvs[i * 2 + 1] = new Vector2(1f, along / width);
            }
            for (int i = 0; i < n - 1; i++)
            {
                int v = i * 2, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }

            var mesh = new Mesh { name = "TP ribbon" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = paper;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---------------- raycasts against the level only (not players, items or other TP) ----------------

        private bool CastDown(Vector3 from, float distance, out float y)
        {
            y = 0f;
            if (!CastStatic(from, Vector3.down, distance, out RaycastHit hit)) return false;
            y = hit.point.y;
            return true;
        }

        private bool CastStatic(Vector3 from, Vector3 dir, float distance, out RaycastHit best)
        {
            best = default;
            int count = Physics.RaycastNonAlloc(from, dir, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider.GetComponentInParent<NetworkIdentity>() != null) continue; // players, items, rolls
                if (_hits[i].distance < bestDistance) { bestDistance = _hits[i].distance; best = _hits[i]; }
            }
            return bestDistance < float.MaxValue;
        }

        private void OnDestroy()
        {
            MeshFilter f = GetComponentInChildren<MeshFilter>();
            if (f != null && f.sharedMesh != null) Destroy(f.sharedMesh);
        }
    }

    internal static class VectorExtensions
    {
        public static Vector3 ToXZ(this Vector2 v) => new Vector3(v.x, 0f, v.y);
    }
}
