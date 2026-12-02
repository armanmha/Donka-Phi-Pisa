using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// Makes an item lying on the ground easy to spot in the dark. Added by <see cref="WorldItem"/> on every game; purely visual.
    ///   - Every item (TP rolls, paddle pieces, junk, the lighter...): a small, steady, warm pool of light around it, like
    ///     a firefly sitting on it (no flicker, no particles). <see cref="SteadyIntensity"/> / <see cref="SteadyRange"/>.
    ///   - Anything that can't be picked up any more (a thrown TP roll lying about) stops glowing.
    ///   - The items in <see cref="Glowing"/> (batteries): their own colour, pulsing, with the item itself lit up too, so
    ///     a player whose flashlight is dying can find one.
    /// </summary>
    public class PickupGlow : MonoBehaviour
    {
        /// <summary>Items that glow on the ground, and their colour.</summary>
        private static readonly (string id, Color colour)[] Glowing =
        {
            ("battery", new Color(0.45f, 1f, 0.35f)), // charged green
        };

        /// <summary>The steady glow on every other item: a soft orange, dim but spread wide so you notice it from further off.</summary>
        public static readonly Color FireflyColour = new Color(1f, 0.5f, 0.12f);
        public const float SteadyIntensity = 2.5f, SteadyRange = 4f;
        /// <summary>How much the item itself glows from within with the steady glow (0 = not at all, 1 = full colour).</summary>
        public const float SteadyEmission = 0.3f;

        /// <summary>Items with a softer steady glow than the rest: (intensity, emission). TP rolls are white, so they
        /// catch a lot of light and need less.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, (float intensity, float emission)> Softer =
            new System.Collections.Generic.Dictionary<string, (float, float)>
            {
                { "tp_roll", (1f, 0.12f) },
            };

        private float _steadyIntensity = SteadyIntensity, _steadyEmission = SteadyEmission;

        public Color colour = new Color(0.45f, 1f, 0.35f);
        [Tooltip("Pulse and light up the item itself (batteries). Off = a steady soft light only.")]
        public bool pulsing = true;
        [Tooltip("Seconds per pulse.")]
        public float pulse = 1.8f;

        private Light _light;
        private Material[] _lit;
        private WorldItem _item;
        private bool _on = true;
        private float _offset;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        /// <summary>Adds the glow to <paramref name="item"/>: pulsing in its colour for the kinds in Glowing, steady firefly light for the rest.</summary>
        public static void AddIfGlows(WorldItem item)
        {
            ItemData data = item != null ? item.Item : null;
            if (data == null || item.GetComponent<PickupGlow>() != null) return;
            foreach ((string id, Color colour) in Glowing)
                if (data.itemId == id) { item.gameObject.AddComponent<PickupGlow>().colour = colour; return; }

            PickupGlow glow = item.gameObject.AddComponent<PickupGlow>();
            glow.colour = FireflyColour;
            glow.pulsing = false;
            if (Softer.TryGetValue(data.itemId, out (float intensity, float emission) soft))
            {
                glow._steadyIntensity = soft.intensity;
                glow._steadyEmission = soft.emission;
            }
        }

        private void Start()
        {
            _offset = Random.value * pulse; // several lying together don't pulse in step
            _item = GetComponent<WorldItem>();

            var go = new GameObject("Glow");
            go.transform.SetParent(transform, false);
            // from the middle of the item, so the glow spreads evenly all round it (not just onto its top)
            go.transform.position = ItemCentre();
            _light = go.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = colour;
            _light.range = pulsing ? 2.2f : SteadyRange;
            _light.intensity = pulsing ? 1f : _steadyIntensity;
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

            // steady glow: the item glows softly from within (the same on every side), set once
            if (!pulsing)
                foreach (Material m in _lit) m.SetColor(EmissionColor, colour * _steadyEmission);
        }

        /// <summary>The middle of the item's visible parts (its pivot if it has none).</summary>
        private Vector3 ItemCentre()
        {
            bool any = false;
            Bounds b = default;
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any ? b.center : transform.position;
        }

        private void Update()
        {
            if (_light == null) return;

            // used up (e.g. a thrown TP roll: it stays in the world but can't be picked up any more): stop glowing
            bool on = _item == null || _item.pickable;
            if (on != _on)
            {
                _on = on;
                _light.enabled = on;
                Color inner = on && !pulsing ? colour * _steadyEmission : Color.black;
                foreach (Material m in _lit) if (m != null) m.SetColor(EmissionColor, inner);
            }
            if (!on || !pulsing) return;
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
