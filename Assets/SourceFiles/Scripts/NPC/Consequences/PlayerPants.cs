using DonkaPhiPisa.CameraEffects;
using DonkaPhiPisa.Health;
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
    /// The "pantsed" consequence. Lives on the "Robot" object next to PlayerHazing.
    ///
    /// When you fail a minigame the frat brother yanks your pants down (server sets <see cref="pantsDown"/>).
    /// While they're down you can't sprint, walk slower and waddle like a penguin (the camera rocks side to side as you walk,
    /// see PantsWaddleCamera). Hold the pull-up key to put them back on; you can't walk while doing it,
    /// and letting go early makes them slip back down. Dying also resets them.
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Player Pants")]
    public class PlayerPants : NetworkBehaviour
    {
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
#if ENABLE_INPUT_SYSTEM
        public Key pullUpKey = Key.X;
#else
        public KeyCode pullUpKey = KeyCode.X;
#endif

        private FirstPersonController _fpc;
        private CharacterController _cc;
        private PlayerHazing _hazing;
        private PlayerHealth _health;

        private float _hold;
        private float _sentAt = -100f;
        private float _bannerUntil;
        private float _waddle, _phase;

        public bool IsPullingUp { get; private set; }

        private void Awake()
        {
            _fpc = GetComponent<FirstPersonController>();
            _cc = GetComponent<CharacterController>();
            _hazing = GetComponent<PlayerHazing>();
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            _health = (root != null ? root.transform : transform).GetComponentInChildren<PlayerHealth>(true);
        }

        public override void OnStartLocalPlayer()
        {
            // make sure the camera can waddle (normally already on the prefab via the setup menu)
            NetworkIdentity root = GetComponentInParent<NetworkIdentity>();
            CinemachineCamera cam = (root != null ? root.transform : transform).GetComponentInChildren<CinemachineCamera>(true);
            if (cam != null && cam.GetComponent<PantsWaddleCamera>() == null) cam.gameObject.AddComponent<PantsWaddleCamera>();
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>Yank this player's pants down.</summary>
        [Server]
        public void ServerPants() => pantsDown = true;

        [Command]
        private void CmdPullUp()
        {
            if (!pantsDown) return;
            if (_hazing != null && _hazing.state != HazeState.None) return; // not mid-minigame
            pantsDown = false;
        }

        // =====================================================================
        // Local player
        // =====================================================================

        private void OnPantsChanged(bool was, bool now)
        {
            if (!isLocalPlayer) return;
            _hold = 0f;
            _sentAt = -100f;
            if (now) _bannerUntil = Time.time + 2.5f;
        }

        private void Update()
        {
            if (isServer && pantsDown && _health != null && _health.isDead) pantsDown = false; // fresh pants when you respawn
            if (!isLocalPlayer) return;

            float dt = Time.deltaTime;
            bool busy = _hazing != null && _hazing.state != HazeState.None;
            IsPullingUp = pantsDown && !busy && !PauseMenu.IsOpen && KeyHeld();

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

            // slower with them down, and you stand still while pulling them up
            if (_fpc != null)
            {
                _fpc.SpeedMultiplier = !pantsDown ? 1f : IsPullingUp ? 0f : speedMultiplier;
                _fpc.SprintBlocked = pantsDown; // can't run with your pants around your ankles
            }

            // waddle follows how far you actually walk
            float speed = 0f;
            if (_cc != null) { Vector3 v = _cc.velocity; speed = new Vector2(v.x, v.z).magnitude; }
            bool waddling = pantsDown && speed > 0.15f && (_fpc == null || _fpc.Grounded);
            _waddle = Mathf.MoveTowards(_waddle, waddling ? 1f : 0f, dt * 3f);
            _phase += speed * dt / Mathf.Max(0.05f, stepLength * 2f);
            LocalWaddle = _waddle;
            LocalWaddlePhase = _phase;
        }

        private bool KeyHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current[pullUpKey].isPressed;
#else
            return Input.GetKey(pullUpKey);
#endif
        }

        private void OnGUI()
        {
            if (!isLocalPlayer || !pantsDown) return;
            if (_hazing != null && _hazing.state != HazeState.None) return;
            float s = HudTheme.Scale;

            // "PANTSED!" slam when it happens
            float left = _bannerUntil - Time.time;
            if (left > 0f)
            {
                float a = Mathf.Clamp01(left / 0.6f);
                float pop = 1f + Mathf.Max(0f, left - 2.2f) * 1.5f;
                HudTheme.Text(new Rect(0, Screen.height * 0.22f, Screen.width, 120f * s), "PANTSED!",
                    HudTheme.Heading(96f * s * pop), new Color(HudTheme.Red.r, HudTheme.Red.g, HudTheme.Red.b, a));
                HudTheme.Text(new Rect(0, Screen.height * 0.22f + 110f * s, Screen.width, 40f * s), "The frat bro yanked your pants down.",
                    HudTheme.Body(30f * s), new Color(HudTheme.White.r, HudTheme.White.g, HudTheme.White.b, a));
            }

            // prompt + progress bar
            float y = Screen.height * 0.7f;
            if (_hold > 0.01f)
            {
                float w = 240f * s, h = 12f * s;
                HudTheme.Text(new Rect(0, y - 34f * s, Screen.width, 30f * s), "Pulling your pants up...", HudTheme.Body(26f * s), HudTheme.White);
                HudTheme.Bar(new Rect((Screen.width - w) / 2f, y, w, h), Mathf.Clamp01(_hold / pullUpTime), HudTheme.Green);
            }
            else HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, "Hold " + pullUpKey, "Pull your pants up");
        }

        private void OnDisable()
        {
            if (!isLocalPlayer) return;
            if (_fpc != null) { _fpc.SpeedMultiplier = 1f; _fpc.SprintBlocked = false; }
            LocalWaddle = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LocalWaddle = 0f;
            LocalWaddlePhase = 0f;
        }
    }
}
