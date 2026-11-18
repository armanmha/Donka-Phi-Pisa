using TMPro;
using UnityEngine;

namespace DonkaPhiPisa.UI
{
    /// <summary>
    /// The title menu's look, for UI that's built while the game runs (the title and pause menus are built in the
    /// editor by TitleMenuBuilder, so they reference these assets directly). Lives at Resources/UI/Menu Style.
    /// Colours match TitleMenuBuilder's.
    /// </summary>
    [CreateAssetMenu(menuName = "Donka Phi Pisa/Menu Style", fileName = "Menu Style")]
    public class MenuStyle : ScriptableObject
    {
        public static readonly Color Bone = new Color(0.93f, 0.89f, 0.78f, 1f);
        public static readonly Color Red = new Color(0.8f, 0.27f, 0.2f, 1f);
        public static readonly Color RecRed = new Color(0.9f, 0.12f, 0.12f, 1f);

        [Tooltip("Headings: Bloodseeker, like the menu items.")]
        public TMP_FontAsset titleFont;
        [Tooltip("Body text: VT323, like the camcorder overlay and settings values.")]
        public TMP_FontAsset textFont;
        [Tooltip("The camcorder REC dot.")]
        public Sprite dot;
        [Tooltip("Played when a notification pops up.")]
        public AudioClip notifySound;

        private static MenuStyle _instance;
        private static bool _loaded;

        /// <summary>The shared style, or null if the asset is missing (callers fall back to TMP's default font).</summary>
        public static MenuStyle Instance
        {
            get
            {
                if (!_loaded)
                {
                    _instance = Resources.Load<MenuStyle>("UI/Menu Style");
                    _loaded = true;
                    if (_instance == null) Debug.LogWarning("[Menu Style] No Resources/UI/Menu Style asset; using default fonts.");
                }
                return _instance;
            }
        }
    }
}
