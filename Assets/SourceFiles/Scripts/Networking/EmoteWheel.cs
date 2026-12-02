using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.Networking
{
/// <summary>
/// Hold B for the emote wheel, point at an emote and let go of B (or click it) to play it.
/// One wheel for the whole game, made on its own, so it works on every map (it used to only be in the forest scenes);
/// a copy left in a scene just removes itself. While it's open the camera stops following the mouse, and the
/// cursor's freed and put in the middle of the screen. Not while typing in the chat, paused or dead.
/// </summary>
[AddComponentMenu("Donka Phi Pisa/Emote Wheel")]
public class EmoteWheel : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public static event System.Action<int, string> EmoteSelected;

    private static EmoteWheel _instance;

    [Range(1f, 4f)] public float scale = 2f;
    public string[] emotes = { "Wave", "Laugh", "Cheer", "Dance", "Sigh", "Scared"};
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

    private Texture2D _wedge;
    private int _builtCount;
    private float _builtRatio;
    private float _builtGap;
    private float _builtOuter;
    private GUIStyle _label;
    private int _hover = -1;
    private StarterAssets.StarterAssetsInputs _inputs;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        if (_instance != null) return;
        var go = new GameObject("Emote Wheel");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<EmoteWheel>();
    }

    private void Awake()
    {
        // the scenes that still have their own wheel: the game-wide one does the job
        if (_instance != null && _instance != this) Destroy(this);
    }

    // Hold B to open, let go over an emote to play it (or in the middle to cancel). Closes itself when you leave the game,
    // open a menu, start typing or die, and keeps the mouse free and the camera still while it's open.
    private void Update()
    {
        if (_instance != this) return;
        bool inGame = NetworkClient.isConnected && NetworkClient.ready && NetworkClient.localPlayer != null;
        if (!inGame || SettingsMenu.IsOpen || PauseMenu.IsOpen || Keybinds.Blocked || Dead())
        {
            if (IsOpen) Close();
            return;
        }

        if (!IsOpen)
        {
            if (BPressedThisFrame()) Open();   // press B -> show wheel
        }
        else
        {
            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                // something (regaining window focus, another script) locked the mouse again: free it
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (_inputs != null) _inputs.look = Vector2.zero; // the camera stays put while you pick
            if (!BHeld())
            {
                if (_hover >= 0) Select(_hover);  // let go over an emote -> play it
                else Close();                     // let go in the middle -> never mind
            }
        }
    }

    private static bool Dead()
    {
        DonkaPhiPisa.Health.PlayerHealth h = NetworkClient.localPlayer != null
            ? NetworkClient.localPlayer.GetComponentInChildren<DonkaPhiPisa.Health.PlayerHealth>() : null;
        return h != null && h.isDead;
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

    // Shows the wheel: frees the mouse, stops it turning the camera, and puts the cursor in the middle of the screen.
    private void Open()
    {
        IsOpen = true;
        _hover = -1;
        _inputs = NetworkClient.localPlayer.GetComponentInChildren<StarterAssets.StarterAssetsInputs>();
        if (_inputs != null)
        {
            _inputs.cursorLocked = false;       // so regaining window focus doesn't lock the mouse mid-pick
            _inputs.cursorInputForLook = false; // and moving the mouse doesn't turn you
            _inputs.look = Vector2.zero;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
#if ENABLE_INPUT_SYSTEM
        // start from the middle of the screen, so the pick is always relative to the centre
        if (Mouse.current != null) Mouse.current.WarpCursorPosition(new Vector2(Screen.width, Screen.height) * 0.5f);
#endif
    }

    // Hides the wheel and gives the mouse back to the camera (or leaves it free if a menu opened meanwhile).
    private void Close()
    {
        IsOpen = false;
        _hover = -1;
        if (_inputs != null)
        {
            _inputs.cursorLocked = true;
            _inputs.cursorInputForLook = true;
            _inputs.look = Vector2.zero;
        }
        _inputs = null;
        // back to playing (unless a menu took over the mouse in the meantime)
        bool menu = PauseMenu.IsOpen || SettingsMenu.IsOpen;
        Cursor.lockState = menu ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = menu;
    }

    private void OnDisable()
    {
        if (IsOpen && _instance == this) Close();
    }

    private void OnDestroy()
    {
        if (_wedge != null) Destroy(_wedge);
    }

    // Works out which slice the mouse points at (a click picks it), then draws the dimmed screen, the slices and their icons/names.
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
        if (dist > innerRadius * 0.6f) // anywhere past most of the hole picks the slice it points at
        {
            float angle = Mathf.Atan2(delta.x, -delta.y) * Mathf.Rad2Deg;
            hover = (int)(Mathf.Repeat(angle + step * 0.5f, 360f) / step) % n;
        }
        if (e.type == EventType.Repaint || e.type == EventType.MouseMove || e.type == EventType.Layout) _hover = hover;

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

    // Makes the label style once, and rebuilds the wedge texture only when the emote count or the wheel's shape changed.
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