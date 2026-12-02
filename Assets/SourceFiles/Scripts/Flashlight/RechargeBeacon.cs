using UnityEngine;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// Makes a recharge station out in the woods easy to find: a lamp that throws a pool of electric-blue light around
    /// it, gently pulsing, and a faint beam of light going straight up into the sky that you can spot over the trees
    /// from far away (it fades out toward the top, and the fog swallows it at a distance). Purely visual, built on
    /// every game when the station appears; the lamp sits at <see cref="lampHeight"/> on the post.
    /// </summary>
    public class RechargeBeacon : MonoBehaviour
    {
        public Color colour = new Color(0.35f, 0.8f, 1f);
        [Tooltip("How high the lamp is on its post (m).")]
        public float lampHeight = 2.5f;
        [Tooltip("How far the lamp lights the ground around it (m).")]
        public float range = 11f;
        public float intensity = 2.5f;
        [Tooltip("How tall the beam into the sky is (m). 0 = no beam.")]
        public float beamHeight = 45f;
        [Range(0f, 1f)] public float beamStrength = 0.22f;

        private Light _light;
        private Material _beam;
        private float _offset;
        private static Mesh _beamMesh;

        private void Start()
        {
            _offset = Random.value * 10f;

            var lamp = new GameObject("Lamp Light");
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = new Vector3(0f, lampHeight - 0.1f, 0f);
            _light = lamp.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = colour;
            _light.range = range;
            _light.intensity = intensity;
            _light.shadows = LightShadows.None;
            _light.renderMode = LightRenderMode.ForcePixel;

            if (beamHeight > 0f) MakeBeam();
        }

        /// <summary>Adds the glowing beam into the sky: an additive, see-through tube on top of the lamp, <see cref="beamHeight"/> tall.</summary>
        private void MakeBeam()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) return;
            _beam = new Material(sh);
            _beam.SetFloat("_Surface", 1f);
            _beam.SetFloat("_Blend", 2f); // additive: it glows, never darkens
            _beam.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _beam.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _beam.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            _beam.SetFloat("_ZWrite", 0f);
            _beam.SetFloat("_Cull", 0f); // both sides, so it's as bright from any angle
            _beam.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            SetBeamColour(beamStrength);

            var go = new GameObject("Beam");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, lampHeight, 0f);
            if (_beamMesh == null) _beamMesh = BeamMesh(); // == null, not ??=: a destroyed mesh must be remade
            go.AddComponent<MeshFilter>().sharedMesh = _beamMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _beam;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.transform.localScale = new Vector3(1f, beamHeight, 1f);
        }

        /// <summary>An open tube 1 m tall, wider at the top, bright at the bottom and fading to nothing at the top.</summary>
        private static Mesh BeamMesh()
        {
            const int sides = 12;
            const float bottom = 0.12f, top = 0.45f;
            var verts = new Vector3[sides * 2];
            var colours = new Color[sides * 2];
            var tris = new int[sides * 6];
            for (int i = 0; i < sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts[i] = d * bottom;
                verts[i + sides] = d * top + Vector3.up;
                colours[i] = Color.white;
                colours[i + sides] = new Color(1f, 1f, 1f, 0f);
                int n = (i + 1) % sides, t = i * 6;
                tris[t] = i; tris[t + 1] = i + sides; tris[t + 2] = n;
                tris[t + 3] = n; tris[t + 4] = i + sides; tris[t + 5] = n + sides;
            }
            var mesh = new Mesh { name = "Recharge Beam", vertices = verts, colors = colours, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void SetBeamColour(float strength)
        {
            if (_beam == null) return;
            var c = new Color(colour.r, colour.g, colour.b, strength);
            _beam.SetColor("_BaseColor", c);
        }

        private void Update()
        {
            float k = 0.5f + 0.5f * Mathf.Sin((Time.time + _offset) * 1.6f); // a slow breath
            if (_light != null) _light.intensity = intensity * Mathf.Lerp(0.75f, 1.1f, k);
            SetBeamColour(beamStrength * Mathf.Lerp(0.7f, 1f, k));
        }

        private void OnDestroy()
        {
            if (_beam != null) Destroy(_beam);
        }
    }
}
