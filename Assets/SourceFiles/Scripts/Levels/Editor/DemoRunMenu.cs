using DonkaPhiPisa.Levels;
using Mirror;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Levels.EditorTools
{
    /// <summary>
    /// Tools > Donka Phi Pisa > Demo > Host Demo: try the demo run before the main menu has its button. Press Play on the
    /// TitleScreen scene, then click this (it's what the button will do: TitleMenuActions.HostDemo).
    /// </summary>
    public static class DemoRunMenu
    {
        private const string Item = "Tools/Donka Phi Pisa/Demo/Host Demo (Play mode, title screen)";

        [MenuItem(Item, priority = 10)]
        private static void Host()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Demo] Press Play on the TitleScreen scene first, then click Host Demo."); return; }
            if (NetworkManager.singleton == null) { Debug.LogWarning("[Demo] No NetworkManager here: start Play from the TitleScreen (or Boot) scene."); return; }
            if (NetworkServer.active || NetworkClient.active) { Debug.LogWarning("[Demo] You're already in a game: Leave it (or stop Play) first."); return; }
            DemoRun.HostDemo();
        }
    }
}
