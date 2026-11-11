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
    public string[] emotes = { "Wave", "Laugh", "Cheer", "Help!", "Sorry", "Thanks" };
    [Tooltip("Optional. One icon per emote, same order. Leave empty to show text.")]
    public Texture2D[] icons;

    [Header("Shape")]
    public float outerRadius = 130f;
    public float innerRadius = 70f;
    public float gapPixels = 3f;
    public float iconSize = 44f;

    [Header("Colors")]
    public Color sliceColor = new Color(0.20f, 0.20f, 0.21f, 0.92f);
    public Color hoverColor = new Color(0.12f, 0.30f, 0.95f, 1f);
    [Range(0f, 0.8f)] public float dimBackground = 0.25f;

    private CursorLockMode _oldLock;
    private bool _oldVisible;
    private Texture2D _wedge;
    private int _builtCount;
    private float _builtRatio;
    private float _builtGap;
    private float _builtOuter;
    private GUIStyle _label;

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
            if (BPressedThisFrame()) Open();   // press B -> show wheel
        }
        else if (!BHeld())
        {
            Close();                           // release B -> hide wheel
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

    private void OnDestroy()
    {
        if (_wedge != null) Destroy(_wedge);
    }

    private void OnGUI()
    {
        if (!IsOpen || emotes == null || emotes.Length == 0) return;

        EnsureResources();

        Event e = Event.current;
        float s = scale * MenuTheme.MenuScale;
        Vector2 center = new Vector2(Screen.width, Screen.height) / s / 2f;
        Vector2 delta = e.mousePosition / s - center;
        int n = emotes.Length;
        float step = 360f / n;

        // slice 0 is centered at the top, going clockwise
        int hover = -1;
        float dist = delta.magnitude;
        if (dist > innerRadius && dist < outerRadius)
        {
            float angle = Mathf.Atan2(delta.x, -delta.y) * Mathf.Rad2Deg;
            hover = (int)(Mathf.Repeat(angle + step * 0.5f, 360f) / step) % n;
        }

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (hover >= 0) Select(hover);
            e.Use();
            return;
        }

        if (e.type != EventType.Repaint) return;

        Color oldColor = GUI.color;
        Matrix4x4 oldMatrix = GUI.matrix;

        if (dimBackground > 0f)
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.color = new Color(0f, 0f, 0f, dimBackground);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        }

        Vector2 screenCenter = new Vector2(Screen.width, Screen.height) / 2f;
        Vector3 uiScale = new Vector3(s, s, 1f);

        // ring segments: move to screen center, rotate, then scale
        for (int i = 0; i < n; i++)
        {
            GUI.matrix = Matrix4x4.TRS(screenCenter, Quaternion.Euler(0f, 0f, i * step), uiScale);
            GUI.color = i == hover ? hoverColor : sliceColor;
            GUI.DrawTexture(new Rect(-outerRadius, -outerRadius, outerRadius * 2f, outerRadius * 2f), _wedge);
        }

        GUI.matrix = Matrix4x4.Scale(uiScale);
        GUI.color = Color.white;

        // icons (or text if no icon is assigned)
        float labelR = (innerRadius + outerRadius) * 0.5f;
        for (int i = 0; i < n; i++)
        {
            float a = i * step * Mathf.Deg2Rad;
            Vector2 p = center + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * labelR;

            if (icons != null && i < icons.Length && icons[i] != null)
            {
                GUI.DrawTexture(new Rect(p.x - iconSize / 2f, p.y - iconSize / 2f, iconSize, iconSize),
                    icons[i], ScaleMode.ScaleToFit);
            }
            else
            {
                GUI.Label(new Rect(p.x - 45f, p.y - 15f, 90f, 30f), emotes[i], _label);
            }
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

    // ---------- generated wedge texture ----------

    private void EnsureResources()
    {
        if (_label == null)
        {
            _label = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                wordWrap = false
            };
            _label.normal.textColor = Color.white;
        }

        int n = emotes.Length;
        float ratio = Mathf.Clamp01(innerRadius / outerRadius);
        if (_wedge != null && n == _builtCount
            && Mathf.Approximately(ratio, _builtRatio)
            && Mathf.Approximately(gapPixels, _builtGap)
            && Mathf.Approximately(outerRadius, _builtOuter)) return;

        if (_wedge != null) Destroy(_wedge);
        _wedge = BuildWedge(n, ratio);
        _builtCount = n;
        _builtRatio = ratio;
        _builtGap = gapPixels;
        _builtOuter = outerRadius;
    }

    // One ring segment centered at the top (white, so GUI.color can tint it).
    private Texture2D BuildWedge(int n, float ratio)
    {
        const int size = 512;
        float half = size * 0.5f;
        float halfWidth = Mathf.PI / n;
        float gap = gapPixels * 0.5f * (size / (outerRadius * 2f));
        var px = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);

                float alpha = Mathf.Min(Mathf.Clamp01(half - d), Mathf.Clamp01(d - half * ratio));
                if (alpha > 0f && n >= 2)
                {
                    float ang = Mathf.Abs(Mathf.Atan2(dx, dy));
                    float edge = d * Mathf.Sin(halfWidth - ang) - gap;
                    alpha = Mathf.Min(alpha, Mathf.Clamp01(edge + 0.5f));
                }

                px[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
        }
    }
}