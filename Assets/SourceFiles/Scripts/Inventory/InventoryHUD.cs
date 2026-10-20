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
        public float slotSize = 60f;
        public float slotSpacing = 8f;
        public float messageDuration = 2f;

        /// <summary>Screen y of the top of the hotbar, so other HUDs can sit just above it.</summary>
        public float HotbarTop => Screen.height - (slotSize + BottomMargin) * HudTheme.Scale;

        /// <summary>Screen y just above the held item's name, for other HUDs' hints.</summary>
        public float AboveHeldName => HotbarTop - 46f * HudTheme.Scale;

        private const float BottomMargin = 20f;

        private PlayerInventory _inventory;
        private PlayerInteractor _interactor;

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
            _interactor = GetComponent<PlayerInteractor>();
        }

        private void OnGUI()
        {
            if (_interactor == null || !_interactor.isLocalPlayer) return;

            DrawCrosshair();
            DrawPrompt();
            DrawHotbar();
            DrawMessage();
        }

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
                "E", _interactor.CurrentPrompt);
        }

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

                // slot number
                HudTheme.Text(new Rect(r.x + 6f * s, r.y + 3f * s, 20f * s, 18f * s), (i + 1).ToString(),
                    HudTheme.Body(13f, TextAnchor.UpperLeft), selected ? HudTheme.Green : HudTheme.WhiteDim);

                InventorySlot slot = _inventory.slots[i];
                if (slot.IsEmpty) continue;

                ItemData item = slot.Item;
                if (item != null && item.icon != null)
                    GUI.DrawTexture(HudTheme.Inset(r, 10f * s), item.icon.texture, ScaleMode.ScaleToFit);
                else
                {
                    GUIStyle nameStyle = HudTheme.Body(13f);
                    nameStyle.wordWrap = true;
                    HudTheme.Text(HudTheme.Inset(r, 4f * s), item != null ? item.displayName : slot.itemId, nameStyle, HudTheme.White);
                    nameStyle.wordWrap = false;
                }

                if (slot.count > 1)
                    HudTheme.Text(new Rect(r.x, r.yMax - 24f * s, r.width - 7f * s, 22f * s), $"x{slot.count}",
                        HudTheme.Heading(17f, TextAnchor.LowerRight), HudTheme.White);
            }

            // name of the held item above the hotbar, with the drop key
            ItemData held = _inventory.SelectedItem;
            if (held != null)
            {
                float rowY = y - 36f * s;
                if (held.worldPrefab != null)
                {
                    GUIStyle nameStyle = HudTheme.Heading(22f, TextAnchor.MiddleRight);
                    float nameWidth = HudTheme.Width(held.displayName, nameStyle);
                    float dropWidth = 110f * s;
                    float left = Screen.width / 2f - (nameWidth + 18f * s + dropWidth) / 2f;
                    HudTheme.Text(new Rect(left, rowY, nameWidth, 28f * s), held.displayName, nameStyle, HudTheme.White);
                    HudTheme.Prompts(left + nameWidth + 18f * s, rowY + 2f * s, 24f, TextAnchor.MiddleLeft, "G", "Drop");
                }
                else
                {
                    HudTheme.Text(new Rect(0, rowY, Screen.width, 28f * s), held.displayName, HudTheme.Heading(22f), HudTheme.White);
                }
            }
        }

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
