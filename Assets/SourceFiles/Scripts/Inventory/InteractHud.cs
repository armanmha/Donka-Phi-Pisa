using DonkaPhiPisa.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DonkaPhiPisa.Inventory
{
    /// <summary>
    /// The "[E] Pick up Flashlight" prompt under the crosshair and the details card beside it (IHasDetails, e.g. the van
    /// shop's goods), in the menus' style like the spectating screen: their typewriter lettering in bone with a soft
    /// shadow straight over the game, and for the card the handwritten name over a dark, see-through backing, in the
    /// top-left corner (under the ping readout, where the Tab player list goes: it steps aside for that), so it never
    /// covers what you're looking at or the prompt. Long lines wrap.
    /// Made by InventoryHUD for your own player; <see cref="Create"/> returns null if the menu fonts aren't available
    /// (InventoryHUD then draws the old wooden prompt).
    /// </summary>
    public class InteractHud : MonoBehaviour
    {
        private const int MaxLines = 6;
        private const float CardLeft = 24f, CardTop = 70f, CardWidth = 640f; // like the Tab player list (PlayerListHUD)

        private TextMeshProUGUI _prompt;
        private RectTransform _card;
        private TextMeshProUGUI _title;
        private readonly TextMeshProUGUI[] _lines = new TextMeshProUGUI[MaxLines];

        public static InteractHud Create()
        {
            if (!MenuFonts.Available) return null;
            Canvas canvas = MenuFonts.NewCanvas("Interact HUD", 4); // under the spectating screen and the pause menu
            var hud = canvas.gameObject.AddComponent<InteractHud>();
            hud.Build((RectTransform)canvas.transform);
            return hud;
        }

        private void Build(RectTransform root)
        {
            // the prompt: centred just under the crosshair
            _prompt = MenuFonts.NewText(root, "Prompt", MenuFonts.Typed, 32f, MenuFonts.Bone);
            var prt = _prompt.rectTransform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0f, -30f);
            prt.sizeDelta = new Vector2(1400f, 44f);
            _prompt.gameObject.SetActive(false);

            // the card: top-left corner, a fixed width, as tall as its (wrapped) text
            var cardGo = new GameObject("Details", typeof(RectTransform));
            _card = (RectTransform)cardGo.transform;
            _card.SetParent(root, false);
            _card.anchorMin = _card.anchorMax = new Vector2(0f, 1f);
            _card.pivot = new Vector2(0f, 1f);
            _card.anchoredPosition = new Vector2(CardLeft, -CardTop);
            _card.sizeDelta = new Vector2(CardWidth, 100f);
            var backing = cardGo.AddComponent<Image>();
            backing.color = new Color(0f, 0f, 0f, 0.55f);
            backing.raycastTarget = false;
            var layout = cardGo.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(26, 26, 16, 20);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;  // every line is the card's width, so long ones wrap
            layout.childForceExpandHeight = false;
            var fit = cardGo.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _title = MenuFonts.NewText(_card, "Title", MenuFonts.Hand, 42f, MenuFonts.Bone, TextAlignmentOptions.Left);
            for (int i = 0; i < MaxLines; i++)
            {
                _lines[i] = MenuFonts.NewText(_card, "Line " + (i + 1), MenuFonts.Typed, 26f, MenuFonts.Bone, TextAlignmentOptions.TopLeft);
                _lines[i].textWrappingMode = TextWrappingModes.Normal;
            }
            cardGo.SetActive(false);
        }

        /// <summary>Shows the prompt ("[E]  Buy ...") or hides it (null).</summary>
        public void SetPrompt(string key, string prompt)
        {
            bool show = !string.IsNullOrEmpty(prompt);
            if (_prompt.gameObject.activeSelf != show) _prompt.gameObject.SetActive(show);
            if (show) _prompt.text = $"<color=#FFFFFF>[{key}]</color>   {prompt}";
        }

        /// <summary>Shows the card, or hides it (null title).</summary>
        public void SetDetails(string title, (string text, DetailKind kind)[] lines)
        {
            bool show = !string.IsNullOrEmpty(title) && !DonkaPhiPisa.UI.PlayerListHUD.IsShowing; // Tab's list goes there
            if (_card.gameObject.activeSelf != show) _card.gameObject.SetActive(show);
            if (!show) return;
            _title.text = title;
            for (int i = 0; i < MaxLines; i++)
            {
                bool used = lines != null && i < lines.Length;
                _lines[i].gameObject.SetActive(used);
                if (!used) continue;
                _lines[i].text = lines[i].text;
                _lines[i].color = lines[i].kind switch
                {
                    DetailKind.Price => MenuFonts.Amber,
                    DetailKind.Warning => MenuFonts.Red,
                    DetailKind.Hint => MenuFonts.Green,
                    _ => MenuFonts.BoneDim,
                };
            }
        }

        /// <summary>Hides both (paused, dead, nothing to show).</summary>
        public void HideAll()
        {
            if (_prompt.gameObject.activeSelf) _prompt.gameObject.SetActive(false);
            if (_card.gameObject.activeSelf) _card.gameObject.SetActive(false);
        }
    }
}
