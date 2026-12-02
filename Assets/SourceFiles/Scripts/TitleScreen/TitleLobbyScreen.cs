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
    /// down the list (a speaker lights up next to whoever's talking, READY / NOT READY beside them), then Ready (or,
    /// for the host, Start Game once everyone's ready) and Leave Lobby where Back usually sits. How friends can join
    /// (the lobby name or address) is on the status line.
    ///
    /// Built when the title screen loads, from pieces of the Browse Lobbies screen (its row, text and Back button), so
    /// it looks like the rest of the menu with no extra setup in the scene. Opens itself when a lobby starts and goes
    /// back to the main screen when it ends.
    /// </summary>
    public class TitleLobbyScreen : MonoBehaviour
    {
        // the menu's layout (pixels on the 1920x1080 canvas, from the top-left; see TitleMenuBuilder)
        private const float ListX = 164f, InfoY = 462f, JoinY = 504f, FirstRowY = 580f, RowSpacing = 62f, ActionY = 830f, BackY = 955f;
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
        private bool _open;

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
            foreach (TitleMenu menu in FindObjectsByType<TitleMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None))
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
        }

        private void OnDestroy() => ReadyLobby.ScreenShowing = false;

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

            // Ready / Start Game, and Leave Lobby where Back usually sits
            _action = Clone(browse.rowTemplate.gameObject, "Ready", ListX, ActionY, out _actionLabel);
            _action.onClick.AddListener(OnAction);
            _leave = Clone(browse.backButton.gameObject, "Leave Lobby", ListX, BackY, out _leaveLabel);
            _leave.onClick.AddListener(ReadyLobby.Leave);
            Link(_action, _leave);

            screen.SetActive(false);
        }

        /// <summary>A copy of a menu item, with its old click actions dropped, placed by mockup coordinates.</summary>
        private Button Clone(GameObject template, string text, float x, float y, out TMP_Text label)
        {
            GameObject go = Instantiate(template, _screen.transform);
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

        private TMP_Text NewText(string name, float x, float y, float width, TMP_FontAsset font, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(_screen.transform, false);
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

        private static void Link(Selectable a, Selectable b)
        {
            foreach ((Selectable from, Selectable to) in new[] { (a, b), (b, a) })
            {
                Navigation nav = from.navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = nav.selectOnDown = to;
                nav.selectOnLeft = nav.selectOnRight = null;
                from.navigation = nav;
            }
        }

        /// <summary>Ready / Not Ready for a player; Start Game for the host (only once everyone's ready).</summary>
        private void OnAction()
        {
            if (ReadyLobby.IsHost) { if (ReadyLobby.EveryoneReady) ReadyLobby.StartGame(); }
            else ReadyLobby.SetReady(!ReadyLobby.LocalReady);
        }

        /// <summary>Opens the screen when a lobby starts (and keeps it open), fills it in, and goes back to the menu when it ends.</summary>
        private void Update()
        {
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
                // Start Game was pressed: stay on this screen (fading out) until the map loads, rather than flashing Main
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
            _info.text = (host ? "Your lobby" : "Lobby") + (string.IsNullOrEmpty(map) ? "" : $"  -  starting on {ReadyLobby.Pretty(map)}");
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
                row.name.text = e.name;
                bool ready = ReadyLobby.IsReady(e);
                row.state.text = e.isHost ? "HOST" : ready ? "READY" : "NOT READY";
                row.state.color = e.isHost ? BoneDim : ready ? Green : Red;
            }

            if (host)
            {
                (int ready, int total) = ReadyLobby.ReadyCount;
                bool all = ReadyLobby.EveryoneReady;
                _actionLabel.text = all ? "Start Game" : $"Start Game   ({ready}/{total} ready)";
                _actionLabel.alpha = all ? 1f : 0.45f;
                _leaveLabel.text = "Close Lobby";
            }
            else
            {
                _actionLabel.text = ReadyLobby.LocalReady ? "Not Ready" : "Ready Up";
                _actionLabel.alpha = 1f;
                _leaveLabel.text = "Leave Lobby";
            }
        }
    }
}
