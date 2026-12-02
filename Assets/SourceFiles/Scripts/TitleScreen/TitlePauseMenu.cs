using DonkaPhiPisa.UI;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The in-game pause menu in the title screen's style: Resume, Settings (the same screens as the title),
    /// Leave Game / End Game and Quit, over the darkened game. PauseMenu shows and hides it, and still does the
    /// pausing itself (freeing the cursor, stopping your character).
    /// Built by Tools > Donka Phi Pisa > Title Screen > Build Pause Menu into Resources/UI/Pause Menu.
    /// </summary>
    public class TitlePauseMenu : MonoBehaviour, IPauseMenuSkin
    {
        public TitleMenu menu;

        [Header("Leave Game / End Game (the host leaving ends it for everyone)")]
        public TMP_Text leaveLabel;
        public TMP_Text leaveQuestion;
        public TMP_Text leaveDetail;

        public bool ConsumesEsc =>
            (menu != null && (!menu.AtRoot || menu.BackFrame == Time.frameCount)) || TitleKeybindRow.BusyThisFrame;

        /// <summary>Called by PauseMenu on Esc: words Leave as End Game for the host, then opens on the first screen.</summary>
        public void Show()
        {
            EnsureEventSystem();

            bool host = NetworkServer.active;
            if (leaveLabel != null) leaveLabel.text = host ? "End Game" : "Leave Game";
            if (leaveQuestion != null) leaveQuestion.text = host ? "End the game?" : "Leave the game?";
            if (leaveDetail != null)
                leaveDetail.text = host ? "You're hosting, so this ends it for everyone and sends them back to the title screen."
                    : "You'll go back to the title screen. Everyone else keeps playing.";

            gameObject.SetActive(true);
            if (menu != null) menu.ResetToFirst();
        }

        public void Hide()
        {
            GameSettings.Save();
            gameObject.SetActive(false);
        }

        /// <summary>The game scenes have no EventSystem (the menu needs one for the keyboard and mouse).</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem)); // in the game scene, so it goes with it
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
