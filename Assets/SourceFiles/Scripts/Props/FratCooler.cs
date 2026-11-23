using UnityEngine;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// The beat-up frat cooler the brothers left at the team's spawn (forest maps). The host puts it in front of the
    /// spawn area and sets the night's tools and a couple of party leftovers on its lid
    /// (DonkaPhiPisa.Objectives.OldPaddle.PaddlePieceSpawner). This component only does the looks:
    /// fits the lantern and cans to the ground, and makes the lantern's batteries sound a bit tired.
    /// </summary>
    public class FratCooler : MonoBehaviour
    {
        public const string PrefabResource = "Props/Frat Cooler";

        [Tooltip("Where items are set down on the lid.")]
        public Transform[] lidSlots = new Transform[0];

        [Header("Lantern")]
        [Tooltip("Every so often the lantern dims for a moment, like its batteries are low.")]
        public float dipEvery = 9f;

        private Light _lantern;
        private float _base, _nextDip, _dipUntil, _dipDepth;

        private void Start()
        {
            // the lantern and the cans stand on the ground by themselves, so fit them to it (same on every game)
            foreach (Transform t in transform)
                if (t.name.StartsWith("Lantern") || t.name.StartsWith("Can")) SettleOnGround(t);

            Transform l = transform.Find("Lantern/Light");
            if (l != null && l.TryGetComponent(out _lantern)) _base = _lantern.intensity;
            _nextDip = Time.time + Random.Range(dipEvery * 0.5f, dipEvery * 1.5f);
        }

        private void Update()
        {
            if (_lantern == null) return;
            if (DonkaPhiPisa.UI.GameSettings.ReduceFlashing) { _lantern.intensity = _base; return; }
            if (Time.time >= _nextDip)
            {
                _dipUntil = Time.time + Random.Range(0.08f, 0.5f);
                _dipDepth = Random.Range(0.35f, 0.75f);
                _nextDip = _dipUntil + Random.Range(dipEvery * 0.4f, dipEvery * 1.6f);
            }
            float k = Time.time < _dipUntil ? 1f - _dipDepth * (0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 30f, 0f)) : 1f;
            _lantern.intensity = _base * k;
        }

        private void SettleOnGround(Transform t)
        {
            // keep how high it sits above the cooler's own ground level (a can lying down vs standing)
            float lift = t.localPosition.y;
            Vector3 p = t.position;
            float g = GroundAt(p);
            if (float.IsNaN(g)) return;
            t.position = new Vector3(p.x, g + lift, p.z);
        }

        private float GroundAt(Vector3 p)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            foreach (RaycastHit hit in Physics.RaycastAll(p + Vector3.up * 5f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform)) return hit.point.y;
            return float.NaN;
        }
    }
}
