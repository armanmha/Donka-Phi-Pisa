using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Objectives.OldPaddle;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// TEMPORARY, for testing: puts a test marker (label + distance, through walls) over every piece of party junk lying
    /// in the world, gold if it's on tonight's wanted list, grey if not. Same switch and same rules as the other test
    /// markers: editor and development builds only, with Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces >
    /// Show Test Markers on. Delete this file to remove them.
    /// </summary>
    public class JunkTestMarkers : MonoBehaviour
    {
        private static readonly Color WantedColor = new Color(1f, 0.82f, 0.2f);
        private static readonly Color JunkColor = new Color(0.75f, 0.75f, 0.75f);
        private float _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (!Debug.isDebugBuild || FindAnyObjectByType<JunkTestMarkers>() != null) return;
            var go = new GameObject("Junk Test Markers");
            DontDestroyOnLoad(go);
            go.AddComponent<JunkTestMarkers>();
        }

        private void Update()
        {
            if (!PaddlePiece.ShowTestMarkers || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f; // new junk (dropped, thrown) and list changes show up within a second

            foreach (WorldItem item in FindObjectsByType<WorldItem>(FindObjectsSortMode.None))
            {
                ItemData data = item.Item;
                if (data == null || !JunkCatalog.TryGet(data.itemId, out JunkInfo junk) || !junk.spawns) continue;
                if (!item.TryGetComponent(out ObjectiveTestMarker marker))
                {
                    marker = item.gameObject.AddComponent<ObjectiveTestMarker>();
                    marker.height = 0.35f;
                    marker.junk = true;
                }
                bool wanted = IsWanted(junk.id);
                marker.label = wanted ? $"{junk.name} (wanted)" : junk.name;
                marker.color = wanted ? WantedColor : JunkColor;
            }
        }

        private static bool IsWanted(string id)
        {
            foreach (WantedEntry w in TeamRep.Wanted)
                if (w.itemId == id) return true;
            return false;
        }
    }
}
