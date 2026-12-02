using System.Collections.Generic;
using DonkaPhiPisa.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The ready-up lobby (ReadyLobby, issue #288) as one of the title menu's own screens, in its style: the players
    /// down the list (a speaker lights up next to whoever's talking, READY / NOT READY beside them), Ready Up
    /// and Leave Lobby where Back usually sits. Once everyone (host included) is ready, a 5-second countdown runs
    /// at the top and the game starts by itself. How friends can join (the lobby name or address) is on the status line.
    /// It also makes the Your Name screen that hosting and joining go through first.
    ///
    /// Built when the title screen loads, from pieces of the Browse Lobbies screen (its row, text and Back button), so
    /// it looks like the rest of the menu with no extra setup in the scene. Opens itself when a lobby starts and goes
    /// back to the main screen when it ends.
    /// </summary>
    public class TitleLobbyScreen : MonoBehaviour
    {
        // the menu's layout (pixels on the 1920x1080 canvas, from the top-left; see TitleMenuBuilder)
        private const float ListX = 164f, InfoY = 462f, JoinY = 504f, FirstRowY = 580f, RowSpacing = 62f, ActionY = 830f, BackY = 955f;
        private const float NameScreenY = 534f, ContinueY = 619f; // the Your Name screen: the box, then Continue
        private const float StateX = 640f, SpeakerX = 590f, SpeakerSize = 34f;
        private static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f, 1f);
        private static readonly Color BoneDim = new Color(0.93f, 0.89f, 0.78f, 0.65f);
        private static readonly Color Green = new Color(0.52f, 0.66f, 0.36f, 1f);
        private static readonly Color Red = new Color(0.8f, 0.27f, 0.2f, 1f);

        private TitleMenu _menu;
        private GameObject _screen;
        private TMP_Text _info, _join;
        private Button _action, _leave;
        private TMP_Text _actionLabel, _leaveLabel;
        private TMP_FontAsset _nameFont, _plainFont;
        private readonly List<(TMP_Text name, TMP_Text state, RawImage speaker)> _rows = new List<(TMP_Text, TMP_Text, RawImage)>();
        private bool _open, _blockingKeys;
        private int _lastTick = -1;
        private TMP_InputField _nameField;
        private GameObject _nameScreen;
        private System.Action _afterName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        /// <summary>On the title screen: puts the Lobby screen on the main menu (the one with Browse Lobbies).</summary>
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (TitleMenu menu in FindObjectsByType<TitleMenu>(FindObjectsInactive.Include))
            {
                if (menu.GetComponent<TitleLobbyScreen>() != null) continue;
                Transform browse = menu.transform.Find("Screen - Lobbies");
                if (browse == null || browse.GetComponent<TitleLobbyList>() == null) continue;
                menu.gameObject.AddComponent<TitleLobbyScreen>();
            }
        }

        private void Start()
        {
            _menu = GetComponent<TitleMenu>();
            TitleLobbyList browse = transform.Find("Screen - Lobbies")?.GetComponent<TitleLobbyList>();
            try { Build(browse); }
            catch (System.Exception e) { Debug.LogException(e); _screen = null; }
            try { BuildNameScreen(browse); }
            catch (System.Exception e) { Debug.LogException(e); _nameScreen = null; }
            TitleMenuActions.AskName = AskName;
        }

        private void OnDestroy()
        {
            ReadyLobby.ScreenShowing = false;
            if (TitleMenuActions.AskName == (System.Func<System.Action, bool>)AskName) TitleMenuActions.AskName = null;
            if (_blockingKeys) DonkaPhiPisa.UI.Keybinds.Blocked = false;
        }

        /// <summary>Makes the screen from the Browse Lobbies screen's row, text and Back button.</summary>
        private void Build(TitleLobbyList browse)
        {
            if (browse == null || browse.rowTemplate == null || browse.emptyText == null || browse.backButton == null) return;
            _nameFont = browse.rowTemplate.GetComponentInChildren<TMP_Text>(true).font;
            _plainFont = browse.emptyText.font;

            var screen = new GameObject("Screen - Lobby (made at runtime)", typeof(RectTransform));
            screen.layer = gameObject.layer;
            var rt = (RectTransform)screen.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            _screen = screen;

            _info = NewText("Info", ListX, InfoY, 1100f, _plainFont, 28f, BoneDim);
            // how friends can join (the online lobby's name, or this computer's address), under the title rather than
            // crammed onto the status line next to Close Lobby
            _join = NewText("How To Join", ListX, JoinY, 1100f, _plainFont, 22f, BoneDim);

            // Ready Up, and Leave Lobby where Back usually sits
            _action = Clone(browse.rowTemplate.gameObject, "Ready Up", ListX, ActionY, out _actionLabel);
            _action.onClick.AddListener(() => ReadyLobby.SetReady(!ReadyLobby.LocalReady));
            _leave = Clone(browse.backButton.gameObject, "Leave Lobby", ListX, BackY, out _leaveLabel);
            _leave.onClick.AddListener(ReadyLobby.Leave);
            LinkAll(new Selectable[] { _action, _leave });

            screen.SetActive(false);
        }

        /// <summary>A copy of a menu item, with its old click actions dropped, placed by mockup coordinates.</summary>
        private Button Clone(GameObject template, string text, float x, float y, out TMP_Text label, Transform parent = null)
        {
            GameObject go = Instantiate(template, parent != null ? parent : _screen.transform);
            go.name = text;
            go.SetActive(true);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -y);
            var button = go.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent(); // the template's own actions (Back...) don't come along
            button.interactable = true;
            label = go.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = text;
            return button;
        }

        private TMP_Text NewText(string name, float x, float y, float width, TMP_FontAsset font, float size, Color color, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent != null ? parent : _screen.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, 60f);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>One row per player: name, a speaker that lights up while they talk, and READY / NOT READY.</summary>
        private (TMP_Text name, TMP_Text state, RawImage speaker) Row(int i)
        {
            while (_rows.Count <= i)
            {
                float y = FirstRowY + _rows.Count * RowSpacing;
                TMP_Text name = NewText("Player " + (_rows.Count + 1), ListX, y, SpeakerX - ListX - 10f, _nameFont, 32f, Bone);
                TMP_Text state = NewText("State " + (_rows.Count + 1), StateX, y, 400f, _plainFont, 30f, Bone);

                var icon = new GameObject("Speaker " + (_rows.Count + 1), typeof(RectTransform));
                icon.layer = gameObject.layer;
                var rt = (RectTransform)icon.transform;
                rt.SetParent(_screen.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(SpeakerX, -y);
                rt.sizeDelta = new Vector2(SpeakerSize, SpeakerSize);
                var speaker = icon.AddComponent<RawImage>();
                speaker.texture = DonkaPhiPisa.Voice.PlayerVoice.SpeakerIcon();
                speaker.color = Green;
                speaker.raycastTarget = false;
                _rows.Add((name, state, speaker));
            }
            return _rows[i];
        }

        /// <summary>Up / down through these in order, wrapping round at both ends.</summary>
        private static void LinkAll(IList<Selectable> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                Navigation nav = items[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = items[(i - 1 + items.Count) % items.Count];
                nav.selectOnDown = items[(i + 1) % items.Count];
                nav.selectOnLeft = nav.selectOnRight = null;
                items[i].navigation = nav;
            }
        }

        // ---------------- your name ----------------

        /// <summary>
        /// A "Name" row with a text box (a copy of Join by IP's address box) showing your name (PlayerName: what
        /// everyone sees, and your lobby's name). Null if the title menu has no address box to copy.
        /// </summary>
        private TMP_InputField NameBox(Transform parent, float y)
        {
            TMP_InputField template = GetComponent<TitleMenuActions>()?.ipField;
            TitleMenuItem templateLook = template != null ? template.GetComponent<TitleMenuItem>() : null;
            if (templateLook == null || templateLook.label == null) return null;

            // the "IP Address" label row and its box are siblings: copy both, then point the box at its new label
            GameObject labelRow = Instantiate(templateLook.label.transform.parent.gameObject, parent);
            labelRow.name = "Name";
            GameObject box = Instantiate(template.gameObject, parent);
            box.name = "Name Box";
            foreach (GameObject go in new[] { labelRow, box })
            {
                var rt = (RectTransform)go.transform;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
                go.SetActive(true);
            }
            TMP_Text label = labelRow.GetComponentInChildren<TMP_Text>(true);
            label.text = "Name";
            var look = box.GetComponent<TitleMenuItem>();
            look.label = label;
            Transform arrow = labelRow.transform.Find("Arrow");
            look.arrow = arrow != null ? arrow.GetComponent<Graphic>() : null;

            var field = box.GetComponent<TMP_InputField>();
            field.onEndEdit = new TMP_InputField.SubmitEvent();
            field.onValueChanged = new TMP_InputField.OnChangeEvent();
            field.onSubmit = new TMP_InputField.SubmitEvent();
            field.characterLimit = DonkaPhiPisa.Networking.PlayerName.MaxLength;
            field.text = DonkaPhiPisa.Networking.PlayerName.Value;
            if (field.placeholder is TMP_Text hint) hint.text = "type your name";
            Restyle(field);
            return field;
        }

        /// <summary>
        /// Makes the copied address box look like the rest of the menu: no box, the name in the same lettering and size
        /// as the question above it, and a blinking cursor so it's clearly somewhere to type.
        /// </summary>
        private void Restyle(TMP_InputField field)
        {
            var rt = (RectTransform)field.transform;
            rt.sizeDelta = new Vector2(560f, 52f);
            if (field.targetGraphic != null) field.targetGraphic.color = new Color(0f, 0f, 0f, 0f); // the outline: invisible, still clickable
            Transform inside = field.transform.Find("Inside");
            if (inside != null) inside.gameObject.SetActive(false);

            if (field.textComponent != null)
            {
                field.textComponent.font = _plainFont; // like the question: "What do the brothers call you?"
                field.textComponent.fontSize = 28f;
                field.textComponent.color = Bone;
            }
            if (field.placeholder is TMP_Text hint)
            {
                hint.font = _plainFont;
                hint.fontSize = 28f;
                hint.color = new Color(Bone.r, Bone.g, Bone.b, 0.35f);
            }
            field.customCaretColor = true;
            field.caretColor = Bone;
            field.caretWidth = 3;
            field.caretBlinkRate = 1.6f;
            field.onFocusSelectAll = false; // keep your name; the cursor goes to the end, ready to add to it or delete

        }

        /// <summary>
        /// The Your Name screen, shown when you host or join (TitleMenuActions.AskName): "What do the brothers call you?",
        /// a Name box with your saved name, Continue (or Enter) to carry on, Back to change your mind.
        /// </summary>
        private void BuildNameScreen(TitleLobbyList browse)
        {
            if (browse == null || browse.rowTemplate == null || browse.backButton == null || _nameFont == null) return;
            var screen = new GameObject("Screen - Your Name (made at runtime)", typeof(RectTransform));
            screen.layer = gameObject.layer;
            var rt = (RectTransform)screen.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;

            NewText("Question", ListX, InfoY, 1100f, _plainFont, 28f, BoneDim, screen.transform).text = "What do the brothers call you?";
            _nameField = NameBox(screen.transform, NameScreenY);
            Button next = Clone(browse.rowTemplate.gameObject, "Continue", ListX, ContinueY, out _, screen.transform);
            next.onClick.AddListener(ContinueWithName);
            Button back = Clone(browse.backButton.gameObject, "Back", ListX, BackY, out _, screen.transform);
            back.onClick.AddListener(() => { _afterName = null; _menu.Back(); });
            if (_nameField != null)
            {
                _nameField.onSubmit.AddListener(_ => ContinueWithName()); // Enter in the box carries on too
                LinkAll(new Selectable[] { _nameField, next, back });
            }
            else LinkAll(new Selectable[] { next, back });
            _nameScreen = screen;
            screen.SetActive(false);
        }

        /// <summary>TitleMenuActions.AskName: shows the Your Name screen; <paramref name="then"/> runs once you Continue.</summary>
        private bool AskName(System.Action then)
        {
            if (_nameScreen == null || _menu == null || _nameField == null) return false;
            _afterName = then;
            _nameField.SetTextWithoutNotify(DonkaPhiPisa.Networking.PlayerName.Value);
            _menu.OpenScreen(_nameScreen);
            // ready to type straight away: the cursor blinks at the end of your name
            _nameField.Select();
            _nameField.ActivateInputField();
            _nameField.MoveTextEnd(false);
            return true;
        }

        /// <summary>Saves the name (cleaned up; an empty one keeps the old name), goes back a screen and hosts / joins.</summary>
        private void ContinueWithName()
        {
            if (_afterName == null) return;
            DonkaPhiPisa.Networking.PlayerName.Value = _nameField.text; // ignored if it cleans up to nothing
            System.Action then = _afterName;
            _afterName = null;
            _menu.Back(); // off the name screen, back to where you were (Game Mode, Join by IP, Browse Lobbies)
            then();
        }

        /// <summary>Opens the screen when a lobby starts (and keeps it open), fills it in, and goes back to the menu when it ends.</summary>
        private void Update()
        {
            // typing your name: keys like V (push to talk) and N mustn't do anything else meanwhile
            bool typing = _nameField != null && _nameField.isFocused;
            if (typing != _blockingKeys) { _blockingKeys = typing; DonkaPhiPisa.UI.Keybinds.Blocked = typing; }

            if (_screen == null || _menu == null) { ReadyLobby.ScreenShowing = false; return; }
            bool inLobby = ReadyLobby.InLobby;
            ReadyLobby.ScreenShowing = inLobby;

            if (inLobby && !_screen.activeSelf)
            {
                _menu.OpenScreen(_screen);
                _open = true;
                _action.interactable = _leave.interactable = true;
            }
            else if (!inLobby && _open && ReadyLobby.Starting)
            {
                // the countdown ran out: stay on this screen (fading out) until the map loads, rather than flashing Main
                _info.text = "Here we go...";
                _actionLabel.text = "Starting...";
                _actionLabel.alpha = 1f;
                _action.interactable = _leave.interactable = false;
                return;
            }
            else if (!inLobby && _open)
            {
                _open = false;
                _screen.SetActive(false);
                _menu.ResetToFirst();
            }
            if (inLobby) Fill();
        }

        /// <summary>How friends get in: "Online lobby: Sam's lobby  (join from Browse Lobbies)", or the address for Wi-Fi.</summary>
        private static string JoinLine()
        {
            string line = RejoinInfo.Line();
            if (string.IsNullOrEmpty(line)) return "";
            return line.Replace("rejoin", "join").Replace("Open Lobbies", "Browse Lobbies");
        }

        private void Fill()
        {
            string map = ReadyLobby.Map;
            bool host = ReadyLobby.IsHost;
            float left = ReadyLobby.SecondsToStart;
            if (left >= 0f)
            {
                // everyone's ready: the countdown, on the same line and in the same size (so it never runs into the
                // player list below), just brighter, ticking each second
                int n = Mathf.CeilToInt(left);
                _info.text = $"EVERYONE'S READY!   STARTING IN {n}...";
                _info.font = _plainFont;
                _info.fontSize = 28f;
                _info.color = Bone;
                if (n != _lastTick) { _lastTick = n; _menu.PlayMove(); }
            }
            else
            {
                (int r, int t) = ReadyLobby.ReadyCount;
                _info.text = (host ? "Your lobby" : "Lobby") + (string.IsNullOrEmpty(map) ? "" : $"  -  starting on {ReadyLobby.Pretty(map)}")
                             + $"   ({r}/{t} ready)";
                _info.font = _plainFont;
                _info.fontSize = 28f;
                _info.color = BoneDim;
                _lastTick = -1;
            }
            _join.text = JoinLine();

            IReadOnlyList<RosterEntry> players = PlayerRoster.Entries;
            for (int i = 0; i < Mathf.Max(players.Count, _rows.Count); i++)
            {
                var row = Row(i);
                bool shown = i < players.Count;
                row.name.gameObject.SetActive(shown);
                row.state.gameObject.SetActive(shown);
                row.speaker.gameObject.SetActive(shown && ReadyLobby.Speaking(players[i]));
                if (!shown) continue;
                RosterEntry e = players[i];
                row.name.text = e.name + (e.isHost ? "  (host)" : "");
                bool ready = ReadyLobby.IsReady(e);
                row.state.text = ready ? "READY" : "NOT READY";
                row.state.color = ready ? Green : Red;
            }

            // everyone (host too) readies up; un-readying during the countdown stops it
            _actionLabel.text = ReadyLobby.LocalReady ? (left >= 0f ? "Not Ready  (stop the countdown)" : "Not Ready") : "Ready Up";
            _leaveLabel.text = host ? "Close Lobby" : "Leave Lobby";
        }
    }
}
