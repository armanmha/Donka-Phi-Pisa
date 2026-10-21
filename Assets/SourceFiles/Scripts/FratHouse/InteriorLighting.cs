using UnityEngine;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.FratHouse
{
    /// <summary>
    /// Brightens the picture while the local camera is inside the house's lit rooms (the night-time horror profile is
    /// tuned for outdoors). Fades a global Volume's weight in and out by camera position, so there are no trigger
    /// colliders to get in the way of the interact raycast. Rooms are boxes in world space; anything outside them
    /// (the yard, the stairwell, the basement) keeps the normal dark look.
    /// </summary>
    [RequireComponent(typeof(Volume))]
    [AddComponentMenu("Donka Phi Pisa/Interior Lighting")]
    public class InteriorLighting : MonoBehaviour
    {
        [Tooltip("World-space boxes counted as 'inside the lit house'.")]
        public Bounds[] litRooms = new Bounds[0];
        [Tooltip("Seconds to fade in/out when you walk through a door.")]
        public float fadeTime = 0.6f;

        private Volume _volume;

        private void Awake()
        {
            _volume = GetComponent<Volume>();
            _volume.weight = 0f;
        }

        private void Update()
        {
            Camera cam = Camera.main;
            float target = 0f;
            if (cam != null)
            {
                Vector3 p = cam.transform.position;
                foreach (Bounds b in litRooms)
                    if (b.Contains(p)) { target = 1f; break; }
            }
            _volume.weight = Mathf.MoveTowards(_volume.weight, target, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.9f, 0.5f, 0.6f);
            foreach (Bounds b in litRooms) Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}
