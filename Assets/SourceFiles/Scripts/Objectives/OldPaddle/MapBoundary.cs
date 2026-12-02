using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// The playable area of a map, from its invisible walls (everything under an object named "InvisibleWalls").
    ///
    /// Works top-down (X/Z only), so height never matters: the walls are tall boxes but don't reach down into
    /// the low ground, and a 3D check could slip under them. A spot is inside when:
    ///   - the straight line from the spawn point to it crosses no wall, and
    ///   - looking out from it in 12 directions, every direction hits a wall (outside the ring, some directions
    ///     run off into nothing).
    /// </summary>
    public class MapBoundary
    {
        private readonly List<(Vector2 a, Vector2 b)> _walls = new List<(Vector2, Vector2)>();
        private const int Directions = 12;
        private const float Far = 5000f;

        public bool HasWalls => _walls.Count > 0;
        public HashSet<Collider> WallColliders { get; } = new HashSet<Collider>();

        /// <summary>Scans the open scene(s) for the solid colliders under "InvisibleWalls" and turns each into a flat wall line.</summary>
        public static MapBoundary Find()
        {
            var result = new MapBoundary();
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "InvisibleWalls") continue;
                foreach (Collider c in t.GetComponentsInChildren<Collider>(true))
                {
                    if (c.isTrigger) continue;
                    result.WallColliders.Add(c);
                    result.AddWall(c);
                }
            }
            return result;
        }

        /// <summary>Adds one wall as a top-down line: along a box's longer side, or corner to corner of any other collider's
        /// bounds.</summary>
        private void AddWall(Collider c)
        {
            if (c is BoxCollider box)
            {
                // the wall runs along the box's longer horizontal side
                Vector3 s = Vector3.Scale(box.size, c.transform.lossyScale);
                Vector3 half = Mathf.Abs(s.x) >= Mathf.Abs(s.z)
                    ? new Vector3(box.size.x * 0.5f, 0f, 0f)
                    : new Vector3(0f, 0f, box.size.z * 0.5f);
                Vector3 a = c.transform.TransformPoint(box.center - half);
                Vector3 b = c.transform.TransformPoint(box.center + half);
                _walls.Add((new Vector2(a.x, a.z), new Vector2(b.x, b.z)));
            }
            else
            {
                Bounds bb = c.bounds;
                _walls.Add((new Vector2(bb.min.x, bb.min.z), new Vector2(bb.max.x, bb.max.z)));
            }
        }

        /// <summary>True if <paramref name="point"/> is inside the walls (always true on a map without walls).</summary>
        public bool Inside(Vector3 point, Vector3 spawn)
        {
            if (_walls.Count == 0) return true;
            var p = new Vector2(point.x, point.z);
            if (Crosses(new Vector2(spawn.x, spawn.z), p)) return false;
            for (int i = 0; i < Directions; i++)
            {
                float a = (i + 0.5f) / Directions * Mathf.PI * 2f;
                if (!Crosses(p, p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Far)) return false; // escapes: outside
            }
            return true;
        }

        /// <summary>Flat distance (metres) from <paramref name="point"/> to the nearest invisible wall; infinity without walls.</summary>
        public float DistanceToWalls(Vector3 point)
        {
            var p = new Vector2(point.x, point.z);
            float best = float.PositiveInfinity;
            foreach ((Vector2 a, Vector2 b) in _walls)
            {
                Vector2 ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        /// <summary>The nearest invisible wall: its direction (flat, normalised) and the closest point on it.</summary>
        public bool NearestWall(Vector3 point, out Vector3 direction, out Vector3 closest)
        {
            direction = Vector3.forward;
            closest = point;
            var p = new Vector2(point.x, point.z);
            float best = float.PositiveInfinity;
            foreach ((Vector2 a, Vector2 b) in _walls)
            {
                Vector2 ab = b - a;
                if (ab.sqrMagnitude < 1e-6f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                Vector2 c = a + ab * t;
                float d = Vector2.Distance(p, c);
                if (d < best)
                {
                    best = d;
                    direction = new Vector3(ab.x, 0f, ab.y).normalized;
                    closest = new Vector3(c.x, point.y, c.y);
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        private bool Crosses(Vector2 p, Vector2 q)
        {
            foreach ((Vector2 a, Vector2 b) in _walls)
                if (SegmentsCross(p, q, a, b)) return true;
            return false;
        }

        /// <summary>True if line p-q crosses line a-b (parallel lines never count as crossing).</summary>
        private static bool SegmentsCross(Vector2 p, Vector2 q, Vector2 a, Vector2 b)
        {
            Vector2 r = q - p, s = b - a;
            float denom = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(denom) < 1e-6f) return false;
            Vector2 ap = a - p;
            float t = (ap.x * s.y - ap.y * s.x) / denom;
            float u = (ap.x * r.y - ap.y * r.x) / denom;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }
    }
}
