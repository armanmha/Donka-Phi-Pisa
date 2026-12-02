using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Monsters
{
    /// <summary>
    /// Plays the Rake model's animations from what the Wendigo AI is doing. Runs on EVERY player's game: only the host
    /// runs the AI, so everyone else works it out from how fast the body moves (NetworkTransform) and the AI's synced
    /// state, hit count and search time.
    ///   - Walking / running: the Locomotion blend tree (Idle -> Walk -> Run) from its speed.
    ///   - Stopped to look around: Search.
    ///   - A chase starts: Screech (the AI stands still for chaseWindup while it plays), then it runs.
    ///   - A flashlight drives it off: Screech again (it flinches for lightFlinchTime), then it runs away.
    ///   - It hits someone: Attack1 / Attack2, taking turns.
    ///   - Just spawned: GetUp (it rises out of the ground before it starts moving).
    /// The controller (RakeMonster.controller) is made by Tools > Donka Phi Pisa > Monsters > Build Rake Monster.
    /// Lives on the Rake's root, next to the Wendigo; the Animator is on the model below it.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Monsters/Rake Animation")]
    public class RakeAnimation : MonoBehaviour
    {
        // state + parameter names in RakeMonster.controller (kept in step with the builder)
        public const string LocomotionState = "Locomotion", ScreechState = "Screech", Attack1State = "Attack1",
            Attack2State = "Attack2", GetUpState = "GetUp";
        public const string SpeedParam = "Speed", LocoSpeedParam = "LocoSpeed", SearchingParam = "Searching";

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

        private Wendigo _ai;
        private Vector3 _lastPosition;
        private float _speed;
        private Wendigo.State _lastState = (Wendigo.State)255;
        private int _lastHits = -1;
        private int _lastLightScares = -1;
        private bool _nextAttackIsSecond;
        private bool _started;

        private static readonly int SpeedId = Animator.StringToHash(SpeedParam);
        private static readonly int LocoSpeedId = Animator.StringToHash(LocoSpeedParam);
        private static readonly int SearchingId = Animator.StringToHash(SearchingParam);

        private void Awake()
        {
            _ai = GetComponent<Wendigo>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false; // the AI moves the body, not the clips
            _lastPosition = transform.position;
        }

        private void Update()
        {
            if (animator == null || _ai == null || animator.runtimeAnimatorController == null) return;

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

            // a chase starts: screech
            Wendigo.State state = _ai.state;
            if (state != _lastState)
            {
                if (state == Wendigo.State.Angry) Play(ScreechState);
                _lastState = state;
            }

            // a flashlight drove it off: it flinches and screeches in the light before running
            int scares = _ai.lightScareCount;
            if (scares != _lastLightScares)
            {
                if (scares > _lastLightScares) Play(ScreechState);
                _lastLightScares = scares;
            }

            // it hit someone: swipe (alternating the two attacks)
            int hits = _ai.hitCount;
            if (hits != _lastHits)
            {
                if (hits > _lastHits) Play(_nextAttackIsSecond ? Attack2State : Attack1State);
                _nextAttackIsSecond = !_nextAttackIsSecond;
                _lastHits = hits;
            }
        }

        private void Play(string state)
        {
            int hash = Animator.StringToHash("Base Layer." + state);
            if (animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, blendTime, 0);
        }
    }
}
