using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// TESTING: shows a label and the distance over an object on screen, through walls, pinned to the screen edge when
    /// it's off-screen. Editor and development builds only. Same switch as the paddle pieces' markers:
    /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Show Test Markers.
    ///
    /// Only the markers that matter right now show: things that belong to an objective (the TP'd trees, the lighter,
    /// the Were-Donkey, the scarecrow, the lost frat jacket) only on maps where that objective rolled, and party junk
    /// not at all in the demo. The van, the cooler and the Paddle Tree always show.
    /// </summary>
    public class ObjectiveTestMarker : MonoBehaviour
    {
        public string label = "Item";
        public Color color = new Color(1f, 0.3f, 0.25f);
        [Tooltip("How far above the object's pivot the marker floats, in metres.")]
        public float height = 0.4f;
        [Tooltip("Party junk (JunkTestMarkers sets this): hidden in the demo.")]
        public bool junk;

        // Dress the Scarecrow's ids (ScarecrowObjective), written out so this compiles with or without the scarecrow code
        private const string ScarecrowObjectiveId = "scarecrow", ScarecrowJacketId = "chapter_jacket";

        private string _objective;
        private bool _resolved;

        /// <summary>Should markers for this objective show? (Null/empty = always.) True when the map rolled it.</summary>
        public static bool ObjectiveShown(string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId)) return true;
            ObjectiveTracker tracker = ObjectiveTracker.Instance;
            return tracker != null && tracker.IndexOf(objectiveId) >= 0;
        }

        /// <summary>Which objective this marked thing belongs to (worked out from what it is; null = none).</summary>
        private string Objective
        {
            get
            {
                if (_resolved) return _objective;
                _resolved = true;
                if (GetComponent<DonkaPhiPisa.Objectives.TPTrees.TPTreeMark>() != null) _objective = DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.ObjectiveId;
                else if (GetComponent<WereDonkey>() != null) _objective = PaddlePieceSpawner.ObjectiveId;
                else if (GetComponent("Scarecrow") != null) _objective = ScarecrowObjectiveId; // by name: the scarecrow lives on its own branch
                else if (TryGetComponent(out DonkaPhiPisa.Inventory.WorldItem item))
                {
                    string id = item.Item != null ? item.Item.itemId : null;
                    if (id == null) _resolved = false; // not synced yet: look again next time
                    else if (id == PaddlePieceSpawner.LighterItemId) _objective = PaddlePieceSpawner.ObjectiveId;
                    else if (id == ScarecrowJacketId) _objective = ScarecrowObjectiveId;
                }
                return _objective;
            }
        }

        private static GUIStyle _style;

        private void OnGUI()
        {
            if (!PaddlePiece.ShowTestMarkers || !Debug.isDebugBuild) return;
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return;
            if (junk && DonkaPhiPisa.Levels.DemoRun.Active) return; // no junk markers in the demo
            if (!ObjectiveShown(Objective)) return;                  // not this map's objective
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * height);
            float distance = Vector3.Distance(cam.transform.position, transform.position);
            bool behind = screen.z < 0f;
            if (behind) { screen.x = Screen.width - screen.x; screen.y = Screen.height - screen.y; }

            const float margin = 40f;
            bool offScreen = behind || screen.x < margin || screen.x > Screen.width - margin ||
                             screen.y < margin || screen.y > Screen.height - margin;
            if (behind) screen.y = margin;
            float x = Mathf.Clamp(screen.x, margin, Screen.width - margin);
            float y = Mathf.Clamp(Screen.height - screen.y, margin, Screen.height - margin);

            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 13, fontStyle = FontStyle.Bold };
            string text = (offScreen ? "" : "▼\n") + label + "\n" + Mathf.RoundToInt(distance) + " m";
            var rect = new Rect(x - 90f, y - 40f, 180f, 60f);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _style);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }
    }
}
