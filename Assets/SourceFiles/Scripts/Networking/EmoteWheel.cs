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
/// Pointing uses the mouse's movement, not the cursor's position (issue #281): a small dot on the wheel moves with
/// the mouse and is kept inside the ring, and the slice it's in stays picked until the dot is clearly in the next
/// one, so the pick can't flicker between neighbours or jump when other menus scale the GUI.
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
    private Vector2 _pointer;              // the dot, in wheel units from the centre (y down, like the screen)

    [Header("Pointing")]
    [Tooltip("How far the dot moves per pixel of mouse movement, in wheel units.")]
    public float pointerSpeed = 0.6f;
    [Tooltip("Degrees past a slice's edge the dot must go before the next slice is picked (stops flicker on the line).")]
    public float stickyDegrees = 8f;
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
            if (Cursor.lockState != CursorLockMode.None || Cursor.visible)
            {
                // something (regaining window focus, another script) locked or showed the mouse again: undo it
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = false; // the wheel draws its own dot
            }
            if (_inputs != null) _inputs.look = Vector2.zero; // the camera stays put while you pick
            MovePointer();
            if (ClickedThisFrame() && _hover >= 0) { Select(_hover); return; }
            if (!BHeld())
            {
                if (_hover >= 0) Select(_hover);  // let go over an emote -> play it
                else Close();                     // let go in the middle -> never mind
            }
        }
    }

    /// <summary>Moves the dot by the mouse's movement this frame (kept inside the ring) and works out the slice it's in.</summary>
    private void MovePointer()
    {
        Vector2 d = MouseDelta();
        _pointer += new Vector2(d.x, -d.y) * pointerSpeed; // screen y goes down
        _pointer = Vector2.ClampMagnitude(_pointer, outerRadius * 0.85f);
        _hover = SliceAt(_pointer, _hover);
    }

    /// <summary>
    /// The slice a point (wheel units from the centre) is in, or -1 in the middle. Keeps <paramref name="current"/>
    /// until the point is <see cref="stickyDegrees"/> past its edge.
    /// </summary>
    private int SliceAt(Vector2 p, int current)
    {
        int n = emotes != null ? emotes.Length : 0;
        if (n == 0) return -1;
        float dist = p.magnitude;
        if (dist < innerRadius * 0.6f) return dist < innerRadius * 0.45f || current < 0 ? -1 : current; // the middle cancels
        float step = 360f / n;
        float angle = Mathf.Atan2(p.x, -p.y) * Mathf.Rad2Deg; // 0 at the top, clockwise
        if (current >= 0 && Mathf.Abs(Mathf.DeltaAngle(angle, current * step)) <= step * 0.5f + stickyDegrees) return current;
        return (int)(Mathf.Repeat(angle + step * 0.5f, 360f) / step) % n;
    }

    private static Vector2 MouseDelta()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
#else
        return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
#endif
    }

    private static bool ClickedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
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

    // Shows the wheel: frees and hides the mouse, stops it turning the camera, and puts the dot in the middle.
    private void Open()
    {
        IsOpen = true;
        _hover = -1;
        _pointer = Vector2.zero;
        _inputs = NetworkClient.localPlayer.GetComponentInChildren<StarterAssets.StarterAssetsInputs>();
        if (_inputs != null)
        {
            _inputs.cursorLocked = false;       // so regaining window focus doesn't lock the mouse mid-pick
            _inputs.cursorInputForLook = false; // and moving the mouse doesn't turn you
            _inputs.look = Vector2.zero;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false; // the wheel draws its own dot
#if ENABLE_INPUT_SYSTEM
        // the real cursor waits in the middle of the screen, well away from the edges, so the mouse keeps reporting movement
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
        int n = emotes.Length;
        float step = 360f / n;
        int hover = _hover; // picked in Update from the mouse's movement (slice 0 at the top, going clockwise)

        if (e.type == EventType.MouseDown) { e.Use(); return; } // clicks are handled in Update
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

        // the dot you point with
        float dot = 9f;
        Vector2 at = center + _pointer;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(at.x - dot / 2f - 1.5f, at.y - dot / 2f - 1.5f, dot + 3f, dot + 3f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(at.x - dot / 2f, at.y - dot / 2f, dot, dot), Texture2D.whiteTexture);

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