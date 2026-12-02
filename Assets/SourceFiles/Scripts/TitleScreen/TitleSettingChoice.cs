using DonkaPhiPisa.UI;
using DonkaPhiPisa.Voice;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    public enum TitleChoiceSetting { InvertY, Fullscreen, PushToTalk, Microphone, ReduceFlashing, Colorblind, ShowStats }

    /// <summary>
    /// A title screen setting you flip or cycle: ON / OFF (current one bright and underlined in red) for the yes/no
    /// settings, or "&lt; Automatic &gt;" for the ones with a list (microphone, colorblind mode). Left / right change
    /// it; Enter or a click steps forward.
    /// </summary>
    public class TitleSettingChoice : Selectable, ISubmitHandler, IPointerClickHandler
    {
        public TitleChoiceSetting setting;

        [Header("ON / OFF")]
        public TMP_Text onText;
        public TMP_Text offText;
        public Graphic underline;

        [Header("< value > (microphone, colorblind mode)")]
        public TMP_Text valueText;

        [Tooltip("Opacity of the choice that isn't set.")]
        [Range(0f, 1f)] public float unsetOpacity = 0.4f;

        protected override void OnEnable()
        {
            base.OnEnable();
            Show();
        }

        /// <summary>Left / right changes the value (with the move sound); up / down moves through the menu as usual.</summary>
        public override void OnMove(AxisEventData eventData)
        {
            if (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right)
            {
                Step(eventData.moveDir == MoveDirection.Right ? 1 : -1);
                TitleMenu menu = GetComponentInParent<TitleMenu>();
                if (menu != null) menu.PlayMove();
                return;
            }
            base.OnMove(eventData);
        }

        public void OnSubmit(BaseEventData eventData) => Step(1);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Step(1);
        }

        /// <summary>
        /// Moves the setting one step (+1 / -1): cycles the colorblind modes or the microphones (Automatic first),
        /// or flips an ON / OFF setting. Applies it straight away.
        /// </summary>
        private void Step(int direction)
        {
            if (!IsInteractable()) return;
            if (setting == TitleChoiceSetting.Colorblind)
            {
                int count = System.Enum.GetValues(typeof(ColorblindMode)).Length;
                GameSettings.Colorblind = (ColorblindMode)(((int)GameSettings.Colorblind + direction + count) % count);
                GameSettings.Apply();
            }
            else if (setting == TitleChoiceSetting.Microphone)
            {
                string[] devices = Microphone.devices;
                if (devices.Length == 0) return;
                string chosen = PlayerVoice.ChosenMicrophone;
                int index = string.IsNullOrEmpty(chosen) ? -1 : System.Array.IndexOf(devices, chosen); // -1 = Automatic
                int next = index + direction;
                if (next < -1) next = devices.Length - 1;
                if (next >= devices.Length) next = -1;
                string pick = next < 0 ? "" : devices[next];
                if (PlayerVoice.Local != null) PlayerVoice.Local.UseMicrophone(pick);
                else PlayerVoice.ChosenMicrophone = pick;
            }
            else
            {
                SetBool(!GetBool());
                GameSettings.Apply();
            }
            Show();
        }

        /// <summary>The current value of an ON / OFF setting (anything not listed is Push to Talk).</summary>
        private bool GetBool()
        {
            switch (setting)
            {
                case TitleChoiceSetting.InvertY: return GameSettings.InvertY;
                case TitleChoiceSetting.Fullscreen: return GameSettings.Fullscreen;
                case TitleChoiceSetting.ReduceFlashing: return GameSettings.ReduceFlashing;
                case TitleChoiceSetting.ShowStats: return GameSettings.ShowStats;
                default: return PlayerVoice.PushToTalk;
            }
        }

        /// <summary>Sets an ON / OFF setting (anything not listed is Push to Talk). Doesn't apply or save it.</summary>
        private void SetBool(bool value)
        {
            switch (setting)
            {
                case TitleChoiceSetting.InvertY: GameSettings.InvertY = value; break;
                case TitleChoiceSetting.Fullscreen: GameSettings.Fullscreen = value; break;
                case TitleChoiceSetting.ReduceFlashing: GameSettings.ReduceFlashing = value; break;
                case TitleChoiceSetting.ShowStats: GameSettings.ShowStats = value; break;
                default: PlayerVoice.PushToTalk = value; break;
            }
        }

        /// <summary>Re-reads the setting (e.g. after Reset to Defaults).</summary>
        public void Show()
        {
            if (setting == TitleChoiceSetting.Colorblind)
            {
                if (valueText != null) valueText.text = $"<  {GameSettings.Colorblind}  >";
                return;
            }
            if (setting == TitleChoiceSetting.Microphone)
            {
                if (valueText == null) return;
                string chosen = PlayerVoice.ChosenMicrophone;
                string shown = Microphone.devices.Length == 0 ? "No microphone"
                    : string.IsNullOrEmpty(chosen) ? "Automatic" : chosen;
                if (shown.Length > 22) shown = shown.Substring(0, 21) + "…";
                valueText.text = $"<  {shown}  >";
                return;
            }

            bool on = GetBool();
            Paint(onText, on);
            Paint(offText, !on);
            TMP_Text current = on ? onText : offText;
            if (underline != null && current != null)
            {
                RectTransform line = underline.rectTransform;
                line.anchoredPosition = new Vector2(current.rectTransform.anchoredPosition.x, line.anchoredPosition.y);
                line.sizeDelta = new Vector2(current.preferredWidth, line.sizeDelta.y);
            }
        }

        private void Paint(TMP_Text text, bool set)
        {
            if (text == null) return;
            Color c = text.color;
            c.a = set ? 1f : unsetOpacity;
            text.color = c;
        }
    }
}
