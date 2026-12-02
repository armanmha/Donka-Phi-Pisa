using System.Collections.Generic;
using System.Text;
using DonkaPhiPisa.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DonkaPhiPisa.TitleScreen
{
    /// <summary>
    /// The Browse Lobbies screen: online lobbies ("Arman's lobby  2/4") then games on this Wi-Fi, one row each,
    /// rebuilt as the lists change (the online list refreshes itself every few seconds while this screen is open).
    /// Pick a row to join it. Rows are copies of a hidden template made by the title menu builder.
    /// </summary>
    public class TitleLobbyList : MonoBehaviour
    {
        public TitleMenuActions actions;
        [Tooltip("A hidden row (Button + TitleMenuItem + label) to copy for each game.")]
        public Button rowTemplate;
        public RectTransform content;
        [Tooltip("Shown when there's nothing to join.")]
        public TMP_Text emptyText;
        public Selectable backButton;
        public float rowSpacing = 62f;
        public float firstRowY = 34f;

        private readonly List<Button> _rows = new List<Button>();
        private readonly List<string> _keys = new List<string>();
        private string _shown;

        /// <summary>Screen opened: asks the online lobby list to keep refreshing while it's up, and forces a rebuild.</summary>
        private void OnEnable()
        {
            _shown = null;
            OnlineLobbies online = TitleMenuActions.Online;
            if (online != null)
            {
                online.WantList = true; // keep it fresh while we're looking at it
                online.Refresh();
            }
        }

        private void OnDisable()
        {
            OnlineLobbies online = TitleMenuActions.Online;
            if (online != null) online.WantList = false;
        }

        /// <summary>Gathers the online lobbies and Wi-Fi games, and rebuilds the rows and the status text only when that list changes.</summary>
        private void Update()
        {
            OnlineLobbies online = TitleMenuActions.Online;
            LanLobbyFinder lan = TitleMenuActions.Lan;

            // what should be listed, and a fingerprint of it so rows are only rebuilt when it changes
            var entries = new List<(string key, string text, bool canJoin, System.Action join)>();
            if (online != null)
                foreach (OnlineLobbies.OnlineLobby lobby in online.Lobbies)
                {
                    OnlineLobbies.OnlineLobby picked = lobby;
                    entries.Add(("online:" + lobby.name, $"{lobby.name}   {lobby.players}/{lobby.maxPlayers}",
                        !lobby.Full && online.Available, () => actions.JoinOnline(picked)));
                }
            if (lan != null)
                foreach (LanLobbyFinder.LanGame game in lan.Games)
                {
                    LanLobbyFinder.LanGame picked = game;
                    entries.Add(("lan:" + game.Address, $"Wi-Fi game   {game.Address}", true, () => actions.JoinLan(picked)));
                }

            var fingerprint = new StringBuilder();
            foreach (var e in entries) fingerprint.Append(e.text).Append(e.canJoin).Append('|');
            if (online != null) fingerprint.Append(online.Status).Append(online.Message).Append(online.HiddenOtherVersion);
            if (fingerprint.ToString() == _shown) return;
            _shown = fingerprint.ToString();

            Rebuild(entries);

            if (emptyText != null)
            {
                emptyText.gameObject.SetActive(entries.Count == 0);
                emptyText.text = online == null ? "Searching for games..."
                    : online.Status == OnlineLobbies.State.Failed ? $"Online play unavailable.  Searching this Wi-Fi..."
                    : online.Status == OnlineLobbies.State.SigningIn ? "Signing in...  Searching this Wi-Fi..."
                    : "No games found yet.  Searching...";
            }

            // say why a lobby someone else can see isn't here (a different game version, or the search failing)
            if (emptyText != null && online != null && entries.Count == 0)
            {
                if (online.HiddenOtherVersion > 0)
                    emptyText.text = $"{online.HiddenOtherVersion} online lobby hidden: it's game version {online.OtherVersion}, yours is {Application.version}.\nBoth of you need the same version.";
                else if (online.Message.StartsWith("Couldn't"))
                    emptyText.text = online.Message + "\nSearching this Wi-Fi...";
            }
        }

        /// <summary>Swaps the rows for fresh copies of the template (full lobbies greyed out), relinks up / down, and keeps the selection.</summary>
        private void Rebuild(List<(string key, string text, bool canJoin, System.Action join)> entries)
        {
            // remember what was selected so the selection survives the rebuild
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            int selectedIndex = selected != null ? _rows.FindIndex(r => r != null && r.gameObject == selected) : -1;
            string selectedKey = selectedIndex >= 0 && selectedIndex < _keys.Count ? _keys[selectedIndex] : null;

            foreach (Button row in _rows) if (row != null) Destroy(row.gameObject);
            _rows.Clear();
            _keys.Clear();

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                Button row = Instantiate(rowTemplate, content);
                row.gameObject.SetActive(true);
                var rt = (RectTransform)row.transform;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -(firstRowY + i * rowSpacing));
                row.GetComponentInChildren<TMP_Text>().text = entry.text;
                row.interactable = entry.canJoin;
                row.onClick.RemoveAllListeners();
                System.Action join = entry.join;
                row.onClick.AddListener(() => join());
                _rows.Add(row);
                _keys.Add(entry.key);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, firstRowY + entries.Count * rowSpacing);

            // up / down through the rows, then Back
            var items = new List<Selectable>(_rows);
            if (backButton != null) items.Add(backButton);
            for (int i = 0; i < items.Count; i++)
            {
                Navigation nav = items[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnUp = items[(i - 1 + items.Count) % items.Count];
                nav.selectOnDown = items[(i + 1) % items.Count];
                nav.selectOnLeft = nav.selectOnRight = null;
                items[i].navigation = nav;
            }

            int keep = selectedKey != null ? _keys.IndexOf(selectedKey) : -1;
            if (keep >= 0 && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_rows[keep].gameObject);
        }
    }
}
