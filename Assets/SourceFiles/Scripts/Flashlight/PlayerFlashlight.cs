using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using Mirror;
using StarterAssets;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Flashlight
{
    /// <summary>
    /// The player's flashlight (issue #33). By default it's a built-in tool every player always has
    /// (no hotbar slot, can't be dropped):
    ///   F = turn it on / off,  R = swap in a Battery from your inventory (full charge).
    /// F also drinks: while you're holding a drink (or being made to chug one), a quick TAP of F is the flashlight
    /// and HOLDING F is the drink, so both always work.
    /// In the frat house tutorial the flashlight is locked until the frat brother's basement welcome
    /// (FratBrotherIntroTrigger with Unlocks Flashlight); everywhere else it's yours from the start.
    /// Untick "builtInTool" to require holding the Flashlight item instead.
    ///
    /// Switching on raises the flashlight into view and the beam clicks on once it's up;
    /// switching off cuts the beam and lowers it out of view.
    /// The battery drains while it's on: the beam dims when low and flickers when nearly dead.
    /// Standing at a RechargeStation tops it up.
    ///
    /// The SERVER owns on/off and the charge (so batteries can't be duplicated), and every player
    /// sees everyone's beam, aimed where they're looking. Lives on the "Robot" object next to PlayerInventory.
    /// The charge belongs to the player, not to a specific flashlight item.
    /// </summary>
    [RequireComponent(typeof(PlayerInventory))]
    [AddComponentMenu("Donka Phi Pisa/Player Flashlight")]
    public class PlayerFlashlight : NetworkBehaviour
    {
        [Header("Tool")]
        [Tooltip("On: every player always has a flashlight, toggled with F. " +
                 "Off: they must pick up the Flashlight item and hold it in the hotbar.")]
        public bool builtInTool = true;

        [Header("Items")]
        [Tooltip("itemId of the flashlight item (only needed when builtInTool is off).")]
        public string flashlightItemId = "flashlight";

        [Tooltip("itemId of the battery R uses up.")]
        public string batteryItemId = "battery";

        [Header("Battery")]
        [Tooltip("Seconds a full battery lasts with the light on.")]
        [Min(1f)] public float batteryLife = 150f;

        [Tooltip("Below this charge the beam starts to dim.")]
        [Range(0f, 1f)] public float dimBelow = 0.3f;

        [Tooltip("Below this charge the beam flickers.")]
        [Range(0f, 1f)] public float flickerBelow = 0.12f;

        [Header("Beam")]
        public float intensity = 24f;
        public float range = 60f;
        [Range(10f, 120f)] public float spotAngle = 60f;
        public Color color = new Color(1f, 0.95f, 0.82f);

        [Tooltip("How quickly the flashlight catches up with where you look. Lower = more lazy sway.")]
        public float followSpeed = 14f;

        [Header("Held Model")]
        [Tooltip("Optional: an imported flashlight model to hold instead of the simple built-in one. " +
                 "Its pivot should be at the handle, its forward (blue Z axis) pointing where the beam shines, about 20 cm long.")]
        public GameObject heldModelPrefab;

        [Tooltip("Distance (metres) in front of the model's pivot where the beam starts, i.e. the lens.")]
        public float beamStart = 0.14f;

        [Tooltip("Where the flashlight sits when raised, relative to the eyes: right, up, forward (metres).")]
        public Vector3 raisedOffset = new Vector3(0.2f, -0.17f, 0.32f);

        [Tooltip("Where it sits when lowered, just out of view.")]
        public Vector3 loweredOffset = new Vector3(0.26f, -0.55f, 0.12f);

        [Tooltip("How far it tips down (degrees) when lowered.")]
        public float loweredTilt = 60f;

        [Tooltip("Seconds to raise or lower the flashlight.")]
        [Min(0.01f)] public float raiseTime = 0.3f;

        [Header("Sounds (all optional)")]
        [Tooltip("Click when the beam switches on (and off, if Click Off Sound is empty).")]
        public AudioClip clickSound;

        [Tooltip("Click when the beam switches off. Empty = uses Click Sound.")]
        public AudioClip clickOffSound;

        [Tooltip("Pressing F with a dead battery. Empty = uses the off click.")]
        public AudioClip deadClickSound;

        [Tooltip("Handling / cloth whoosh as the flashlight is raised.")]
        public AudioClip raiseSound;

        [Tooltip("As it's lowered. Empty = uses Raise Sound.")]
        public AudioClip lowerSound;

        [Tooltip("Swapping in a new battery.")]
        public AudioClip batterySwapSound;

        [Tooltip("Electrical crackle each time a low battery makes the beam flicker.")]
        public AudioClip flickerSound;

        [Tooltip("The battery running out completely.")]
        public AudioClip batteryDeadSound;

        [Tooltip("Plugging the flashlight into a Recharge Station.")]
        public AudioClip plugInSound;

        [Range(0f, 1f)] public float soundVolume = 0.8f;

        /// <summary>Is the light on? (synced)</summary>
        [SyncVar] public bool isOn;

        /// <summary>Battery charge 0..1 (synced).</summary>
        [SyncVar] public float charge = 1f;

        /// <summary>True while a RechargeStation is charging this player (synced, for the HUD).</summary>
        [SyncVar] public bool isCharging;

        /// <summary>The RechargeStation this player's flashlight is plugged into, or null (synced).</summary>
        [SyncVar] public NetworkIdentity chargingAt;

        /// <summary>Has this player put fresh batteries in (R) at least once? (the basement chairs wait for it). Synced.</summary>
        [SyncVar] public bool swappedBattery;

        /// <summary>False until this player is allowed a flashlight (tutorial: after the basement welcome). Synced.</summary>
        [SyncVar] public bool unlocked = true;

        // owner's look pitch, so other players see the beam aimed up/down too (the camera tilt itself isn't synced)
        [SyncVar] private float _pitch;

        /// <summary>Every flashlight on the server (used by RechargeStation).</summary>
        public static readonly HashSet<PlayerFlashlight> ServerFlashlights = new HashSet<PlayerFlashlight>();

        private PlayerInventory _inventory;
        private PlayerHealth _health;
        private Transform _eyes;               // PlayerCameraRoot: tilts with the mouse on the owner only
        private Transform _rig;                // the held flashlight (model + beam), chases the eyes each frame
        private Light _light;
        private Material _lensMaterial;        // built-in model only: glows while lit
        private float _raise;                  // 0 = lowered out of view, 1 = raised
        private bool _wasLit;
        private bool _wasOn;
        private bool _wasPluggedIn;
        private AudioSource _audio;            // 3D, at the player's head, so teammates hear it nearby
        private float _lastRechargeTime = -100f;
        private float _lastSentPitch;
        private float _nextPitchSend;
        private float _flickerUntil, _nextFlicker;
        private float _hudSize; // 0 = compact (light off), 1 = full size (on or charging)


        /// <summary>
        /// Can the light be on right now? The built-in tool needs a free hand: not while you're holding an item from the
        /// hotbar (put it away by pressing its number again). Otherwise only while holding the Flashlight item.
        /// </summary>
        public bool CanUse
        {
            get
            {
                if (!unlocked) return false;
                if (builtInTool) return !HandsFull;
                ItemData held = _inventory != null ? _inventory.SelectedItem : null;
                return held != null && held.itemId == flashlightItemId;
            }
        }

        /// <summary>Holding an item from the hotbar (so no hand free for the built-in flashlight).</summary>
        public bool HandsFull => _inventory != null && _inventory.SelectedItem != null;

        /// <summary>Does this player own a flashlight at all? (used by RechargeStation)</summary>
        public bool HasFlashlight => unlocked && (builtInTool || (_inventory != null && _inventory.Has(flashlightItemId)));

        /// <summary>The held flashlight (model + beam), or null before Start. Used by FlashlightHandIK.</summary>
        public Transform HeldRig => _rig;

        /// <summary>0 = lowered out of view, 1 = fully raised. Used by FlashlightHandIK.</summary>
        public float RaiseAmount => _raise;

        /// <summary>Where this player is looking (their camera on the owner, the synced pitch on everyone else). Used by FlashlightHandIK.</summary>
        public Quaternion Aim => AimRotation();

        /// <summary>The player's eye point (camera root), or null before Start. Used by FlashlightHandIK.</summary>
        public Transform Eyes => _eyes;

        public bool IsDead => _health != null && _health.isDead;

        /// <summary>Shows a short message on this player's screen (server only).</summary>
        [Server]
        public void ServerMessage(string message) => _inventory.TargetShowMessage(message);

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _health = GetComponent<PlayerHealth>();
        }

        private void Start()
        {
            FirstPersonController controller = GetComponent<FirstPersonController>();
            _eyes = controller != null && controller.CinemachineCameraTarget != null
                ? controller.CinemachineCameraTarget.transform
                : transform;
            CreateRig();
        }

        public override void OnStartServer()
        {
            ServerFlashlights.Add(this);
            // a level that hands out the flashlight later (the frat house tutorial) starts you without one
            if (DonkaPhiPisa.FratHouse.FratBrotherIntroTrigger.AnyUnlocksFlashlight) unlocked = false;
        }

        [Tooltip("Battery level a flashlight handed out mid-level starts at (the tutorial: half, so you go find batteries).")]
        [Range(0f, 1f)] public float chargeWhenUnlocked = 0.5f;

        /// <summary>Server: this player gets their flashlight (e.g. after the frat brother's basement welcome).</summary>
        [Server]
        public void ServerUnlock()
        {
            if (unlocked) return;
            unlocked = true;
            charge = chargeWhenUnlocked;
            _inventory.TargetShowMessage("You've got a flashlight now");
        }

        public override void OnStopServer() => ServerFlashlights.Remove(this);

        /// <summary>
        /// Every game: builds the held flashlight (model, spot light beam, switched off) and its audio source at the head.
        /// Only your own beam casts shadows.
        /// </summary>
        private void CreateRig()
        {
            // not parented to the eyes: it chases them each frame instead, which gives it a little sway
            _rig = new GameObject("Held Flashlight").transform;
            _rig.SetParent(transform, false);

            Transform model = heldModelPrefab != null
                ? Instantiate(heldModelPrefab, _rig, false).transform
                : BuildSimpleModel(_rig);

            // it's only for looks: never block movement or the E look-ray, and don't shadow our own beam
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;

            GameObject beam = new GameObject("Beam");
            beam.transform.SetParent(_rig, false);
            beam.transform.localPosition = new Vector3(0f, 0f, beamStart);
            _light = beam.AddComponent<Light>();
            _light.type = LightType.Spot;
            _light.color = color;
            _light.range = range;
            _light.spotAngle = spotAngle;
            _light.innerSpotAngle = spotAngle * 0.55f; // a wider bright core, so the beam reads as strong
            // only your own beam casts shadows: cheaper, and it's the one that matters for the scares
            _light.shadows = isLocalPlayer ? LightShadows.Soft : LightShadows.None;
            _light.renderMode = LightRenderMode.ForcePixel;
            _light.enabled = false;

            _rig.gameObject.SetActive(false);

            // its own audio source rather than the rig's, because the rig is switched off when lowered
            GameObject audioObject = new GameObject("Flashlight Audio");
            audioObject.transform.SetParent(_eyes, false);
            _audio = audioObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 1f;
            _audio.minDistance = 1f;
            _audio.maxDistance = 20f;
            _audio.rolloffMode = AudioRolloffMode.Linear;
        }

        private void Play(AudioClip clip, float volume = 1f)
        {
            if (clip != null && _audio != null) _audio.PlayOneShot(clip, volume * soundVolume);
        }

        /// <summary>A plain flashlight from primitives: black handle, metal head, glowing lens. Points along +Z.</summary>
        private Transform BuildSimpleModel(Transform parent)
        {
            Transform model = new GameObject("Model").transform;
            model.SetParent(parent, false);

            Renderer handle = AddPart(model, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), new Vector3(0.032f, 0.075f, 0.032f), new Color(0.07f, 0.07f, 0.08f));
            Material metal = AddPart(model, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.1f), new Vector3(0.048f, 0.025f, 0.048f), new Color(0.35f, 0.35f, 0.37f)).sharedMaterial;
            AddPart(model, PrimitiveType.Cube, new Vector3(0f, 0.017f, -0.02f), new Vector3(0.008f, 0.006f, 0.02f), Color.black, false).sharedMaterial = metal;
            Renderer lens = AddPart(model, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.126f), new Vector3(0.04f, 0.002f, 0.04f), new Color(0.9f, 0.88f, 0.75f));

            _lensMaterial = lens.material;
            _lensMaterial.EnableKeyword("_EMISSION");
            _lensMaterial.SetColor("_EmissionColor", Color.black);
            if (handle.sharedMaterial.HasProperty("_Smoothness")) handle.sharedMaterial.SetFloat("_Smoothness", 0.6f);
            return model;
        }

        /// <summary>One coloured primitive of the built-in model, with no collider. Cylinders are laid along Z unless <paramref name="alongZ"/> is false.</summary>
        private static Renderer AddPart(Transform parent, PrimitiveType shape, Vector3 position, Vector3 scale, Color color, bool alongZ = true)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = alongZ ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity; // cylinders stand along Y; lay them along Z
            part.transform.localScale = scale;

            // copy the pipeline's default material so each part can have its own colour
            Renderer renderer = part.GetComponent<Renderer>();
            Material mat = new Material(renderer.sharedMaterial);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            mat.color = color;
            renderer.sharedMaterial = mat;
            return renderer;
        }

        // ---------------- server API ----------------

        /// <summary>Called by RechargeStation every frame a player stands in it.</summary>
        [Server]
        public void ServerRecharge(float amount)
        {
            charge = Mathf.Min(1f, charge + amount);
            _lastRechargeTime = Time.time;
        }

        /// <summary>
        /// Server, every frame: switches the light off if you can't use it (dead, hands full, on the charger), drains the
        /// battery while it's on (telling everyone when it dies), and keeps isCharging up to date.
        /// </summary>
        private void ServerUpdate()
        {
            // the light only works while the flashlight is in your hand, and you're alive
            if (isOn && (!CanUse || IsDead || chargingAt != null)) isOn = false;
            if (IsDead && chargingAt != null) chargingAt = null;

            if (isOn)
            {
                charge = Mathf.Max(0f, charge - Time.deltaTime / batteryLife);
                if (charge <= 0f)
                {
                    isOn = false;
                    _inventory.TargetShowMessage("Flashlight died");
                    RpcBatteryDied();
                }
            }

            bool charging = Time.time - _lastRechargeTime < 0.25f;
            if (charging != isCharging) isCharging = charging;
        }

        // ---------------- client -> server ----------------

        /// <summary>In a frat brother's jump scare or minigame (F and R are minigame keys then, not the flashlight).</summary>
        private bool BeingHazed
        {
            get
            {
                if (_hazing == null) _hazing = GetComponent<DonkaPhiPisa.NPC.PlayerHazing>();
                return _hazing != null && _hazing.state != DonkaPhiPisa.NPC.HazeState.None;
            }
        }
        private DonkaPhiPisa.NPC.PlayerHazing _hazing;

        /// <summary>Server: turns the light on or off, or tells you why not (hands full, on the charger, dead battery).</summary>
        [Command]
        private void CmdToggle()
        {
            if (builtInTool && unlocked && HandsFull && !IsDead && !BeingHazed)
            {
                _inventory.TargetShowMessage($"Hands full. Press {_inventory.selectedSlot + 1} again to put the {_inventory.SelectedItem.displayName} away");
                return;
            }
            if (!CanUse || IsDead || BeingHazed) return;
            if (chargingAt != null)
            {
                _inventory.TargetShowMessage($"Your flashlight is on the charger. [{Keybinds.KeyName(GameAction.Interact)}] Take it back");
                return;
            }
            if (!isOn && charge <= 0f)
            {
                _inventory.TargetShowMessage($"Battery's dead. [{Keybinds.KeyName(GameAction.Reload)}] Swap in a battery or find a charging station");
                return;
            }
            isOn = !isOn;
        }

        /// <summary>Server: uses up a Battery from your inventory for a full charge, unless it's already full or you have none.</summary>
        [Command]
        private void CmdSwapBattery()
        {
            if (!HasFlashlight || IsDead || BeingHazed) return;
            if (charge >= 0.99f)
            {
                _inventory.TargetShowMessage("Battery is already full");
                return;
            }
            if (!_inventory.TryRemove(batteryItemId, 1))
            {
                _inventory.TargetShowMessage("No batteries");
                return;
            }
            charge = 1f;
            swappedBattery = true;
            _inventory.TargetShowMessage("New battery in");
            RpcBatterySwapped();
        }

        [ClientRpc]
        private void RpcBatterySwapped() => Play(batterySwapSound);

        [ClientRpc]
        private void RpcBatteryDied() => Play(batteryDeadSound);

        [Command(channel = Channels.Unreliable)]
        private void CmdSetPitch(float pitch) => _pitch = Mathf.Clamp(pitch, -90f, 90f);

        // ---------------- per frame ----------------

        /// <summary>
        /// Server runs the battery; your own game reads F (toggle) and R (new battery) and sends your look pitch.
        /// No flashlight keys while paused or being hazed.
        /// </summary>
        private void Update()
        {
            if (isServer) ServerUpdate();
            if (!isLocalPlayer) return;

            if (PauseMenu.IsOpen || BeingHazed) { _fDownAt = -1f; SendPitch(); return; } // no flashlight during a scare or minigame

            // with your hands full F just tells you so (the server answers)
            if ((CanUse || (builtInTool && unlocked && HandsFull)) && ToggleTriggered())
            {
                // a dead battery just clicks (the server will refuse to turn it on)
                if (CanUse && !isOn && charge <= 0f) Play(deadClickSound != null ? deadClickSound : clickOffSound != null ? clickOffSound : clickSound);
                CmdToggle();
            }
            if (HasFlashlight && BatteryPressed()) CmdSwapBattery(); // swapping batteries works with your hands full

            SendPitch();
        }

        /// <summary>Lets other players know where we're aiming, ~10 times a second when it changes.</summary>
        private void SendPitch()
        {
            float pitch = OwnerPitch();
            if (Time.time >= _nextPitchSend && Mathf.Abs(pitch - _lastSentPitch) > 0.5f)
            {
                _nextPitchSend = Time.time + 0.1f;
                _lastSentPitch = pitch;
                CmdSetPitch(pitch);
            }
        }

        /// <summary>
        /// Every game: raises or lowers the held flashlight toward where the player looks, plays the plug-in / whoosh /
        /// click sounds, and lights the beam (dimmed by the battery) once it's nearly up.
        /// </summary>
        private void LateUpdate()
        {
            if (_rig == null) return;

            // click into the charger
            bool pluggedIn = chargingAt != null;
            if (pluggedIn != _wasPluggedIn)
            {
                _wasPluggedIn = pluggedIn;
                if (pluggedIn) Play(plugInSound);
            }

            // whoosh as it starts to come up or go down
            if (isOn != _wasOn)
            {
                _wasOn = isOn;
                Play(isOn ? raiseSound : lowerSound != null ? lowerSound : raiseSound, 0.6f);
            }

            // raise when switched on, lower when switched off
            // (and lowered while a frat brother hazes you, so you're not frozen holding it up; it comes back up after)
            _raise = Mathf.MoveTowards(_raise, isOn && !BeingHazed ? 1f : 0f, Time.deltaTime / raiseTime);
            bool visible = _raise > 0f;
            bool justShown = visible && !_rig.gameObject.activeSelf;
            if (_rig.gameObject.activeSelf != visible) _rig.gameObject.SetActive(visible);
            if (!visible) return;

            float eased = Mathf.SmoothStep(0f, 1f, _raise);
            Quaternion aim = AimRotation();
            Quaternion held = aim * Quaternion.Euler(loweredTilt * (1f - eased), 0f, 0f);

            _rig.position = _eyes.position + aim * Vector3.Lerp(loweredOffset, raisedOffset, eased);
            _rig.rotation = justShown ? held : Quaternion.Slerp(_rig.rotation, held, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));

            // the beam clicks on once the flashlight is (almost) up, and off the moment it's switched off
            bool lit = isOn && _raise >= 0.85f;
            if (lit != _wasLit)
            {
                _wasLit = lit;
                Play(lit || clickOffSound == null ? clickSound : clickOffSound);
            }

            float brightness = lit ? Brightness() : 0f;
            _light.enabled = lit;
            _light.intensity = intensity * brightness;
            if (_lensMaterial != null) _lensMaterial.SetColor("_EmissionColor", color * (3f * brightness));
        }

        private Quaternion AimRotation()
        {
            // the owner's eyes already tilt with the mouse; everyone else's copy uses the synced pitch
            if (isLocalPlayer) return _eyes.rotation;
            return transform.rotation * Quaternion.Euler(_pitch, 0f, 0f);
        }

        private float OwnerPitch()
        {
            float x = _eyes.localEulerAngles.x;
            return x > 180f ? x - 360f : x;
        }

        /// <summary>1 when healthy, fading as the charge runs low, with flickers near the end.</summary>
        private float Brightness()
        {
            float b = dimBelow > 0f ? Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(charge / dimBelow)) : 1f;

            if (charge < flickerBelow)
            {
                // the closer to empty, the more often it cuts out
                float nearlyDead = 1f - charge / flickerBelow;
                if (Time.time >= _nextFlicker)
                {
                    _flickerUntil = Time.time + Random.Range(0.04f, 0.12f + 0.25f * nearlyDead);
                    _nextFlicker = _flickerUntil + Random.Range(0.1f, 2.5f * (1f - nearlyDead) + 0.15f);
                    Play(flickerSound, Random.Range(0.4f, 0.8f));
                }
                if (Time.time < _flickerUntil) b *= Random.Range(0f, 0.3f);
            }
            return b;
        }

        // ---------------- HUD (styled by HudTheme) ----------------

        [Header("HUD gauge")]
        [Tooltip("Gauge diameter in pixels at 1080p.")]
        public float gaugeSize = 116f;

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!isLocalPlayer || !(CanUse || (builtInTool && unlocked)) || IsDead) return; // the battery stays on screen with your hands full
            if (!BeingHazed) DrawHint();

            // full size while the light is on or charging; a little smaller and fainter while it's off
            if (Event.current.type == EventType.Repaint)
                _hudSize = Mathf.MoveTowards(_hudSize, isOn || chargingAt != null ? 1f : 0f, Time.unscaledDeltaTime / 0.35f);
            float k = Mathf.Lerp(0.82f, 1f, Mathf.SmoothStep(0f, 1f, _hudSize));
            float s = HudTheme.Scale;

            // a round badge in the bottom-right corner, mirroring the health paddle in the bottom-left
            float size = gaugeSize * s * k, margin = 24f * s;
            Rect gauge = new Rect(Screen.width - size - margin, Screen.height - size - margin, size, size);
            Vector2 centre = gauge.center;

            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.85f, 1f, _hudSize));

            // no badge behind it: a ring of charge segments with the flashlight icon floating inside
            DrawChargeRing(gauge);
            float shadowOffset = 2f * s;
            DrawFlashlightIcon(centre + new Vector2(shadowOffset, shadowOffset), size * 0.46f, isOn && chargingAt == null, s * k, shadow: true);
            DrawFlashlightIcon(centre, size * 0.46f, isOn && chargingAt == null, s * k);

            if (chargingAt != null)
                HudTheme.Text(new Rect(gauge.x - 40f * s, gauge.y - 28f * s, gauge.width + 80f * s, 24f * s), "CHARGING",
                    HudTheme.Heading(16f), HudTheme.Yellow);

            GUI.color = oldColor;
        }

        // the arc is drawn as many thin slices, so it grows and shrinks smoothly with the charge
        private const int ArcSlices = 180; // 2 degrees each

        /// <summary>
        /// The charge ring: a dark track all the way round, and a lit arc from the top, clockwise,
        /// covering exactly `charge` of the circle (85% = 85% of the way round).
        /// </summary>
        private void DrawChargeRing(Rect gauge)
        {
            if (Event.current.type != EventType.Repaint) return;
            Vector2 centre = gauge.center;

            Color full = charge < flickerBelow ? HudTheme.Red : charge < dimBelow ? HudTheme.Yellow : HudTheme.White;
            if (charge < flickerBelow && charge > 0f && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.3f)
                full.a *= 0.35f; // blinks when the battery is about to die

            // soft dark halo, then the empty track all the way round
            HudTheme.Ring(HudTheme.Grow(gauge, 1.5f * HudTheme.Scale), new Color(0f, 0f, 0f, 0.35f));
            DrawArcTexture(gauge, TrackTexture, 0f, new Color(0f, 0f, 0f, 0.4f));

            // the lit arc: whole slices, then a final partial slice faded in so the end moves smoothly
            Texture2D slice = SliceTexture;
            float lit = Mathf.Clamp01(charge) * ArcSlices;
            int whole = Mathf.FloorToInt(lit);
            float sweep = Mathf.Repeat(Time.unscaledTime * 0.9f, 1f) * 360f; // charging pulse position
            for (int i = 0; i <= whole && i < ArcSlices; i++)
            {
                float amount = i < whole ? 1f : lit - whole;
                if (amount <= 0f) break;

                float angle = i * 360f / ArcSlices;
                Color color = full;
                if (chargingAt != null)
                {
                    float distance = Mathf.Abs(Mathf.DeltaAngle(angle, sweep));
                    color = Color.Lerp(color, HudTheme.Yellow, Mathf.Clamp01(1f - distance / 40f) * 0.8f);
                }
                color.a *= amount;
                DrawArcTexture(gauge, slice, angle, color);
            }
        }

        /// <summary>Draws a ring texture over the gauge, tinted and turned clockwise by <paramref name="angle"/> degrees around its centre.</summary>
        private static void DrawArcTexture(Rect gauge, Texture2D texture, float angle, Color color)
        {
            Vector2 centre = gauge.center;
            Matrix4x4 before = GUI.matrix;
            if (angle != 0f)
                GUI.matrix = before
                             * Matrix4x4.TRS(centre, Quaternion.Euler(0f, 0f, angle), Vector3.one)
                             * Matrix4x4.TRS(-centre, Quaternion.identity, Vector3.one);
            Color oldColor = GUI.color;
            GUI.color = oldColor * color;
            GUI.DrawTexture(gauge, texture, ScaleMode.StretchToFill, true);
            GUI.color = oldColor;
            GUI.matrix = before;
        }

        private static Texture2D _slice, _track;
        private static Texture2D SliceTexture => _slice != null ? _slice : _slice = MakeArc(360f / ArcSlices + 0.25f);
        private static Texture2D TrackTexture => _track != null ? _track : _track = MakeArc(360f);

        /// <summary>A white arc of the ring starting at the top and going clockwise for `span` degrees.</summary>
        private static Texture2D MakeArc(float span)
        {
            const int size = 256;
            const float outer = size / 2f - 1f, thickness = size * 0.075f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f; // texture y goes up
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - (outer - thickness) + 0.5f);
                float angle = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg; // 0 = top, clockwise
                if (angle < 0f) angle += 360f;
                if (span < 360f && angle > span) a = 0f;
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        /// <summary>A little flashlight pointing up and to the right, with beam rays when it's on.</summary>
        private void DrawFlashlightIcon(Vector2 centre, float length, bool lit, float s, bool shadow = false)
        {
            // see-through, like it's painted on the glass
            Color body = lit ? new Color(HudTheme.White.r, HudTheme.White.g, HudTheme.White.b, 0.8f) : new Color(HudTheme.White.r, HudTheme.White.g, HudTheme.White.b, 0.45f);
            Color lens = lit ? new Color(1f, 0.95f, 0.75f, 0.85f) : new Color(0.5f, 0.47f, 0.4f, 0.45f);
            if (shadow) body = lens = new Color(0f, 0f, 0f, 0.3f); // a faint drop shadow so it reads over bright ground
            const float tilt = -35f; // point up and to the right

            Matrix4x4 before = GUI.matrix;
            GUI.matrix = before
                         * Matrix4x4.TRS(centre, Quaternion.Euler(0f, 0f, tilt), Vector3.one)
                         * Matrix4x4.TRS(-centre, Quaternion.identity, Vector3.one);

            // drawn pointing right, centred a little left so the rays fit
            float x0 = centre.x - length * 0.55f, cy = centre.y;
            float handleH = length * 0.24f, headH = length * 0.4f;
            HudTheme.Fill(new Rect(x0, cy - handleH / 2f, length * 0.62f, handleH), body);                      // handle
            HudTheme.Fill(new Rect(x0 + length * 0.18f, cy - handleH / 2f - 2f * s, length * 0.1f, 2f * s), body); // button
            HudTheme.Fill(new Rect(x0 + length * 0.62f, cy - headH / 2f, length * 0.26f, headH), body);         // head
            HudTheme.Fill(new Rect(x0 + length * 0.88f, cy - headH * 0.42f, length * 0.06f, headH * 0.84f), lens); // lens
            // grip lines on the handle
            for (int i = 0; i < 3 && !shadow; i++)
                HudTheme.Fill(new Rect(x0 + length * (0.08f + i * 0.12f), cy - handleH / 2f, Mathf.Max(1f, 1.5f * s), handleH),
                    new Color(0f, 0f, 0f, 0.35f));

            if (lit && !shadow)
            {
                // three short beam rays fanning out from the lens
                Vector2 from = new Vector2(x0 + length * 1.0f, cy);
                for (int i = -1; i <= 1; i++)
                {
                    float rayAngle = i * 22f;
                    Vector2 dir = new Vector2(Mathf.Cos(rayAngle * Mathf.Deg2Rad), Mathf.Sin(rayAngle * Mathf.Deg2Rad));
                    Vector2 mid = from + dir * length * 0.2f;
                    Bar(mid, Mathf.Max(2f, 2.5f * s), length * 0.26f, rayAngle + 90f, new Color(1f, 0.9f, 0.55f, 0.9f));
                }
            }

            GUI.matrix = before;
        }

        /// <summary>A bar centred at `at`, `length` long along `angle` (0 = pointing up, clockwise).</summary>
        private static void Bar(Vector2 at, float width, float length, float angle, Color color)
        {
            Matrix4x4 before = GUI.matrix;
            GUI.matrix = before
                         * Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, angle), Vector3.one)
                         * Matrix4x4.TRS(-at, Quaternion.identity, Vector3.one);
            HudTheme.Fill(new Rect(at.x - width / 2f, at.y - length / 2f, width, length), color);
            GUI.matrix = before;
        }

        private void OnDestroy()
        {
            if (_lensMaterial != null) Destroy(_lensMaterial);
        }

        // ---------------- input ----------------

        [Tooltip("While F also drinks: a press shorter than this (seconds) is the flashlight, longer is the drink.")]
        public float tapTime = 0.25f;
        private float _fDownAt = -1f;

        /// <summary>
        /// Should the flashlight toggle this frame? Normally on pressing F. While F is also the drink key (holding a
        /// drink, or a frat brother making you chug one), only a quick tap toggles it, so holding F to drink doesn't.
        /// </summary>
        private bool ToggleTriggered()
        {
            // holding something you can throw: F throws it (PlayerInteractor), so it doesn't touch the light
            if (FIsThrow) { _fDownAt = -1f; return false; }
            if (!FSharedWithDrink) { _fDownAt = -1f; return FPressed(); }
            if (FPressed()) _fDownAt = Time.time;
            if (_fDownAt >= 0f && FReleased())
            {
                bool tap = Time.time - _fDownAt < tapTime;
                _fDownAt = -1f;
                return tap;
            }
            return false;
        }

        /// <summary>Is F also drinking right now? (a drink selected in the hotbar, or being made to chug one)</summary>
        private bool FSharedWithDrink
        {
            get
            {
                ItemData held = _inventory.SelectedItem;
                if (held != null && held.consumable) return true;
                if (_forcedDrink == null) _forcedDrink = GetComponent<DonkaPhiPisa.NPC.PlayerForcedDrink>();
                return _forcedDrink != null && _forcedDrink.mustDrink;
            }
        }
        private DonkaPhiPisa.NPC.PlayerForcedDrink _forcedDrink;

        /// <summary>Is F the throw key right now? (holding a throwable: the basketball, a TP roll, the Pledge Rope...)</summary>
        private bool FIsThrow
        {
            get
            {
                ItemData held = _inventory != null ? _inventory.SelectedItem : null;
                return held != null && held.throwable && PlayerInteractor.ThrowKey(held) == GameAction.Flashlight;
            }
        }

        private static bool FPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(GameAction.Flashlight);
