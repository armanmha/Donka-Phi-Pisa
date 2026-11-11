using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The selected look for one title menu item (button or text field): dim bone-white normally, bright white with
    /// a slowly blinking red ▶ when selected. Hovering with the mouse selects it, so keyboard, gamepad and mouse
    /// share one selection.
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class TitleMenuItem : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        public TMP_Text label;
        public Graphic arrow;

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
            if (EventSystem.current != null && GetComponent<Selectable>().IsInteractable())
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        private void Refresh(bool selected)
        {
            _selected = selected;
            if (label != null) label.color = selected ? selectedColor : normalColor;
            if (arrow != null) arrow.enabled = selected;
        }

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
