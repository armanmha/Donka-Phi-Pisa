using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Open Package Manager: opens Unity's Package Manager (in Unity 6 it's under
    /// Window > Package Management), then brings it to the front, in the middle of the screen at a normal size, in case
    /// it opened off-screen or behind the editor. Says in the Console whether Unity made the window at all.
    /// Switch it to "My Assets" (top left) to download and import Asset Store packs.
    /// </summary>
    public static class OpenPackageManager
    {
        [MenuItem("Tools/Donka Phi Pisa/Open Package Manager", priority = 1000)]
        public static void Open()
        {
            UnityEditor.PackageManager.UI.Window.Open("");
            // it can take a moment to appear: then find it and pull it into view
            EditorApplication.delayCall += BringIntoView;
        }

        /// <summary>
        /// Runs a moment after <see cref="Open"/>: finds the Package Manager window, centres it on the main screen if it's
        /// floating, and focuses it. Warns in the Console if Unity never made the window.
        /// </summary>
        private static void BringIntoView()
        {
            EditorWindow found = null;
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (w.GetType().Name.Contains("PackageManager")) { found = w; break; }
            if (found == null)
            {
                Debug.LogWarning("[Package Manager] Unity didn't open the Package Manager window. Try Window > Package Management > " +
                                 "Package Manager, check you're signed in (top right), or restart Unity.");
                return;
            }
            // floating windows can end up off-screen: put it in the middle of the main screen, at a usable size
            Rect screen = EditorGUIUtility.GetMainWindowPosition();
            var size = new Vector2(Mathf.Min(1100f, screen.width - 80f), Mathf.Min(700f, screen.height - 80f));
            if (!found.docked) found.position = new Rect(screen.center - size * 0.5f, size);
            found.Show();
            found.Focus();
            Debug.Log($"[Package Manager] Opened ({(found.docked ? "as a tab" : "floating")}). Switch the top-left dropdown to My Assets.");
        }
    }
}
