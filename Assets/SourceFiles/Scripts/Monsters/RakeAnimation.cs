using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// Plays the Rake model's animations and sounds from what the Wendigo AI is doing. Runs on EVERY player's game: only
    /// the host runs the AI, so everyone else works it out from how fast the body moves (NetworkTransform) and the AI's
    /// synced state, hit count, search time, light scares and first-encounter target.
    ///   - Walking / running: the Locomotion blend tree (Idle -> Walk -> Run) from its speed.
    ///   - Stopped to look around: Search.
    ///   - A chase starts: Screech + the screech sound (the AI stands still for chaseWindup while it plays), then it runs.
    ///   - A flashlight drives it off: Screech again (it flinches for lightFlinchTime), then it runs away.
    ///   - It hits someone: Attack1 / Attack2, taking turns.
    ///   - Just spawned: GetUp (it rises out of the ground before it starts moving).
    ///   - Its first encounter: Stare (standing tall, still) while it watches the player it's showing itself to.
    /// Lurking sound: while it stalks anyone, every so often; everyone near enough hears the same piece, from where it is.
    /// It stops as soon as it chases, runs off or loses interest.
    /// The controller (RakeMonster.controller) is made by Tools > Donka Phi Pisa > Monsters > Build Rake Monster, which
    /// also fills in the sounds (Rake/Sounds/RakeScreech and RakeLurk). Lives on the Rake's root, next to the Wendigo.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Monsters/Rake Animation")]
    public class RakeAnimation : MonoBehaviour
    {
        // state + parameter names in RakeMonster.controller (kept in step with the builder)
        public const string LocomotionState = "Locomotion", ScreechState = "Screech", Attack1State = "Attack1",
            Attack2State = "Attack2", GetUpState = "GetUp";
        public const string SpeedParam = "Speed", LocoSpeedParam = "LocoSpeed", SearchingParam = "Searching",
            StaringParam = "Staring";

        [Tooltip("The model's Animator. Found automatically if empty.")]
        public Animator animator;

        [Tooltip("Speed (m/s) at which the Walk clip looks right (feet don't slide). Tune in Play mode.")]
        public float walkClipSpeed = 2f;
        [Tooltip("Speed (m/s) at which the Run clip looks right.")]
        public float runClipSpeed = 6f;
        [Tooltip("The clips play faster or slower to match how fast it really moves, within this range.")]
        public Vector2 playbackRange = new Vector2(0.7f, 1.6f);
        [Tooltip("Seconds to blend into Screech / Attack / GetUp.")]
        public float blendTime = 0.12f;

        /// <summary>
        /// How long the screech lasts (s), animation and sound. RakeMonster.controller plays the Screech clip in exactly
        /// this long, and the AI stands still screeching for this long before a chase (the builder sets its Chase Windup).
        /// Change it here, then run Build Rake Monster.
        /// </summary>
        public const float ScreechSeconds = 5f;

        [Header("Screech (everyone nearby hears it)")]
        public AudioClip screechClip;
        [Range(0f, 1f)] public float screechVolume = 1f;
        [Tooltip("Seconds after the screech animation starts that the sound starts.")]
        public float screechSoundDelay = 0f;
        [Tooltip("Skip this many seconds at the start of the sound file (silence / dead noise before the screech).")]
        public float screechSoundStart = 0f;
        [Tooltip("Seconds the sound fades in at its start, and fades out before the screech ends (so it never cuts off abruptly).")]
        public float screechFadeIn = 0.25f, screechFadeOut = 1f;
        [Tooltip("Random pitch between these, so it never sounds exactly the same.")]
        public Vector2 screechPitch = new Vector2(0.95f, 1.05f);
        [Tooltip("Full volume within this distance (m)...")]
        public float screechNearDistance = 4f;
        [Tooltip("...fading out to silent at this distance (m).")]
        public float screechFarDistance = 70f;

        [Header("Lurking (everyone near it hears it while it stalks someone)")]
        public AudioClip lurkClip;
        [Range(0f, 1f)] public float lurkVolume = 0.8f;
        [Tooltip("The first one comes this long after it starts stalking you (s, random between x and y)...")]
        public Vector2 lurkFirstDelay = new Vector2(2f, 5f);
        [Tooltip("...then one every this often (s, random between x and y), measured from the end of the last one.")]
        public Vector2 lurkInterval = new Vector2(8f, 16f);
        public Vector2 lurkPitch = new Vector2(0.92f, 1.06f);
        [Tooltip("Each time, a random piece of the lurk file this long (s, random between x and y) plays.")]
        public Vector2 lurkLength = new Vector2(4f, 7f);
        [Tooltip("Seconds each piece fades in and out.")]
        public float lurkFade = 0.8f;
        [Tooltip("Full volume within this distance (m), fading to silent at Far Distance. It comes from where the Rake is.")]
        public float lurkNearDistance = 8f;
        public float lurkFarDistance = 60f;

        private Wendigo _ai;
        private Vector3 _lastPosition;
        private float _speed;
        private Wendigo.State _lastState = (Wendigo.State)255;
        private int _lastHits = -1;
        private int _lastLightScares = -1;
        private bool _nextAttackIsSecond;
        private bool _started;

        private AudioSource _screechSource, _lurkSource;
        private readonly FadedClip _screech = new FadedClip(), _lurk = new FadedClip();
        private float _screechAt = -1f;     // when the delayed screech sound starts
        private float _screechLength;       // how long this screech's sound plays
        private float _screechEndAt = -1f;  // a short (flashlight) screech: when it breaks off and runs
        private bool _screeching;
        private bool _wasStalking;
        private float _nextLurkAt;

        private static readonly int SpeedId = Animator.StringToHash(SpeedParam);
        private static readonly int LocoSpeedId = Animator.StringToHash(LocoSpeedParam);
        private static readonly int SearchingId = Animator.StringToHash(SearchingParam);
        private static readonly int StaringId = Animator.StringToHash(StaringParam);

        private void Awake()
        {
            _ai = GetComponent<Wendigo>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false; // the AI moves the body, not the clips
            _lastPosition = transform.position;
            _screechSource = MakeSource(screechNearDistance, screechFarDistance);
            _lurkSource = MakeSource(lurkNearDistance, lurkFarDistance);
            if (_ai != null) _ai.OnLurk += PlayLurk;
        }

        private void OnDestroy()
        {
            if (_ai != null) _ai.OnLurk -= PlayLurk;
        }

        /// <summary>A new 3D audio source: full volume up to <paramref name="near"/> m and silent past <paramref name="far"/> m.</summary>
        private AudioSource MakeSource(float near, float far)
        {
            AudioSource s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f; // 3D: you can tell where it is
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = near;
            s.maxDistance = far;
            s.dopplerLevel = 0f;
            return s;
        }

        /// <summary>
        /// Every game: drives the animator from how fast the Rake is really moving and the AI's synced state, and plays
        /// the get-up, screech and attack one-shots when that state changes.
        /// </summary>
        private void Update()
        {
            if (_ai == null) return;
            UpdateSounds();
            if (animator == null || animator.runtimeAnimatorController == null) return;

            // the first frame it exists on this game: a fresh spawn rises up; one we joined late is already up
            if (!_started)
            {
                _started = true;
                _lastState = _ai.state;
                _lastHits = _ai.hitCount;
                _lastLightScares = _ai.lightScareCount;
                if (_ai.state == Wendigo.State.Starting) Play(GetUpState);
            }

            // how fast it's really moving (flat), smoothed
            float dt = Time.deltaTime;
            Vector3 p = transform.position;
            float v = dt > 0f ? new Vector2(p.x - _lastPosition.x, p.z - _lastPosition.z).magnitude / dt : 0f;
            _lastPosition = p;
            if (v > 20f) v = 0f; // teleported (respawned closer to the players)
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));

            animator.SetFloat(SpeedId, _speed);
            float clipSpeed = _speed < (walkClipSpeed + runClipSpeed) * 0.5f ? walkClipSpeed : runClipSpeed;
            animator.SetFloat(LocoSpeedId, _speed < 0.2f ? 1f : Mathf.Clamp(_speed / Mathf.Max(0.1f, clipSpeed), playbackRange.x, playbackRange.y));
            animator.SetBool(SearchingId, _ai.searchingUntil > 0 && NetworkTime.time < _ai.searchingUntil);
            animator.SetBool(StaringId, _ai.debutNetId != 0);

            // a chase starts: the full screech (it stands still for all of it, then charges)
            Wendigo.State state = _ai.state;
            if (state != _lastState)
            {
                if (state == Wendigo.State.Angry) Screech(ScreechSeconds);
                else if (_lastState == Wendigo.State.Angry && _screeching) BreakOffScreech(); // chase called off mid-screech
                _lastState = state;
            }

            // a flashlight drove it off: a short flinch-screech in the light, then it breaks off and runs
            int scares = _ai.lightScareCount;
            if (scares != _lastLightScares)
            {
                if (scares > _lastLightScares) Screech(Mathf.Min(ScreechSeconds, Mathf.Max(0.3f, _ai.lightFlinchTime)));
                _lastLightScares = scares;
            }
            if (_screechEndAt >= 0f && Time.time >= _screechEndAt) BreakOffScreech();
            if (_screeching && _screechEndAt < 0f && !_screech.Playing && _screechAt < 0f) _screeching = false;

            // it hit someone: swipe (alternating the two attacks)
            int hits = _ai.hitCount;
            if (hits != _lastHits)
            {
                if (hits > _lastHits) Play(_nextAttackIsSecond ? Attack2State : Attack1State);
                _nextAttackIsSecond = !_nextAttackIsSecond;
                _lastHits = hits;
            }
        }

        /// <summary>
        /// Screech for <paramref name="seconds"/>: the animation (made to last ScreechSeconds in the controller) and the
        /// sound together. Shorter than ScreechSeconds = a flinch: it breaks off into running when the time's up.
        /// </summary>
        private void Screech(float seconds)
        {
            Play(ScreechState);
            _screeching = true;
            _screechLength = Mathf.Max(0.2f, seconds - Mathf.Max(0f, screechSoundDelay));
            _screechAt = Time.time + Mathf.Max(0f, screechSoundDelay);
            _screechEndAt = seconds < ScreechSeconds - 0.01f ? Time.time + seconds : -1f;
        }

        /// <summary>Stops screeching early: back to walking/running, the sound fading out quickly.</summary>
        private void BreakOffScreech()
        {
            _screechEndAt = -1f;
            _screechAt = -1f;
            _screeching = false;
            _screech.FadeOutNow(0.35f);
            if (animator != null && animator.runtimeAnimatorController != null) Play(LocomotionState);
        }

        // ---------------- sounds ----------------

        /// <summary>
        /// Every frame: starts the screech sound when its delay is up, fades the lurk sound out when the stalking stops,
        /// and on the host, picks the next piece of lurk sound for everyone to hear.
        /// </summary>
        private void UpdateSounds()
        {
            if (_screechAt >= 0f && Time.time >= _screechAt) PlayScreechSound();
            _screech.Tick();

            // the lurking sound: while it stalks anyone, the host picks a piece every so often and everyone in
            // earshot hears it (3D, from the Rake; silent past lurkFarDistance)
            bool stalking = Stalking();
            if (!stalking && _wasStalking) _lurk.FadeOutNow(0.4f); // it's chasing / gone: cut it (quick fade)
            _lurk.Tick();

            if (NetworkServer.active)
            {
                if (stalking && !_wasStalking) _nextLurkAt = Time.time + Random.Range(lurkFirstDelay.x, lurkFirstDelay.y);
                if (stalking && lurkClip != null && Time.time >= _nextLurkAt)
                {
                    // a random piece of the (long) file each time, so it never sounds quite the same
                    float length = Mathf.Min(Random.Range(lurkLength.x, lurkLength.y), lurkClip.length);
                    float start = Random.Range(0f, Mathf.Max(0f, lurkClip.length - length));
                    _ai.ServerLurk(start, length, Random.Range(lurkPitch.x, lurkPitch.y));
                    _nextLurkAt = Time.time + length + Random.Range(lurkInterval.x, lurkInterval.y);
                }
            }
            _wasStalking = stalking;
        }

        /// <summary>The host said: play this piece of the lurk sound (every player's game, the host's included).</summary>
        private void PlayLurk(float start, float length, float pitch)
        {
            if (lurkClip == null || !Stalking()) return;
            float fade = Mathf.Min(lurkFade, length * 0.4f);
            _lurk.Play(_lurkSource, lurkClip, lurkVolume, pitch, start, length, fade, fade);
        }

        /// <summary>Plays the screech sound for the current screech's length, at a slightly random pitch.</summary>
        private void PlayScreechSound()
        {
            _screechAt = -1f;
            if (screechClip == null) return;
            // a short flinch fades out faster, so its fade-out still fits
            float fadeOut = Mathf.Min(screechFadeOut, _screechLength * 0.5f);
            _screech.Play(_screechSource, screechClip, screechVolume, Random.Range(screechPitch.x, screechPitch.y),
                screechSoundStart, _screechLength, Mathf.Min(screechFadeIn, _screechLength * 0.3f), fadeOut);
        }

        /// <summary>Is it stalking someone (or showing itself to someone, first encounter) right now?</summary>
        private bool Stalking() =>
            _ai.debutNetId != 0 || _ai.state == Wendigo.State.Stalking || _ai.state == Wendigo.State.Lurking;

        private void Play(string state)
        {
            int hash = Animator.StringToHash("Base Layer." + state);
            if (animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, blendTime, 0);
        }
    }
}
