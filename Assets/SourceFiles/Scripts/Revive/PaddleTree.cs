using UnityEngine;

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// The Paddle Tree: where the dead come back. A big old dead birch (like the forest's, only wider) hung with the
    /// paddles of pledges who never made it, with a burned ΔΦΠ plank nailed to it and iron hooks in the trunk.
    /// Hang a dead teammate's paddle on one of the hooks to bring them back (the revive itself comes next).
    /// Built by Tools > Donka Phi Pisa > Revive > Build Paddle Tree.
    /// </summary>
    public class PaddleTree : MonoBehaviour
    {
        [Tooltip("Where a teammate's paddle hangs on the trunk (an iron hook each; one per player).")]
        public Transform[] hangSpots = new Transform[0];

        [Tooltip("The centre of the trunk at the ground (local), for distance checks.")]
        public Vector3 trunkBase;

        [Tooltip("The trunk's radius at chest height, in metres.")]
        public float trunkRadius = 0.4f;
    }
}
