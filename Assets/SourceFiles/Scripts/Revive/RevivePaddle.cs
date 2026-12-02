using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Revive
{
    /// <summary>
    /// The paddle a player drops when they die (like the head in R.E.P.O.).
    /// A teammate presses E to pick it up, carries it at their side, and G drops it.
    /// Bringing it into a RevivePoint brings its owner back to life there.
    ///
    /// The SERVER decides who carries it and where it rests; every client just follows along:
    /// while carried it sits at the carrier's side, otherwise at the synced rest position.
    /// Spawned by PlayerHealth when a player dies. Set up by Tools > Donka Phi Pisa > Revive.
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public class RevivePaddle : NetworkBehaviour, IInteractable
    {
        [Header("Carrying")]
        [Tooltip("Where the paddle sits relative to the carrier's feet: right (x), up (y), forward (z), in metres.")]
        public Vector3 carryOffset = new Vector3(0.4f, 0.75f, 0.3f);

        [Tooltip("Rotation while carried. (0, 0, 90) holds it upright with the blade up.")]
        public Vector3 carryRotation = new Vector3(0f, -20f, 90f);

        [Header("Safety")]
        [Tooltip("If the paddle ends up below this height (fell off the map), it goes back to where its owner died.")]
        public float fallLimitY = -5f;

        /// <summary>The dead player this paddle belongs to (their player root).</summary>
        [SyncVar] public NetworkIdentity owner;

        /// <summary>Shown in prompts. Swap in real player names once the lobby has them.</summary>
        [SyncVar] public string ownerName = "Teammate";

        /// <summary>Who is carrying it right now (their player root), or null if it's on the ground.</summary>
        [SyncVar] public NetworkIdentity carrier;

        // where the paddle lies when nobody carries it; synced so late joiners and drops line up
        [SyncVar] private Vector3 _restPosition;
        [SyncVar] private Quaternion _restRotation = Quaternion.identity;

        /// <summary>Every paddle in the world, on the server (used by RevivePoint).</summary>
        public static readonly HashSet<RevivePaddle> ServerPaddles = new HashSet<RevivePaddle>();

        /// <summary>The paddle the local player is carrying, or null. Read by PlayerInteractor so G drops this first.</summary>
        public static RevivePaddle CarriedByLocalPlayer { get; private set; }

        private Vector3 _deathPosition;     // server: where to put it back if it falls off the map
        private Quaternion _deathRotation;
        private bool _wasCarried;           // server: notices a carrier who disconnected
        private Collider[] _colliders;
        private bool _collidersOn = true;

        private void Awake()
        {
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        // ---------------- server API ----------------

        /// <summary>Call before NetworkServer.Spawn: sets who it belongs to and where it lies.</summary>
        [Server]
        public void ServerInit(NetworkIdentity deadPlayer, Vector3 position, Quaternion rotation)
        {
            owner = deadPlayer;
            ownerName = Networking.PlayerRoster.NameOf(deadPlayer);
            _restPosition = _deathPosition = position;
            _restRotation = _deathRotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }

        public override void OnStartServer() => ServerPaddles.Add(this);

        public override void OnStopServer() => ServerPaddles.Remove(this);

        public override void OnStopClient()
        {
            if (CarriedByLocalPlayer == this) CarriedByLocalPlayer = null;
        }

        /// <summary>Puts the paddle down on the floor in front of whoever carries it.</summary>
        [Server]
        public void ServerDrop()
        {
            if (carrier == null) return;
            Transform body = BodyOf(carrier);
            Vector3 from = body != null ? body.position + body.forward * 0.7f : transform.position;
            float yaw = body != null ? body.eulerAngles.y : transform.eulerAngles.y;
            carrier = null;
            _wasCarried = false;
            LieDownAt(from, yaw);
        }

        /// <summary>Puts the paddle on the ground at a point (snapped to the floor), even if someone is carrying it.</summary>
        [Server]
        public void ServerPlaceAt(Vector3 point, float yaw)
        {
            carrier = null;
            _wasCarried = false;
            LieDownAt(point, yaw);
        }

        /// <summary>A player died or left: anything they were carrying falls where they stand.</summary>
        public static void ServerDropAllCarriedBy(NetworkIdentity player)
        {
            foreach (RevivePaddle paddle in ServerPaddles)
                if (paddle != null && paddle.carrier == player) paddle.ServerDrop();
        }

        /// <summary>A player left the game: their paddle has nobody to revive, so remove it.</summary>
        public static void ServerDestroyPaddlesOwnedBy(NetworkIdentity player)
        {
            foreach (RevivePaddle paddle in new List<RevivePaddle>(ServerPaddles))
                if (paddle != null && paddle.owner == player) NetworkServer.Destroy(paddle.gameObject);
        }

        /// <summary>Is this player already carrying a paddle? (one at a time)</summary>
        public static bool IsCarrying(NetworkIdentity player)
        {
            foreach (RevivePaddle paddle in ServerPaddles)
                if (paddle != null && paddle.carrier == player) return true;
            return false;
        }

        /// <summary>Server: sets the synced rest spot flat on the floor under a point, or back where its owner died if there's no floor.</summary>
        [Server]
        private void LieDownAt(Vector3 point, float yaw)
        {
            // find the floor under the point, ignoring triggers and players' capsules
            Vector3 ground = point;
            RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 1.5f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider is CharacterController || hit.transform.IsChildOf(transform)) continue;
                if (hit.distance < best) { best = hit.distance; ground = hit.point; }
            }

            // no floor under it (edge of the map): put it back where its owner died
            if (best == float.MaxValue)
            {
                _restPosition = _deathPosition;
                _restRotation = _deathRotation;
                return;
            }

            // flat on the ground, face up
            _restPosition = ground + Vector3.up * 0.03f;
            _restRotation = Quaternion.Euler(90f, yaw, 0f);
        }

        // ---------------- IInteractable (E to pick up) ----------------

        public string GetPrompt(PlayerInteractor player) => $"Pick up {ownerName}'s paddle";

        public bool CanInteract(PlayerInteractor player) => carrier == null && CarriedByLocalPlayer == null;

        /// <summary>Server: E picks it up, unless someone has it, it's your own paddle, you're dead, or you already carry one.</summary>
        [Server]
        public void ServerInteract(PlayerInteractor player)
        {
            if (carrier != null) return;   // someone grabbed it first

            NetworkIdentity who = player.GetComponentInParent<NetworkIdentity>();
            if (who == null || who == owner || IsCarrying(who)) return;

            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health != null && health.isDead) return;

            carrier = who;
            _wasCarried = true;
        }

        // ---------------- G to drop ----------------

        [Command(requiresAuthority = false)]
        private void CmdDrop(NetworkConnectionToClient sender = null)
        {
            // only the carrier may drop it
            if (carrier != null && carrier.connectionToClient == sender) ServerDrop();
        }

        /// <summary>Runs the server checks, keeps <see cref="CarriedByLocalPlayer"/> up to date, and sends G (drop) for the local carrier.</summary>
        private void Update()
        {
            if (isServer) ServerChecks();

            bool mine = carrier != null && carrier.isLocalPlayer;
            if (mine) CarriedByLocalPlayer = this;
            else if (CarriedByLocalPlayer == this) CarriedByLocalPlayer = null;

            if (mine && !PauseMenu.IsOpen && DropPressed()) CmdDrop();
        }

        /// <summary>Server, every frame: drops it if its carrier disconnected, and sends it back to the death spot if it fell off the map.</summary>
        [Server]
        private void ServerChecks()
        {
            // the carrier disconnected: their NetworkIdentity is gone, so drop it where it was
            if (_wasCarried && carrier == null)
            {
                _wasCarried = false;
                LieDownAt(transform.position, transform.eulerAngles.y);
            }

            // fell off the map
            if (carrier == null && _restPosition.y < fallLimitY)
            {
                _restPosition = _deathPosition;
                _restRotation = _deathRotation;
            }
        }

        // ---------------- following the carrier (every client and the server) ----------------

        /// <summary>Sits at the carrier's side or at the synced rest spot, and turns its colliders off while carried.</summary>
        private void LateUpdate()
        {
            Transform body = carrier != null ? BodyOf(carrier) : null;
            if (body != null)
            {
                transform.SetPositionAndRotation(
                    body.position + body.rotation * carryOffset,
                    body.rotation * Quaternion.Euler(carryRotation));
            }
            else
            {
                transform.SetPositionAndRotation(_restPosition, _restRotation);
            }

            // carried paddles can't be looked at, picked up, or bumped into
            bool collidersOn = body == null;
            if (collidersOn != _collidersOn)
            {
                _collidersOn = collidersOn;
                foreach (Collider c in _colliders) c.enabled = collidersOn;
            }
        }

        /// <summary>The part of a player that actually moves (the "Robot" with the CharacterController).</summary>
        private static Transform BodyOf(NetworkIdentity player)
        {
            if (player == null) return null;
            CharacterController body = player.GetComponentInChildren<CharacterController>();
            return body != null ? body.transform : player.transform;
        }

        // ---------------- carrier hint ----------------

        /// <summary>Local carrier only: a board above the hotbar saying whose paddle you carry, where to take it, and the drop key.</summary>
        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (CarriedByLocalPlayer != this) return;

            // a board just above the hotbar: what you're carrying, where to take it, how to drop it
            float s = HudTheme.Scale;
            InventoryHUD hud = carrier != null ? carrier.GetComponentInChildren<InventoryHUD>() : null;
            float bottom = hud != null ? hud.AboveHeldName - 46f * s : Screen.height - 220f * s;

            string line = $"Carrying {ownerName}'s paddle";
            GUIStyle titleStyle = HudTheme.Heading(24f);
            GUIStyle hintStyle = HudTheme.Body(17f);
            string hint = "Bring it to a respawn point";
            float w = Mathf.Max(HudTheme.Width(line, titleStyle), HudTheme.Width(hint, hintStyle)) + 160f * s;
            Rect panel = new Rect((Screen.width - w) / 2f, bottom - 74f * s, w, 74f * s);
            HudTheme.Panel(panel);

            HudTheme.Text(new Rect(panel.x, panel.y + 8f * s, panel.width, 30f * s), line, titleStyle, HudTheme.Yellow);
            float hintWidth = HudTheme.Width(hint, hintStyle);
            float rowWidth = hintWidth + 24f * s + 90f * s;
            float left = Screen.width / 2f - rowWidth / 2f;
            HudTheme.Text(new Rect(left, panel.y + 42f * s, hintWidth, 24f * s), hint, HudTheme.Body(17f, TextAnchor.MiddleLeft), HudTheme.White);
            HudTheme.Prompts(left + hintWidth + 24f * s, panel.y + 42f * s, 24f, TextAnchor.MiddleLeft, Keybinds.KeyName(GameAction.Drop), "Drop");
        }

        private static bool DropPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(GameAction.Drop);
#else
            return Input.GetKeyDown(KeyCode.G);
#endif
        }
    }
}
