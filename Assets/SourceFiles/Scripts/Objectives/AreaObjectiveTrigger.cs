using DonkaPhiPisa.NPC;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives
{
    /// <summary>
    /// The first time any player walks into this box, reports <c>ObjectiveEvents.Reached(areaId)</c>
    /// (e.g. the tutorial's "Sneak through the laundry room"). Server only; the box is checked by position, no physics.
    /// Put it on an empty GameObject; the box is drawn in the Scene view.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Area Objective Trigger")]
    public class AreaObjectiveTrigger : MonoBehaviour
    {
        [Tooltip("Lowercase id, e.g. \"laundry\". Objectives wait for ObjectiveEvents.Reached(this id).")]
        public string areaId = "laundry";

        [Tooltip("Size of the box, in metres (centred on this object).")]
        public Vector3 size = new Vector3(4f, 2.5f, 4f);

        private bool _reported;
        private float _nextCheck;

        private void Update()
        {
            if (_reported || !NetworkServer.active || Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.2f;

            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                Vector3 local = transform.InverseTransformPoint(p.transform.position + Vector3.up * 0.5f);
                if (Mathf.Abs(local.x) > size.x * 0.5f || Mathf.Abs(local.y) > size.y * 0.5f || Mathf.Abs(local.z) > size.z * 0.5f) continue;

                _reported = true;
                ObjectiveTracker.ServerReport(ObjectiveEvents.Reached(areaId));
                return;
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.2f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, size);
            Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.8f);
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}
