using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The camcorder corners of the title screen: a blinking ● REC and a timestamp that ticks forward from a fixed
    /// night in 2004, like footage being recorded.
    /// </summary>
    public class CamcorderOverlay : MonoBehaviour
    {
        public Graphic recDot;
        public TMP_Text timestamp;

        [Tooltip("When the tape starts, as yyyy-MM-dd HH:mm:ss (24-hour).")]
        public string startTime = "2004-11-08 23:47:23";

        [Tooltip("Seconds per REC blink cycle (dot on for two thirds of it).")]
        public float blinkPeriod = 1.5f;

        /// <summary>While true the REC dot and timestamp stop dead (the title scare loop freezes them on the jumpscare).</summary>
        public static bool Frozen;

        /// <summary>
        /// Above 0 the tape is rewinding (0..1 through it): the REC dot goes out and the timestamp runs backwards to
        /// where the tape started. Set back to 0 and the tape carries on recording from the start.
        /// </summary>
        public static float Rewind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFrozen()
        {
            Frozen = false;
            Rewind = 0f;
        }

        private DateTime _start;
        private float _startedAt;
        private bool _rewinding;
        private float _rewindFrom; // how far into the tape it was when the rewind began (seconds)

        private void Start()
        {
            if (!DateTime.TryParseExact(startTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _start))
                _start = new DateTime(2004, 11, 8, 23, 47, 23);
            _startedAt = Time.unscaledTime;
        }

        private void Update()
        {
            if (Rewind > 0f)
            {
                if (!_rewinding)
                {
                    _rewinding = true;
                    _rewindFrom = Time.unscaledTime - _startedAt;
                }
                if (recDot != null) recDot.enabled = false;
                ShowTime(_rewindFrom * (1f - Mathf.Clamp01(Rewind)));
                return;
            }
            if (_rewinding)
            {
                _rewinding = false;
                _startedAt = Time.unscaledTime; // back at the start of the tape
            }

            if (Frozen) return;
            float elapsed = Time.unscaledTime - _startedAt;
            if (recDot != null) recDot.enabled = elapsed % blinkPeriod < blinkPeriod * 2f / 3f;
            ShowTime(elapsed);
        }

        private void ShowTime(float elapsed)
        {
            if (timestamp != null)
                timestamp.text = _start.AddSeconds(Mathf.Floor(elapsed))
                    .ToString("MMM dd yyyy  hh:mm:ss tt", CultureInfo.InvariantCulture).ToUpperInvariant();
        }
    }
}
