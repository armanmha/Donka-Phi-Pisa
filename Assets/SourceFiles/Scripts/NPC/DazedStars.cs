using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Little glowing stars circling someone's head while they're dazed (a frat brother hit by a firework).
    /// Purely visual: whoever owns it sets <see cref="show"/>. Made with <see cref="On"/>.
    /// </summary>
    public class DazedStars : MonoBehaviour
    {
        public bool show;
        public float height = 2f, radius = 0.28f, spin = 220f;

        private Transform _ring;
        private float _fade;
        private Material _mat;

        /// <summary>Adds the stars to <paramref name="who"/>, circling <paramref name="height"/> m above its feet.</summary>
        public static DazedStars On(Transform who, float height)
        {
            var stars = who.gameObject.AddComponent<DazedStars>();
            stars.height = height;
            return stars;
        }

        /// <summary>Makes the ring of four little gold stars above the head (hidden), the first time they're needed.</summary>
        private void Build()
        {
            _ring = new GameObject("Dazed Stars").transform;
            _ring.SetParent(transform, false);
            _ring.localPosition = Vector3.up * height;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            _mat = new Material(sh);
            Color gold = new Color(1f, 0.85f, 0.3f);
            _mat.SetColor("_BaseColor", gold);
            _mat.color = gold;
            for (int i = 0; i < 4; i++)
            {
                GameObject star = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(star.GetComponent<Collider>());
                star.name = "Star";
                star.transform.SetParent(_ring, false);
                float a = i / 4f * Mathf.PI * 2f;
                star.transform.localPosition = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                star.transform.localScale = Vector3.one * 0.07f;
                Renderer r = star.GetComponent<Renderer>();
                r.sharedMaterial = _mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _ring.gameObject.SetActive(false);
        }

        /// <summary>Grows or shrinks the stars as <see cref="show"/> changes, and spins and bobs them while they're up.</summary>
        private void LateUpdate()
        {
            _fade = Mathf.MoveTowards(_fade, show ? 1f : 0f, Time.deltaTime * 4f);
            if (_fade <= 0f) { if (_ring != null && _ring.gameObject.activeSelf) _ring.gameObject.SetActive(false); return; }
            if (_ring == null) Build();
            if (!_ring.gameObject.activeSelf) _ring.gameObject.SetActive(true);
            _ring.localPosition = Vector3.up * height + Vector3.up * Mathf.Sin(Time.time * 5f) * 0.03f;
            _ring.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 3f) * 12f, Time.time * spin, 0f); // wobbling round
            _ring.localScale = Vector3.one * _fade;
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
