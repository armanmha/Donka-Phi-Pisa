using System.Collections.Generic;
using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The title screen menu: one column of items at a time (Main, Play, Join by IP, Credits...). Each screen is a
    /// child of this canvas; opening one hides the current one and remembers it, so Back (button, Esc or the
    /// gamepad's B) returns to it with the same item selected. Keyboard, gamepad and mouse share one selection.
    ///
    /// Built by Tools > Donka Phi Pisa > Title Screen > Build Title Menu.
    /// While the team's Settings board (SettingsMenu) is open, this menu hides and ignores input.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class TitleMenu : MonoBehaviour
    {
        [Tooltip("The screen shown when the title screen opens.")]
        public GameObject firstScreen;

        [Header("Sounds")]
        public AudioSource sounds;
        [Tooltip("Plays when the selection moves to another item.")]
        public AudioClip moveSound;
        [Tooltip("Plays when an item is pressed.")]
        public AudioClip selectSound;
        [Tooltip("Plays when going back. Empty = the select sound.")]
        public AudioClip backSound;
        [Range(0f, 1f)] public float volume = 0.8f;

        private readonly Stack<GameObject> _history = new Stack<GameObject>();
        private readonly Dictionary<GameObject, GameObject> _lastSelected = new Dictionary<GameObject, GameObject>();
        private GameObject _current;
        private CanvasGroup _group;
        private bool _settingsWasOpen;
        private bool _fieldWasFocused;
        private GameObject _lastHeard; // the selection the move sound last played for

        /// <summary>
        /// Fired whenever the player actually uses the menu: presses an item, opens a screen or goes back.
        /// Just moving the selection around doesn't count. The title screen's idle scares reset on this.
        /// </summary>
        public static event System.Action Used;

        public static void NotifyUsed() => Used?.Invoke();

        private void Awake() => _group = GetComponent<CanvasGroup>();

        private void Start()
        {
            foreach (Transform child in transform)
                if (child.GetComponentInChildren<Selectable>(true) != null)
                    child.gameObject.SetActive(child.gameObject == firstScreen);
            if (firstScreen != null) Show(firstScreen, restore: false);
        }

        /// <summary>Hides the current screen and shows this one (Back returns to the current one).</summary>
        public void OpenScreen(GameObject screen)
        {
            if (screen == null) return;
            NotifyUsed();
            if (_current != null)
            {
                _lastSelected[_current] = Selected;
                _history.Push(_current);
                _current.SetActive(false);
            }
            Show(screen, restore: false);
        }

        /// <summary>True on the first screen (nothing to go Back to).</summary>
        public bool AtRoot => _history.Count == 0;

        /// <summary>The frame Back last went back a screen (so the same Esc isn't used twice).</summary>
        public int BackFrame { get; private set; } = -1;

        /// <summary>Back to the first screen with its first item selected, forgetting where you'd been (pause menu reopening).</summary>
        public void ResetToFirst()
        {
            _history.Clear();
            _lastSelected.Clear();
            foreach (Transform child in transform)
                if (child.GetComponentInChildren<Selectable>(true) != null)
                    child.gameObject.SetActive(child.gameObject == firstScreen);
            if (firstScreen != null) Show(firstScreen, restore: false);
        }

        /// <summary>Returns to the previous screen (saving any settings changed). Does nothing on the first screen.</summary>
        public void Back()
        {
            if (_history.Count == 0) return;
            NotifyUsed();
            BackFrame = Time.frameCount;
            GameSettings.Save();
            _current.SetActive(false);
            Show(_history.Pop(), restore: true);
        }

        /// <summary>Makes a screen the current one and selects its first item, or (coming back) the item you were last on.</summary>
        private void Show(GameObject screen, bool restore)
        {
            _current = screen;
            _lastHeard = null; // the item a new screen starts on doesn't tick
            screen.SetActive(true);
            GameObject target = restore && _lastSelected.TryGetValue(screen, out GameObject last) && last != null
                ? last
                : FirstSelectable(screen);
            Select(target);
        }

        /// <summary>
        /// Hides the menu while the Settings board is up, handles Esc / B to go back (unless something else used that press),
        /// keeps something on the current screen selected, and ticks when the selection moves.
        /// </summary>
        private void Update()
        {
            // the team's Settings board draws over everything; step aside while it's up
            bool settingsOpen = SettingsMenu.IsOpen;
            _group.alpha = settingsOpen ? 0f : 1f;
            _group.interactable = _group.blocksRaycasts = !settingsOpen;
            if (settingsOpen) { _settingsWasOpen = true; return; }
            if (_settingsWasOpen)
            {
                _settingsWasOpen = false;
                Select(_lastSelected.TryGetValue(_current, out GameObject last) && last != null ? last : FirstSelectable(_current));
            }
            if (_current == null) return;

            // Esc / B goes back, except on the frame Esc closed Settings or stopped typing in a field
            bool fieldFocused = AnyFieldFocused();
            if (BackPressed() && SettingsMenu.ClosedFrame != Time.frameCount && !fieldFocused && !_fieldWasFocused
                && !TitleKeybindRow.BusyThisFrame && !TitleMenuActions.Connecting
                && TitleMenuActions.CancelledFrame != Time.frameCount && _history.Count > 0
                && !DonkaPhiPisa.Networking.ReadyLobby.InLobby) // in the lobby, Leave Lobby is the way out
            {
                PlayBack();
                Back();
            }
            _fieldWasFocused = fieldFocused;

            // never leave nothing selected (clicking empty space deselects): put it back on this screen
            GameObject selected = Selected;
            if (selected == null || !selected.activeInHierarchy || !selected.transform.IsChildOf(_current.transform))
                Select(_lastSelected.TryGetValue(_current, out GameObject last) && last != null && last.activeInHierarchy
                    ? last
                    : FirstSelectable(_current));
            else
            {
                _lastSelected[_current] = selected;
                // a new selection by keyboard, gamepad or mouse (not one made by opening a screen) ticks
                if (selected != _lastHeard)
                {
                    if (_lastHeard != null && _lastHeard.activeInHierarchy && _lastHeard.transform.IsChildOf(_current.transform))
                        Play(moveSound, Random.Range(0.95f, 1.05f));
                    _lastHeard = selected;
                }
            }
        }

        /// <summary>The move sound, for changing a setting with left / right.</summary>
        public void PlayMove() => Play(moveSound, Random.Range(0.95f, 1.05f));

        /// <summary>The press sound. Called by TitleMenuItem when its button is clicked or submitted.</summary>
        public void PlaySelect() => Play(selectSound, 1f);

        /// <summary>The back sound (or, without one, the same press sound as any other button).</summary>
        public void PlayBack() => Play(backSound != null ? backSound : selectSound, 1f);

        private void Play(AudioClip clip, float pitch)
        {
            if (sounds == null || clip == null) return;
            sounds.pitch = pitch;
            sounds.PlayOneShot(clip, volume);
        }

        private static GameObject Selected => EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

        private static void Select(GameObject target)
        {
            if (EventSystem.current == null || target == null) return;
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(target);
        }

        private static GameObject FirstSelectable(GameObject screen)
        {
            Selectable first = screen.GetComponentInChildren<Selectable>();
            return first != null ? first.gameObject : null;
        }

        private bool AnyFieldFocused()
        {
            if (_current == null) return false;
            foreach (TMP_InputField field in _current.GetComponentsInChildren<TMP_InputField>())
                if (field.isFocused) return true;
            return false;
        }

        /// <summary>Esc on the keyboard, or B (east button) on a gamepad, this frame.</summary>
        private static bool BackPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }
}
