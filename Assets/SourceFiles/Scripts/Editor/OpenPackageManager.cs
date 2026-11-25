using UnityEditor;

namespace DonkaPhiPisa.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Open Package Manager: opens Unity's Package Manager directly (in Unity 6 it's under
    /// Window > Package Management, and this works even if that menu doesn't). Switch it to "My Assets" (top left) to
    /// download and import Asset Store packs.
    /// </summary>
    public static class OpenPackageManager
    {
        [MenuItem("Tools/Donka Phi Pisa/Open Package Manager", priority = 1000)]
        public static void Open() => UnityEditor.PackageManager.UI.Window.Open("");
    }
}
