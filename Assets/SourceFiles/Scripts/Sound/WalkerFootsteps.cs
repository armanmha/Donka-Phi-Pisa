using UnityEngine;

namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// Footsteps for things that walk around without an animation telling us when a foot lands: the frat brothers and
    /// the Wendigo. Every game works it out from how far it's moved (the server walks them; everyone else sees them
    /// move), so nothing's networked: a step every stride, on whatever's underfoot (<see cref="Footsteps"/>), louder and
    /// carrying further the faster it goes. Creeping along is barely a whisper, running is easy to hear.
    ///
    /// A monster (<see cref="monster"/>) also has its own feet: soft creature steps when it creeps
    /// (Resources/Sounds/Footsteps/Monster/Creep), heavy stomps when it runs (Monster/Stomp), over the ground's sound.
    /// FratBrotherNPC and Wendigo add this themselves; it works on anything else that moves too.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Sound/Walker Footsteps")]
    public class WalkerFootsteps : MonoBehaviour
    {
        [Tooltip("A monster: creature steps and stomps as well as the ground's sound.")]
        public bool monster;
        [Tooltip("Metres per step when walking (it lengthens when running).")]
        public float stride = 0.8f;
        [Tooltip("At this speed (m/s) or faster it's running: longest strides, loudest steps (a monster stomps).")]
        public float runSpeed = 5f;
        [Tooltip("How loud a running step is (creeping is much quieter).")]
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("How far a running step can be heard (m). Slower steps carry less far.")]
        public float hearRange = 30f;

        private Vector3 _last;
        private float _speed, _sinceStep, _lastAnimationStep = -100f;
        private bool _started;

        private void OnEnable() => _started = false;

        private void Start()
        {
            // its walk/run animations may mark when each foot lands ("OnFootstep", like the player's): listen for them
            foreach (Animator a in GetComponentsInChildren<Animator>(true))
                if (!a.TryGetComponent(out FootstepEventRelay _)) a.gameObject.AddComponent<FootstepEventRelay>().steps = this;
        }

        /// <summary>A foot landed, says the animation (FootstepEventRelay): step now. Takes over from the stride timing.</summary>
        public void AnimationStep()
        {
            if (_speed < 0.4f) return; // the animation can still be blending out after it stopped
            _lastAnimationStep = Time.time;
            Step(Mathf.Clamp01(_speed / runSpeed));
        }

        /// <summary>Every game: works out its speed from how far it moved, and steps once per stride (unless the animation is marking steps).</summary>
        private void Update()
        {
            Vector3 p = transform.position;
            if (!_started) { _last = p; _started = true; return; }
            Vector3 move = p - _last;
            _last = p;
            move.y = 0f;
            float dist = move.magnitude;
            if (dist > 3f) return; // teleported (spawned, moved by a script): not a step
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            _speed = Mathf.Lerp(_speed, dist / dt, 1f - Mathf.Exp(-8f * dt)); // smoothed: network updates come in bursts
            if (_speed < 0.4f) { _sinceStep = stride * 0.6f; return; } // standing: the first step comes soon after it moves

            if (Time.time - _lastAnimationStep < 1.5f) return; // the animation is marking the steps: it knows best
            float run = Mathf.Clamp01(_speed / runSpeed);
            _sinceStep += dist;
            if (_sinceStep < stride * Mathf.Lerp(1f, 1.7f, run)) return;
            _sinceStep = 0f;
            Step(run);
        }

        /// <summary>One step on whatever's underfoot, louder and further-reaching the closer to running (0-1); a monster adds creeps or stomps.</summary>
        private void Step(float run)
        {
            Vector3 feet = transform.position;
            Footsteps.Surface surface = Footsteps.Under(feet);
            float loud = volume * Mathf.Lerp(0.15f, 1f, run * run); // creeping is quiet, running isn't
            float range = hearRange * Mathf.Lerp(0.35f, 1f, run);
            AudioClip ground = Footsteps.Clip(surface);

            if (!monster)
            {
                Footsteps.PlayAt(ground, feet, loud * Footsteps.Loudness(surface), range);
                return;
            }
            bool stomp = run >= 0.95f;
            AudioClip own = Footsteps.Pick(stomp ? "Footsteps/Monster/Stomp" : "Footsteps/Monster/Creep");
            Footsteps.PlayAt(own, feet, stomp ? volume : loud, stomp ? hearRange * 1.5f : range, minDistance: stomp ? 3f : 1.5f,
                pitch: stomp ? 1f : 0.95f, pitchSpread: 0.08f);
            Footsteps.PlayAt(ground, feet, loud * 0.6f * Footsteps.Loudness(surface), range, pitch: 0.8f); // heavier feet
        }
    }
}
