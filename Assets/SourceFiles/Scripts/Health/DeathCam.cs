using DonkaPhiPisa.Characters;
using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Cinematic camera the moment you die: pulls out of your eyes and either rises into a top-down
    /// "eagle eye" shot over your ragdoll, or slowly circles it like a car game replay.
    /// Runs until spectating starts (PlayerSpectator.startDelay) or you're revived.
    ///
    /// Purely on your own screen, nothing networked. It spawns its own Cinemachine camera with a higher
    /// priority than PlayerRagdoll's ragdoll camera, so it takes over without changing that script.
    /// Lives on the "Robot" object next to PlayerHealth.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    [AddComponentMenu("Donka Phi Pisa/Death Cam")]
    public class DeathCam : MonoBehaviour
    {
        public enum Style { EagleEye, Orbit }

        [Tooltip("EagleEye: rises high above the body looking down. Orbit: circles the body low, like a car game replay.")]
        public Style style = Style.EagleEye;

        [Tooltip("Seconds to pull out from your eyes to the full shot.")]
        public float pullOutTime = 2f;

        [Tooltip("Degrees per second the camera circles the body (both styles).")]
        public float orbitSpeed = 15f;

        [Header("Eagle eye")]
        [Tooltip("How high above the body the camera ends up, in metres.")]
        public float eagleHeight = 9f;

        [Header("Orbit")]
        public float orbitDistance = 4f;
        public float orbitHeight = 1.8f;

        [Header("Lens")]
        public float startFov = 60f;
        public float endFov = 45f;

        [Header("Spotlight")]
        [Tooltip("Shine a light from the camera onto your body so you can see it in the dark. Only you see it.")]
        public bool spotlight = true;
        public Color lightColor = new Color(0.75f, 0.82f, 1f); // cold moonlight
        [Tooltip("How bright the body is lit. Scaled by distance automatically, so it stays the same however high the camera goes.")]
        public float lightIntensity = 3f;
        [Tooltip("Cone width in degrees.")]
        public float lightAngle = 35f;
        [Tooltip("How far past the body the light reaches, in metres.")]
        public float lightExtraRange = 6f;

        [Header("Fog")]
        [Tooltip("Thin out the forest fog on your screen while the death cam is up, so the high shot isn't just grey.")]
        public bool thinFog = true;
        [Range(0f, 1f)] public float fogMultiplier = 0.4f;

        [Tooltip("Must be above PlayerRagdoll's camera (1002) so this one wins.")]
        public int priority = 1003;

        private PlayerHealth _health;
        private PlayerRagdoll _ragdoll;
        private PlayerSpectator _spectator;
        private NetworkIdentity _me;
        private Transform _eyes;

        private CinemachineCamera _cam;
        private Light _light;
        private float _savedFogDensity = -1f;
        private bool _wasDead;
        private float _startTime;
        private float _yaw;
        private Vector3 _startPos;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            _ragdoll = GetComponent<PlayerRagdoll>();
            _spectator = GetComponent<PlayerSpectator>();
            _me = GetComponentInParent<NetworkIdentity>();
            FirstPersonController controller = GetComponent<FirstPersonController>();
            _eyes = controller != null && controller.CinemachineCameraTarget != null ? controller.CinemachineCameraTarget.transform : null;
        }

        private void Start()
        {
            if (_me == null || !_me.isLocalPlayer) enabled = false; // only your own screen
        }

        /// <summary>Starts the cam the frame you die; stops it once you're revived or spectating takes over.</summary>
        private void Update()
        {
            bool dead = _health.isDead;
            if (dead && !_wasDead) StartCam();
            _wasDead = dead;

            // hand over to spectating, or back to your eyes when revived
            if (_cam != null && (!dead || (_spectator != null && _spectator.IsSpectating))) StopCam();
        }

        /// <summary>
        /// Moves the camera from your eyes out to the eagle-eye or orbit shot around the body, keeping it out of walls,
        /// and keeps the spotlight bright enough to reach the body from however far away it is.
        /// </summary>
        private void LateUpdate()
        {
            if (_cam == null) return;

            Vector3 body = BodyPosition();
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - _startTime) / Mathf.Max(0.01f, pullOutTime)));
            _yaw += orbitSpeed * Time.deltaTime;
            Quaternion around = Quaternion.Euler(0f, _yaw, 0f);

            Vector3 shot = style == Style.EagleEye
                // nearly straight down; the small step back keeps LookAt from spinning when exactly overhead
                ? body + Vector3.up * eagleHeight + around * Vector3.back * 1.5f
                : body + Vector3.up * orbitHeight + around * Vector3.back * orbitDistance;

            Vector3 want = Vector3.Lerp(_startPos, shot, t);

            // don't put the camera inside a wall (ravine walls, trees)
            Vector3 dir = want - body;
            if (dir.sqrMagnitude > 0.01f &&
                Physics.SphereCast(body, 0.25f, dir.normalized, out RaycastHit hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore) &&
                !IsMine(hit.collider))
                want = body + dir.normalized * Mathf.Max(0.5f, hit.distance - 0.1f);

            _cam.transform.position = want;
            _cam.transform.rotation = Quaternion.LookRotation(body - want, Vector3.up);
            _cam.Lens.FieldOfView = Mathf.Lerp(startFov, endFov, t);

            if (_light != null)
            {
                // fade in as the camera pulls out, and always reach the body however far away the camera is
                // lights fade with distance squared, so a camera 9 m up needs ~80x the power to look the same
                float distance = Vector3.Distance(want, body);
                _light.intensity = lightIntensity * t * Mathf.Max(1f, distance * distance);
                _light.range = distance + lightExtraRange;
            }
        }

        /// <summary>Spawns the local death camera at your eyes (plus its spotlight) and thins the fog on your screen.</summary>
        private void StartCam()
        {
            if (_cam != null) return;

            var go = new GameObject("DeathCam (local)");
            _cam = go.AddComponent<CinemachineCamera>();
            _cam.Lens = LensSettings.Default;
            _cam.Lens.FieldOfView = startFov;
            _cam.Lens.NearClipPlane = 0.05f;
            _cam.Priority = priority;

            // start at your eyes, facing where you were looking, then pull out
            _startPos = _eyes != null ? _eyes.position : transform.position + Vector3.up * 1.6f;
            _yaw = transform.eulerAngles.y;
            _startTime = Time.time;
            go.transform.SetPositionAndRotation(_startPos, transform.rotation);

            if (spotlight)
            {
                // a child of the camera, so it always points where the camera looks (at the body)
                var lightGo = new GameObject("DeathCam Light");
                lightGo.transform.SetParent(go.transform, false);
                _light = lightGo.AddComponent<Light>();
                _light.type = LightType.Spot;
                _light.color = lightColor;
                _light.intensity = 0f; // fades in during LateUpdate
                _light.spotAngle = lightAngle;
                _light.shadows = LightShadows.None; // cheap
            }

            // fog is per-screen (RenderSettings), so this only changes your own view
            if (thinFog && RenderSettings.fog && _savedFogDensity < 0f)
            {
                _savedFogDensity = RenderSettings.fogDensity;
                RenderSettings.fogDensity = _savedFogDensity * fogMultiplier;
            }
        }

        /// <summary>Drops the camera's priority so Cinemachine blends away, kills the light, puts the fog back, then deletes it.</summary>
        private void StopCam()
        {
            if (_cam == null) return;
            _cam.Priority = -1000;
            if (_light != null) Destroy(_light.gameObject); // off right away, not during the blend
            _light = null;
            RestoreFog();
            Destroy(_cam.gameObject, 0.6f); // let Cinemachine blend away first
            _cam = null;
        }

        private Vector3 BodyPosition()
        {
            // the ragdoll's hips while limp; the player's waist otherwise (e.g. the ragdoll hasn't kicked in yet)
            Transform hips = _ragdoll != null ? _ragdoll.Hips : null;
            return hips != null ? hips.position : transform.position + Vector3.up * 0.9f;
        }

        private bool IsMine(Collider c) => _me != null && c.transform.IsChildOf(_me.transform);

        private void RestoreFog()
        {
            if (_savedFogDensity < 0f) return;
            RenderSettings.fogDensity = _savedFogDensity;
            _savedFogDensity = -1f;
        }

        private void OnDestroy()
        {
            RestoreFog();
            if (_cam != null) Destroy(_cam.gameObject);
        }
    }
}
