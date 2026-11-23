using UnityEngine;

namespace DonkaPhiPisa.Lighting
{
    /// <summary>
    /// Optional, one per scene: tunes the small light every player carries around (PlayerAmbientLight) for this map,
    /// or turns it off. Scenes without one use PlayerAmbientLight's defaults. Changes apply live in Play mode,
    /// so tweak it while walking around, then copy the values back after stopping (Play-mode changes are lost).
    /// </summary>
    [AddComponentMenu("Donka Phi Pisa/Ambient Light Settings")]
    public class AmbientLightSettings : MonoBehaviour
    {
        [Tooltip("Untick for maps that are bright enough on their own.")]
        public bool lightOn = true;

        [Tooltip("Brightness. ~1 = see your feet and the ground around you; 2+ starts to feel like a lamp.")]
        [Range(0f, 4f)] public float intensity = PlayerAmbientLight.DefaultIntensity;

        [Tooltip("How far it reaches (metres). Things past this get no light at all.")]
        [Range(1f, 15f)] public float range = PlayerAmbientLight.DefaultRange;

        [Tooltip("A cold, slightly blue tint reads as moonlight; warm reads as a lantern.")]
        public Color color = PlayerAmbientLight.DefaultColor;

        [Tooltip("Where the light sits relative to your eyes: right, up, forward (metres).")]
        public Vector3 offset = PlayerAmbientLight.DefaultOffset;
    }
}
