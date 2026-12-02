using DonkaPhiPisa.UI;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Items
{
    /// <summary>
    /// Hauling a rope in hand over hand. Local player only.
    ///   - Look at a rope you're tied to (or at whatever's on the other end) and hold left-click: the rope gets shorter,
    ///     so the other end comes to you. A teammate is dragged closer, an object slides over, a teammate dangling off a
    ///     ledge is hauled up. You brace while you haul, so the rope doesn't drag you.
    ///     A rope tied to a tree or a post can't come to you, so hauling it in pulls you to it instead.
    ///   - Let go and the rope slides back out to the length it was tied with (PledgeRope.returnSpeed).
    /// The server changes the rope's length (PledgeRope.ServerReel); each player's own game does the pulling as usual.
    /// </summary>
    public partial class PlayerRopeTool
    {
        [Header("Hauling in")]
        [Tooltip("How far away you can grab your rope to haul it (m).")]
        public float reelReach = 3.5f;
        [Tooltip("Each pull of the rope tugs your view this much (degrees).")]
        public float reelKick = 1.5f;

        private PledgeRope _reelTarget;   // our rope that we're looking at
        private PledgeRope _reeling;      // our rope we're hauling right now
        private int _reelDirection;       // 1 in, -1 out, 0 not
        private float _nextReelKick;

        /// <summary>
        /// Every frame: finds our rope under the crosshair and, while left-click is held, asks the server to haul it in
        /// (and to stop when we let go), with a little view tug for each pull.
        /// </summary>
        private void UpdateReel()
        {
            _reelTarget = InputAllowed ? FindOwnRope() : null;
            if (_reelTarget != null) _tiePrompt = null; // looking at our own rope: left-click hauls it, it doesn't tie a new one

            int want = 0;
            PledgeRope rope = _reeling != null && PledgeRope.All.Contains(_reeling) && _reeling.Involves(_me) ? _reeling : _reelTarget;
            if (rope != null && InputAllowed)
            {
                // keep hauling while the button is held, even if your aim drifts off the rope (hand over hand)
                bool holding = _reeling != null || _reelTarget != null;
                if (holding && MouseHeld(0)) want = 1;
            }
            if (want == 0) rope = _reeling;

            if (want != _reelDirection || rope != _reeling)
            {
                if (_reeling != null && _reeling != rope && _reeling.netIdentity != null) _interactor.CmdRopeReel(_reeling.netIdentity, 0);
                if (rope != null && rope.netIdentity != null) _interactor.CmdRopeReel(rope.netIdentity, (sbyte)want);
                _reeling = want != 0 ? rope : null;
                _reelDirection = want;
                _nextReelKick = Time.time;
            }

            // hand over hand: a little tug of the view with each pull
            if (_reeling != null && _reelDirection != 0 && Time.time >= _nextReelKick)
            {
                DonkaPhiPisa.CameraEffects.CameraKick.Kick(new Vector3(reelKick * _reelDirection, 0f, 0f));
                _nextReelKick = Time.time + 0.4f;
            }
        }

        /// <summary>A rope we're tied to that we're looking at (the rope itself, or whatever's on its other end), or null.</summary>
        private PledgeRope FindOwnRope()
        {
            Camera cam = _interactor.AimCamera;
            if (cam == null) return null;
            Ray ray = new Ray(cam.transform.position, cam.transform.forward);

            // looking straight at the teammate or object on the other end
            if (Physics.Raycast(ray, out RaycastHit hit, reelReach * 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                var id = hit.collider.GetComponentInParent<Mirror.NetworkIdentity>();
                if (id != null && id != _me)
                    foreach (PledgeRope rope in PledgeRope.All)
                        if (rope.Involves(_me) && rope.Other(_me) == id) return rope;
            }

            // or at the rope
            PledgeRope best = null;
            float bestDistance = float.MaxValue;
            foreach (PledgeRope rope in PledgeRope.All)
            {
                if (!rope.Involves(_me)) continue;
                if (rope.RayNear(ray, reelReach, 0.35f, out _, out float distance) && distance < bestDistance && distance > 0.3f)
                {
                    bestDistance = distance;
                    best = rope;
                }
            }
            return best;
        }

        private static bool MouseHeld(int button)
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current == null) return false;
            return button == 0 ? Mouse.current.leftButton.isPressed : Mouse.current.rightButton.isPressed;
#else
            return Input.GetMouseButton(button);
#endif
        }

        /// <summary>The hauling hints. True if it drew something.</summary>
        private bool DrawReelPrompts(float s)
        {
            if (_reelTarget == null && _reeling == null) return false;
            float y = Screen.height / 2f + (string.IsNullOrEmpty(_interactor.CurrentPrompt) ? 26f : 64f) * s;
            string inLabel = _reeling != null && _reelDirection > 0 ? "Hauling in..." : "Haul in";
            HudTheme.Prompts(Screen.width / 2f, y, 30f, TextAnchor.MiddleCenter, "Hold LMB", inLabel);
            return true;
        }
    }
}
