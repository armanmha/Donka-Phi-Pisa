using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// A list taller than its window (the Key Bindings): slides the content so the selected row stays in view,
    /// and scrolls with the mouse wheel. Put it on the window (with a RectMask2D); content is its child.
    /// </summary>
    public class TitleScrollFollow : MonoBehaviour
    {
        public RectTransform content;

        [Tooltip("How close (pixels) the selected row may get to the window's top or bottom edge.")]
        public float margin = 40f;

        [Tooltip("How quickly it glides to the new position.")]
        public float speed = 14f;

        public float wheelStep = 60f;

        private RectTransform _window;
        private float _targetY;

        private void Awake() => _window = (RectTransform)transform;

        private void OnEnable()
        {
            _targetY = 0f;
            if (content != null) content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f);
        }

        private void Update()
        {
            if (content == null) return;
            float maxY = Mathf.Max(0f, content.rect.height - _window.rect.height);

            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.transform.IsChildOf(content))
            {
                // where the selected row sits in the window, if the content were already at its target
                float y = _window.InverseTransformPoint(selected.transform.position).y + (_targetY - content.anchoredPosition.y);
                float top = _window.rect.yMax - margin, bottom = _window.rect.yMin + margin;
                if (y > top) _targetY -= y - top;
                else if (y < bottom) _targetY += bottom - y;
            }

#if ENABLE_INPUT_SYSTEM
            float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f; // one notch = 120
#else
            float wheel = Input.mouseScrollDelta.y;
#endif
            if (Mathf.Abs(wheel) > 0.01f) _targetY -= wheel * wheelStep;

            _targetY = Mathf.Clamp(_targetY, 0f, maxY);
            float current = content.anchoredPosition.y;
            float next = Mathf.Lerp(current, _targetY, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, next);
        }
    }
}
