using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Networking
{
    [AddComponentMenu("Donka Phi Pisa/Emote Wheel")]
    public class EmoteWheel : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        public static event System.Action<int, string> EmoteSelected;

        [Range(1f, 4f)] public float scale = 2f;
        public string[] emotes = { "Wave", "Laugh", "Thumbs Up", "Dance", "Sorry", "Cry" };
        public float radius = 100f;
        public Vector2 slotSize = new Vector2(90f, 36f);
        public float deadZone = 30f;
        public Color normal = new Color(0.1f, 0.1f, 0.14f, 0.85f);
        public Color hover = new Color(1f, 0.65f, 0.15f, 1f);

        private CursorLockMode _oldLock;
        private bool _oldVisible;

        private void Update()
        {
            bool inGame = NetworkClient.isConnected && NetworkClient.ready;
            if (!inGame || SettingsMenu.IsOpen)
            {
                if (IsOpen) Close();
                return;
            }

            if (!IsOpen)
            {
                if (BPressedThisFrame()) Open();
            }
            else if (!BHeld())
            {
                Close(); 
            }
        }

        private static bool BPressedThisFrame()
        {
        #if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame;
        #else
            return Input.GetKeyDown(KeyCode.B);
        #endif
        }

        private static bool BHeld()
        {
        #if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.bKey.isPressed;
        #else
            return Input.GetKey(KeyCode.B);
        #endif
        }

        private void Open()
        {
            IsOpen = true;
            _oldLock = Cursor.lockState;
            _oldVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Close()
        {
            IsOpen = false;
            Cursor.lockState = _oldLock;
            Cursor.visible = _oldVisible;
        }

        private void OnDisable()
        {
            if (IsOpen) Close();
        }

        private void OnGUI()
        {
            if (!IsOpen || emotes == null || emotes.Length == 0) return;

            Event e = Event.current;
            float s = scale * MenuTheme.MenuScale;
            Vector2 center = new Vector2(Screen.width, Screen.height) / s / 2f;
            Vector2 mouse = e.mousePosition / s - center;

            int n = emotes.Length;
            int hovered = -1;
            if (mouse.magnitude > deadZone)
            {
                float angle = Mathf.Atan2(mouse.x, -mouse.y) * Mathf.Rad2Deg;
                hovered = (int)(Mathf.Repeat(angle + 180f / n, 360f) / (360f / n)) % n;
            }

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (hovered >= 0) Select(hovered);
                else Close();
                e.Use();
                return;
            }

            if (e.type != EventType.Repaint) return;

            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            GUIStyle label = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 15
            };

            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector2 pos = center + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * radius;
                Rect rect = new Rect(pos.x - slotSize.x / 2f, pos.y - slotSize.y / 2f, slotSize.x, slotSize.y);
                bool hot = i == hovered;

                GUI.color = hot ? hover : normal;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);

                label.normal.textColor = hot ? Color.black : Color.white;
                GUI.color = Color.white;
                GUI.Label(rect, emotes[i], label);
            }

            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        private void Select(int index)
        {
            Debug.Log($"[Emote] {emotes[index]}");
            EmoteSelected?.Invoke(index, emotes[index]);
            Close();
        }
    }
}