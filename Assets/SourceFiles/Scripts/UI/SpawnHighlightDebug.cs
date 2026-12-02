using DonkaPhiPisa.Levels;
using DonkaPhiPisa.Props;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// Debug: "Highlight spawn" under World in the debug menu (` key) puts a waypoint on where the van dropped the team
    /// off: the frat cooler the brothers leave there (every game sees the same one), or the spawn area if there's no
    /// cooler on this map. Pinned to the screen edge when it's off screen. Editor and development builds only.
    /// </summary>
    public class SpawnHighlightDebug : MonoBehaviour
    {
        private const string Key = "world.spawn", Label = "Highlight spawn (drop-off)", Group = "World";
        private static readonly Color Green = new Color(0.45f, 1f, 0.5f);

        private static Transform _spot;
        private float _nextLook;

/// <summary>Makes the one object when the game starts and adds the debug box, greyed out while there's no spawn spot.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!DebugOptions.Allowed || FindAnyObjectByType<SpawnHighlightDebug>() != null) return;
            var go = new GameObject("Spawn Highlight Debug");
            DontDestroyOnLoad(go);
            go.AddComponent<SpawnHighlightDebug>();
            DebugOptions.SetAvailability(Key, Label, false, Group, () => _spot != null, "no spawn on this map");
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 1f;
            FratCooler cooler = FindAnyObjectByType<FratCooler>();
            _spot = cooler != null ? cooler.transform : SpawnAreaPicker.Current != null ? SpawnAreaPicker.Current.transform : null;
        }

        private void OnGUI()
        {
            if (_spot == null || !DebugOptions.Get(Key, Label, false, Group)) return;
            DebugWaypoint.Draw(_spot.position + Vector3.up * 1.5f, "Spawn (drop-off)", Green);
        }
    }
}
