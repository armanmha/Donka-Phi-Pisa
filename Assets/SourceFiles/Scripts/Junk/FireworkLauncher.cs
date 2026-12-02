using System.Collections;
using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Junk
{
    // Client -> server: fire a rocket from the launcher I'm holding
    public struct FireLauncherMessage : NetworkMessage
    {
        public Vector3 eye, direction;
    }

    // Server -> everyone: a rocket's away (every game flies the same path from this)
    public struct FireworkShotMessage : NetworkMessage
    {
        public Vector3 from, velocity;
        public byte burst; // which firework it bursts into
    }

    /// <summary>
    /// The firework launcher from the van shop (the "firework" item: one in the stack per rocket). Hold it and left-click
    /// (or F) to fire; hold right-click to aim down the sight (the launcher comes up to the middle of your view, the camera
    /// zooms in and the mouse slows down, like any shooter). Fired:
    /// a firework rocket shoots out where you're looking, trailing sparks, and bursts in a firework where it hits
    /// something (or after a moment in the air): a loud, bright burst whose bang pulls anything listening toward it
    /// (NoiseEvents), away from you. A Wendigo near the burst runs away; a frat brother it hits is dazed, then flees. The launcher's gone with the last rocket.
    ///
    /// The host checks you're holding one and takes a rocket; every game flies the rocket along the same path (same
    /// start, speed and gravity, stopping at the first thing it hits), so nothing about the flight is networked.
    /// The rocket and bursts are made by Party Junk > Build Party Junk (Resources/Items/Visuals). Creates itself.
    /// </summary>
    public class FireworkLauncher : MonoBehaviour
    {
        public const float Speed = 32f, Gravity = 4f, MaxFlight = 1.4f, NoiseRange = 70f, Cooldown = 0.7f;
        /// <summary>A Wendigo this close to a burst runs off; a frat brother this close (or hit) is dazed.</summary>
        public const float WendigoScareRange = 15f, StunSplash = 3f;
        private const float AimZoom = 0.6f, AimSensitivity = 0.6f, AimSeconds = 0.18f;

        /// <summary>This game's player aiming down the launcher's sight: 0 not at all, 1 fully (HeldItemView reads it).</summary>
        public static float AimAmount { get; private set; }
        private const float Step = 1f / 60f;

        private static FireworkLauncher _instance;
        private bool _serverHooked, _clientHooked;
        private float _nextShot;
        private static Material _trailMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Firework Launcher");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<FireworkLauncher>();
        }

        /// <summary>
        /// Hooks up the message handlers once the server / client start, then, while this game's player holds the launcher,
        /// handles aiming (right-click) and asks the host to fire (left-click or F), with a short cooldown.
        /// </summary>
        private void Update()
        {
            if (NetworkServer.active && !_serverHooked)
            {
                NetworkServer.ReplaceHandler<FireLauncherMessage>(OnFire);
                _serverHooked = true;
            }
            if (!NetworkServer.active) _serverHooked = false;

            if (!NetworkClient.active) { _clientHooked = false; UpdateAim(false); return; }
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<FireworkShotMessage>(OnShot);
                _clientHooked = true;
            }

            // while holding the launcher: right-click aims, left-click fires (not F: that's the flashlight / drink key)
            PlayerInventory inventory = LocalInventory();
            bool usable = inventory != null && Holding(inventory) && !PauseMenu.IsOpen && !Keybinds.Blocked &&
                          !DonkaPhiPisa.Networking.EmoteWheel.IsOpen && Cursor.lockState == CursorLockMode.Locked && !LocalDead(inventory);
            bool inVan = usable && DonkaPhiPisa.Props.PledgeVan.ItemsBlocked(inventory);
            UpdateAim(usable && !inVan && MouseHeld(1));
            if (!usable || Time.unscaledTime < _nextShot) return;
            if (!MousePressed(0)) return;
            if (inVan) { DonkaPhiPisa.Props.PledgeVan.ItemsBlocked(inventory, tried: true); return; }
            Camera cam = Camera.main;
            if (cam == null) return;
            _nextShot = Time.unscaledTime + Cooldown;
            NetworkClient.Send(new FireLauncherMessage { eye = cam.transform.position, direction = cam.transform.forward });
        }

        // ---------------- aiming down the sight (this game only) ----------------

        private bool _zoomed; // we changed the camera's zoom and must put it back

        /// <summary>Eases <see cref="AimAmount"/> toward aiming or not, slowing the mouse and zooming the player's camera to match.</summary>
        private void UpdateAim(bool aiming)
        {
            AimAmount = Mathf.MoveTowards(AimAmount, aiming ? 1f : 0f, Time.unscaledDeltaTime / AimSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, AimAmount);
            StarterAssets.FirstPersonController.AimSensitivityScale = Mathf.Lerp(1f, AimSensitivity, eased);
            if (AimAmount <= 0f && !_zoomed) return;
            Unity.Cinemachine.CinemachineCamera cam = NetworkClient.localPlayer != null
                ? NetworkClient.localPlayer.GetComponentInChildren<Unity.Cinemachine.CinemachineCamera>(true) : null;
            if (cam != null)
            {
                Unity.Cinemachine.LensSettings lens = cam.Lens;
                lens.FieldOfView = GameSettings.FieldOfView * Mathf.Lerp(1f, AimZoom, eased);
                cam.Lens = lens;
            }
            _zoomed = AimAmount > 0f;
        }

        private static bool LocalDead(PlayerInventory inventory)
        {
            PlayerHealth health = inventory.GetComponent<PlayerHealth>();
            return health != null && health.isDead;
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

        private static bool MousePressed(int button)
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current == null) return false;
            return button == 0 ? Mouse.current.leftButton.wasPressedThisFrame : Mouse.current.rightButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(button);
