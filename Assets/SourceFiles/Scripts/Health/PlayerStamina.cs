using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using StarterAssets;
using UnityEngine;

namespace DonkaPhiPisa.Health
{
    /// <summary>
    /// Stamina for sprinting. Sprinting (Shift while moving) drains it; it refills after a short rest.
    /// Run it dry and you're WINDED: no sprinting until it's back to `recoverAt`, so you can't just tap Shift.
    /// The bar sits right on top of the hotbar, the same width, and only shows while you're sprinting or winded.
    /// FirstPersonController asks CanSprint.
    ///
    /// Only matters on your own computer (it just limits how fast you can move), so nothing here is networked.
    /// Lives on the "Robot" object next to FirstPersonController.
    /// </summary>
    [RequireComponent(typeof(FirstPersonController))]
    [AddComponentMenu("Donka Phi Pisa/Player Stamina")]
    public class PlayerStamina : MonoBehaviour
    {
        [Tooltip("Seconds of sprinting from full.")]
        [Min(0.5f)] public float sprintSeconds = 8f;

        [Tooltip("Seconds to refill from empty, once it starts refilling.")]
        [Min(0.5f)] public float refillSeconds = 7f;

        [Tooltip("Seconds after you stop sprinting before it starts refilling (0 = straight away).")]
        public float refillDelay = 0f;

        [Tooltip("After running dry, sprinting comes back once stamina is this full (0..1).")]
        [Range(0f, 1f)] public float recoverAt = 0.35f;

        [Tooltip("Seconds the bar stays up once it's full again, before it fades out.")]
        public float hideAfter = 0.6f;

        [Tooltip("Optional: heavy breathing when you run out. Only you hear it.")]
        public AudioClip windedSound;

        /// <summary>0..1.</summary>
        public float Stamina { get; private set; } = 1f;

        /// <summary>Ran dry and hasn't recovered enough to sprint yet.</summary>
        public bool Winded { get; private set; }

        public bool CanSprint => !Winded && Stamina > 0f;

        /// <summary>Something else using stamina right now, compared with sprinting (1 = as fast). E.g. climbing a rope. 0 = nothing.</summary>
        [HideInInspector] public float ExtraDrain;

        /// <summary>An energy drink: full stamina that doesn't drain for <paramref name="seconds"/>.</summary>
        public void Boost(float seconds)
        {
            Stamina = 1f;
            Winded = false;
            _boostUntil = Mathf.Max(_boostUntil, Time.time + seconds);
        }

        /// <summary>Still buzzing from an energy drink.</summary>
        public bool Boosted => Time.time < _boostUntil;
        private float _boostUntil = -100f;

        /// <summary>Uses up a chunk of stamina at once (0..1), e.g. slamming into a wall on a rope.</summary>
        public void Spend(float amount)
        {
            Stamina = Mathf.Max(0f, Stamina - amount);
            _lastSprintTime = Time.time;
            if (Stamina <= 0f) Winded = true;
        }

        private FirstPersonController _controller;
        private InventoryHUD _hud;
        private float _lastSprintTime = -100f;
        private float _lastNotFullTime = -100f;
        private float _barAlpha;

        private void Awake()
        {
            _controller = GetComponent<FirstPersonController>();
            _hud = GetComponent<InventoryHUD>();
        }

        private void Update()
        {
            if (!_controller.isLocalPlayer) return;
            float dt = Time.deltaTime;

            bool sprinting = _controller.enabled && _controller.IsSprinting; // not while dead (the controller is switched off)
            if ((sprinting || ExtraDrain > 0f) && Boosted)
            {
                Stamina = 1f; // an energy drink: sprint all you like for now
                _lastSprintTime = Time.time;
            }
            else if (sprinting || ExtraDrain > 0f)
            {
                Stamina = Mathf.Max(0f, Stamina - dt / sprintSeconds * (sprinting ? Mathf.Max(1f, ExtraDrain) : ExtraDrain));
                _lastSprintTime = Time.time;
                if (Stamina <= 0f && !Winded)
                {
                    Winded = true;
                    if (windedSound != null) AudioSource.PlayClipAtPoint(windedSound, transform.position, 0.8f);
                }
            }
            else if (Time.time - _lastSprintTime >= refillDelay)
            {
                Stamina = Mathf.Min(1f, Stamina + dt / refillSeconds);
            }

            if (Winded && Stamina >= recoverAt) Winded = false;

            // up while you're running and while it refills; it only fades out once it's full again
            // (a short moment after it fills, so you see it top off)
            if (Stamina < 1f) _lastNotFullTime = Time.time;
            bool show = Winded || Time.time - _lastSprintTime < hideAfter || Time.time - _lastNotFullTime < hideAfter;
            _barAlpha = Mathf.MoveTowards(_barAlpha, show ? 1f : 0f, dt / (show ? 0.15f : 0.4f));
        }

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!_controller.isLocalPlayer || _barAlpha <= 0f || PauseMenu.IsOpen) return;
            if (_hud != null && _hud.Hidden) return; // dead: the hotbar's gone, so is this

            // right on top of the hotbar, exactly as wide as it
            float s = HudTheme.Scale;
            Rect hotbar = _hud != null ? _hud.HotbarRect : new Rect(Screen.width / 2f - 160f * s, Screen.height - 92f * s, 320f * s, 72f * s);
            float h = 9f * s;
            Rect bar = new Rect(hotbar.x, hotbar.y - h - 18f * s, hotbar.width, h);

            Color color = Winded ? HudTheme.Red : Stamina < 0.3f ? HudTheme.Yellow : HudTheme.Green;
            if (Winded) color.a = 0.7f + 0.3f * Mathf.Sin(Time.time * 8f); // throbs while you catch your breath

            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _barAlpha);
            HudTheme.Bar(bar, Stamina, color);
            if (Winded)
                HudTheme.Text(new Rect(bar.xMax + 10f * s, bar.y - 7f * s, 120f * s, 22f * s), "WINDED",
                    HudTheme.Heading(15f, TextAnchor.MiddleLeft), HudTheme.Red);
            GUI.color = old;
        }
    }
}
