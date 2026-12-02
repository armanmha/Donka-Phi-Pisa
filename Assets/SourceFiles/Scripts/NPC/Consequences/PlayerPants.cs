using DonkaPhiPisa.CameraEffects;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// Consequence: the frat brother pants you. Lives on "Robot".
    ///
    /// While your pants are down you can't sprint or jump, you walk slower, and you waddle like a penguin (the camera rocks
    /// side to side as you walk, see PantsWaddleCamera). Hold the pull-up key to put them back on; you can't walk
    /// while doing it, and letting go early makes them slip back down.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Consequences/Pants")]
    public class PlayerPants : PlayerConsequence
    {
        public const string ConsequenceId = "pantsed";

        /// <summary>Local player only: read by PantsWaddleCamera.</summary>
        public static float LocalWaddle { get; private set; }
        /// <summary>Local player only: waddle cycles walked so far (one cycle = a step left and a step right).</summary>
        public static float LocalWaddlePhase { get; private set; }

        [SyncVar(hook = nameof(OnPantsChanged))] public bool pantsDown;

        [Header("Pants down")]
        [Tooltip("Walk speed while your pants are down (1 = normal). Sprinting is blocked entirely.")]
        [Range(0.1f, 1f)] public float speedMultiplier = 0.55f;
        [Tooltip("Length of one waddle step in meters. Shorter = faster waddle.")]
        public float stepLength = 0.4f;

        [Header("Pulling them up")]
        [Tooltip("Seconds you have to hold the key.")]
        public float pullUpTime = 2.5f;
#if !ENABLE_INPUT_SYSTEM
        public KeyCode pullUpKey = KeyCode.Space; // with the Input System it's the Jump key (Settings > Controls)
#endif
        [Tooltip("Cloth rustle + belt buckle while you hold the key. Follows your progress, stops if you let go.")]
        public AudioClip pullUpSound;

        // ---- PlayerConsequence ----
        public override string Id => ConsequenceId;
        public override string DisplayName => "PANTSED!";
        public override string Description => "The frat bro yanked your pants down.";
        public override bool IsActive => pantsDown;
        public override float SpeedMultiplier => IsPullingUp ? 0f : speedMultiplier; // stand still while pulling them up
        public override bool BlocksSprint => true; // can't run with your pants around your ankles
        public override bool BlocksJump => true;   // ...or jump (Space pulls them up instead)

        public override void ServerApply() => pantsDown = true;
        public override void ServerClear() => pantsDown = false;

        public bool IsPullingUp { get; private set; }

        private FirstPersonController _fpc;
        private CharacterController _cc;
        private PlayerHazing _hazing;
        private AudioSource _audio;

        private float _hold;
        private float _sentAt = -100f;
        private float _waddle, _phase;

        protected override void Awake()
        {
            base.Awake();
            _fpc = GetComponent<FirstPersonController>();
            _cc = GetComponent<CharacterController>();
            _hazing = GetComponent<PlayerHazing>();
        }

        public override void OnStartLocalPlayer()
        {
            // make sure the camera can waddle (normally already on the prefab via the setup menu)
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            CinemachineCamera cam = (root != null ? root.transform : transform).GetComponentInChildren<CinemachineCamera>(true);
            if (cam != null && cam.GetComponent<PantsWaddleCamera>() == null) cam.gameObject.AddComponent<PantsWaddleCamera>();
        }

        [Command]
        private void CmdPullUp()
        {
            if (!pantsDown) return;
            if (_hazing != null && _hazing.state != HazeState.None) return; // not mid-minigame
            ServerClear();
        }

        // =====================================================================
        // Local player
        // =====================================================================

        private void OnPantsChanged(bool was, bool now)
        {
            if (!isLocalPlayer) return;
            _hold = 0f;
            _sentAt = -100f;
            if (now) ShowBanner();
        }

        private bool Busy => _hazing != null && _hazing.state != HazeState.None;

        /// <summary>
        /// Local player: holding the key fills the pull-up and asks the server to clear it when full (letting go drains
        /// it), and works out the waddle from how fast you're really walking for PantsWaddleCamera.
        /// </summary>
        private void Update()
        {
            if (!isLocalPlayer) return;

            float dt = Time.deltaTime;
            bool wasPulling = IsPullingUp;
            IsPullingUp = pantsDown && !Busy && !PauseMenu.IsOpen && KeyHeld();
            if (IsPullingUp != wasPulling) PullUpSound(IsPullingUp);

            if (IsPullingUp)
            {
                _hold += dt;
                if (_hold >= pullUpTime && Time.time - _sentAt > 1f)
                {
                    _sentAt = Time.time;
                    CmdPullUp();
                }
            }
            else _hold = Mathf.MoveTowards(_hold, 0f, dt * 2f); // let go and they slip back down

            // waddle follows how far you actually walk
            float speed = 0f;
            if (_cc != null) { Vector3 v = _cc.velocity; speed = new Vector2(v.x, v.z).magnitude; }
            bool waddling = pantsDown && speed > 0.15f && (_fpc == null || _fpc.Grounded);
            _waddle = Mathf.MoveTowards(_waddle, waddling ? 1f : 0f, dt * 3f);
            _phase += speed * dt / Mathf.Max(0.05f, stepLength * 2f);
            LocalWaddle = _waddle;
            LocalWaddlePhase = _phase;
        }

        /// <summary>Starts the rustle from wherever you got to (so picking it back up carries on), or cuts it when you let go.</summary>
        private void PullUpSound(bool pulling)
        {
            if (pullUpSound == null) return;
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f; // your own pants, right in your ears
                _audio.clip = pullUpSound;
            }

            if (!pulling)
            {
                if (pantsDown) _audio.Stop(); // still down = let go early; once they're up the buckle plays out
                return;
            }
            _audio.time = Mathf.Clamp01(_hold / pullUpTime) * pullUpSound.length * 0.98f;
            _audio.Play();
        }

#if ENABLE_INPUT_SYSTEM
        private static string PullUpKeyName => Keybinds.KeyName(GameAction.Jump);
#else
        private string PullUpKeyName => pullUpKey.ToString();
#endif

        private bool KeyHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Held(GameAction.Jump);
#else
            return Input.GetKey(pullUpKey);
#endif
        }

        /// <summary>Local player, pants down: the "Hold Space" prompt, or the pull-up progress bar while you hold it.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer || !pantsDown || Busy) return;
            float s = HudTheme.Scale;
            float y = Screen.height * 0.7f;
            if (_hold > 0.01f)
            {
                float w = 240f * s, h = 12f * s;
                HudTheme.Text(new Rect(0, y - 34f * s, Screen.width, 30f * s), "Pulling your pants up...", HudTheme.Body(26f * s), HudTheme.White);
                HudTheme.Bar(new Rect((Screen.width - w) / 2f, y, w, h), Mathf.Clamp01(_hold / pullUpTime), HudTheme.Green);
            }
            else HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, "Hold " + PullUpKeyName, "Pull your pants up");
        }

        private void OnDisable()
        {
            if (isLocalPlayer) LocalWaddle = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalWaddle = 0f;
            LocalWaddlePhase = 0f;
        }
    }
}
