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

        private class Lamp { public Light light; public float baseIntensity, nextDip, dipUntil, dipDepth; }
        private readonly System.Collections.Generic.List<Lamp> _lamps = new System.Collections.Generic.List<Lamp>();

        private void Start()
        {
            // the lantern and the cans stand on the ground by themselves, so fit them to it (same on every game)
            foreach (Transform t in transform)
                if (t.name.StartsWith("Lantern") || t.name.StartsWith("Can")) SettleOnGround(t);

            // every lantern dims on its own schedule
            foreach (Transform t in transform)
            {
                if (!t.name.StartsWith("Lantern")) continue;
                Transform l = t.Find("Light");
                if (l == null || !l.TryGetComponent(out Light light)) continue;
                _lamps.Add(new Lamp { light = light, baseIntensity = light.intensity,
                    nextDip = Time.time + Random.Range(dipEvery * 0.3f, dipEvery * 1.5f) });
            }
        }

        /// <summary>Now and then dims each lantern for a moment with a flicker (steady with Reduce Flashing on).</summary>
        private void Update()
        {
            foreach (Lamp lamp in _lamps)
            {
                if (lamp.light == null) continue;
                if (DonkaPhiPisa.UI.GameSettings.ReduceFlashing) { lamp.light.intensity = lamp.baseIntensity; continue; }
                if (Time.time >= lamp.nextDip)
                {
                    lamp.dipUntil = Time.time + Random.Range(0.08f, 0.5f);
                    lamp.dipDepth = Random.Range(0.35f, 0.75f);
                    lamp.nextDip = lamp.dipUntil + Random.Range(dipEvery * 0.4f, dipEvery * 1.6f);
                }
                float k = Time.time < lamp.dipUntil
                    ? 1f - lamp.dipDepth * (0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 30f, lamp.baseIntensity))
                    : 1f;
                lamp.light.intensity = lamp.baseIntensity * k;
            }
        }

        /// <summary>Moves a lantern or can up or down onto the ground under it.</summary>
        private void SettleOnGround(Transform t)
        {
            // keep how high it sits above the cooler's own ground level (a can lying down vs standing)
            float lift = t.localPosition.y;
            Vector3 p = t.position;
            float g = GroundAt(p);
            if (float.IsNaN(g)) return;
            t.position = new Vector3(p.x, g + lift, p.z);
        }

        /// <summary>The ground's height under p: the terrain, or else the first thing below that isn't part of the cooler. NaN if
        /// nothing.</summary>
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