#endif
        }

        private static PlayerInventory LocalInventory()
        {
            NetworkIdentity me = NetworkClient.localPlayer;
            if (me == null) return null;
            DonkaPhiPisa.Health.PlayerHealth health = me.GetComponentInChildren<DonkaPhiPisa.Health.PlayerHealth>();
            if (health != null && health.isDead) return null; // dead: can't fire, no hint
            return me.GetComponentInChildren<PlayerInventory>();
        }

        private static bool Holding(PlayerInventory inventory) => inventory.SelectedSlotData.itemId == JunkCatalog.FireworkId;

        // ---------------- the host ----------------

        // Mirror drops a player's connection if a message handler throws (on the host that's your own game: you're
        // thrown back to the server screen), so a mistake in here is logged instead and the game carries on.
        private static void OnFire(NetworkConnectionToClient conn, FireLauncherMessage msg)
        {
            try { ServerFire(conn, msg); }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        /// <summary>
        /// Server: checks the player is alive and holding the launcher, takes a rocket, and tells every game to fly it
        /// (from near their real head, not wherever the client claims). Then waits for it to burst on the server too.
        /// </summary>
        private static void ServerFire(NetworkConnectionToClient conn, FireLauncherMessage msg)
        {
            PlayerInventory inventory = conn.identity != null ? conn.identity.GetComponentInChildren<PlayerInventory>() : null;
            PlayerHealth health = inventory != null ? inventory.GetComponent<PlayerHealth>() : null;
            if (inventory == null || (health != null && health.isDead) || !Holding(inventory)) return;
            // don't trust the client: the shot comes from roughly where this player's head is
            Vector3 head = inventory.transform.position + Vector3.up * 1.5f;
            Vector3 eye = Vector3.Distance(msg.eye, head) <= 2.5f ? msg.eye : head;
            Vector3 dir = msg.direction.sqrMagnitude > 0.01f ? msg.direction.normalized : inventory.transform.forward;
            if (!inventory.TryRemoveFromSlot(inventory.selectedSlot, 1)) return;

            var shot = new FireworkShotMessage
            {
                from = eye + dir * 0.9f, // out of the launcher's mouth, clear of the shooter
                velocity = dir * Speed,
                burst = (byte)Random.Range(0, 3),
            };
            NetworkServer.SendToAll(shot);
            // where (and when) every game's rocket will burst, and what it hit on the way
            Fly(shot.from, shot.velocity, out Vector3 at, out float time, out Collider hit);
            _instance.StartCoroutine(ServerBurstLater(at, time, hit, inventory.gameObject));
        }

        /// <summary>
        /// Server, when the rocket bursts: a Wendigo anywhere near the flash bolts (away from whoever fired), and a frat
        /// brother it hits, or who's right by the burst, is knocked dazed for a few seconds, then runs off.
        /// The bang is also a noise (NoiseEvents) for anything that listens for those.
        /// </summary>
        private static IEnumerator ServerBurstLater(Vector3 at, float delay, Collider hit, GameObject by)
        {
            yield return new WaitForSeconds(delay);
            try
            {
                PlayerHazing shooter = by != null ? by.GetComponentInChildren<PlayerHazing>() : null;
                Vector3 from = by != null ? by.transform.position : at;
                FratBrotherNPC struck = hit != null ? hit.GetComponentInParent<FratBrotherNPC>() : null;

                foreach (DonkaPhiPisa.Monsters.Wendigo w in FindObjectsByType<DonkaPhiPisa.Monsters.Wendigo>(FindObjectsSortMode.None))
                    if (Vector3.Distance(w.transform.position, at) <= WendigoScareRange || (hit != null && hit.GetComponentInParent<DonkaPhiPisa.Monsters.Wendigo>() == w))
                        w.ServerScare(at, shooter);

                foreach (FratBrotherNPC b in FindObjectsByType<FratBrotherNPC>(FindObjectsSortMode.None))
                    if (b == struck || Vector3.Distance(b.transform.position + Vector3.up, at) <= StunSplash)
                        b.ServerStun(from);

                NoiseEvents.ServerMake(at, NoiseRange, by);
            }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        // ---------------- the flight (the same on every game) ----------------

        /// <summary>Where a rocket fired from <paramref name="from"/> bursts, and after how long.</summary>
        public static List<Vector3> Fly(Vector3 from, Vector3 velocity, out Vector3 burstAt, out float time) =>
            Fly(from, velocity, out burstAt, out time, out _);

        /// <summary>...and what it hit (null if it burst in the air).</summary>
        public static List<Vector3> Fly(Vector3 from, Vector3 velocity, out Vector3 burstAt, out float time, out Collider hitCollider)
        {
            hitCollider = null;
            var path = new List<Vector3> { from };
            Vector3 p = from, v = velocity;
            time = 0f;
            while (time < MaxFlight)
            {
                Vector3 next = p + v * Step;
                v += Vector3.down * Gravity * Step;
                if (Physics.Linecast(p, next, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    burstAt = hit.point - (next - p).normalized * 0.4f; // just short of whatever it hit
                    hitCollider = hit.collider;
                    time += Step * (hit.distance / Mathf.Max(0.001f, (next - p).magnitude));
                    path.Add(burstAt);
                    return path;
                }
                p = next;
                time += Step;
                path.Add(p);
            }
            burstAt = p;
            return path;
        }

        // ---------------- every game: the rocket and its burst ----------------

        private void OnShot(FireworkShotMessage msg)
        {
            try { StartCoroutine(FlyRocket(msg)); } // (see OnFire: a visual mistake must never disconnect anyone)
            catch (System.Exception e) { Debug.LogException(e); }
        }

        /// <summary>Every game: moves a rocket along the shared flight path, then leaves its trail hanging and bursts it.</summary>
        private IEnumerator FlyRocket(FireworkShotMessage msg)
        {
            List<Vector3> path = Fly(msg.from, msg.velocity, out Vector3 at, out float time);
            GameObject rocket = MakeRocket(msg.from, msg.velocity);
            float t = 0f;
            while (t < time && rocket != null)
            {
                t += Time.deltaTime;
                float f = Mathf.Clamp(t / Step, 0f, path.Count - 1.001f);
                int i = Mathf.FloorToInt(f);
                Vector3 p = Vector3.Lerp(path[i], path[Mathf.Min(i + 1, path.Count - 1)], f - i);
                Vector3 heading = path[Mathf.Min(i + 1, path.Count - 1)] - path[i];
                rocket.transform.position = p;
                if (heading.sqrMagnitude > 0.0001f) rocket.transform.rotation = Quaternion.LookRotation(heading);
                yield return null;
            }
            if (rocket != null)
            {
                // leave the sparks trailing in the air a moment, then go
                if (rocket.GetComponent<TrailRenderer>() is TrailRenderer trail) trail.transform.SetParent(null, true);
                Destroy(rocket);
            }
            Burst(at, msg.burst);
        }

        /// <summary>A looks-only rocket (the built one, or a plain stick) with a trail of sparks, its shriek and a small orange glow.</summary>
        private static GameObject MakeRocket(Vector3 at, Vector3 velocity)
        {
            GameObject prefab = Resources.Load<GameObject>("Items/Visuals/Firework Rocket");
            GameObject rocket = prefab != null ? Instantiate(prefab) : NewPlainRocket();
            rocket.transform.SetPositionAndRotation(at, Quaternion.LookRotation(velocity));
            foreach (Collider c in rocket.GetComponentsInChildren<Collider>()) Destroy(c);

            // a spitting trail of sparks behind it
            var trail = rocket.AddComponent<TrailRenderer>();
            trail.time = 0.5f;
            trail.startWidth = 0.18f;
            trail.endWidth = 0f;
            trail.minVertexDistance = 0.1f;
            if (_trailMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh != null)
                {
                    _trailMaterial = new Material(sh);
                    _trailMaterial.SetFloat("_Surface", 1f);
                    _trailMaterial.SetFloat("_Blend", 2f); // glowing
                    _trailMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _trailMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    _trailMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                    _trailMaterial.SetFloat("_ZWrite", 0f);
                    _trailMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
            }
            trail.sharedMaterial = _trailMaterial;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.8f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;

            // its shriek, riding with it
            var src = rocket.AddComponent<AudioSource>();
            src.clip = FireworkFuse.Whistle;
            src.time = 0.9f; // straight to the rising part (the fuse is already lit)
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = 70f;
            src.Play();

            var glow = new GameObject("Glow");
            glow.transform.SetParent(rocket.transform, false);
            Light l = glow.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 6f;
            l.intensity = 2f;
            l.color = new Color(1f, 0.6f, 0.25f);
            l.shadows = LightShadows.None;
            return rocket;
        }

        /// <summary>If the rocket hasn't been built (Build Party Junk): a small red stick.</summary>
        private static GameObject NewPlainRocket()
        {
            GameObject rocket = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rocket.transform.localScale = new Vector3(0.06f, 0.2f, 0.06f);
            var holder = new GameObject("Firework Rocket");
            rocket.transform.SetParent(holder.transform, false);
            rocket.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return holder;
        }

        /// <summary>The bang and the light show, with one of the firework bursts (or simple sparks if they aren't built).</summary>
        private static void Burst(Vector3 at, int which)
        {
            GameObject prefab = Resources.Load<GameObject>($"Items/Visuals/Firework Burst {which + 1}") ??
                                Resources.Load<GameObject>("Items/Visuals/Firework Burst 1");
            FireworkFuse.Burst(at, sparks: prefab == null);
            if (prefab == null) return;
            GameObject burst = Instantiate(prefab, at, Quaternion.identity);
            foreach (ParticleSystem ps in burst.GetComponentsInChildren<ParticleSystem>()) if (ps.main.playOnAwake) ps.Play();
            Destroy(burst, 6f);
        }

        // ---------------- the hint while holding it, and the sight while aiming ----------------

        /// <summary>The aiming sight: a ring with a dot in the middle of the screen, fading in as you aim.</summary>
        private static void Reticle(float s)
        {
            // a ring with a dot: where the rocket starts off (it drops a little over distance)
            Color old = GUI.color;
            GUI.color = new Color(1f, 0.85f, 0.5f, Mathf.InverseLerp(0.5f, 1f, AimAmount) * 0.9f);
            float cx = Screen.width / 2f, cy = Screen.height / 2f, r = 16f * s, t = Mathf.Max(1f, 2f * s);
            for (int i = 0; i < 32; i++)
            {
                float a = i / 32f * Mathf.PI * 2f;
                GUI.DrawTexture(new Rect(cx + Mathf.Cos(a) * r - t / 2f, cy + Mathf.Sin(a) * r - t / 2f, t, t), Texture2D.whiteTexture);
            }
            GUI.DrawTexture(new Rect(cx - t, cy - t, t * 2f, t * 2f), Texture2D.whiteTexture);
            GUI.color = old;
        }


        /// <summary>While holding the launcher: the fire / aim hint with rockets left, and the sight while aiming.</summary>
        private void OnGUI()
        {
            if (!NetworkClient.active || PauseMenu.IsOpen) return;
            PlayerInventory inventory = LocalInventory();
            if (inventory == null || !Holding(inventory)) return;
            int left = inventory.SelectedSlotData.count;
            float s = HudTheme.Scale;
            HudTheme.Prompts(Screen.width / 2f, Screen.height - 150f * s, 26f, TextAnchor.MiddleCenter,
                "LMB", left == 1 ? "Fire (last rocket)" : $"Fire ({left} rockets)", "RMB", "Aim");
            if (AimAmount > 0.5f) Reticle(s);
        }
    }
}
