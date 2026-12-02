using DonkaPhiPisa.Health;
using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Climbing a hanging Pledge Rope (one that was thrown up and caught on a ledge or over a beam). Local player only.
    ///   - Look at the rope within reach and press E to grab it (one climber at a time).
    ///   - The rope swings, and you swing with it: grabbing it on the run sets it swinging, every pull up makes it
    ///     sway, and A/D swings it on purpose. It bounces off walls; hitting one hard costs stamina, very hard knocks you off.
    ///   - W climbs up, S slides down. Climbing is slow and tiring, and slower still while the rope swings.
    ///     Climbing up uses a lot of stamina, just hanging on uses some. Run out and you slowly slide down.
    ///   - Space lets go. Reaching the end of the rope or the ground lets go too.
    ///   - At the top you pull yourself up onto the ledge, if there's room to stand; otherwise you stay at the top.
    ///   - Getting scared, hit or knocked down (anything that locks your controls or ragdolls you) knocks you off.
    /// It uses the controller's riding mode (no walking or gravity, looking still works) and moves the body itself, so
    /// everyone sees you swing; the rope itself (PledgeRope) does the swinging.
    /// </summary>
    public partial class PlayerRopeTool
    {
        [Header("Climbing")]
        [Tooltip("How far away you can grab a hanging rope (m).")]
        public float grabReach = 2.6f;
        [Tooltip("Climbing up (m/s), when the rope is still.")]
        public float climbUpSpeed = 0.9f;
        [Tooltip("Sliding down (m/s).")]
        public float climbDownSpeed = 2f;
        [Tooltip("Sliding down with no stamina left (m/s).")]
        public float tiredSlideSpeed = 0.6f;
        [Tooltip("Stamina use climbing up, compared with sprinting (1 = the same). A full bar climbs about 6 m.")]
        public float climbStaminaUse = 1.2f;
        [Tooltip("Stamina use just hanging on, compared with sprinting.")]
        public float hangStaminaUse = 0.2f;
        [Tooltip("How much a swinging rope slows you down (per m/s of swing).")]
        public float swingSlowdown = 0.5f;
        [Tooltip("How hard A/D swings the rope (m/s²).")]
        public float swingPush = 2.5f;
        [Tooltip("Every pull up makes the rope sway this much (m/s), left and right in turn.")]
        public float pullSway = 0.12f;
        [Tooltip("Holding still (no keys) steadies the rope: this much extra slowing of the swing.")]
        public float steadying = 3f;
        [Tooltip("Swinging into a wall faster than this (m/s) costs stamina...")]
        public float slamTired = 2f;
        [Tooltip("...and faster than this knocks you off.")]
        public float slamKnockOff = 4.5f;
        [Tooltip("Seconds to pull yourself up onto the ledge at the top.")]
        public float mantleTime = 0.5f;

        private PlayerStamina _stamina;

        private PledgeRope _climbTarget;   // the hanging rope we're looking at
        private PledgeRope _climbing;      // the rope we're on
        private float _climbedSincePull;   // for the sway each pull adds
        private int _pullSide = 1;
        private float _climbStartedAt;
        private bool _mantling;
        private Vector3 _mantleFrom, _mantleTo;
        private float _mantleT;
        private float _noRoomUntil;

        /// <summary>True while the local player is climbing a rope.</summary>
        public bool IsClimbing => _climbing != null;

        /// <summary>Picks the climbable rope nearest along the crosshair within <see cref="grabReach"/>, skipping ones someone else is on.</summary>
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
                if (!rope.Climbable || (rope.climber != null && rope.climber != _me)) continue; // someone's already on it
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
                if (rope.hanging && rope.climber == null &&
                    Mathf.Min(Vector3.Distance(me, rope.PositionA), Vector3.Distance(me, rope.PositionB)) < 2f) return true;
            return false;
        }

        /// <summary>Grabs the rope we're looking at where our hands are, tells the server we're on it, and switches to riding mode.</summary>
        private void StartClimb()
        {
            if (_climbTarget == null || _cc == null || !_cc.enabled) return;
            _climbing = _climbTarget;
            _climbTarget = null;

            // grab it where our hands are; running into it sets it swinging
            Vector3 hands = transform.position + Vector3.up * PledgeRope.ClimbHandHeight;
            _climbing.LocalClimbBegin(hands, _cc.velocity);
            _interactor.CmdRopeClimb(_climbing.netIdentity, true);

            _climbedSincePull = 0f;
            _climbStartedAt = Time.time;
            _mantling = false;
            if (_fpc != null) _fpc.IsRiding = true; // no walking or gravity; looking around still works
        }

        /// <summary>
        /// Every frame on the rope: knocks you off if needed, climbs or slides with W/S, swings with A/D, spends stamina,
        /// tries the pull-up at the top, lets go at the bottom, and moves the body to hang below the hands.
        /// </summary>
        private void UpdateClimb()
        {
            // knocked off: the rope's gone, someone else got it first, scared or hazed (controls locked), ragdolled, dead
            bool taken = _climbing != null && _climbing.climber != null && _climbing.climber != _me && Time.time - _climbStartedAt > 0.5f;
            bool knockedOff = _climbing == null || !_climbing.Climbable || taken || (_fpc != null && _fpc.InputLocked) ||
                              (_ragdoll != null && _ragdoll.IsRagdolled) || (!_mantling && (_cc == null || !_cc.enabled));
            if (knockedOff) { StopClimb(false); return; }

            Drain(0f);
            if (_mantling) { UpdateMantle(); return; }

            float dt = Time.deltaTime;
            bool typing = PauseMenu.IsOpen || Keybinds.Blocked;
            if (!typing && Keybinds.Pressed(GameAction.Jump)) { StopClimb(true); return; }

            bool up = !typing && Keybinds.Held(GameAction.MoveForward);
            bool down = !typing && Keybinds.Held(GameAction.MoveBack);
            float side = typing ? 0f : (Keybinds.Held(GameAction.MoveRight) ? 1f : 0f) - (Keybinds.Held(GameAction.MoveLeft) ? 1f : 0f);
            bool tired = _stamina != null && _stamina.Winded;

            Camera cam = _interactor.AimCamera;
            Vector3 right = cam != null ? Flat(cam.transform.right).normalized : transform.right;

            // up and down the rope: slow and tiring, slower the more it swings
            float hold = 1f / (1f + swingSlowdown * _climbing.SwingSpeed);
            float distance = _climbing.LocalClimbDistance;
            if (down) distance += climbDownSpeed * dt;
            else if (up && !tired)
            {
                float climbed = climbUpSpeed * hold * dt;
                distance -= climbed;
                Drain(climbStaminaUse);
                // every pull sways the rope, left and right in turn
                _climbedSincePull += climbed;
                if (_climbedSincePull >= 0.4f)
                {
                    _climbedSincePull = 0f;
                    _pullSide = -_pullSide;
                    _climbing.LocalClimbKick(right * (_pullSide * pullSway));
                }
            }
            else if (tired) distance += tiredSlideSpeed * dt; // arms give out
            else Drain(hangStaminaUse);                        // just hanging on

            // A/D: swing it. Holding still steadies it.
            if (side != 0f) { _climbing.LocalClimbPush(right * (side * swingPush)); Drain(hangStaminaUse); }
            _climbing.LocalSteadying = side == 0f && !up && !down ? steadying : 0f;

            // swinging into a wall
            float slam = _climbing.TakeSlam();
            if (slam > slamKnockOff) { StopClimb(false); return; }
            if (slam > slamTired && _stamina != null) _stamina.Spend(0.08f);

            // the top: pull yourself up onto the ledge
            if (distance <= 0.35f)
            {
                distance = 0.35f;
                if (Time.time >= _noRoomUntil && TryMantle()) return;
            }
            _climbing.LocalClimbDistance = distance;

            // off the end of the rope, or down on the ground: let go
            if (distance >= _climbing.hangLength - 0.05f || (down && OnGround())) { StopClimb(false); return; }

            // hands on the rope where it's swung to, body hanging below them
            Vector3 target = _climbing.LocalHands - Vector3.up * PledgeRope.ClimbHandHeight;
            _cc.Move((target - transform.position) * (1f - Mathf.Exp(-25f * dt)));
        }

        /// <summary>
        /// At the top: starts the pull-up onto the ledge if there's floor and room to stand just past the edge.
        /// Returns false (and waits a second before trying again) when there's no room.
        /// </summary>
        private bool TryMantle()
        {
            // onto the ledge: a step past the edge, toward where the rope is tied (or the way we're facing, off a beam)
            Vector3 edge = _climbing.HangPivot;
            int n = _climbing.View.Count;
            Vector3 next = n > 1 ? _climbing.BendAt(1) : _climbing.PositionB;
            Vector3 onto = Flat(next - edge);
            if (onto.sqrMagnitude < 0.01f && _interactor.AimCamera != null) onto = Flat(_interactor.AimCamera.transform.forward);
            if (onto.sqrMagnitude < 0.01f) onto = transform.forward;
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
            if (_stamina != null) _stamina.Spend(0.05f);
            return true;
        }

        /// <summary>Moves the body through the pull-up: up level with the ledge, then forward onto it, then lets go of the rope.</summary>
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

        /// <summary>Lets go of the rope (tells the server), gives back normal movement and stamina, and hops a little if we jumped off.</summary>
        private void StopClimb(bool jumpOff)
        {
            if (_climbing != null)
            {
                _climbing.LocalClimbEnd();
                if (_climbing.netIdentity != null) _interactor.CmdRopeClimb(_climbing.netIdentity, false);
            }
            _climbing = null;
            _mantling = false;
            if (_cc != null && !_cc.enabled && (_ragdoll == null || !_ragdoll.IsRagdolled)) _cc.enabled = true;
            if (_fpc != null)
            {
                _fpc.IsRiding = false;
                if (jumpOff) _fpc.VerticalVelocity = 3.5f;
            }
            if (_stamina != null) _stamina.ExtraDrain = 0f;
        }

        private void Drain(float use)
        {
            if (_stamina != null) _stamina.ExtraDrain = Mathf.Max(use, use > 0f ? _stamina.ExtraDrain : 0f);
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
                    Keybinds.KeyName(GameAction.MoveLeft) + "/" + Keybinds.KeyName(GameAction.MoveRight), "Swing",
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
