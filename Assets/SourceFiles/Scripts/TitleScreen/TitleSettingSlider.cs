using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    public enum TitleSliderSetting
    {
        MasterVolume, AmbienceVolume, VoiceVolume, MicVolume, MicSensitivity,
        MouseSensitivity, FieldOfView, Brightness, HeadBob,
        VoiceLinesVolume, // (new ones go at the end: the scene stores these as numbers)
    }

    /// <summary>
    /// A title screen slider tied to one GameSettings value (same ranges and labels as the in-game Settings board).
    /// Changes apply as it moves; the title menu saves them when you go Back.
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public class TitleSettingSlider : MonoBehaviour
    {
        public TitleSliderSetting setting;
        public TMP_Text valueText;

        private Slider _slider;
        private bool _syncing;

        private void Awake()
        {
            _slider = GetComponent<Slider>();
            _slider.onValueChanged.AddListener(OnChanged);
        }

        private void OnEnable() => Sync();

        /// <summary>Re-reads the setting (e.g. after Reset to Defaults).</summary>
        public void Sync()
        {
            if (_slider == null) _slider = GetComponent<Slider>();
            _syncing = true;
            Range(setting, out float min, out float max);
            _slider.minValue = min;
            _slider.maxValue = max;
            _slider.value = Get(setting);
            _syncing = false;
            Show();
        }

        private void OnChanged(float value)
        {
            if (_syncing) return;
            Set(setting, value);
            GameSettings.Apply();
            Show();
        }

        private void Show()
        {
            if (valueText != null) valueText.text = Format(setting, _slider.value);
        }

        /// <summary>The slider's min and max for each setting (same limits as the in-game Settings board).</summary>
        private static void Range(TitleSliderSetting s, out float min, out float max)
        {
            switch (s)
            {
                case TitleSliderSetting.VoiceVolume:
                case TitleSliderSetting.VoiceLinesVolume: min = 0f; max = 3f; break;
                case TitleSliderSetting.MicVolume: min = 0f; max = 2f; break;
                case TitleSliderSetting.MicSensitivity: min = 0.25f; max = 4f; break;
                case TitleSliderSetting.MouseSensitivity: min = 0.2f; max = 3f; break;
                case TitleSliderSetting.FieldOfView: min = 50f; max = 100f; break;
                case TitleSliderSetting.Brightness: min = -1f; max = 1f; break;
                default: min = 0f; max = 1f; break;
            }
        }

        /// <summary>Reads the GameSettings value this slider controls.</summary>
        private static float Get(TitleSliderSetting s)
        {
            switch (s)
            {
                case TitleSliderSetting.MasterVolume: return GameSettings.MasterVolume;
                case TitleSliderSetting.AmbienceVolume: return GameSettings.AmbienceVolume;
                case TitleSliderSetting.VoiceVolume: return GameSettings.VoiceVolume;
                case TitleSliderSetting.VoiceLinesVolume: return GameSettings.VoiceLinesVolume;
                case TitleSliderSetting.MicVolume: return GameSettings.MicVolume;
                case TitleSliderSetting.MicSensitivity: return GameSettings.MicSensitivity;
                case TitleSliderSetting.MouseSensitivity: return GameSettings.MouseSensitivity;
                case TitleSliderSetting.FieldOfView: return GameSettings.FieldOfView;
                case TitleSliderSetting.Brightness: return GameSettings.Brightness;
                default: return GameSettings.HeadBobStrength;
            }
        }

        /// <summary>Writes the slider's value into the matching GameSettings value (Apply is called separately).</summary>
        private static void Set(TitleSliderSetting s, float v)
        {
            switch (s)
            {
                case TitleSliderSetting.MasterVolume: GameSettings.MasterVolume = v; break;
                case TitleSliderSetting.AmbienceVolume: GameSettings.AmbienceVolume = v; break;
                case TitleSliderSetting.VoiceVolume: GameSettings.VoiceVolume = v; break;
                case TitleSliderSetting.VoiceLinesVolume: GameSettings.VoiceLinesVolume = v; break;
                case TitleSliderSetting.MicVolume: GameSettings.MicVolume = v; break;
                case TitleSliderSetting.MicSensitivity: GameSettings.MicSensitivity = v; break;
                case TitleSliderSetting.MouseSensitivity: GameSettings.MouseSensitivity = v; break;
                case TitleSliderSetting.FieldOfView: GameSettings.FieldOfView = v; break;
                case TitleSliderSetting.Brightness: GameSettings.Brightness = v; break;
                default: GameSettings.HeadBobStrength = v; break;
            }
        }

        /// <summary>The text shown next to the slider: percent, "x1.0", degrees, "Muted" / "Off" at zero, etc.</summary>
        private static string Format(TitleSliderSetting s, float v)
        {
            switch (s)
            {
                case TitleSliderSetting.MicVolume: return v < 0.01f ? "Muted" : Percent(v);
                case TitleSliderSetting.MicSensitivity:
                case TitleSliderSetting.MouseSensitivity: return $"x{v:0.0}";
                case TitleSliderSetting.FieldOfView: return $"{Mathf.RoundToInt(v)}°";
                case TitleSliderSetting.Brightness: return $"{(v >= 0f ? "+" : "")}{v:0.0}";
                case TitleSliderSetting.HeadBob: return v <= 0.001f ? "Off" : Percent(v);
                default: return Percent(v);
            }
        }

        private static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";
    }
}
