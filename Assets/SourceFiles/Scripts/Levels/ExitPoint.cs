using UnityEngine;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// One of a map's possible exits (3-4 near the edge; Tools > Donka Phi Pisa > Levels > Suggest Exit Points For
    /// Open Scene picks good spots). Each match the host picks one and the brothers' Pledge Van waits there, dark,
    /// until the night's work is done. The van parks along this object's forward (blue arrow), with its sliding door
    /// on the right (green box: inside the van, where the whole team must be to leave). The van outline turns red if the ground there is too bumpy.
    /// </summary>
    public class ExitPoint : MonoBehaviour
    {
        [Tooltip("The scene loaded when the team leaves from here. Must be in File > Build Profiles' scene list.")]
        public string nextScene = "Camp";

        // how level the ground under the van and the team must be
        public const float MaxSlope = 7f, MaxBump = 0.18f;          // for suggesting a spot
        public const float RuntimeMaxSlope = 10f, RuntimeMaxBump = 0.3f; // a saved spot worse than this is skipped in play

        /// <summary>
        /// Measures the ground under the van and where the team stands (the van's footprint plus the door side, with a
        /// metre spare): fits a plane to it. <paramref name="slope"/> is that plane's tilt in degrees, <paramref name="bump"/>
        /// the most the ground rises above or dips below it (in metres), <paramref name="height"/> the plane's height at
        /// <paramref name="pos"/>. False if there's no terrain under it.
        /// </summary>
        public static bool MeasureGround(Vector3 pos, float yaw, out float height, out Vector3 normal, out float slope, out float bump)
        {
            height = pos.y; normal = Vector3.up; slope = 0f; bump = 0f;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            var samples = new System.Collections.Generic.List<Vector3>(176);
            for (float x = -1.6f; x <= 3.41f; x += 0.5f)
            for (float z = -3.6f; z <= 3.41f; z += 0.5f)
            {
                float h = TerrainHeight(pos + rot * new Vector3(x, 0f, z));
                if (float.IsNaN(h)) return false;
                samples.Add(new Vector3(x, h, z));
            }
            // least-squares plane h = a + b x + c z (in the van's own x/z)
            double n = samples.Count, sx = 0, sz = 0, sxx = 0, sxz = 0, szz = 0, sh = 0, sxh = 0, szh = 0;
            foreach (Vector3 q in samples)
            {
                sx += q.x; sz += q.z; sxx += q.x * q.x; sxz += q.x * q.z; szz += q.z * q.z;
                sh += q.y; sxh += q.x * q.y; szh += q.z * q.y;
            }
            double Det(double a1, double b1, double c1, double a2, double b2, double c2, double a3, double b3, double c3) =>
                a1 * (b2 * c3 - c2 * b3) - b1 * (a2 * c3 - c2 * a3) + c1 * (a2 * b3 - b2 * a3);
            double d = Det(n, sx, sz, sx, sxx, sxz, sz, sxz, szz);
            if (System.Math.Abs(d) < 1e-9) return false;
            float pa = (float)(Det(sh, sx, sz, sxh, sxx, sxz, szh, sxz, szz) / d);
            float pb = (float)(Det(n, sh, sz, sx, sxh, sxz, sz, szh, szz) / d);
            float pc = (float)(Det(n, sx, sh, sx, sxx, sxh, sz, sxz, szh) / d);
            foreach (Vector3 q in samples) bump = Mathf.Max(bump, Mathf.Abs(q.y - (pa + pb * q.x + pc * q.z)));
            height = pa;
            normal = rot * new Vector3(-pb, 1f, -pc).normalized;
            slope = Vector3.Angle(Vector3.up, normal);
            return true;
        }

        /// <summary>The terrain's height under <paramref name="p"/>, or NaN when no terrain covers that spot.</summary>
        private static float TerrainHeight(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            return float.NaN;
        }

        private void OnDrawGizmos()
        {
            bool rough = MeasureGround(transform.position, transform.eulerAngles.y, out _, out _, out float slope, out float bump)
                         && (slope > MaxSlope || bump > MaxBump);
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            Gizmos.color = rough ? new Color(1f, 0.25f, 0.2f, 0.9f) : new Color(0.85f, 0.82f, 0.7f, 0.8f); // red: too bumpy
            Gizmos.DrawWireCube(new Vector3(0f, 1.52f, -0.12f), new Vector3(2.05f, 2.2f, 5.7f)); // the van
            Gizmos.color = new Color(0.3f, 1f, 0.45f, 0.6f);
            Gizmos.DrawWireCube(new Vector3(0f, 1.43f, -1.2f), new Vector3(1.8f, 1.9f, 3.4f));     // inside: where the team must be to leave
            Gizmos.color = new Color(0.3f, 0.6f, 1f);
            Gizmos.DrawLine(new Vector3(0f, 0.3f, 2.6f), new Vector3(0f, 0.3f, 4.5f));
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
