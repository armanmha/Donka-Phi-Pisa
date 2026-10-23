using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>Line-of-sight checks that only count the level as blocking (players, items and NPCs don't).</summary>
    public static class NPCVision
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>True if nothing solid in the level is between the two points.</summary>
        public static bool Clear(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float length = d.magnitude;
            if (length < 0.01f) return true;

            int count = Physics.RaycastNonAlloc(from, d / length, Hits, length, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                // anything networked (players, the NPC, items) doesn't block sight
                if (Hits[i].collider.GetComponentInParent<Mirror.NetworkIdentity>() != null) continue;
                return false;
            }
            return true;
        }

        /// <summary>Flat angle (ignoring up/down) between a facing direction and a direction to something.</summary>
        public static float FlatAngle(Vector3 facing, Vector3 toTarget)
        {
            facing.y = 0f;
            toTarget.y = 0f;
            if (facing.sqrMagnitude < 0.0001f || toTarget.sqrMagnitude < 0.0001f) return 0f;
            return Vector3.Angle(facing, toTarget);
        }
    }
}
