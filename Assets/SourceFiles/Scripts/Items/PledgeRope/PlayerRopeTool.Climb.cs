using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Climbing a hanging Pledge Rope (one that was thrown up and caught on a ledge or over a beam). Local player only.
    ///   - Look at the rope within reach and press E to grab it: you hang off it facing the wall, hands on the rope.
    ///   - W climbs up, S slides down, along the rope's path (round the edge it goes over). You can look around but not walk.
    ///   - Climbing up uses stamina, and so does just hanging there, a little. Run out and you slowly slide down.
    ///   - Space lets go (a small hop off the wall). Reaching the bottom or the ground lets go too.
    ///   - At the top you pull yourself up onto the ledge, if there's room to stand; otherwise you stay at the top.
    ///   - Getting scared, hit or knocked down (anything that locks your controls or ragdolls you) knocks you off.
    /// It uses the controller's riding mode (no walking or gravity, looking still works) and moves the body itself;
    /// the body's position is synced like normal walking, so everyone sees you climb.
    /// </summary>
    public partial class PlayerRopeTool
    {
        [Header("Climbing")]
        [Tooltip("How far away you can grab a hanging rope (m).")]
        public float grabReach = 2.6f;
        [Tooltip("Climbing up (m/s).")]
        public float climbUpSpeed = 1.6f;
        [Tooltip("Sliding down (m/s).")]
        public float climbDownSpeed = 2.6f;
        [Tooltip("Sliding down with no stamina left (m/s).")]
        public float tiredSlideSpeed = 0.5f;
        [Tooltip("Stamina use climbing up, compared with sprinting (1 = the same).")]
        public float climbStaminaUse = 1.3f;
        [Tooltip("Stamina use just hanging on, compared with sprinting.")]
        public float hangStaminaUse = 0.25f;
        [Tooltip("How far below your hands your feet are (m).")]
        public float handHeight = 1.35f;
        [Tooltip("How far from the rope your body hangs (m), so you don't press into the wall.")]
        public float wallGap = 0.32f;
        [Tooltip("Seconds to pull yourself up onto the ledge at the top.")]
        public float mantleTime = 0.5f;

        private PlayerStamina _stamina;

        private PledgeRope _climbTarget;   // the hanging rope we're looking at
        private PledgeRope _climbing;      // the rope we're on
        private float _along;              // how far up the rope our hands are (m from its bottom)
        private Vector3 _away;             // which way our body hangs off the rope (flat, away from the wall)
        private bool _mantling;
        private Vector3 _mantleFrom, _mantleTo;
        private float _mantleT;
        private float _noRoomUntil;

        /// <summary>True while the local player is climbing a rope.</summary>
        public bool IsClimbing => _climbing != null;

        private void FindClimbTarget()
        {
            _climbTarget = null;
            if (!InputAllowed || _interactor.CurrentTarget != null || (_fpc != null && _fpc.IsRiding)) return;
            if (_ragdoll != null && _ragdoll.IsRagdolled) return;
            Camera cam = _interactor.AimCamera;
            if (cam == null) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            float best = float.MaxValue;
            foreach (PledgeRope rope in PledgeRope.All)
            {
                if (!rope.Climbable) continue;
                if (rope.RayNear(ray, grabReach, 0.3f, out _, out float distance) && distance < best)
                {
                    best = distance;
                    _climbTarget = rope;
                }
            }
        }

        /// <summary>Standing right next to the top or bottom of a hanging rope (so hold E takes it down)?</summary>
        private bool NearHangingEnd()
        {
            Vector3 me = PledgeRope.PlayerAttach(_me);
            foreach (PledgeRope rope in PledgeRope.All)
                if (rope.hanging && Mathf.Min(Vector3.Distance(me, rope.PositionA), Vector3.Distance(me, rope.PositionB)) < 2f) return true;
            return false;
        }

        private void StartClimb()
        {
            if (_climbTarget == null || _cc == null || !_cc.enabled) return;
            _climbing = _climbTarget;
            _climbTarget = null;

            // grab the rope where it's nearest our hands
            Vector3 hands = transform.position + Vector3.up * handHeight;
            _along = Mathf.Clamp(_climbing.ClosestAlong(hands), 0.1f, TopAlong(_climbing));
            Vector3 grip = _climbing.PointAlong(_along);
            _away = Flat(transform.position - grip);
            if (_away.sqrMagnitude < 0.01f && _interactor.AimCamera != null) _away = -Flat(_interactor.AimCamera.transform.forward);
            if (_away.sqrMagnitude < 0.01f) _away = -transform.forward;
            _away.Normalize();

            _mantling = false;
            if (_fpc != null) _fpc.IsRiding = true; // no walking or gravity; looking around still works
        }

        private void UpdateClimb()
        {
            // knocked off: the rope's gone, scared or hazed (controls locked), ragdolled, dead
            bool knockedOff = _climbing == null || !_climbing.Climbable || (_fpc != null && _fpc.InputLocked) ||
                              (_ragdoll != null && _ragdoll.IsRagdolled) || (!_mantling && (_cc == null || !_cc.enabled));
            if (knockedOff) { StopClimb(false); return; }

            Drain(0f);
            if (_mantling) { UpdateMantle(); return; }
            if (PauseMenu.IsOpen || Keybinds.Blocked) { Drain(hangStaminaUse); return; }

            if (Keybinds.Pressed(GameAction.Jump)) { StopClimb(true); return; }

            bool up = Keybinds.Held(GameAction.MoveForward), down = Keybinds.Held(GameAction.MoveBack);
            bool tired = _stamina != null && _stamina.Winded;
            float dt = Time.deltaTime;

            if (down) _along -= climbDownSpeed * dt;
            else if (up && !tired) { _along += climbUpSpeed * dt; Drain(climbStaminaUse); }
            else if (tired) _along -= tiredSlideSpeed * dt;   // arms give out
            else Drain(hangStaminaUse);                        // just hanging on

            // the top: pull yourself up onto the ledge
            float top = TopAlong(_climbing);
            if (_along >= top)
            {
                _along = top;
                if (Time.time >= _noRoomUntil && TryMantle()) return;
            }

            // the bottom: let go
            if (_along <= 0.05f || (down && OnGround())) { StopClimb(false); return; }

            // hands on the rope, body hanging just off it
            Vector3 grip = _climbing.PointAlong(_along);
            Vector3 target = grip - Vector3.up * handHeight + _away * wallGap;
            _cc.Move((target - transform.position) * (1f - Mathf.Exp(-18f * dt)));
        }

        /// <summary>How far up the rope you can climb: to the edge it goes over (then you pull yourself up), or near its top.</summary>
        private static float TopAlong(PledgeRope rope)
        {
            int n = rope.View.Count;
            float total = rope.PathLength(rope.PositionA, rope.PositionB);
            if (n > 0)
            {
                // the last bit runs flat over the top of the ledge to where it's tied: stop at the edge
                Vector3 edge = rope.BendAt(n - 1);
                Vector3 lastBit = rope.PositionB - edge;
                if (lastBit.sqrMagnitude > 0.0001f && Mathf.Abs(lastBit.normalized.y) < 0.6f)
                    return Mathf.Max(0.1f, rope.ClosestAlong(edge));
            }
            return Mathf.Max(0.1f, total - 0.2f);
        }

        private bool TryMantle()
        {
            // onto the ledge: a step past the edge, toward where the rope is tied
            int n = _climbing.View.Count;
            Vector3 edge = n > 0 ? _climbing.BendAt(n - 1) : _climbing.PositionB;
            Vector3 onto = Flat(_climbing.PositionB - edge);
            if (onto.sqrMagnitude < 0.01f) onto = -_away;
            onto.Normalize();

            Vector3 probe = edge + onto * 0.5f + Vector3.up * 1.2f;
            float radius = _cc != null ? _cc.radius : 0.3f;
            float height = _cc != null ? _cc.height : 1.8f;
            bool room = Physics.Raycast(probe, Vector3.down, out RaycastHit floor, 2.5f, ~0, QueryTriggerInteraction.Ignore) &&
                        floor.normal.y > 0.6f &&
                        !Physics.CheckCapsule(floor.point + Vector3.up * (radius + 0.05f), floor.point + Vector3.up * (height - radius),
                                              radius * 0.9f, ~0, QueryTriggerInteraction.Ignore);
            if (!room)
            {
                _noRoomUntil = Time.time + 1f; // don't try every frame (and show "No room" meanwhile)
                return false;
            }

            _mantling = true;
            _mantleT = 0f;
            _mantleFrom = transform.position;
            _mantleTo = floor.point + Vector3.up * 0.02f;
            _cc.enabled = false; // moved by hand for the pull-up (over the edge without catching on it)
            Drain(climbStaminaUse);
            return true;
        }

        private void UpdateMantle()
        {
            _mantleT += Time.deltaTime / Mathf.Max(0.05f, mantleTime);
            float t = Mathf.Clamp01(_mantleT);
            // first up level with the ledge, then forward onto it
            Vector3 raised = new Vector3(_mantleFrom.x, _mantleTo.y + 0.25f, _mantleFrom.z);
            transform.position = t < 0.55f
                ? Vector3.Lerp(_mantleFrom, raised, Mathf.SmoothStep(0f, 1f, t / 0.55f))
                : Vector3.Lerp(raised, _mantleTo, Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f));
            if (t >= 1f) StopClimb(false);
        }

        private void StopClimb(bool jumpOff)
        {
            _climbing = null;
            _mantling = false;
            if (_cc != null && !_cc.enabled && (_ragdoll == null || !_ragdoll.IsRagdolled)) _cc.enabled = true;
            if (_fpc != null)
            {
                _fpc.IsRiding = false;
                if (jumpOff) _fpc.VerticalVelocity = 3.5f;
            }
            if (jumpOff && _cc != null && _cc.enabled) _cc.Move(_away * 0.3f); // a little hop off the wall
            if (_stamina != null) _stamina.ExtraDrain = 0f;
        }

        private void Drain(float use)
        {
            if (_stamina != null) _stamina.ExtraDrain = use;
        }

        private bool OnGround() =>
            Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, 0.25f, ~0, QueryTriggerInteraction.Ignore);

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Climbing hints. True if it drew something (the other rope prompts then stay out of the way).</summary>
        private bool DrawClimbPrompts(float s)
        {
            if (_climbing != null)
            {
                if (_mantling) return true;
                if (Time.time < _noRoomUntil)
                    HudTheme.Prompts(Screen.width / 2f, Screen.height * 0.72f - 40f * s, 26f, TextAnchor.MiddleCenter, "!", "No room to climb up here");
                HudTheme.Prompts(Screen.width / 2f, Screen.height * 0.72f, 30f, TextAnchor.MiddleCenter,
                    Keybinds.KeyName(GameAction.MoveForward), "Climb",
                    Keybinds.KeyName(GameAction.MoveBack), "Down",
                    Keybinds.KeyName(GameAction.Jump), "Let go");
                return true;
            }
            if (_climbTarget != null && _tiePrompt == null)
            {
                float y = Screen.height / 2f + 26f * s;
                HudTheme.Prompts(Screen.width / 2f, y, 30f, TextAnchor.MiddleCenter, Keybinds.KeyName(GameAction.Interact), "Climb rope");
                return true;
            }
            return false;
        }
    }
}
