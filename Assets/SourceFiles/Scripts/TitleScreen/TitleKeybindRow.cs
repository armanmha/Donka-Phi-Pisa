using System;
using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// One rebindable key on the title screen's Key Bindings list. Enter or a click, then press the new key
    /// (Esc cancels; 1-9 stay on the hotbar). Taking a key another action uses swaps them, as in the in-game Settings.
    /// While it listens, menu navigation is paused so arrow keys can be bound too.
    /// </summary>
    public class TitleKeybindRow : Selectable, ISubmitHandler, IPointerClickHandler
    {
        public GameAction action;
        public TMP_Text keyText;

        private static TitleKeybindRow _listening;
        private static int _stoppedFrame = -1;
        private static event Action KeysChanged;
        private int _startedFrame;

        /// <summary>True while a row waits for a key, and on the frame it stops (so that Esc doesn't also go Back).</summary>
        public static bool BusyThisFrame => _listening != null || _stoppedFrame == Time.frameCount;

        /// <summary>Re-reads every visible row (after Reset Keys).</summary>
        public static void RefreshAll() => KeysChanged?.Invoke();

        protected override void OnEnable()
        {
            base.OnEnable();
            KeysChanged += Show;
            Show();
        }

        protected override void OnDisable()
        {
            KeysChanged -= Show;
            if (_listening == this) Stop();
            base.OnDisable();
        }

        public void OnSubmit(BaseEventData eventData) => Toggle();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Toggle();
        }

        /// <summary>Starts listening for a new key (stopping any other row that was), or stops if this row already was.</summary>
        private void Toggle()
        {
            if (!IsInteractable()) return;
            if (_listening == this) { Stop(); return; }
            if (_listening != null) _listening.Stop();
            _listening = this;
            _startedFrame = Time.frameCount; // the Enter that started it mustn't become the new key
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = false;
            if (keyText != null) keyText.text = "Press a key...";
        }

        private void Stop()
        {
            if (_listening == this) _listening = null;
            _stoppedFrame = Time.frameCount;
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;
            Show();
        }

        /// <summary>While this row listens: Esc cancels, any other key (but 1-9) becomes the action's new key and is saved.</summary>
        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (_listening != this || Time.frameCount == _startedFrame) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame) { Stop(); return; }
            foreach (KeyControl key in keyboard.allKeys)
            {
                if (key == null || !key.wasPressedThisFrame) continue;
                if (key.keyCode >= Key.Digit1 && key.keyCode <= Key.Digit9) continue; // the hotbar
                Keybinds.Set(action, key.keyCode);
                GameSettings.ApplyKeybinds();
                Stop();
                RefreshAll(); // a swap changes another row too
                return;
            }
#endif
        }

        private void Show()
        {
            if (keyText != null && _listening != this) keyText.text = Keybinds.KeyName(action);
        }
    }
}
