using DonkaPhiPisa.CameraEffects;
using DonkaPhiPisa.Sound;
using Mirror;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.UI
{
    /// <summary>Which HUD palette to use (issue #152). Protanopia and Deuteranopia share the red-green-safe one.</summary>
    public enum ColorblindMode { Off, Protanopia, Deuteranopia, Tritanopia }

    /// <summary>
    /// Player settings (issue #51), saved on this computer with PlayerPrefs so they stick between sessions.
    /// Change a value, then call Apply() (SettingsMenu does both). Other scripts read the values directly,
    /// e.g. FirstPersonController multiplies its look speed by MouseSensitivity.
    /// </summary>
    public static class GameSettings
    {
        // ---------------- defaults ----------------

        public const float DefaultMasterVolume = 1f;
        public const float DefaultAmbienceVolume = 1f;
        public const float DefaultVoiceVolume = 1f;
        public const float DefaultVoiceLinesVolume = 1f;
        public const float DefaultMicVolume = 1f;
        public const float DefaultMicSensitivity = 1f;
        public const float DefaultMouseSensitivity = 1f;
        public const bool DefaultInvertY = false;
        public const float DefaultFieldOfView = 60f;
        public const float DefaultBrightness = 0f;
        public const float DefaultHeadBob = 1f;
        public const ColorblindMode DefaultColorblind = ColorblindMode.Off;
        public const bool DefaultReduceFlashing = false;
        public const bool DefaultShowStats = false;

        // ---------------- values ----------------

        /// <summary>0..1, everything you hear.</summary>
        public static float MasterVolume = DefaultMasterVolume;

        /// <summary>0..1, the forest ambience (wind, insects, owls...).</summary>
        public static float AmbienceVolume = DefaultAmbienceVolume;

        /// <summary>0..3, how loud other players' voices are (1 = normal, above 1 = boosted).</summary>
        public static float VoiceVolume = DefaultVoiceVolume;

        /// <summary>0..3, how loud recorded voice lines are: emotes and the frat brothers (1 = normal, above 1 = boosted).</summary>
        public static float VoiceLinesVolume = DefaultVoiceLinesVolume;

        /// <summary>0..3, how loud your microphone is sent (1 = normal).</summary>
        public static float MicVolume = DefaultMicVolume;

        /// <summary>0.25..4, voice activation: higher picks up quieter talking (and more background noise).</summary>
        public static float MicSensitivity = DefaultMicSensitivity;

        /// <summary>Multiplies the mouse look speed (1 = normal).</summary>
        public static float MouseSensitivity = DefaultMouseSensitivity;

        /// <summary>Moving the mouse up looks down.</summary>
        public static bool InvertY = DefaultInvertY;

        /// <summary>Camera field of view in degrees.</summary>
        public static float FieldOfView = DefaultFieldOfView;

        /// <summary>Added to the scene's exposure: -1 darker .. +1 brighter.</summary>
        public static float Brightness = DefaultBrightness;

        /// <summary>0 = no head bob, 1 = full.</summary>
        public static float HeadBobStrength = DefaultHeadBob;

        public static bool Fullscreen = true;

        /// <summary>Swaps the HUD's good / warning / bad colours for ones this kind of colour blindness can tell apart.</summary>
        public static ColorblindMode Colorblind = DefaultColorblind;

        /// <summary>Photosensitivity: steady lights instead of flickering ones, no beat-pulsing party lights, no white
        /// jump-scare flash, and a softer damage flash and low-health heartbeat.</summary>
        public static bool ReduceFlashing = DefaultReduceFlashing;

        /// <summary>Shows a small ping / FPS readout in the top-left corner (PerformanceOverlay).</summary>
        public static bool ShowStats = DefaultShowStats;

        // ---------------- save / load ----------------

        private const string Prefix = "settings.";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadOnStart()
        {
            Load();
            Apply();
        }

        /// <summary>Reads every setting from PlayerPrefs, falling back to the defaults for anything never saved.
        /// Fullscreen comes from the window's current mode instead.</summary>
        public static void Load()
        {
            MasterVolume = PlayerPrefs.GetFloat(Prefix + "masterVolume", DefaultMasterVolume);
            AmbienceVolume = PlayerPrefs.GetFloat(Prefix + "ambienceVolume", DefaultAmbienceVolume);
            VoiceVolume = PlayerPrefs.GetFloat(Prefix + "voiceVolume", DefaultVoiceVolume);
            VoiceLinesVolume = PlayerPrefs.GetFloat(Prefix + "voiceLinesVolume", DefaultVoiceLinesVolume);
            MicVolume = PlayerPrefs.GetFloat(Prefix + "micVolume", DefaultMicVolume);
            MicSensitivity = PlayerPrefs.GetFloat(Prefix + "micSensitivity", DefaultMicSensitivity);
            MouseSensitivity = PlayerPrefs.GetFloat(Prefix + "mouseSensitivity", DefaultMouseSensitivity);
            InvertY = PlayerPrefs.GetInt(Prefix + "invertY", DefaultInvertY ? 1 : 0) == 1;
            FieldOfView = PlayerPrefs.GetFloat(Prefix + "fieldOfView", DefaultFieldOfView);
            Brightness = PlayerPrefs.GetFloat(Prefix + "brightness", DefaultBrightness);
            HeadBobStrength = PlayerPrefs.GetFloat(Prefix + "headBob", DefaultHeadBob);
            int colorblind = PlayerPrefs.GetInt(Prefix + "colorblind", (int)DefaultColorblind);
            Colorblind = System.Enum.IsDefined(typeof(ColorblindMode), colorblind) ? (ColorblindMode)colorblind : DefaultColorblind;
            ReduceFlashing = PlayerPrefs.GetInt(Prefix + "reduceFlashing", DefaultReduceFlashing ? 1 : 0) == 1;
            ShowStats = PlayerPrefs.GetInt(Prefix + "showStats", DefaultShowStats ? 1 : 0) == 1;
            Fullscreen = Screen.fullScreenMode != FullScreenMode.Windowed;
        }

        /// <summary>Writes every setting to PlayerPrefs so it sticks next launch (Fullscreen isn't saved; Unity remembers it).</summary>
        public static void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "masterVolume", MasterVolume);
            PlayerPrefs.SetFloat(Prefix + "ambienceVolume", AmbienceVolume);
            PlayerPrefs.SetFloat(Prefix + "voiceVolume", VoiceVolume);
            PlayerPrefs.SetFloat(Prefix + "voiceLinesVolume", VoiceLinesVolume);
            PlayerPrefs.SetFloat(Prefix + "micVolume", MicVolume);
            PlayerPrefs.SetFloat(Prefix + "micSensitivity", MicSensitivity);
            PlayerPrefs.SetFloat(Prefix + "mouseSensitivity", MouseSensitivity);
            PlayerPrefs.SetInt(Prefix + "invertY", InvertY ? 1 : 0);
            PlayerPrefs.SetFloat(Prefix + "fieldOfView", FieldOfView);
            PlayerPrefs.SetFloat(Prefix + "brightness", Brightness);
            PlayerPrefs.SetFloat(Prefix + "headBob", HeadBobStrength);
            PlayerPrefs.SetInt(Prefix + "colorblind", (int)Colorblind);
            PlayerPrefs.SetInt(Prefix + "reduceFlashing", ReduceFlashing ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "showStats", ShowStats ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Puts every setting back to its default (Fullscreen is left alone). Doesn't save or apply on its own.</summary>
        public static void ResetToDefaults()
        {
            MasterVolume = DefaultMasterVolume;
            AmbienceVolume = DefaultAmbienceVolume;
            VoiceVolume = DefaultVoiceVolume;
            VoiceLinesVolume = DefaultVoiceLinesVolume;
            MicVolume = DefaultMicVolume;
            MicSensitivity = DefaultMicSensitivity;
            MouseSensitivity = DefaultMouseSensitivity;
            InvertY = DefaultInvertY;
            FieldOfView = DefaultFieldOfView;
            Brightness = DefaultBrightness;
            HeadBobStrength = DefaultHeadBob;
            Colorblind = DefaultColorblind;
            ReduceFlashing = DefaultReduceFlashing;
            ShowStats = DefaultShowStats;
        }

        // ---------------- applying ----------------

        /// <summary>Pushes the values to the game. Cheap; safe to call every time a slider moves.</summary>
        public static void Apply()
        {
            AudioListener.volume = MasterVolume;
            AmbientSoundscape.VolumeScale = AmbienceVolume;
            HeadBob.GlobalScale = HeadBobStrength;
            ApplyFieldOfView();
            ApplyBrightness();
            ApplyKeybinds();

            if (!Application.isEditor && (Screen.fullScreenMode != FullScreenMode.Windowed) != Fullscreen)
            {
                // fullscreen at the monitor's own resolution (just switching the mode keeps the window's size,
                // which letterboxes a 4:3 window on a wide screen)
                if (Fullscreen) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                else Screen.fullScreenMode = FullScreenMode.Windowed;
            }
        }

        /// <summary>Sets the local player's camera FOV. Called again whenever a new local player spawns.</summary>
        public static void ApplyFieldOfView()
        {
            NetworkIdentity player = NetworkClient.localPlayer;
            if (player == null) return;
            CinemachineCamera cam = player.GetComponentInChildren<CinemachineCamera>(true);
            if (cam == null) return;
            LensSettings lens = cam.Lens;
            lens.FieldOfView = FieldOfView;
            cam.Lens = lens;
        }

        /// <summary>Points the local player's Move / Jump / Sprint at the keys chosen in Settings > Controls.</summary>
        public static void ApplyKeybinds()
        {
#if ENABLE_INPUT_SYSTEM
            NetworkIdentity player = NetworkClient.localPlayer;
            if (player != null) Keybinds.ApplyTo(player.GetComponentInChildren<PlayerInput>(true));
#endif
        }

        // brightness: a top-priority global Volume that only overrides exposure, on top of the scene's own look
        private static Volume _brightnessVolume;
        private static ColorAdjustments _brightnessAdjust;

        /// <summary>Sets the brightness offset: makes the brightness Volume the first time, then adds the setting to
        /// the scene's own exposure so dark scenes stay darker than bright ones.</summary>
        private static void ApplyBrightness()
        {
            if (_brightnessVolume == null)
            {
                GameObject go = new GameObject("Brightness Setting");
                Object.DontDestroyOnLoad(go);
                _brightnessVolume = go.AddComponent<Volume>();
                _brightnessVolume.isGlobal = true;
                _brightnessVolume.priority = 1000f;
                VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _brightnessAdjust = profile.Add<ColorAdjustments>();
                _brightnessVolume.sharedProfile = profile;
            }

            // keep the scene's own exposure (e.g. the horror profile's) and add the player's offset to it
            float sceneExposure = 0f;
            foreach (Volume v in Object.FindObjectsByType<Volume>())
            {
                if (v == _brightnessVolume || !v.isGlobal || v.sharedProfile == null) continue;
                if (v.sharedProfile.TryGet(out ColorAdjustments adjust) && adjust.postExposure.overrideState)
                {
                    sceneExposure = adjust.postExposure.value;
                    break;
                }
            }
            _brightnessAdjust.postExposure.Override(sceneExposure + Brightness);
        }
    }
}
