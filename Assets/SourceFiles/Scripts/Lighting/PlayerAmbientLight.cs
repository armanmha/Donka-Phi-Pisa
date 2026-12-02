using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Lighting
{
    /// <summary>
    /// A small, dim light around YOU (like Lethal Company): enough to see your feet, the ground right around you
    /// and the trunk of a tree you walk up to, nothing further. Without a flashlight the forest is otherwise black.
    ///
    /// Local only: each player has their own, it's never networked and other players never see yours
    /// (so lights don't stack up when the group stands together). It follows whatever camera you're looking
    /// through, so it also works while ragdolled or spectating.
    ///
    /// Needs no setup: it creates itself when the game starts and switches on whenever there is a local player.
    /// To tune it for one map (or turn it off, e.g. in a well-lit level), add an AmbientLightSettings object to
    /// that scene: Tools > Donka Phi Pisa > Lighting > Add Ambient Light Settings To Open Scene.
    /// </summary>
    [AddComponentMenu("")] // created automatically, don't add by hand
    public class PlayerAmbientLight : MonoBehaviour
    {
        // defaults, used when the scene has no AmbientLightSettings
        public const float DefaultIntensity = 0.8f;
        public const float DefaultRange = 6f;
        public static readonly Color DefaultColor = new Color(0.72f, 0.78f, 0.9f); // faint, cold moonlight
        public static readonly Vector3 DefaultOffset = new Vector3(0f, 0.35f, -0.15f); // a little above and behind the eyes

        /// <summary>The one instance (for other features that want to dim it, e.g. a blackout).</summary>
        public static PlayerAmbientLight Instance { get; private set; }

        /// <summary>Extra multiplier other features can set (0 = off, 1 = normal). Not saved.</summary>
        public float Multiplier { get; set; } = 1f;

        /// <summary>Set by PlayerSpectator while you're dead and watching a teammate: the light gets bigger and brighter (issue #266).</summary>
        public static bool Spectating { get; set; }

        private const float SpectateIntensity = 2.5f; // times the map's own setting
        private const float SpectateRange = 22f;      // metres: reaches the teammate you're watching and around them

        private Light _light;
        private AmbientLightSettings _settings;
        private float _current; // smoothed intensity, so switching scenes or settings fades instead of popping

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("Player Ambient Light");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PlayerAmbientLight>();
        }

        private void Awake()
        {
            _light = gameObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.shadows = LightShadows.None; // cheap, and no shadow of your own head
            _light.renderMode = LightRenderMode.ForcePixel;
            _light.enabled = false;
            SceneManager.sceneLoaded += OnSceneLoaded;
            FindSettings();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => FindSettings();

        private void FindSettings() => _settings = FindFirstObjectByType<AmbientLightSettings>();

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            bool on = NetworkClient.active && DonkaPhiPisa.Networking.LobbyMember.HasGameBody && cam != null
                      && (_settings == null || _settings.isActiveAndEnabled && _settings.lightOn);

            float baseIntensity = _settings != null ? _settings.intensity : DefaultIntensity;
            if (Spectating) baseIntensity = Mathf.Max(baseIntensity, DefaultIntensity) * SpectateIntensity;
            float target = on ? baseIntensity * Mathf.Max(0f, Multiplier) : 0f;
            _current = Mathf.MoveTowards(_current, target, Time.deltaTime * 3f);
            _light.enabled = _current > 0.001f;
            if (!_light.enabled || cam == null) return;

            Transform t = cam.transform;
            // offset in the camera's yaw only, so looking up or down doesn't swing the light around
            Vector3 flatForward = Vector3.ProjectOnPlane(t.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.ProjectOnPlane(t.up, Vector3.up);
            Quaternion yaw = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
            Vector3 offset = _settings != null ? _settings.offset : DefaultOffset;
            transform.position = t.position + yaw * offset;

            _light.intensity = _current;
            float range = _settings != null ? _settings.range : DefaultRange;
            _light.range = Spectating ? Mathf.Max(range, SpectateRange) : range;
            _light.color = _settings != null ? _settings.color : DefaultColor;
        }
    }
}
