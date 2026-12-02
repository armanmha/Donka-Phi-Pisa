using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Makes an item lying on the ground easy to spot in the dark: it glows softly (its own material lit up) and throws
    /// a small pool of pulsing light around itself. Batteries do this, so a player whose flashlight is dying can find one.
    /// Added by <see cref="WorldItem"/> on every game for the items in <see cref="Glowing"/>; purely visual.
    /// </summary>
    public class PickupGlow : MonoBehaviour
    {
        /// <summary>Items that glow on the ground, and their colour.</summary>
        private static readonly (string id, Color colour)[] Glowing =
        {
            ("battery", new Color(0.45f, 1f, 0.35f)), // charged green
        };

        public Color colour = new Color(0.45f, 1f, 0.35f);
        [Tooltip("Seconds per pulse.")]
        public float pulse = 1.8f;

        private Light _light;
        private Material[] _lit;
        private float _offset;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        /// <summary>Adds the glow to <paramref name="item"/> if it's one of the glowing kinds.</summary>
        public static void AddIfGlows(WorldItem item)
        {
            ItemData data = item != null ? item.Item : null;
            if (data == null || item.GetComponent<PickupGlow>() != null) return;
            foreach ((string id, Color colour) in Glowing)
                if (data.itemId == id) { item.gameObject.AddComponent<PickupGlow>().colour = colour; return; }
        }

        private void Start()
        {
            _offset = Random.value * pulse; // several lying together don't pulse in step

            var go = new GameObject("Glow");
            go.transform.SetParent(transform, false);
            go.transform.position = transform.position + Vector3.up * 0.3f;
            _light = go.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = colour;
            _light.range = 2.2f;
            _light.shadows = LightShadows.None;
            _light.renderMode = LightRenderMode.ForcePixel; // shows even when lots of lights are about

            // light up its own materials (copies, so the item's shared material isn't touched)
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            var lit = new System.Collections.Generic.List<Material>();
            foreach (Renderer r in renderers)
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                Material[] mats = r.materials; // instances
                foreach (Material m in mats)
                {
                    if (m == null || !m.HasProperty(EmissionColor)) continue;
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    lit.Add(m);
                }
            }
            _lit = lit.ToArray();
        }

        private void Update()
        {
            if (_light == null) return;
            float k = 0.5f + 0.5f * Mathf.Sin((Time.time + _offset) / pulse * Mathf.PI * 2f); // 0..1
            _light.intensity = Mathf.Lerp(0.5f, 1.6f, k);
            Color glow = colour * Mathf.Lerp(0.25f, 0.9f, k);
            foreach (Material m in _lit) if (m != null) m.SetColor(EmissionColor, glow);
        }

        private void OnDestroy()
        {
            if (_lit == null) return;
            foreach (Material m in _lit) if (m != null) Destroy(m);
        }
    }
}
