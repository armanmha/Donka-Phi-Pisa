using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// On a settings row's label: hovering the label selects the row's control (slider, ON/OFF, key box), so the
    /// whole row reacts to the mouse, not just the control itself.
    /// </summary>
    public class TitleMenuRowHover : MonoBehaviour, IPointerEnterHandler
    {
        public Selectable target;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (TitleMenuItem.MouseMoved() && target != null && target.IsInteractable() && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(target.gameObject);
        }
    }
}
