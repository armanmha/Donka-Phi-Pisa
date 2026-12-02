using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DonkaPhiPisa.Consumables
{
    /// <summary>
    /// The "drunk" hallucination effect for the LOCAL player only. Lives on the "Robot" object
    /// next to FirstPersonController. PlayerConsumer calls AddDose() when you finish a drink.
    ///
    /// What it does, scaled by how drunk you are (Level, 0-1):
    /// - Screen: wobbly lens distortion, colour fringing, slow hue shifting, pulsing blur, smeared turns
    ///   (a URP Volume made in code, so there's nothing to set up in the scene)
    /// - Movement: you drift sideways, slowly veer off course, and at high levels lurch suddenly
    /// - Audio: everything gets muffled
    /// The camera sway itself is DrunkCameraSway (on PlayerFollowCamera), which reads LocalLevel.
    ///
    /// Nothing here is networked: other players just see you stumbling around.
    /// </summary>
    // run before FirstPersonController so the stumble is ready when it moves this frame
    [DefaultExecutionOrder(-50)]
    [AddComponentMenu("Donka Phi Pisa/Drunk Effects")]
    public class DrunkEffects : MonoBehaviour
    {
        /// <summary>How drunk the local player is right now (0 = sober, 1 = wasted). Read by DrunkCameraSway.</summary>
        public static float LocalLevel { get; private set; }

        /// <summary>Multiplies the whole effect. Hook up to an accessibility setting later (0 = off).</summary>
        public static float GlobalScale = 1f;

        [Header("Timing")]
        [Tooltip("How fast the drink kicks in (level per second). 0.25 = a 0.4 drink takes ~1.6 s to fully hit.")]
        public float kickInSpeed = 0.25f;

        [Tooltip("How fast you sober up once the buzz runs out (level per second). 0.04 = one Fermented Donkey Juice (0.4) fades in 10 s.")]
        public float soberSpeed = 0.04f;

        [Tooltip("Longest the buzz can be stacked up for, in seconds.")]
        public float maxHoldTime = 150f;

        [Header("Screen")]
        [Range(0f, 1f)] public float maxLensWobble = 0.45f;
        [Range(0f, 1f)] public float maxChromatic = 1f;
        [Range(0f, 180f)] public float maxHueShift = 35f;
        [Tooltip("Blur kicks in above this level.")]
        [Range(0f, 1f)] public float blurStartLevel = 0.3f;
        [Range(0f, 1f)] public float maxMotionBlur = 0.6f;
        [Range(0f, 1f)] public float maxVignette = 0.35f;

        [Header("Movement")]
        [Tooltip("How hard you sway left and right (m/s) when fully drunk.")]
        public float swayStrength = 1.8f;

        [Tooltip("Seconds for one full left-right-left sway. Each sway varies a bit around this.")]
        public float swayPeriod = 2.6f;

        [Tooltip("Sway when standing still compared to walking. 0.3 = 30%.")]
        [Range(0f, 1f)] public float standingSway = 0.3f;

        [Tooltip("Extra random wandering (m/s) on top of the sway, when fully drunk.")]
        public float staggerSpeed = 0.6f;

        [Tooltip("How fast you veer off course (degrees/s) when fully drunk.")]
        public float yawDrift = 22f;

        [Tooltip("Sudden stumble to one side (m/s) when fully drunk. Only above lurchStartLevel.")]
        public float lurchStrength = 3f;
        [Range(0f, 1f)] public float lurchStartLevel = 0.25f;

        [Tooltip("Seconds between stumbles (random in this range, shorter when drunker).")]
        public Vector2 lurchInterval = new Vector2(3f, 7f);

        [Header("Audio")]
        public bool muffleAudio = true;
        [Tooltip("Low-pass cutoff (Hz) when fully drunk. 22000 = no muffling.")]
        public float minCutoff = 1500f;

        /// <summary>Current level on this player (0-1).</summary>
        public float Level => _level;
        /// <summary>The level it's heading toward (rises to this, then fades once the buzz runs out).</summary>
        public float Target => _target;
        /// <summary>Seconds the current buzz holds before it starts fading (0 = already fading).</summary>
        public float HoldTimeLeft => Mathf.Max(0f, _holdUntil - Time.time);
        /// <summary>Roughly how long until completely sober (s): the hold, then fading at soberSpeed.</summary>
        public float SecondsUntilSober => Mathf.Max(_level, _target) <= 0f ? 0f
            : HoldTimeLeft + Mathf.Max(_level, _target) / Mathf.Max(0.0001f, soberSpeed);

        /// <summary>Local player: fired when the last drink has completely worn off (or SoberUp() was called).</summary>
        public event System.Action SoberedUp;

        private NetworkIdentity _identity;
        private FirstPersonController _fpc;
        private CharacterController _cc;

        private float _level;       // what you feel right now
        private float _target;      // what you're heading toward
        private float _holdUntil;   // buzz stays at _target until this time, then fades

        private Vector3 _lurch;
        private float _nextLurch;
        private float _swayPhase;

        private GameObject _volumeObject;
        private Volume _volume;
        private VolumeProfile _profile;
        private LensDistortion _lens;
        private ChromaticAberration _chroma;
        private ColorAdjustments _color;
        private DepthOfField _dof;
        private MotionBlur _motion;
        private Vignette _vignette;

        private AudioLowPassFilter _lowPass;

        private bool IsLocal => _identity == null || _identity.isLocalPlayer; // no NetworkIdentity = offline testing

        private void Awake()
        {
            _identity = GetComponentInParent<NetworkIdentity>();
            _fpc = GetComponent<FirstPersonController>();
            _cc = GetComponent<CharacterController>();
        }

        // ---------------- public API ----------------

        /// <summary>Get drunker. strength 0-1 adds to the current level; duration extends how long it lasts.</summary>
        public void AddDose(float strength, float duration)
        {
            _target = Mathf.Clamp01(Mathf.Max(_target, _level) + strength);
            _holdUntil = Mathf.Min(Mathf.Max(_holdUntil, Time.time) + duration, Time.time + maxHoldTime);
        }

        /// <summary>Instantly sober (e.g. on respawn).</summary>
        public void SoberUp()
        {
            bool wasDrunk = _level > 0f || _target > 0f;
            _level = _target = 0f;
            _holdUntil = 0f;
            _lurch = Vector3.zero;
            if (_fpc != null) _fpc.ExtraVelocity = Vector3.zero;
            if (IsLocal) LocalLevel = 0f;
            ApplyScreen(0f, Time.time);
            ApplyAudio(0f);
            if (wasDrunk) SoberedUp?.Invoke();
        }

        [ContextMenu("Test: One Drink")]
        private void TestOneDrink() => AddDose(0.4f, 30f);

        [ContextMenu("Test: Wasted")]
        private void TestWasted() => AddDose(1f, 60f);

        [ContextMenu("Test: Sober Up")]
        private void TestSober() => SoberUp();

        // ---------------- update ----------------

        /// <summary>
        /// Local player only: eases the level toward the target (fading once the buzz runs out), fires SoberedUp when it
        /// hits zero, and applies the screen, movement and audio effects for this frame.
        /// </summary>
        private void Update()
        {
            if (!IsLocal) return;

            float dt = Time.deltaTime;
            float t = Time.time;

            // after the buzz runs out, slowly sober up
            if (t > _holdUntil) _target = Mathf.MoveTowards(_target, 0f, soberSpeed * dt);
            bool wasDrunk = _level > 0f;
            _level = _level < _target ? Mathf.MoveTowards(_level, _target, kickInSpeed * dt) : _target;
            if (wasDrunk && _level <= 0f && _target <= 0f) SoberedUp?.Invoke();

            float L = _level * GlobalScale;
            LocalLevel = L;

            ApplyScreen(L, t);
            ApplyMovement(L, t, dt);
            ApplyAudio(L);
        }

        /// <summary>
        /// The stumbling: sideways sway, wandering and the odd lurch, handed to FirstPersonController as ExtraVelocity,
        /// plus slowly turning you off course. Does nothing while sober, respawning or input-locked.
        /// </summary>
        private void ApplyMovement(float L, float t, float dt)
        {
            if (_fpc != null) _fpc.ExtraVelocity = Vector3.zero;
            if (L <= 0.001f || _cc == null || !_cc.enabled) return;
            if (_fpc != null && (!_fpc.enabled || _fpc.IsRespawning || _fpc.InputLocked)) return;

            Vector3 v = _cc.velocity;
            float speed = new Vector3(v.x, 0f, v.z).magnitude;
            float walk = _fpc != null ? Mathf.Max(0.1f, _fpc.MoveSpeed) : 2f;
            float moving = Mathf.Clamp01(speed / walk);
            float movingScale = Mathf.Lerp(standingSway, 1f, moving);

            // one cup should already feel it, so the low end ramps up faster than linear
            float feel = Mathf.Pow(L, 0.7f);

            // sway: rocking left and right like you can't walk a straight line.
            // The rhythm and size drift a little so it never feels like a metronome.
            _swayPhase += dt / Mathf.Max(0.3f, swayPeriod) * Mathf.Lerp(0.75f, 1.25f, Mathf.PerlinNoise(t * 0.15f, 21.7f));
            float swayAmount = Mathf.Lerp(0.5f, 1.2f, Mathf.PerlinNoise(t * 0.3f, 4.4f));
            float sway = Mathf.Sin(_swayPhase * Mathf.PI * 2f) * swayAmount;

            // plus slow random wandering side to side
            float wanderSide = (Mathf.PerlinNoise(t * 0.35f, 7.1f) - 0.5f) * 2f;

            // sideways only, so it never adds to your walking/running speed
            Vector3 drift = transform.right * (sway * swayStrength + wanderSide * staggerSpeed);
            drift *= feel * movingScale;

            // every so often, a sudden stumble to one side (bigger while walking)
            if (L >= lurchStartLevel && t >= _nextLurch)
            {
                if (_nextLurch > 0f) _lurch = transform.right * (Random.value < 0.5f ? -1f : 1f) * lurchStrength * feel * Mathf.Lerp(0.5f, 1f, moving);
                _nextLurch = t + Random.Range(lurchInterval.x, lurchInterval.y) / Mathf.Lerp(0.7f, 1.5f, L);
            }
            _lurch = Vector3.MoveTowards(_lurch, Vector3.zero, lurchStrength * 1.5f * dt);

            // handed to FirstPersonController so it's part of the same Move() as walking
            // (a second Move() per frame made the controller think you'd stopped, so you couldn't walk)
            if (_fpc != null) _fpc.ExtraVelocity = drift + _lurch;

            // veer off course (adds to the mouse turning, Mirror syncs the body rotation like normal)
            float veer = (Mathf.PerlinNoise(t * 0.2f, 11.3f) - 0.5f) * 2f;
            transform.Rotate(0f, veer * yawDrift * feel * movingScale * dt, 0f);
        }

        /// <summary>
        /// Drives the drunk post-processing (lens wobble, colour fringing, hue drift, blur, vignette) from the level.
        /// Switches the volume off when sober, and only makes it the first time you drink.
        /// </summary>
        private void ApplyScreen(float L, float t)
        {
            if (L <= 0.001f)
            {
                if (_volume != null) { _volume.weight = 0f; _volume.enabled = false; }
                return;
            }
            EnsureVolume();
            _volume.enabled = true;
            _volume.weight = 1f;

            // the world breathes in and out
            float wobble = Mathf.Sin(t * 1.3f) * 0.6f + Mathf.Sin(t * 0.71f + 1.7f) * 0.4f;
            _lens.intensity.Override(wobble * maxLensWobble * L);
            _lens.center.Override(new Vector2(0.5f + Mathf.Sin(t * 0.43f) * 0.08f * L, 0.5f + Mathf.Cos(t * 0.37f) * 0.06f * L));

            // colour fringing that comes and goes, like double vision at the edges
            _chroma.intensity.Override((0.35f + 0.65f * Mathf.PerlinNoise(t * 0.8f, 3f)) * maxChromatic * L);

            // colours slowly drift and get a bit too vivid (hue shift only really shows when very drunk)
            _color.hueShift.Override(Mathf.Sin(t * 0.25f) * maxHueShift * L * L);
            _color.saturation.Override(25f * L);
            _color.postExposure.Override(Mathf.Sin(t * 0.9f) * 0.25f * L);

            // things further away go blurry, pulsing in and out of focus
            float blurL = Mathf.InverseLerp(blurStartLevel, 1f, L);
            _dof.active = blurL > 0.01f;
            if (_dof.active)
            {
                float focusPulse = 0.5f + 0.5f * Mathf.Sin(t * 0.6f);
                _dof.gaussianStart.Override(Mathf.Lerp(12f, 1.5f, blurL * (0.6f + 0.4f * focusPulse)));
                _dof.gaussianEnd.Override(_dof.gaussianStart.value + 10f);
                _dof.gaussianMaxRadius.Override(Mathf.Lerp(0.5f, 1.5f, blurL));
            }

            // turning your head smears the picture
            _motion.intensity.Override(maxMotionBlur * L);

            _vignette.intensity.Override(maxVignette * L);
        }

        /// <summary>Muffles everything you hear by putting a low-pass filter on your own audio listener (added the first time you drink).</summary>
        private void ApplyAudio(float L)
        {
            if (!muffleAudio) return;
            if (_lowPass == null)
            {
                if (L <= 0.001f) return;
                AudioListener listener = FindOwnListener();
                if (listener == null) return;
                _lowPass = listener.GetComponent<AudioLowPassFilter>();
                if (_lowPass == null) _lowPass = listener.gameObject.AddComponent<AudioLowPassFilter>();
            }
            _lowPass.enabled = L > 0.001f;
            // exponential so it feels gradual, not "fine, fine, underwater"
            _lowPass.cutoffFrequency = Mathf.Lerp(22000f, minCutoff, Mathf.Pow(L, 0.6f));
        }

        // ---------------- setup ----------------

        /// <summary>Makes the global post-processing volume and its profile in code the first time it's needed (nothing to set up in the scene).</summary>
        private void EnsureVolume()
        {
            if (_volume != null) return;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "DrunkProfile (runtime)";
            // overrides: false = only the values we set below replace the scene's own grading
            _lens = _profile.Add<LensDistortion>(false);
            _chroma = _profile.Add<ChromaticAberration>(false);
            _color = _profile.Add<ColorAdjustments>(false);
            _dof = _profile.Add<DepthOfField>(false);
            _dof.mode.Override(DepthOfFieldMode.Gaussian);
            _dof.highQualitySampling.Override(true);
            _motion = _profile.Add<MotionBlur>(false);
            _vignette = _profile.Add<Vignette>(false);
            _vignette.smoothness.Override(0.6f);

            _volumeObject = new GameObject("DrunkVolume (local player)");
            _volumeObject.layer = 0; // Default layer, which the player camera's volume mask includes
            _volume = _volumeObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 100f; // above the scene's volumes
            _volume.sharedProfile = _profile;
        }

        private AudioListener FindOwnListener()
        {
            Transform root = _identity != null ? _identity.transform : transform.root;
            foreach (AudioListener listener in root.GetComponentsInChildren<AudioListener>(true))
                if (listener.enabled) return listener;
            return null;
        }

        private void OnDestroy()
        {
            if (IsLocal) LocalLevel = 0f;
            if (_volumeObject != null) Destroy(_volumeObject);
            if (_profile != null) Destroy(_profile);
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => LocalLevel = 0f;
#endif
    }
}
