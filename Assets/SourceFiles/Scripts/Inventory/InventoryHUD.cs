using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// The local player's interaction HUD: crosshair, "[E] Pick up ..." prompt, the wooden hotbar at the bottom,
    /// the held item's name, and short messages like "Inventory full". Styled by HudTheme.
    /// Uses OnGUI so it needs no Canvas setup.
    /// </summary>
    [RequireComponent(typeof(PlayerInventory), typeof(PlayerInteractor))]
    public class InventoryHUD : MonoBehaviour
    {
        [Tooltip("Slot size in pixels at 1080p (scales with the screen).")]
        public float slotSize = 72f;
        public float slotSpacing = 8f;
        public float messageDuration = 2f;

        /// <summary>Screen y of the top of the hotbar, so other HUDs can sit just above it.</summary>
        public float HotbarTop => Screen.height - (slotSize + BottomMargin) * HudTheme.Scale;

        /// <summary>Screen y just above the held item's name, for other HUDs' hints.</summary>
        public float AboveHeldName => HotbarTop - 64f * HudTheme.Scale;

        /// <summary>The whole hotbar row on screen (for the stamina bar that sits on top of it).</summary>
        public Rect HotbarRect
        {
            get
            {
                float s = HudTheme.Scale;
                int n = _inventory != null ? Mathf.Max(1, _inventory.slots.Count) : 4;
                float width = n * slotSize * s + (n - 1) * slotSpacing * s;
                return new Rect((Screen.width - width) / 2f, HotbarTop, width, slotSize * s);
            }
        }

        private const float BottomMargin = 20f;

        private PlayerInventory _inventory;
        private PlayerInteractor _interactor;
        private DonkaPhiPisa.Health.PlayerHealth _health;

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _interactor = GetComponent<PlayerInteractor>();
            _health = GetComponentInParent<DonkaPhiPisa.Health.PlayerHealth>();
        }

        private InteractHud _hud;
        private bool _hudTried;

        /// <summary>
        /// Your own player, every frame: the E prompt and details card in the menus' style (InteractHud), hidden while
        /// paused or dead. Without the menu fonts they're drawn the old way in OnGUI instead.
        /// </summary>
        private void LateUpdate()
        {
            if (_interactor == null || !_interactor.isLocalPlayer) return;
            if (!_hudTried) { _hudTried = true; _hud = InteractHud.Create(); }
            if (_hud == null) return;
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen || SettingsMenu.IsOpen || Hidden) { _hud.HideAll(); return; }

            _hud.SetPrompt(Keybinds.KeyName(GameAction.Interact), _interactor.CurrentPrompt);
            if (_interactor.CurrentTarget is IHasDetails described
                && described.GetDetails(_interactor, out string title, out (string text, DetailKind kind)[] lines))
                _hud.SetDetails(title, lines);
            else
                _hud.SetDetails(null, null);
        }

        private void OnDestroy()
        {
            if (_hud != null) Destroy(_hud.gameObject);
        }

        /// <summary>True while this player is dead (the hotbar and its hints are hidden then, issue #260).</summary>
        public bool Hidden => _health != null && _health.isDead;

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (_interactor == null || !_interactor.isLocalPlayer) return;
            if (Hidden) return; // dead: no hotbar, crosshair or prompts while you spectate

            DrawCrosshair();
            if (_hud == null) // the menus'-style prompt and card (InteractHud) show these otherwise
            {
                DrawPrompt();
                DrawDetails();
            }
            DrawHotbar();
            DrawMessage();
        }

        /// <summary>A small dot in the middle of the screen, bigger and brighter while you're looking at something you can use.</summary>
        private void DrawCrosshair()
        {
            float s = HudTheme.Scale;
            bool target = _interactor.CurrentTarget != null;
            float size = (target ? 7f : 4f) * s;
            Rect dot = new Rect(Screen.width / 2f - size / 2f, Screen.height / 2f - size / 2f, size, size);
            HudTheme.Fill(new Rect(dot.x + s, dot.y + s, dot.width, dot.height), HudTheme.Outline);
            HudTheme.Fill(dot, target ? HudTheme.White : HudTheme.WhiteDim);
        }

        private void DrawPrompt()
        {
            if (string.IsNullOrEmpty(_interactor.CurrentPrompt)) return;
            HudTheme.Prompts(Screen.width / 2f, Screen.height / 2f + 26f * HudTheme.Scale, 30f, TextAnchor.MiddleCenter,
                Keybinds.KeyName(GameAction.Interact), _interactor.CurrentPrompt);
        }

        /// <summary>
        /// A small card to the right of the crosshair for things that say more than their prompt (IHasDetails, e.g. the
        /// van shop's goods): the name, then what it does, how to use it and what it costs.
        /// </summary>
        private void DrawDetails()
        {
            if (!(_interactor.CurrentTarget is IHasDetails described)) return;
            if (!described.GetDetails(_interactor, out string title, out (string text, DetailKind kind)[] lines)) return;

            float s = HudTheme.Scale;
            GUIStyle head = HudTheme.Heading(22f, TextAnchor.MiddleLeft);
            GUIStyle body = HudTheme.Body(18f, TextAnchor.MiddleLeft);
            float pad = 16f * s, headH = 32f * s, lineH = 26f * s;
            float w = HudTheme.Width(title, head);
            foreach (var line in lines) w = Mathf.Max(w, HudTheme.Width(line.text, body));
            w = Mathf.Min(w + pad * 2f, Screen.width * 0.45f);
            float h = pad * 2f + headH + lines.Length * lineH + 4f * s;

            // right of the crosshair, nudged up so the E prompt below it stays clear
            Rect r = new Rect(Screen.width / 2f + 70f * s, Screen.height / 2f - h * 0.6f, w, h);
            HudTheme.Panel(r);
            float y = r.y + pad;
            HudTheme.Text(new Rect(r.x + pad, y, w - pad * 2f, headH), title.ToUpperInvariant(), head, HudTheme.White);
            y += headH + 4f * s;
            foreach (var line in lines)
            {
                Color color = line.kind == DetailKind.Price ? HudTheme.Yellow
                    : line.kind == DetailKind.Warning ? HudTheme.Red
                    : line.kind == DetailKind.Hint ? HudTheme.Green
                    : HudTheme.White;
                HudTheme.Text(new Rect(r.x + pad, y, w - pad * 2f, lineH), line.text, body, color);
                y += lineH;
            }
        }

        /// <summary>The hotbar slots (number, icon or name, stack count; the selected one raised) and the held item's name above.</summary>
        private void DrawHotbar()
        {
            int n = _inventory.slots.Count;
            if (n == 0) return;

            float s = HudTheme.Scale;
            float size = slotSize * s, gap = slotSpacing * s;
            float total = n * size + (n - 1) * gap;
            float x0 = (Screen.width - total) / 2f;
            float y = HotbarTop;

            for (int i = 0; i < n; i++)
            {
                Rect r = new Rect(x0 + i * (size + gap), y, size, size);
                bool selected = i == _inventory.selectedSlot;
                HudTheme.Slot(r, selected);

                // the slot's number, like it's burned into the wood
                if (selected) r.y -= 4f * s; // matches the raised selected box
                HudTheme.Text(new Rect(r.x + 9f * s, r.y + 7f * s, 20f * s, 18f * s), (i + 1).ToString(),
                    HudTheme.Heading(14f, TextAnchor.UpperLeft), selected ? HudTheme.Green : HudTheme.WhiteDim);

                InventorySlot slot = _inventory.slots[i];
                if (slot.IsEmpty) continue;

                ItemData item = slot.Item;
                if (item != null && item.icon != null)
                    GUI.DrawTexture(HudTheme.Inset(r, 10f * s), item.icon.texture, ScaleMode.ScaleToFit);
                else
                {
                    GUIStyle nameStyle = HudTheme.Body(14f);
                    nameStyle.wordWrap = true;
                    HudTheme.Text(HudTheme.Inset(r, 8f * s), item != null ? item.displayName : slot.itemId, nameStyle, HudTheme.White);
                    nameStyle.wordWrap = false;
                }

                if (slot.count > 1)
                    HudTheme.Text(new Rect(r.x, r.yMax - 24f * s, r.width - 7f * s, 22f * s), $"x{slot.count}",
                        HudTheme.Heading(17f, TextAnchor.LowerRight), HudTheme.White);
            }

            // name of the held item above the hotbar (the keys are on the controls board, top-right)
            ItemData held = _inventory.SelectedItem;
            if (held != null)
                HudTheme.Text(new Rect(0, y - 58f * s, Screen.width, 30f * s), held.displayName.ToUpperInvariant(), HudTheme.Heading(24f), HudTheme.White);
        }

        /// <summary>The latest short message (e.g. "Inventory full") under the crosshair for a couple of seconds, fading out.</summary>
        private void DrawMessage()
        {
            if (string.IsNullOrEmpty(_inventory.Message)) return;
            float age = Time.time - _inventory.MessageTime;
            if (age > messageDuration) return;

            float s = HudTheme.Scale;
            GUIStyle style = HudTheme.Body(19f);
            float w = HudTheme.Width(_inventory.Message, style) + 40f * s, h = 38f * s;
            Rect r = new Rect((Screen.width - w) / 2f, Screen.height / 2f + 68f * s, w, h);

            // fade out over the last half second
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((messageDuration - age) / 0.5f));
            HudTheme.Panel(r);
            HudTheme.Text(r, _inventory.Message, style, HudTheme.Yellow);
            GUI.color = old;
        }
    }
}
