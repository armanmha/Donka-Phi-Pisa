using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Sound
{
    /// <summary>
    /// The game's recorded sound effects in Resources/Sounds (e.g. "Van/VanUnlock", "Tree/TreeHum", "Altar/AltarDrone"),
    /// loaded on first use and kept. Play() fires a one-shot in the world; Loop() keeps one going on an object.
    /// Every call is safe when the sound is missing (it just returns null), so callers can fall back to a made-up one.
    /// Import settings for these folders: SoundImportSettings.
    /// </summary>
    public static class SoundBank
    {
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();

        /// <summary>The clip at Resources/Sounds/<paramref name="path"/>, or null.</summary>
        public static AudioClip Get(string path)
        {
            if (Clips.TryGetValue(path, out AudioClip clip)) return clip;
            clip = Resources.Load<AudioClip>("Sounds/" + path);
            Clips[path] = clip;
            return clip;
        }

        private static readonly Dictionary<string, AudioClip[]> Folders = new Dictionary<string, AudioClip[]>();

        /// <summary>Every clip in the folder Resources/Sounds/<paramref name="folder"/> (empty if there are none).</summary>
        public static AudioClip[] GetAll(string folder)
        {
            if (Folders.TryGetValue(folder, out AudioClip[] clips)) return clips;
            clips = Resources.LoadAll<AudioClip>("Sounds/" + folder);
            Folders[folder] = clips;
            return clips;
        }

        /// <summary>
        /// A one-shot at a point in the world (or riding along with <paramref name="follow"/>), after <paramref name="delay"/>
        /// seconds. Falls off naturally between <paramref name="minDistance"/> and <paramref name="maxDistance"/>.
        /// </summary>
        public static AudioSource Play(string path, Vector3 at, float volume = 1f, float minDistance = 2f, float maxDistance = 40f,
            float delay = 0f, Transform follow = null, float pitch = 1f)
        {
            AudioClip clip = Get(path);
            if (clip == null) return null;
            var go = new GameObject(clip.name);
            if (follow != null) go.transform.SetParent(follow, false);
            go.transform.position = at;
            AudioSource src = Setup(go.AddComponent<AudioSource>(), clip, volume, minDistance, maxDistance, AudioRolloffMode.Logarithmic);
            src.pitch = pitch;
            if (delay > 0f) src.PlayDelayed(delay); else src.Play();
            Object.Destroy(go, delay + clip.length / Mathf.Max(0.1f, pitch) + 0.3f);
            return src;
        }

        /// <summary>A sound that isn't anywhere in particular (for the HUD: the shop announced, the rep counted).</summary>
        public static AudioSource Play2D(string path, float volume = 1f, float delay = 0f)
        {
            AudioClip clip = Get(path);
            if (clip == null) return null;
            var go = new GameObject(clip.name);
            Object.DontDestroyOnLoad(go); // a map change doesn't cut it off
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            if (delay > 0f) src.PlayDelayed(delay); else src.Play();
            Object.Destroy(go, delay + clip.length + 0.3f);
            return src;
        }

        /// <summary>
        /// A looping sound on <paramref name="parent"/>. With <see cref="AudioRolloffMode.Linear"/> it's silent beyond
        /// <paramref name="maxDistance"/> (a hum you only hear close by); with Logarithmic it carries.
        /// </summary>
        public static AudioSource Loop(string path, Transform parent, Vector3 localPosition, float volume, float minDistance,
            float maxDistance, AudioRolloffMode rolloff = AudioRolloffMode.Linear)
        {
            AudioClip clip = Get(path);
            if (clip == null) return null;
            var go = new GameObject(clip.name + " (loop)");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            AudioSource src = Setup(go.AddComponent<AudioSource>(), clip, volume, minDistance, maxDistance, rolloff);
            src.loop = true;
            src.time = Random.Range(0f, clip.length * 0.9f); // two of the same never start in step
            src.Play();
            return src;
        }

        /// <summary>Shared setup for Play and Loop: a fully 3D source with the clip, volume and range, no Doppler, not playing yet.</summary>
        private static AudioSource Setup(AudioSource src, AudioClip clip, float volume, float minDistance, float maxDistance, AudioRolloffMode rolloff)
        {
            src.clip = clip;
            src.volume = volume;
            src.spatialBlend = 1f;
            src.rolloffMode = rolloff;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.dopplerLevel = 0f;
            src.playOnAwake = false;
            return src;
        }
    }
}
