using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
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
    /// F still drinks/eats when a consumable is selected in the hotbar (PlayerConsumer), so it doesn't toggle then.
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
        public float intensity = 6f;
        public float range = 25f;
        [Range(10f, 120f)] public float spotAngle = 55f;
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

        private GUIStyle _style;
        private Texture2D _white;

        /// <summary>Can the light be on right now? Always for the built-in tool, otherwise only while holding the item.</summary>
        public bool CanUse
        {
            get
            {
                if (builtInTool) return true;
                ItemData held = _inventory != null ? _inventory.SelectedItem : null;
                return held != null && held.itemId == flashlightItemId;
            }
        }

        /// <summary>Does this player own a flashlight at all? (used by RechargeStation)</summary>
        public bool HasFlashlight => builtInTool || (_inventory != null && _inventory.Has(flashlightItemId));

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

        public override void OnStartServer() => ServerFlashlights.Add(this);

        public override void OnStopServer() => ServerFlashlights.Remove(this);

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
            _light.innerSpotAngle = spotAngle * 0.45f;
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

        [Command]
        private void CmdToggle()
        {
            if (!CanUse || IsDead) return;
            if (chargingAt != null)
            {
                _inventory.TargetShowMessage("Your flashlight is on the charger. [E] Take it back");
                return;
            }
            if (!isOn && charge <= 0f)
            {
                _inventory.TargetShowMessage("Battery's dead. [R] Swap in a battery or find a charging station");
                return;
            }
            isOn = !isOn;
        }

        [Command]
        private void CmdSwapBattery()
        {
            if (!HasFlashlight || IsDead) return;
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

        private void Update()
        {
            if (isServer) ServerUpdate();
            if (!isLocalPlayer) return;

            if (CanUse && TogglePressed())
            {
                // a dead battery just clicks (the server will refuse to turn it on)
                if (!isOn && charge <= 0f) Play(deadClickSound != null ? deadClickSound : clickOffSound != null ? clickOffSound : clickSound);
                CmdToggle();
            }
            if (CanUse && BatteryPressed()) CmdSwapBattery();

            // let other players know where we're aiming, ~10 times a second when it changes
            float pitch = OwnerPitch();
            if (Time.time >= _nextPitchSend && Mathf.Abs(pitch - _lastSentPitch) > 0.5f)
            {
                _nextPitchSend = Time.time + 0.1f;
                _lastSentPitch = pitch;
                CmdSetPitch(pitch);
            }
        }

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
            _raise = Mathf.MoveTowards(_raise, isOn ? 1f : 0f, Time.deltaTime / raiseTime);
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

        // ---------------- HUD (placeholder, matches InventoryHUD) ----------------

        private void OnGUI()
        {
            if (!isLocalPlayer || !CanUse || IsDead) return;
            EnsureStyles();

            // bottom-right corner, mirroring the health paddle in the bottom-left
            float scale = Screen.height / 1080f;
            float w = 200f * scale, margin = 20f * scale;
            float x = Screen.width - w - margin;
            float barY = Screen.height - margin - 10f * scale;

            Rect bar = new Rect(x, barY, w, 10f * scale);
            DrawRect(bar, new Color(0f, 0f, 0f, 0.6f));
            Color fill = charge < flickerBelow ? new Color(0.9f, 0.25f, 0.2f)
                : charge < dimBelow ? new Color(0.95f, 0.75f, 0.25f)
                : new Color(0.95f, 0.95f, 0.85f);
            DrawRect(new Rect(bar.x, bar.y, bar.width * charge, bar.height), fill);

            _style.fontSize = Mathf.RoundToInt(16f * scale);
            string title = chargingAt != null ? "On the charger" : $"Flashlight {(isOn ? "ON" : "OFF")}";
            GUI.Label(new Rect(x, barY - 50f * scale, w, 24f * scale), $"{title}   {Mathf.RoundToInt(charge * 100f)}%", _style);

            int batteries = _inventory.CountOf(batteryItemId);
            GUI.Label(new Rect(x, barY - 28f * scale, w, 24f * scale), $"[F] Light    [R] Battery x{batteries}", _style);
        }

        private void EnsureStyles()
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            if (_style != null) return;
            _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontSize = 16 };
            _style.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        }

        private void DrawRect(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        private void OnDestroy()
        {
            if (_white != null) Destroy(_white);
            if (_lensMaterial != null) Destroy(_lensMaterial);
        }

        // ---------------- input ----------------

        private bool TogglePressed()
        {
            // F belongs to PlayerConsumer while a consumable is selected (hold F to drink)
            ItemData held = _inventory.SelectedItem;
            if (held != null && held.consumable) return false;

#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.F);
#endif
        }

        private static bool BatteryPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }
    }
}
