using UnityEngine;

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// The Paddle Tree: where the dead come back. A big old dead birch (like the forest's, only wider) hung with the
    /// paddles of pledges who never made it, with a burned ΔΦΠ plank nailed to it and iron hooks in the trunk.
    /// Hang a dead teammate's paddle on one of the hooks to bring them back (the revive itself comes next).
    /// Built by Tools > Donka Phi Pisa > Revive > Build Paddle Tree; planted somewhere new each match by PaddleTreeSpawner.
    /// </summary>
    public class PaddleTree : MonoBehaviour
    {
        [Tooltip("Where a teammate's paddle hangs on the trunk (an iron hook each; one per player).")]
        public Transform[] hangSpots = new Transform[0];

        [Tooltip("The centre of the trunk at the ground (local), for distance checks.")]
        public Vector3 trunkBase;

        [Tooltip("The trunk's radius at chest height, in metres.")]
        public float trunkRadius = 0.4f;

        /// <summary>The tree in this map (null if none).</summary>
        public static PaddleTree Current { get; private set; }

        private void OnEnable() => Current = this;

        private void OnDisable()
        {
            if (Current == this) Current = null;
        }

        private void Start() => SettleRoots();

        /// <summary>
        /// Every game: sets the stones, candle stubs and wax around the roots on the ground under each of them, so they
        /// don't float or sink on uneven ground (the tree itself is planted by the server).
        /// </summary>
        private void SettleRoots()
        {
            Transform roots = transform.Find("Roots");
            if (roots == null) return;
            foreach (Transform part in roots)
            {
                Vector3 local = part.localPosition;
                float ground = GroundHeight(part.position);
                if (float.IsNaN(ground)) continue;
                // keep its height above the ground as built (built on flat ground at y = 0)
                Vector3 world = part.position;
                world.y = ground + local.y * transform.lossyScale.y;
                part.position = world;
            }
        }

        /// <summary>The terrain's height under a point, or NaN if there's no terrain there.</summary>
        public static float GroundHeight(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            return float.NaN;
        }
    }
}
