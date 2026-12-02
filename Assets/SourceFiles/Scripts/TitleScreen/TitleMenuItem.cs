using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The selected look for one title menu item (button or text field): dim bone-white normally, bright white with
    /// a slowly blinking red ▶ when selected. Hovering with the mouse selects it, so keyboard, gamepad and mouse
    /// share one selection.
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class TitleMenuItem : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler,
        ISubmitHandler, IPointerClickHandler
    {
        public TMP_Text label;
        public Graphic arrow;

        [Tooltip("A Back button: pressing it plays the back sound instead of the select sound.")]
        public bool isBack;

        [Tooltip("No press sound (sliders: Enter does nothing on them).")]
        public bool silentPress;

        public Color normalColor = new Color(0.93f, 0.89f, 0.78f, 0.65f);
        public Color selectedColor = Color.white;

        [Tooltip("Blinks per second of the ▶ while selected (0 = steady).")]
        public float arrowBlinkSpeed = 1f;

        private bool _selected;

        private void OnEnable()
        {
            Refresh(EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject);
        }

        public void OnSelect(BaseEventData eventData) => Refresh(true);
        public void OnDeselect(BaseEventData eventData) => Refresh(false);

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (MouseMoved() && EventSystem.current != null && GetComponent<Selectable>().IsInteractable())
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        /// <summary>
        /// Whether the mouse moved this frame. Hover only selects when it did: when a screen reappears under a
        /// resting pointer, Unity reports a "hover" too, which would steal the remembered selection on Back.
        /// </summary>
        public static bool MouseMoved()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f;
#else
            return Input.GetAxisRaw("Mouse X") != 0f || Input.GetAxisRaw("Mouse Y") != 0f;
#endif
        }

        public void OnSubmit(BaseEventData eventData) => PlayPressSound();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) PlayPressSound();
        }

        /// <summary>Clicked or submitted: marks the menu as used and plays the press (or back) sound, unless this item is silent.</summary>
        private void PlayPressSound()
        {
            if (!GetComponent<Selectable>().IsInteractable()) return;
            TitleMenu.NotifyUsed(); // pressing an item counts as using the menu (just moving onto it doesn't)
            if (silentPress) return;
            TitleMenu menu = GetComponentInParent<TitleMenu>();
            if (menu == null) return;
            if (isBack) menu.PlayBack();
            else menu.PlaySelect();
        }

        private void Refresh(bool selected)
        {
            _selected = selected;
            if (label != null) label.color = selected ? selectedColor : normalColor;
            if (arrow != null) arrow.enabled = selected;
        }

        /// <summary>While selected, pulses the ▶ arrow's opacity (unscaled time, so it keeps going while paused).</summary>
        private void Update()
        {
            if (!_selected || arrow == null || arrowBlinkSpeed <= 0f) return;
            // a soft VCR-style pulse rather than a hard on/off blink
            float wave = (Mathf.Sin(Time.unscaledTime * arrowBlinkSpeed * Mathf.PI * 2f) + 1f) * 0.5f;
            Color c = arrow.color;
            c.a = Mathf.Lerp(0.45f, 1f, wave);
            arrow.color = c;
        }
    }
}