#else
            return Input.GetKeyDown(KeyCode.F);
#endif
        }

        private static bool FReleased()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Released(GameAction.Flashlight);
#else
            return Input.GetKeyUp(KeyCode.F);
#endif
        }

        /// <summary>HUD hint above the gauge: how to turn it on, or to swap the battery when it's running low.</summary>
        private void DrawHint()
        {
            if (Event.current.type != EventType.Repaint || chargingAt != null) return;
            if (FIsThrow && !isOn) return; // F throws the held item right now, not the light
            float s = HudTheme.Scale;
            float x = Screen.width - (gaugeSize * 0.5f + 24f) * s;   // centred over the gauge
            float y = Screen.height - (gaugeSize + 24f + 26f) * s;   // just above it
            string key = Keybinds.KeyName(GameAction.Flashlight);
            if (FSharedWithDrink) key = "Tap " + key;
            if (!isOn) HudTheme.Prompts(x, y, 26f, TextAnchor.MiddleCenter, key, "Flashlight");
            else if (charge < 0.6f && _inventory.Has(batteryItemId)) // you've got a spare and it's not full: show R
                HudTheme.Prompts(x, y, 26f, TextAnchor.MiddleCenter, Keybinds.KeyName(GameAction.Reload), "New battery");
        }

        private static bool BatteryPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keybinds.Pressed(GameAction.Reload);
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }
    }
}
