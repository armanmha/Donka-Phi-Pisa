using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// One of the four pieces of the old Donka Phi Pisa paddle ("The Old Paddle" objective).
    /// Sits on the piece's world-item prefab next to its WorldItem; the item ids below are what the inventory
    /// and the altar use to tell the pieces apart.
    ///
    /// The paddle is the same picture as the death/revive paddle, cut into: the handle, then the blade split
    /// between the three letters: Donka (the Delta), Phi and Pisa (the Pi). The break lines are jagged and shared between neighbours,
    /// so the pieces fit back together on the altar.
    /// </summary>
    public class PaddlePiece : MonoBehaviour
    {
        public enum Part { Handle = 0, Donka = 1, Phi = 2, Pisa = 3 }

        public const int PieceCount = 4;

        /// <summary>Item ids, indexed by Part.</summary>
        public static readonly string[] ItemIds =
        {
            "paddle_piece_handle",
            "paddle_piece_donka",
            "paddle_piece_phi",
            "paddle_piece_pisa",
        };

        /// <summary>Display names, indexed by Part.</summary>
        public static readonly string[] DisplayNames =
        {
            "Paddle Handle",
            "Donka Piece",
            "Phi Piece",
            "Pisa Piece",
        };

        [Tooltip("Which piece of the paddle this is.")]
        public Part part;

        [Tooltip("Where this piece sits relative to the centre of the whole paddle (metres, paddle lying along +X, " +
                 "letters facing -Z). The altar uses it to put the pieces back together.")]
        public Vector3 assembledOffset;

        public string ItemId => ItemIds[(int)part];

        /// <summary>
        /// TESTING: the on-screen waypoints (name + distance, through walls) over the paddle pieces, the altar, junk and
        /// the other objective things. Off by default: tick "Waypoints (test markers)" under Objectives in the debug
        /// menu (` key), or Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Show Test Markers.
        /// Editor and development builds only.
        /// </summary>
        public static bool ShowTestMarkers
        {
            get => DonkaPhiPisa.UI.DebugOptions.Get(MarkersKey, MarkersLabel, false, MarkersGroup);
            set => DonkaPhiPisa.UI.DebugOptions.Set(MarkersKey, MarkersLabel, value, MarkersGroup);
        }

        private const string MarkersKey = "objectives.waypoints", MarkersLabel = "Waypoints (test markers)", MarkersGroup = "Objectives";

        /// <summary>Puts the checkbox in the debug menu from the start, even before any marker exists.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterMarkersOption() => _ = ShowTestMarkers;

        // ---------------- test markers ----------------

        private static GUIStyle _markerStyle;

        private void OnGUI()
        {
            if (!ShowTestMarkers || !Debug.isDebugBuild) return;
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return; // the pause menu hides the HUD
            if (!ObjectiveTestMarker.ObjectiveShown(PaddlePieceSpawner.ObjectiveId)) return; // only when the paddle is the objective
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 world = transform.position + Vector3.up * 0.5f;
            Vector3 screen = cam.WorldToScreenPoint(world);
            float distance = Vector3.Distance(cam.transform.position, transform.position);

            // behind the camera: mirror it so the marker points the right way round
            bool behind = screen.z < 0f;
            if (behind) { screen.x = Screen.width - screen.x; screen.y = Screen.height - screen.y; }

            const float margin = 40f;
            bool offScreen = behind || screen.x < margin || screen.x > Screen.width - margin ||
                             screen.y < margin || screen.y > Screen.height - margin;
            if (behind) screen.y = margin; // things behind you show along the bottom edge
            float x = Mathf.Clamp(screen.x, margin, Screen.width - margin);
            float y = Mathf.Clamp(Screen.height - screen.y, margin, Screen.height - margin);

            _markerStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
            };

            string text = (offScreen ? "" : "\u25BC\n") + DisplayNames[(int)part] + "\n" + Mathf.RoundToInt(distance) + " m";
            var rect = new Rect(x - 90f, y - 40f, 180f, 60f);

            _markerStyle.normal.textColor = Color.black; // shadow so it reads on any background
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _markerStyle);
            _markerStyle.normal.textColor = offScreen ? new Color(1f, 0.75f, 0.35f, 0.85f) : new Color(1f, 0.6f, 0.2f);
            GUI.Label(rect, text, _markerStyle);
        }

        public static bool IsPieceItem(string itemId) => IndexOf(itemId) >= 0;

        public static int IndexOf(string itemId)
        {
            for (int i = 0; i < ItemIds.Length; i++) if (ItemIds[i] == itemId) return i;
            return -1;
        }
    }
}
