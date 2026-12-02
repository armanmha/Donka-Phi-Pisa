using System.Collections.Generic;
using DonkaPhiPisa.Revive;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Spectating while dead (issue #46), like R.E.P.O.: a moment after you die, your camera follows a
    /// living teammate from over their shoulder. The camera stays behind them, turning to face the way they're moving
    /// (or the way they're facing when they stand still), so their run always reads right (issue #277). The mouse only
    /// tilts it up and down. Left/right arrow (or click) to switch teammate. The HUD shows who you're watching and where your paddle is. Being revived snaps
    /// you back to your own eyes.
    ///
    /// Purely on your own screen: it just moves your own camera (and your ears) to someone else, using
    /// positions that are already synced, so nothing here is networked.
    /// Lives on the "Robot" object next to PlayerHealth.
    /// </summary>
    [RequireComponent(typeof(PlayerHealth))]
    [AddComponentMenu("Donka Phi Pisa/Player Spectator")]
    public class PlayerSpectator : MonoBehaviour
    {
        [Tooltip("Seconds of the 'YOU DIED' screen before spectating starts.")]
        public float startDelay = 2.5f;

        [Tooltip("How far behind the teammate the camera sits, in metres.")]
        public float distance = 3f;

        [Tooltip("How high above their eyes the camera's pivot sits, in metres.")]
        public float height = 0.3f;

        [Tooltip("Degrees the view tilts per pixel of mouse movement (up/down only: left/right follows the teammate).")]
        public float mouseSensitivity = 0.15f;

        [Tooltip("How quickly the camera swings round behind the teammate when they change direction (higher = snappier).")]
        public float followTurnSpeed = 5f;

        [Tooltip("Moving faster than this (m/s), the camera faces where they're going; slower, where they're facing.")]
        public float followMoveSpeed = 1f;

        [Tooltip("How far you can look down (positive) and up (negative), in degrees.")]
        public Vector2 pitchLimits = new Vector2(60f, -30f);

        /// <summary>True while this (local) player is watching a teammate. Read by PlayerHealthHUD.</summary>
        public bool IsSpectating => _target != null;

        private PlayerHealth _health;
        private NetworkIdentity _me;
        private CinemachineCamera _camera;
        private CinemachineThirdPersonFollow _follow;
        private Transform _ownEyes;
        private Transform _pivot;              // what our camera follows while spectating: behind the teammate, tilted by our mouse
        private AudioListener _ownEars;        // on our own (dead) head
        private AudioListener _spectatorEars;  // on our camera while spectating

        private PlayerHealth _target;
        private float _deadSince = -1f;
        private float _yaw, _pitch;
        private Vector3 _lastTargetPos;      // to work out which way the teammate is moving
        private Vector3 _targetVelocity;     // flat, smoothed

        // the follow camera's own settings, put back when we stop spectating
        private Transform _savedFollow;
        private float _savedDistance, _savedArm;
        private bool _savedAvoid;

        [Tooltip("How much brighter the scene's ambient light is while you spectate (your screen only, issue #266).")]
        public float ambientBoost = 2.5f;

        // the scene's ambient light, put back when we stop spectating (only if we're still in the same scene)
        private Color _savedSky, _savedEquator, _savedGround;
        private float _savedAmbientIntensity;
        private bool _bright;
        private UnityEngine.SceneManagement.Scene _brightScene;


        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            _me = GetComponentInParent<NetworkIdentity>();
        }

        /// <summary>Local player only (switches itself off otherwise): finds your follow camera, eyes and ears, and makes the pivot.</summary>
        private void Start()
        {
            if (_me == null || !_me.isLocalPlayer) { enabled = false; return; }

            _camera = _me.GetComponentInChildren<CinemachineCamera>(true);
            _follow = _camera != null ? _camera.GetComponent<CinemachineThirdPersonFollow>() : null;
            FirstPersonController controller = GetComponent<FirstPersonController>();
            _ownEyes = controller != null && controller.CinemachineCameraTarget != null ? controller.CinemachineCameraTarget.transform : null;

            foreach (AudioListener listener in _me.GetComponentsInChildren<AudioListener>(true))
                if (listener.enabled) { _ownEars = listener; break; }

            _pivot = new GameObject("Spectator Pivot").transform;

            if (_camera == null || _follow == null || _ownEyes == null)
                Debug.LogWarning("[Spectator] Couldn't find the player's follow camera, so spectating is off.");

            _hud = SpectatorHud.Create(); // the menus' style; null = draw the old board in OnGUI
        }

        private void OnDestroy()
        {
            if (_pivot != null) Destroy(_pivot.gameObject);
            if (_target != null) PlayerAmbientLightSpectating(false);
            Darken();
            if (_hud != null) Destroy(_hud.gameObject);
        }

        private SpectatorHud _hud;

        /// <summary>Every frame: fills in and shows the spectating overlay (hidden when not spectating or paused).</summary>
        private void UpdateHud()
        {
            if (_hud == null) return;
            bool show = IsSpectating && !PauseMenu.IsOpen;
            _hud.Show(show);
            if (!show) return;
            RevivePaddle paddle = MyPaddle();
            string paddleLine = PaddleStatus(paddle) ?? PaddleItemStatus();
            _hud.Set(_health.rejoinedSpectator, NameOf(_target), paddle != null && paddle.carrier == _target.netIdentity,
                paddleLine, Carried(paddle, paddleLine), Keybinds.KeyName(GameAction.Chat));
        }

        /// <summary>
        /// Alive: back to your own eyes. Dead for startDelay seconds: watches a living teammate (moving on if they die,
        /// back to the death screen if nobody's left), with clicks to switch and the mouse to tilt the view.
        /// </summary>
        private void Update()
        {
            if (_follow == null) return;

            // alive: make sure we're looking through our own eyes
            if (!_health.isDead)
            {
                _deadSince = -1f;
                if (IsSpectating) StopSpectating();
                return;
            }

            if (_deadSince < 0f) _deadSince = Time.time;
            if (Time.time - _deadSince < startDelay && !_health.rejoinedSpectator) return; // a rejoin goes straight to watching

            // keep watching someone who's alive; if nobody is, fall back to the death screen
            if (_target == null || _target.isDead)
            {
                PlayerHealth next = NextLivingTeammate(_target, 1);
                if (next == null)
                {
                    if (IsSpectating) StopSpectating();
                    return;
                }
                Watch(next);
            }

            if (PauseMenu.IsOpen) return;

            if (NextPressed()) Watch(NextLivingTeammate(_target, 1));
            if (PreviousPressed()) Watch(NextLivingTeammate(_target, -1));

            // the mouse tilts the view; which way it faces follows the teammate (LateUpdate)
            Vector2 look = MouseDelta() * mouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - look.y, pitchLimits.y, pitchLimits.x);
        }

        private void LateUpdate()
        {
            UpdateHud();
            if (!IsSpectating) return;

            Transform eyes = EyesOf(_target);
            FollowBehind(eyes);
            _pivot.SetPositionAndRotation(eyes.position + Vector3.up * height, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        /// <summary>
        /// Swings the camera round behind the teammate: facing the way they're moving while they move (so running
        /// sideways or backwards doesn't look like sliding), and the way they're facing when they stop.
        /// </summary>
        private void FollowBehind(Transform eyes)
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 pos = _target.transform.position;
            Vector3 step = pos - _lastTargetPos;
            _lastTargetPos = pos;
            step.y = 0f;
            Vector3 velocity = step / dt;
            if (velocity.sqrMagnitude > 20f * 20f) velocity = Vector3.zero; // teleported (respawned, revived): not a run
            _targetVelocity = Vector3.Lerp(_targetVelocity, velocity, 1f - Mathf.Exp(-8f * dt));

            float wanted = _targetVelocity.magnitude > followMoveSpeed
                ? Mathf.Atan2(_targetVelocity.x, _targetVelocity.z) * Mathf.Rad2Deg
                : eyes.eulerAngles.y;
            _yaw = Mathf.LerpAngle(_yaw, wanted, 1f - Mathf.Exp(-followTurnSpeed * dt));
        }

        // ---------------- switching camera ----------------

        /// <summary>
        /// Points your camera at a teammate from behind. The first time, it also turns your first-person camera into an
        /// over-the-shoulder one (saving its settings) and moves your ears to the camera.
        /// </summary>
        private void Watch(PlayerHealth teammate)
        {
            if (teammate == null || teammate == _target) return;

            if (!IsSpectating)
            {
                // pull our first-person camera back into an over-the-shoulder camera that dodges walls
                _savedFollow = _camera.Follow;
                _savedDistance = _follow.CameraDistance;
                _savedArm = _follow.VerticalArmLength;
                _savedAvoid = _follow.AvoidObstacles.Enabled;
                _follow.CameraDistance = distance;
                _follow.VerticalArmLength = 0f;
                _follow.AvoidObstacles.Enabled = true;

                Brighten();
                PlayerAmbientLightSpectating(true);

                // hear the world from the camera, not from our own body back where we died
                if (_ownEars != null) _ownEars.enabled = false;
                Camera view = _camera.GetComponentInParent<NetworkIdentity>().GetComponentInChildren<Camera>();
                if (view != null && view.GetComponent<AudioListener>() == null) _spectatorEars = view.gameObject.AddComponent<AudioListener>();
            }

            _target = teammate;
            _yaw = EyesOf(teammate).eulerAngles.y;   // start behind them, looking where they look
            _pitch = 15f;
            _lastTargetPos = teammate.transform.position;
            _targetVelocity = Vector3.zero;
            _camera.Follow = _pivot;
            _camera.PreviousStateIsValid = false;     // jump straight there rather than sweeping across the map
        }

        /// <summary>Puts the follow camera's saved settings back, back on your own eyes, and gives you your own ears again.</summary>
        private void StopSpectating()
        {
            _target = null;
            _follow.CameraDistance = _savedDistance;
            _follow.VerticalArmLength = _savedArm;
            _follow.AvoidObstacles.Enabled = _savedAvoid;
            _camera.Follow = _savedFollow != null ? _savedFollow : _ownEyes;
            _camera.PreviousStateIsValid = false;

            if (_spectatorEars != null) Destroy(_spectatorEars);
            if (_ownEars != null) _ownEars.enabled = true;
            Darken();
            PlayerAmbientLightSpectating(false);
        }

        private static void PlayerAmbientLightSpectating(bool on) => DonkaPhiPisa.Lighting.PlayerAmbientLight.Spectating = on;

        /// <summary>Lifts the scene's ambient light so the dark forest is readable while you watch (your screen only).</summary>
        private void Brighten()
        {
            if (_bright) return;
            _bright = true;
            _brightScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            _savedSky = RenderSettings.ambientSkyColor;
            _savedEquator = RenderSettings.ambientEquatorColor;
            _savedGround = RenderSettings.ambientGroundColor;
            _savedAmbientIntensity = RenderSettings.ambientIntensity;
            RenderSettings.ambientSkyColor = Lift(_savedSky);
            RenderSettings.ambientEquatorColor = Lift(_savedEquator);
            RenderSettings.ambientGroundColor = Lift(_savedGround);
            RenderSettings.ambientIntensity = _savedAmbientIntensity * ambientBoost; // for maps lit by the skybox
        }

        /// <summary>Puts the ambient light back (skipped if the map changed meanwhile: the new map has its own).</summary>
        private void Darken()
        {
            if (!_bright) return;
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene() == _brightScene)
            {
                RenderSettings.ambientSkyColor = _savedSky;
                RenderSettings.ambientEquatorColor = _savedEquator;
                RenderSettings.ambientGroundColor = _savedGround;
                RenderSettings.ambientIntensity = _savedAmbientIntensity;
            }
            _bright = false;
        }

        /// <summary>A colour times ambientBoost, with a small floor so a pitch-black ambient still lifts a little.</summary>
        private Color Lift(Color c) => new Color(Mathf.Max(c.r * ambientBoost, 0.06f), Mathf.Max(c.g * ambientBoost, 0.065f), Mathf.Max(c.b * ambientBoost, 0.08f), c.a);

        /// <summary>The living teammate after (dir = 1) or before (dir = -1) `current`, in a fixed order everyone shares.</summary>
        private PlayerHealth NextLivingTeammate(PlayerHealth current, int dir)
        {
            List<PlayerHealth> living = new List<PlayerHealth>();
            foreach (PlayerHealth player in OrderedPlayers())
                if (player != _health && !player.isDead) living.Add(player);
            if (living.Count == 0) return null;

            int index = current != null ? living.IndexOf(current) : -1;
            if (index < 0) return living[0];
            return living[((index + dir) % living.Count + living.Count) % living.Count];
        }

        /// <summary>Every player, sorted by network id so "Player 2" is the same person on everyone's screen.</summary>
        private static List<PlayerHealth> OrderedPlayers()
        {
            var players = new List<PlayerHealth>();
            foreach (PlayerHealth player in PlayerHealth.ClientPlayers)
                if (player != null) players.Add(player);
            players.Sort((a, b) => a.netId.CompareTo(b.netId));
            return players;
        }

        private static Transform EyesOf(PlayerHealth player)
        {
            FirstPersonController controller = player.GetComponent<FirstPersonController>();
            return controller != null && controller.CinemachineCameraTarget != null
                ? controller.CinemachineCameraTarget.transform
                : player.transform;
        }

        private static string NameOf(PlayerHealth player)
        {
            // their real name from the roster; "Player 2" only if the list hasn't arrived yet
            if (Networking.PlayerRoster.TryGet(player.netId, out Networking.RosterEntry entry)) return entry.name;
            return $"Player {OrderedPlayers().IndexOf(player) + 1}";
        }

        // ---------------- HUD ----------------

        /// <summary>While spectating: who you're watching at the top, and a board at the bottom with your paddle and the controls.</summary>
        private void OnGUI()
        {
            if (_hud != null) return; // the menus'-style overlay (SpectatorHud) is showing it instead
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!IsSpectating) return;
            float s = HudTheme.Scale;

            // top: who you're watching
            if (_health.rejoinedSpectator)
                HudTheme.Text(new Rect(0, 26f * s, Screen.width, 34f * s), "YOU REJOINED  -  SPECTATING UNTIL THE NEXT MAP", HudTheme.Heading(28f), HudTheme.Yellow);
            else
                HudTheme.Text(new Rect(0, 26f * s, Screen.width, 34f * s), "YOU ARE DEAD", HudTheme.Heading(28f), HudTheme.Red);
            RevivePaddle paddle = MyPaddle();
            HudTheme.Text(new Rect(0, 62f * s, Screen.width, 50f * s), $"SPECTATING  {NameOf(_target).ToUpperInvariant()}",
                HudTheme.Heading(44f), HudTheme.White);
            if (paddle != null && paddle.carrier == _target.netIdentity)
                HudTheme.Text(new Rect(0, 112f * s, Screen.width, 28f * s), "carrying your paddle", HudTheme.Body(20f), HudTheme.Green);

            // bottom: a board with where your paddle is, and the controls
            string paddleLine = PaddleStatus(paddle) ?? PaddleItemStatus();
            GUIStyle lineStyle = HudTheme.Body(19f);
            float w = Mathf.Max(paddleLine != null ? HudTheme.Width(paddleLine, lineStyle) : 0f, 560f * s) + 60f * s;
            float h = (paddleLine != null ? 88f : 52f) * s;
            Rect panel = new Rect((Screen.width - w) / 2f, Screen.height - h - 30f * s, w, h);
            HudTheme.Panel(panel);
            float y = panel.y + 12f * s;
            if (paddleLine != null)
            {
                HudTheme.Text(new Rect(panel.x, y, panel.width, 28f * s), paddleLine, lineStyle, Carried(paddle, paddleLine) ? HudTheme.Yellow : HudTheme.White);
                y += 36f * s;
            }
            HudTheme.Prompts(Screen.width / 2f, y, 26f, TextAnchor.MiddleCenter, "Arrows / Click", "Switch teammate", "Mouse", "Look up / down",
                Keybinds.KeyName(GameAction.Chat), "Dead chat");
        }

        /// <summary>
        /// Is my paddle being carried? (The old carried paddle says so itself; the paddle item, the usual one now, has
        /// no RevivePaddle, so its status line says. Reading paddle.carrier with no paddle threw every frame.)
        /// </summary>
        private static bool Carried(RevivePaddle paddle, string line) =>
            paddle != null ? paddle.carrier != null : line != null && line.StartsWith("A teammate");

        private RevivePaddle MyPaddle()
        {
            foreach (RevivePaddle paddle in FindObjectsByType<RevivePaddle>(FindObjectsSortMode.None))
                if (paddle.owner == _me) return paddle;
            return null;
        }

        /// <summary>Where my paddle is now that it's an item: lying somewhere, or in a teammate's inventory.</summary>
        private string PaddleItemStatus()
        {
            if (_me == null) return null;
            string prefix = $"revive_paddle:{_me.netId}:";
            string tree = "";
            if (PaddleTree.Current != null)
                tree = PaddleTree.Current.FreeHooks == 0 ? "  —  the Paddle Tree has no hooks left" : "";
            foreach (DonkaPhiPisa.Inventory.WorldItem w in FindObjectsByType<DonkaPhiPisa.Inventory.WorldItem>(FindObjectsSortMode.None))
                if (w != null && w.itemIdOverride != null && w.itemIdOverride.StartsWith(prefix))
                {
                    string far = PaddleTree.Current != null && tree.Length == 0
                        ? $"  —  {Mathf.RoundToInt(Vector3.Distance(w.transform.position, PaddleTree.Current.transform.position))} m from the Paddle Tree" : tree;
                    return $"Your paddle is lying on the ground{far}";
                }
            foreach (PlayerHealth p in PlayerHealth.ClientPlayers)
            {
                if (p == null || !p.TryGetComponent(out DonkaPhiPisa.Inventory.PlayerInventory inv)) continue;
                foreach (DonkaPhiPisa.Inventory.InventorySlot slot in inv.slots)
                    if (!slot.IsEmpty && slot.itemId.StartsWith(prefix))
                    {
                        string far = PaddleTree.Current != null && tree.Length == 0
                            ? $"  —  {Mathf.RoundToInt(Vector3.Distance(p.transform.position, PaddleTree.Current.transform.position))} m from the Paddle Tree" : tree;
                        return $"A teammate is carrying your paddle{far}";
                    }
            }
            return null;
        }

        /// <summary>
        /// Where my old-style carried paddle is (lying or carried) and how far it is from the Paddle Tree or the nearest
        /// revive point. Null if there's no such paddle.
        /// </summary>
        private static string PaddleStatus(RevivePaddle paddle)
        {
            if (paddle == null) return null;

            string where = "";
            float nearest = float.MaxValue;
            foreach (RevivePoint point in RevivePoint.All)
                if (point != null) nearest = Mathf.Min(nearest, Vector3.Distance(point.transform.position, paddle.transform.position));
            if (PaddleTree.Current != null)
            {
                float tree = Vector3.Distance(PaddleTree.Current.transform.position, paddle.transform.position);
                if (tree < nearest) nearest = tree;
                where = PaddleTree.Current.FreeHooks == 0
                    ? "  —  the Paddle Tree has no hooks left"
                    : $"  —  {Mathf.RoundToInt(nearest)} m from the Paddle Tree";
            }
            else if (nearest < float.MaxValue) where = $"  —  {Mathf.RoundToInt(nearest)} m from a respawn point";

            return paddle.carrier != null
                ? $"A teammate is carrying your paddle{where}"
                : $"Your paddle is lying where you died{where}";
        }

        // ---------------- input ----------------

        /// <summary>
        /// Right arrow (or D) or a left click this frame (issue #261). Clicks are ignored while the player list is open,
        /// since they're for its Mute buttons; keys are ignored while typing in the chat.
        /// </summary>
        private static bool NextPressed()
        {
            if (!Keybinds.Blocked)
            {
#if ENABLE_INPUT_SYSTEM
                if (Keyboard.current != null && (Keyboard.current.rightArrowKey.wasPressedThisFrame || Keyboard.current.dKey.wasPressedThisFrame)) return true;
#else
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) return true;
#endif
            }
            if (DonkaPhiPisa.UI.PlayerListHUD.IsShowing) return false; // clicks go to the player list's Mute buttons
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        /// <summary>Left arrow (or A) or a right click this frame (clicks ignored while the player list is open).</summary>
        private static bool PreviousPressed()
        {
            if (!Keybinds.Blocked)
            {
#if ENABLE_INPUT_SYSTEM
                if (Keyboard.current != null && (Keyboard.current.leftArrowKey.wasPressedThisFrame || Keyboard.current.aKey.wasPressedThisFrame)) return true;
#else
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) return true;
#endif
            }
            if (DonkaPhiPisa.UI.PlayerListHUD.IsShowing) return false;
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(1);
#endif
        }

        private static Vector2 MouseDelta()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
#else
            return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
#endif
        }
    }
}
