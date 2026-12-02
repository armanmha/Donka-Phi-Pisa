using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// Test-scene helper, not part of the game. A picture-in-picture camera in the corner of the
    /// Game view that films your own player from the outside, so you can see how the flashlight
    /// hold looks to other players while you keep playing in first person.
    ///
    /// Your body stays hidden in your own first-person view; it's drawn only for this camera.
    ///
    /// Put it on an empty GameObject in a test scene. Keys while playing:
    ///   F3 = show / hide      F4 = right hand close-up / whole body
    ///   [ and ] = orbit around    - and = = zoom out / in
    ///   ; and ' = tilt up / down  9 / 8 = move the view up / down
    /// </summary>
    [DefaultExecutionOrder(1100)] // after FlashlightHandIK, so it frames the arm where it actually ends up
    public class OutsideViewCamera : MonoBehaviour
    {
        [Tooltip("Show the outside view. F3 toggles it while playing.")]
        public bool visible = true;

        [Tooltip("On: close-up of the right hand. Off: whole body. F4 toggles it while playing.")]
        public bool focusHand = true;

        [Tooltip("Where the camera sits around the player, in degrees. 0 = behind, 90 = left side, 180 = in front, 270 = right side.")]
        public float orbitAngle = 225f;

        [Tooltip("How far above the target the camera looks down from, in degrees. ; and ' tilt it while playing.")]
        [Range(-60f, 80f)] public float pitch = 10f;

        [Tooltip("Moves the point the camera looks at (and orbits around) up or down, in metres. 9 (up) / 8 (down) while playing.")]
        public float heightOffset = 0f;

        [Tooltip("Camera distance from the right hand in close-up mode (metres).")]
        [Min(0.2f)] public float handDistance = 0.7f;

        [Tooltip("Camera distance from the chest in whole-body mode (metres).")]
        [Min(0.5f)] public float bodyDistance = 2.6f;

        [Tooltip("Where the view sits in the Game view: x, y, width, height, as fractions of the screen.")]
        public Rect screenArea = new Rect(0.62f, 0.55f, 0.36f, 0.42f);

        private Camera _cam;
        private Transform _player;
        private Animator _animator;
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<ShadowCastingMode> _savedModes = new List<ShadowCastingMode>();
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private PlayerFlashlight _flashlight;
        private Transform _heldInHand;

        private void Awake()
        {
            var go = new GameObject("Outside View Camera");
            go.transform.SetParent(transform, false);
            _cam = go.AddComponent<Camera>();
            _cam.depth = 50;            // draw on top of the player's own camera
            _cam.nearClipPlane = 0.05f;
            _cam.enabled = false;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeRender;
            RenderPipelineManager.endCameraRendering += AfterRender;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeRender;
            RenderPipelineManager.endCameraRendering -= AfterRender;
            RestoreRenderers();
            if (_cam != null) _cam.enabled = false;
        }

        /// <summary>The test keys: F3 / F4 toggles, and held keys orbit, tilt, raise and zoom the view (see the class summary).</summary>
        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || DonkaPhiPisa.UI.Keybinds.Blocked) return;

            if (kb.f3Key.wasPressedThisFrame) visible = !visible;
            if (kb.f4Key.wasPressedThisFrame) focusHand = !focusHand;

            if (kb.leftBracketKey.isPressed) orbitAngle -= 90f * Time.deltaTime;
            if (kb.rightBracketKey.isPressed) orbitAngle += 90f * Time.deltaTime;

            if (kb.semicolonKey.isPressed) pitch = Mathf.Clamp(pitch + 45f * Time.deltaTime, -60f, 80f);
            if (kb.quoteKey.isPressed) pitch = Mathf.Clamp(pitch - 45f * Time.deltaTime, -60f, 80f);

            if (kb.digit9Key.isPressed) heightOffset += 0.3f * Time.deltaTime;
            if (kb.digit8Key.isPressed) heightOffset -= 0.3f * Time.deltaTime;

            float zoom = 0f;
            if (kb.minusKey.isPressed) zoom += 1f;
            if (kb.equalsKey.isPressed) zoom -= 1f;
            if (zoom != 0f)
            {
                if (focusHand) handDistance = Mathf.Max(0.2f, handDistance + zoom * 0.5f * Time.deltaTime);
                else bodyDistance = Mathf.Max(0.5f, bodyDistance + zoom * 1.5f * Time.deltaTime);
            }
        }

        /// <summary>Places the corner camera around your player (hand or chest), turning with the way your model faces.</summary>
        private void LateUpdate()
        {
            FindPlayer();

            bool show = visible && _player != null;
            _cam.enabled = show;
            if (!show) return;

            _cam.rect = screenArea;

            // face the way the visible model faces, so "front" and "right side" stay put as you turn
            Transform facing = _animator != null ? _animator.transform : _player;
            Vector3 target = Target() + Vector3.up * heightOffset;
            Quaternion around = Quaternion.Euler(pitch, facing.eulerAngles.y + orbitAngle, 0f);
            float distance = focusHand ? handDistance : bodyDistance;

            _cam.transform.position = target + around * (Vector3.back * distance);
            _cam.transform.LookAt(target);
        }

        /// <summary>Finds your local player and the humanoid Animator of the model you're wearing right now.</summary>
        private void FindPlayer()
        {
            if (_player == null && NetworkClient.localPlayer != null)
                _player = NetworkClient.localPlayer.transform;
            if (_player == null) return;

            // the player prefab holds several models and only the chosen one is active, so re-check
            if (_animator != null && _animator.isActiveAndEnabled) return;
            _animator = null;
            foreach (Animator a in _player.GetComponentsInChildren<Animator>())
            {
                if (a.isHuman && a.isActiveAndEnabled)
                {
                    _animator = a;
                    break;
                }
            }
        }

        /// <summary>
        /// What the camera looks at: the right hand (between it and the held flashlight, if it's up) or the chest.
        /// Falls back to a point 1.2 m above the player if there's no humanoid model.
        /// </summary>
        private Vector3 Target()
        {
            if (_animator != null)
            {
                Transform bone = _animator.GetBoneTransform(focusHand ? HumanBodyBones.RightHand : HumanBodyBones.Chest);
                if (bone != null)
                {
                    // close-up: centre between the hand and the flashlight it's holding
                    if (focusHand)
                    {
                        if (_heldInHand == null) _heldInHand = _animator.transform.Find("Flashlight In Hand");
                        if (_heldInHand != null && _heldInHand.gameObject.activeInHierarchy)
                            return (bone.position + _heldInHand.position) * 0.5f;
                    }
                    return bone.position;
                }
            }
            return _player.position + Vector3.up * 1.2f;
        }

        // The game hides your own body by switching its renderers to "shadows only".
        // Turn them back on just while this camera draws, then put them back.
        private void BeforeRender(ScriptableRenderContext context, Camera cam)
        {
            if (cam != _cam || _player == null) return;

            _player.GetComponentsInChildren(true, _renderers);
            _savedModes.Clear();
            foreach (Renderer r in _renderers)
            {
                _savedModes.Add(r.shadowCastingMode);
                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                    r.shadowCastingMode = ShadowCastingMode.On;
            }

            // your first-person flashlight (floating at your eyes) is only for you; other players see the one in the hand
            if (_flashlight == null) _flashlight = _player.GetComponentInChildren<PlayerFlashlight>();
            if (_flashlight != null && _flashlight.HeldRig != null)
                foreach (Renderer r in _flashlight.HeldRig.GetComponentsInChildren<Renderer>())
                    if (r.enabled)
                    {
                        r.enabled = false;
                        _hidden.Add(r);
                    }
        }

        private void AfterRender(ScriptableRenderContext context, Camera cam)
        {
            if (cam == _cam) RestoreRenderers();
        }

        /// <summary>Puts back what <see cref="BeforeRender"/> changed: the body's shadow-only modes and the first-person flashlight.</summary>
        private void RestoreRenderers()
        {
            for (int i = 0; i < _renderers.Count && i < _savedModes.Count; i++)
                if (_renderers[i] != null) _renderers[i].shadowCastingMode = _savedModes[i];
            _renderers.Clear();
            _savedModes.Clear();

            foreach (Renderer r in _hidden)
                if (r != null) r.enabled = true;
            _hidden.Clear();
        }
    }
}
