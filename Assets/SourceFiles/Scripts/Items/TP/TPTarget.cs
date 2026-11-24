using System.Collections.Generic;
using DonkaPhiPisa.Objectives;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Something worth TPing (the mounted donkey head, the ceiling fan, a composite photo...).
    /// A TP roll that lands within <see cref="hitRadius"/> of it counts as a hit: the server reports
    /// <c>ObjectiveEvents.TPHit(targetId)</c> (and <c>ObjectiveEvents.TPBonus</c> for bonus targets) the first time,
    /// and the thrower gets <see cref="hitMessage"/>. The aim marker turns green over it.
    /// Plain scene object: no networking needed (every game has the same scene).
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/TP Target")]
    public class TPTarget : MonoBehaviour
    {
        [Tooltip("Lowercase id, e.g. \"donkey_head\". Objectives wait for ObjectiveEvents.TPHit(this id).")]
        public string targetId = "donkey_head";

        [Tooltip("How close (m) to the object a roll has to land to count. Big = forgiving.")]
        public float hitRadius = 0.9f;

        [Tooltip("Bonus targets also count toward the optional \"TP the kitchen\" order.")]
        public bool bonus;

        [Tooltip("Shown to whoever hits it (the first time). Empty = nothing (the default: the objective list shows it).")]
        public string hitMessage = "";

        [Tooltip("Optional: the area that counts as the object (e.g. a collider around a tree trunk). Empty = its renderers.")]
        public Collider hitArea;

        private static readonly List<TPTarget> All = new List<TPTarget>();
        private bool _hit; // server: already counted

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        /// <summary>The object's visible box, so the hit area follows its shape (a wide fan, a tall photo...).</summary>
        public Bounds VisualBounds
        {
            get
            {
                if (hitArea != null) return hitArea.bounds;
                Renderer[] renderers = GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return new Bounds(transform.position, Vector3.one * 0.2f);
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                return b;
            }
        }

        public float DistanceTo(Vector3 point) => Vector3.Distance(VisualBounds.ClosestPoint(point), point);

        /// <summary>The closest target a roll landing at <paramref name="point"/> would hit, or null.</summary>
        public static TPTarget FindHit(Vector3 point)
        {
            TPTarget best = null;
            float bestDistance = float.MaxValue;
            foreach (TPTarget t in All)
            {
                if (t == null) continue;
                float d = t.DistanceTo(point);
                if (d <= t.hitRadius && d < bestDistance) { best = t; bestDistance = d; }
            }
            return best;
        }

        /// <summary>True if <paramref name="point"/> is within <paramref name="margin"/> of any target (paper there stays hanging on it).</summary>
        public static bool IsOn(Vector3 point, float margin)
        {
            foreach (TPTarget t in All)
                if (t != null && t.DistanceTo(point) <= margin) return true;
            return false;
        }

        /// <summary>Server: a roll landed on it. Returns the message for the thrower ("" if it was already hit).</summary>
        public string ServerOnHit()
        {
            if (_hit) return "";
            _hit = true;
            ObjectiveTracker.ServerReport(ObjectiveEvents.TPHit(targetId));
            if (bonus) ObjectiveTracker.ServerReport(ObjectiveEvents.TPBonus);
            return hitMessage;
        }

        private void OnDrawGizmosSelected()
        {
            Bounds b = VisualBounds;
            Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.6f);
            Gizmos.DrawWireCube(b.center, b.size + Vector3.one * (hitRadius * 2f));
        }
    }
}
