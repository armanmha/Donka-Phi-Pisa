using UnityEngine;

namespace DonkaPhiPisa.Objectives.OldPaddle
{
    /// <summary>
    /// TESTING: shows a label and the distance over an object on screen, through walls, pinned to the screen edge when
    /// it's off-screen. Editor and development builds only. Same switch as the paddle pieces' markers:
    /// Tools > Donka Phi Pisa > Objectives > Broken Paddle Pieces > Show Test Markers.
    /// </summary>
    public class ObjectiveTestMarker : MonoBehaviour
    {
        public string label = "Item";
        public Color color = new Color(1f, 0.3f, 0.25f);
        [Tooltip("How far above the object's pivot the marker floats, in metres.")]
        public float height = 0.4f;

        private static GUIStyle _style;

        private void OnGUI()
        {
            if (!PaddlePiece.ShowTestMarkers || !Debug.isDebugBuild) return;
            if (DonkaPhiPisa.UI.PauseMenu.IsOpen) return;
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
