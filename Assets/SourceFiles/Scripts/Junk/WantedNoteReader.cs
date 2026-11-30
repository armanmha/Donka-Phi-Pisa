using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.UI;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// E on the note: holds it up in front of you to read (only on your screen). E again, Esc, or walking away puts it down.
    /// </summary>
    public class WantedNoteReader : MonoBehaviour, IInteractable, ILocalInteractable
    {
        private const float PutDownDistance = 3.5f;

        public static bool Reading { get; private set; }
        private static WantedNoteReader _open;
        private float _openedAt;
        private Transform _reader; // the part of the player that walks around (the networked root stays at the spawn)

        public string GetPrompt(PlayerInteractor player) => "Read the brothers' list";
        public bool CanInteract(PlayerInteractor player) => !Reading;
        public void ServerInteract(PlayerInteractor player) { } // reading happens on your own screen

        public void LocalInteract(PlayerInteractor player)
        {
            _open = this;
            _reader = player.transform;
            Reading = true;
            _openedAt = Time.unscaledTime;
        }

        private void Update()
        {
            if (_open != this) return;
            bool again = Time.unscaledTime - _openedAt > 0.15f && Keybinds.Pressed(GameAction.Interact);
            bool walkedOff = _reader == null || Vector3.Distance(_reader.position, transform.position) > PutDownDistance;
            if (again || walkedOff || PauseMenu.IsOpen) Close();
        }

        private void OnDisable()
        {
            if (_open == this) Close();
        }

        private static void Close()
        {
            _open = null;
            Reading = false;
        }

        private static readonly Color Paper = new Color(0.86f, 0.82f, 0.7f, 1f);
        private static readonly Color Ink = new Color(0.14f, 0.1f, 0.08f, 1f);
        private static readonly Color InkDim = new Color(0.14f, 0.1f, 0.08f, 0.6f);

        private void OnGUI()
        {
            if (_open != this) return;
            float s = HudTheme.Scale;
            float t = Mathf.Clamp01((Time.unscaledTime - _openedAt) / 0.2f);
            float ease = 1f - (1f - t) * (1f - t);

            HudTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.45f * ease));

            float w = 520f * s, h = 640f * s;
            var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f + (1f - ease) * 40f * s, w, h);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, ease);
            Matrix4x4 oldMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(-2f, r.center); // held a bit crooked

            HudTheme.Fill(r, Paper);
            // a few faint ruled lines, like it was torn out of a notebook
            for (float ly = r.y + 120f * s; ly < r.yMax - 30f * s; ly += 38f * s)
                HudTheme.Fill(new Rect(r.x + 20f * s, ly, r.width - 40f * s, Mathf.Max(1f, s)), new Color(0.35f, 0.45f, 0.6f, 0.18f));

            float x = r.x + 44f * s, cw = r.width - 88f * s, y = r.y + 40f * s;
            HudTheme.Text(new Rect(x, y, cw, 56f * s), "WE WANT:", HudTheme.Heading(44f, TextAnchor.MiddleLeft), Ink);
            y += 80f * s;

            foreach (WantedEntry e in TeamRep.Wanted)
            {
                if (!JunkCatalog.TryGet(e.itemId, out JunkInfo j)) continue;
                string what = e.count <= 1 ? j.one : $"{e.count} {j.many}";
                HudTheme.Text(new Rect(x, y, cw, 38f * s), "- " + what, HudTheme.Body(30f, TextAnchor.MiddleLeft), Ink);
                HudTheme.Text(new Rect(x, y, cw, 38f * s), $"{j.listRep} rep", HudTheme.Body(22f, TextAnchor.MiddleRight), InkDim);
                y += 38f * s;
            }

            y += 30f * s;
            int total = JunkCatalog.WantedTotal(TeamRep.Wanted);
            HudTheme.Text(new Rect(x, y, cw, 32f * s), $"have {TeamRep.WantedHave}/{total}", HudTheme.Body(24f, TextAnchor.MiddleLeft), InkDim);
            y += 38f * s;
            HudTheme.Text(new Rect(x, y, cw, 32f * s), $"all of it: +{JunkCatalog.FullListBonus} rep", HudTheme.Body(24f, TextAnchor.MiddleLeft), InkDim);
            y += 54f * s;
            HudTheme.Text(new Rect(x, y, cw, 34f * s), "in the van when it leaves.", HudTheme.Body(26f, TextAnchor.MiddleLeft), Ink);
            HudTheme.Text(new Rect(x, r.yMax - 70f * s, cw, 34f * s), "- the bros", HudTheme.Body(28f, TextAnchor.MiddleRight), Ink);

            GUI.matrix = oldMatrix;
            HudTheme.Prompts(Screen.width / 2f, r.yMax + 24f * s, 26f, TextAnchor.MiddleCenter, Keybinds.KeyName(GameAction.Interact), "Put it down");
            GUI.color = old;
        }
    }
}
