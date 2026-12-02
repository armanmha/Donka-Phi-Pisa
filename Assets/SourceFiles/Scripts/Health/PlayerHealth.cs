using DonkaPhiPisa.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Revive;
using Mirror;
using StarterAssets;
using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Player health. Lives on the "Robot" object next to FirstPersonController.
    /// The SERVER owns the number: only server code calls TakeDamage / Heal
    /// (enemies, traps, DamageZone...). Every client just reads the synced value.
    /// At 0 the player dies, loses control, and drops their paddle. A teammate has to carry the
    /// paddle to a RevivePoint to bring them back (like R.E.P.O.). Turn on autoRespawn for the old
    /// "respawn after respawnDelay seconds" behaviour.
    /// </summary>
    public class PlayerHealth : NetworkBehaviour
    {
        [Min(1)] public int maxHealth = 100;

        [Header("Death")]
        [Tooltip("Off: dying drops a paddle that a teammate must carry to a RevivePoint. " +
                 "On: respawn automatically after respawnDelay seconds instead.")]
        public bool autoRespawn = false;

        [Tooltip("Seconds between dying and respawning (only when autoRespawn is on).")]
        public float respawnDelay = 5f;

        [Tooltip("Dropped where the player dies. Set up by Tools > Donka Phi Pisa > Revive.")]
        public RevivePaddle revivePaddlePrefab;

        [Tooltip("If the whole team is dead, everyone goes back to the main menu after this many seconds.")]
        public float teamWipeRestartDelay = 6f;

        [Tooltip("Scripts switched off while dead. Leave empty to use FirstPersonController " +
                 "(and PlayerInteractor, if the inventory system is in the project).")]
        public Behaviour[] disableWhenDead;

        [Header("Testing")]
        [Tooltip("K = hurt yourself 10, H = heal 10. Only works in the Editor and development builds.")]
        public bool debugKeys = true;

        [SyncVar(hook = nameof(OnHealthChanged))] public int health = 100;
        /// <summary>
        /// Dead with no body to show: they died on an earlier map (and arrive in the van still dead), or dropped out and
        /// came back. No ragdoll slumped in the van seats, just nothing there. Before isDead so it's known when that changes.
        /// </summary>
        [SyncVar(hook = nameof(OnNoBodyChanged))] public bool noBody;
        [SyncVar(hook = nameof(OnDeadChanged))] public bool isDead;

        /// <summary>Every player's health on the server (used by DamageZone and future enemies).</summary>
        public static readonly HashSet<PlayerHealth> ServerPlayers = new HashSet<PlayerHealth>();

        /// <summary>Every player's health on this client (used by the HUD to tell if the whole team is dead).</summary>
        public static readonly HashSet<PlayerHealth> ClientPlayers = new HashSet<PlayerHealth>();

        /// <summary>True on a client when every player is dead.</summary>
        public static bool EveryoneDead => AllDead(ClientPlayers);

        /// <summary>Fires on every client (and host) when health changes: (oldValue, newValue).</summary>
        public event Action<int, int> HealthChanged;

        /// <summary>Server: a player died, and what got them ("rake", "blackout", "ravine", "frat", "drink" or "woods").</summary>
        public static event Action<PlayerHealth, string> ServerDied;
        /// <summary>Server: a dead player was brought back.</summary>
        public static event Action<PlayerHealth> ServerRevived;

        public float Fraction => maxHealth > 0 ? (float)health / maxHealth : 0f;

        /// <summary>Time.time of the last hit, for the HUD's red flash.</summary>
        public float LastHitTime { get; private set; } = -100f;

        /// <summary>Time.time when this player should respawn, for the HUD countdown.</summary>
        public float RespawnAt { get; private set; }

        private RespawnPlayer _respawn;
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();

        /// <summary>If disableWhenDead is empty, fills it with the FirstPersonController and PlayerInteractor (when they're there).</summary>
        private void Awake()
        {
            _respawn = GetComponent<RespawnPlayer>();

            if (disableWhenDead == null || disableWhenDead.Length == 0)
            {
                // found by name so health doesn't depend on the inventory scripts existing
                var found = new List<Behaviour>();
                FirstPersonController controller = GetComponent<FirstPersonController>();
                if (controller != null) found.Add(controller);
                if (GetComponent("PlayerInteractor") is Behaviour interactor) found.Add(interactor);
                disableWhenDead = found.ToArray();
            }
        }

        public override void OnStartServer()
        {
            health = maxHealth;
            isDead = false;
            ServerPlayers.Add(this);
        }

        public override void OnStopServer()
        {
            ServerPlayers.Remove(this);
            RevivePaddle.ServerDropAllCarriedBy(netIdentity);
            RevivePaddle.ServerDestroyPaddlesOwnedBy(netIdentity);
            RevivePaddleItem.ServerRemoveAllOf(netIdentity);
        }

        public override void OnStartClient() => ClientPlayers.Add(this);

        public override void OnStopClient() => ClientPlayers.Remove(this);

        // ---------------- server API ----------------

        /// <summary>Debug ("Invincible" in the debug menu): no damage and no dying, from anything.</summary>
        [SyncVar] public bool debugInvincible;

        /// <summary>Local player: turn Invincible on/off (the server takes the damage, so it has to know).</summary>
        [Command]
        public void CmdSetDebugInvincible(bool on)
        {
            if (DebugAllowed) debugInvincible = on;
        }

        [Server]
        public void TakeDamage(int amount, string cause = null)
        {
            if (isDead || amount <= 0 || debugInvincible) return;
            health = Mathf.Max(0, health - amount);
            if (health == 0) { _cause = cause; Die(); }
        }

        [Server]
        public void Heal(int amount)
        {
            if (isDead || amount <= 0) return;
            health = Mathf.Min(maxHealth, health + amount);
        }

        /// <summary>
        /// Kills the player instantly (used by KillZone, e.g. falling into the ravine).
        /// If paddleSpawn is set, their paddle (and any paddle they were carrying) appears there
        /// instead of where they died, so teammates can actually reach it.
        /// </summary>
        [Server]
        public void Kill(Transform paddleSpawn = null, string cause = null)
        {
            if (isDead || debugInvincible) return;

            if (paddleSpawn != null)
            {
                // a paddle we were carrying goes to the spawn spot too, nudged so they don't overlap
                Vector3 offset = paddleSpawn.right * 0.5f;
                foreach (RevivePaddle carried in new List<RevivePaddle>(RevivePaddle.ServerPaddles))
                    if (carried != null && carried.carrier == netIdentity)
                    {
                        carried.ServerPlaceAt(paddleSpawn.position + offset, paddleSpawn.eulerAngles.y);
                        offset += paddleSpawn.right * 0.5f;
                    }
            }

            _paddleSpawnOverride = paddleSpawn;
            _cause = cause;
            health = 0;
            Die();
            _paddleSpawnOverride = null;
        }

        // set by Kill() so DropPaddle() spawns the paddle somewhere other than where we died
        private Transform _paddleSpawnOverride;
        // what's killing us, set just before Die() (for the end-of-run report)
        private string _cause;

        /// <summary>
        /// Server: marks the player dead and drops anything paddle-related they had. Then either respawns them after a delay
        /// (autoRespawn) or drops their own paddle, and starts the team-wipe restart if nobody's left alive.
        /// </summary>
        [Server]
        private void Die()
        {
            isDead = true;
            string cause = string.IsNullOrEmpty(_cause) ? "woods" : _cause;
            _cause = null;
            ServerDied?.Invoke(this, cause);

            // a paddle we were carrying falls where we stand
            RevivePaddle.ServerDropAllCarriedBy(netIdentity);
            if (TryGetComponent(out DonkaPhiPisa.Inventory.PlayerInventory inventory))
                RevivePaddleItem.ServerSpillFrom(inventory, transform.position);

            if (autoRespawn)
            {
                StartCoroutine(RespawnAfterDelay());
                return;
            }

            DropPaddle();
            if (AllDead(ServerPlayers)) StartCoroutine(RestartAfterTeamWipe());
        }

        /// <summary>
        /// Server: drops this player's revive paddle where they died (or at Kill's spawn spot). Uses the paddle item if it's set up,
        /// else the old carried paddle prefab, else falls back to auto-respawning them.
        /// </summary>
        [Server]
        private void DropPaddle()
        {
            // the paddle as a real item (picked up into the inventory, hung on the Paddle Tree)
            Transform at = _paddleSpawnOverride != null ? _paddleSpawnOverride : transform;
            if (RevivePaddleItem.ServerDrop(netIdentity, at.position, at.eulerAngles.y)) return;
            // not set up yet: the old carried paddle
            if (revivePaddlePrefab == null)
            {
                Debug.LogWarning("[PlayerHealth] No revive paddle prefab set (run Tools > Donka Phi Pisa > Revive), " +
                                 "so this player respawns automatically instead.");
                StartCoroutine(RespawnAfterDelay());
                return;
            }

            RevivePaddle paddle = Instantiate(revivePaddlePrefab);
            Transform spot = _paddleSpawnOverride != null ? _paddleSpawnOverride : transform;
            paddle.ServerInit(netIdentity, spot.position + Vector3.up * 0.03f, Quaternion.Euler(90f, spot.eulerAngles.y, 0f));
            NetworkServer.Spawn(paddle.gameObject);
        }

        // the map a team wipe is already restarting from (so two deaths in the same moment don't restart twice)
        private static UnityEngine.SceneManagement.Scene _wipedScene;
        private const float WipeFadeTime = 1.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _wipedScene = default;

        /// <summary>
        /// Nobody is left to carry paddles: the run is over. After a few seconds on the death screen everything fades
        /// to black and the host ends the session, which sends everyone back to the main menu (like Leave Game).
        /// (A proper "the whole team died" screen comes later.)
        /// </summary>
        [Server]
        private IEnumerator RestartAfterTeamWipe()
        {
            UnityEngine.SceneManagement.Scene here = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (_wipedScene == here) yield break;
            _wipedScene = here;
            Debug.Log("[PlayerHealth] The whole team is dead: the run is lost.");

            // a few seconds on the death screen, then the lose ending (which ends the game and rolls the credits)
            yield return new WaitForSeconds(Mathf.Max(0f, teamWipeRestartDelay - WipeFadeTime));
            if (!NetworkServer.active || !AllDead(ServerPlayers)) { _wipedScene = default; yield break; } // someone came back
            DonkaPhiPisa.Levels.RunEnding.ServerLose();
        }

        /// <summary>Server: end the session, which sends everyone back to the main menu (like Leave Game).</summary>
        public static void ServerGoToMainMenu()
        {
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null || !NetworkServer.active) return;
            // stopping the host disconnects everyone; every game goes to the offline scene (the main menu)
            bool noMenuScene = string.IsNullOrEmpty(manager.offlineScene);
            if (NetworkClient.isConnected) manager.StopHost();
            else manager.StopServer();
            if (noMenuScene) LoadMainMenuByHand(manager);
        }

        /// <summary>
        /// Client: when the host ends the game, go to the main menu even if this NetworkManager has no offline scene
        /// (started from a map in the Editor).
        /// </summary>
        public static void ClientGoToMenuOnDisconnect()
        {
            if (NetworkServer.active || NetworkManager.singleton == null || !string.IsNullOrEmpty(NetworkManager.singleton.offlineScene)) return;
            NetworkClient.OnDisconnectedEvent -= OnDisconnectedGoToMenu;
            NetworkClient.OnDisconnectedEvent += OnDisconnectedGoToMenu;
        }

        private const string MainMenuScene = "TitleScreen";

        /// <summary>
        /// Started from a map in the Editor (not from the title screen), the NetworkManager has no offline scene:
        /// load the title screen ourselves, without this map's NetworkManager (the title screen has its own).
        /// </summary>
        private static void LoadMainMenuByHand(NetworkManager manager)
        {
            if (manager != null) Destroy(manager.gameObject);
            UnityEngine.SceneManagement.SceneManager.LoadScene(MainMenuScene);
        }

        private static void OnDisconnectedGoToMenu()
        {
            NetworkClient.OnDisconnectedEvent -= OnDisconnectedGoToMenu;
            if (NetworkServer.active) return; // the host handles itself
            LoadMainMenuByHand(NetworkManager.singleton);
        }

        /// <summary>
        /// Every game: fades to black and frees the mouse for the menu after a team wipe. A client with no offline scene set
        /// also signs up to load the title screen itself once the host disconnects it.
        /// </summary>
        [ClientRpc]
        private void RpcTeamWipeFade()
        {
            ScreenFader.FadeOut(WipeFadeTime, fadeInOnNextScene: true);
            Cursor.lockState = CursorLockMode.None; // the menu needs the mouse
            Cursor.visible = true;
            // a client whose NetworkManager has no offline scene (started from a map in the Editor) goes there by hand
            if (!isServer && NetworkManager.singleton != null && string.IsNullOrEmpty(NetworkManager.singleton.offlineScene))
            {
                NetworkClient.OnDisconnectedEvent -= OnDisconnectedGoToMenu;
                NetworkClient.OnDisconnectedEvent += OnDisconnectedGoToMenu;
            }
        }

        /// <summary>Brings a dead player back at a position (a RevivePoint) and moves them there on every screen.</summary>
        /// <summary>
        /// True for a player who dropped out and came back on the same map (RejoinMemory, issue #269): dead and
        /// spectating until the next map. Their screen says so instead of "you died".
        /// </summary>
        [SyncVar] public bool rejoinedSpectator;

        /// <summary>
        /// Dead, and nobody has their paddle (nobody carried it out of the forest): the Camp's shop sells it back, one
        /// slot per lost paddle with their name on it. Kept up to date by the server while in the Camp (VanShop).
        /// </summary>
        [SyncVar] public bool paddleLost;

        /// <summary>
        /// Server: makes a player who just rejoined a spectator. Dead, but not a death: no paddle is dropped (so they
        /// can't be revived until the next map, or by the Founder's Paddle), it isn't in the run report, and it can't
        /// end the run.
        /// </summary>
        [Server]
        public void ServerMakeRejoinSpectator()
        {
            if (isDead) return;
            rejoinedSpectator = true;
            noBody = true;
            health = 0;
            isDead = true;
        }

        /// <summary>
        /// Server: a player who died on an earlier map and hasn't been revived yet starts this one still dead,
        /// spectating (MapCarryOver). Not a new death: no paddle is dropped (theirs is with whoever carried it), it isn't
        /// in the run report, and it can't end the run on its own.
        /// </summary>
        [Server]
        public void ServerArriveDead()
        {
            if (isDead) return;
            rejoinedSpectator = false;
            noBody = true; // no body in the van seats
            health = 0;
            isDead = true;
        }

        [Server]
        public void ServerRevive(Vector3 position, Quaternion rotation, float healthFraction)
        {
            if (!isDead) return;
            rejoinedSpectator = false;
            noBody = false;
            paddleLost = false;
            health = Mathf.Clamp(Mathf.RoundToInt(maxHealth * healthFraction), 1, maxHealth);
            isDead = false;
            ServerRevived?.Invoke(this);
            ServerTeleport(position, rotation);
        }

        [Server]
        public void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            // the owner moves itself (its CharacterController needs a proper teleport) and everyone else snaps there
            TargetTeleport(position, rotation);
            if (TryGetComponent(out NetworkTransformBase networkTransform))
                networkTransform.RpcTeleport(position, rotation);
        }

        private static bool AllDead(HashSet<PlayerHealth> players)
        {
            if (players.Count == 0) return false;
            foreach (PlayerHealth player in players)
                if (player != null && !player.isDead) return false;
            return true;
        }

        [Server]
        private IEnumerator RespawnAfterDelay()
        {
            yield return new WaitForSeconds(respawnDelay);
            health = maxHealth;
            noBody = false;
            isDead = false;
            TargetRespawn();
        }

        /// <summary>The owning client moves itself back to spawn (its NetworkTransform syncs the position).</summary>
        [TargetRpc]
        private void TargetRespawn()
        {
            if (_respawn != null) _respawn.Respawn();
            else Debug.LogWarning("[PlayerHealth] No RespawnPlayer on this object, so the player respawns where they died.");
        }

        /// <summary>
        /// The owning client moves itself to the spot (switching the CharacterController off for a moment so it sticks),
        /// resets its fall speed and camera, and plays the respawn sound.
        /// </summary>
        [TargetRpc]
        private void TargetTeleport(Vector3 position, Quaternion rotation)
        {
            // the CharacterController ignores direct position changes unless it's switched off for a moment
            CharacterController characterController = GetComponent<CharacterController>();
            if (characterController != null) characterController.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            if (characterController != null) characterController.enabled = true;

            FirstPersonController controller = GetComponent<FirstPersonController>();
            if (controller != null)
            {
                controller.ResetVerticalVelocity();
                controller.ResetCameraRotation(rotation.eulerAngles.y);
            }

            if (_respawn != null && _respawn.respawnSound != null)
                AudioSource.PlayClipAtPoint(_respawn.respawnSound, position);
        }

        // ---------------- hooks (run on every client, and on the host) ----------------

        private void OnHealthChanged(int oldValue, int newValue)
        {
            if (newValue < oldValue) LastHitTime = Time.time;
            HealthChanged?.Invoke(oldValue, newValue);
        }

        // the body hides (or shows) as soon as we know there isn't one
        private void OnNoBodyChanged(bool before, bool after)
        {
            if (isDead) SetBodyVisible(false);
        }

        private void OnDeadChanged(bool wasDead, bool nowDead)
        {
            if (nowDead) RespawnAt = Time.time + respawnDelay;
            if (isLocalPlayer) SetControlsEnabled(!nowDead);
            SetBodyVisible(!nowDead);
        }

        /// <summary>
        /// Every game: hides a dead player's body (unless it ragdolls) and shows it again on revive. On other players' games
        /// their collider is switched off too, so you can walk through where they died.
        /// </summary>
        private void SetBodyVisible(bool visible)
        {
            // dead players vanish (only their paddle is left); remember what we hid so revive restores exactly that.
            // With a PlayerRagdoll the body stays instead: it collapses on the floor until the revive.
            // (not one who has no body: they died on an earlier map, so there's nothing to collapse)
            bool ragdoll = !noBody && TryGetComponent(out DonkaPhiPisa.Characters.RagdollOnDeath ragdollOnDeath) && ragdollOnDeath.enabled;
            if (!ragdoll && !visible)
            {
                // (can run twice; the list is only cleared once they're shown again)
                foreach (Renderer r in GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled) continue;
                    r.enabled = false;
                    _hiddenRenderers.Add(r);
                }
            }
            else if (visible)
            {
                foreach (Renderer r in _hiddenRenderers)
                    if (r != null) r.enabled = true;
                _hiddenRenderers.Clear();
            }

            // other players can walk through the spot where a dead player was
            if (!isLocalPlayer && TryGetComponent(out CharacterController characterController))
                characterController.enabled = visible;
        }

        private void SetControlsEnabled(bool on)
        {
            // dead players can't walk, look around, pick up or drop
            foreach (Behaviour b in disableWhenDead)
                if (b != null) b.enabled = on;
        }

        // ---------------- testing ----------------

        private void Update()
        {
            if (!isLocalPlayer || !debugKeys || !DebugAllowed || PauseMenu.IsOpen) return;
            if (KeyPressed(KeyCodeHurt)) CmdDebugDamage(10);
            if (KeyPressed(KeyCodeHeal)) CmdDebugHeal(10);
        }

        private static bool DebugAllowed => Application.isEditor || Debug.isDebugBuild;

        [Command]
        private void CmdDebugDamage(int amount)
        {
            if (DebugAllowed) TakeDamage(amount);
        }

        [Command]
        private void CmdDebugHeal(int amount)
        {
            if (DebugAllowed) Heal(amount);
        }

#if ENABLE_INPUT_SYSTEM
        private const Key KeyCodeHurt = Key.K;
        private const Key KeyCodeHeal = Key.H;
        private static bool KeyPressed(Key key) => !DonkaPhiPisa.UI.Keybinds.Blocked && Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
#else
        private const KeyCode KeyCodeHurt = KeyCode.K;
        private const KeyCode KeyCodeHeal = KeyCode.H;
        private static bool KeyPressed(KeyCode key) => Input.GetKeyDown(key);
#endif
    }
}
