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

        // how friends get back in (issue #267), in the menu's own lettering at the bottom of the first screen
        private TMP_Text _joinLine;
        private const float JoinX = 164f, JoinY = 955f; // where Back sits on the other screens (mockup pixels, top-left)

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
            EnsureJoinLine();
            UpdateJoinLine();
        }

        private void Update() => UpdateJoinLine();

        /// <summary>
        /// Makes the "Your address: ..." line once, in the same typewriter lettering and colour as the settings screens'
        /// text (copied from the Leave Game popup's detail line), at the bottom left where Back sits on the other screens.
        /// </summary>
        private void EnsureJoinLine()
        {
            if (_joinLine != null || leaveDetail == null) return;
            var go = new GameObject("Join Line", typeof(RectTransform));
            go.layer = gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(JoinX, -JoinY);
            rt.sizeDelta = new Vector2(1500f, 60f);
            _joinLine = go.AddComponent<TextMeshProUGUI>();
            _joinLine.font = leaveDetail.font;
            _joinLine.fontSize = 28f;
            _joinLine.color = new Color(0.93f, 0.89f, 0.78f, 0.65f); // the menu's dimmed bone, like its unselected items
            _joinLine.alignment = TextAlignmentOptions.Left;
            _joinLine.textWrappingMode = TextWrappingModes.NoWrap;
            _joinLine.raycastTarget = false;
        }

        /// <summary>Shown on the pause screen itself (not over Settings, whose Back sits there), when there's a way back in.</summary>
        private void UpdateJoinLine()
        {
            if (_joinLine == null) return;
            string line = DonkaPhiPisa.Networking.RejoinInfo.Line();
            bool show = !string.IsNullOrEmpty(line) && menu != null && menu.AtRoot;
            _joinLine.gameObject.SetActive(show);
            if (show) _joinLine.text = line.Replace("Open Lobbies", "Browse Lobbies");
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
