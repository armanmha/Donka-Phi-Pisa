using System.Collections;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    public class LobbyNotificationHUD : MonoBehaviour
    {
        [SerializeField] private float displaySeconds = 3f;

        private string notificationMessage = "";
        private bool showNotification = false;
        private Coroutine hideRoutine;

        public void ShowNotification(string message)
        {
            notificationMessage = message;
            showNotification = true;

            // Restart the timer so back-to-back joins don't hide each other early
            if (hideRoutine != null)
                StopCoroutine(hideRoutine);
            hideRoutine = StartCoroutine(HideAfterDelay());
        }

        private IEnumerator HideAfterDelay()
        {
            yield return new WaitForSeconds(displaySeconds);
            showNotification = false;
            hideRoutine = null;
        }

        private void OnGUI()
        {
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!showNotification)
                return;

            GUI.Box(new Rect(20, 20, 300, 50), notificationMessage);
        }
    }
}
