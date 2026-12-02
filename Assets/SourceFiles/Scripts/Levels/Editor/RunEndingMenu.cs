using DonkaPhiPisa.Levels;
using Mirror;
using UnityEditor;
using UnityEngine;

namespace DonkaPhiPisa.Editor
{
    /// <summary>Tools > Donka Phi Pisa > Ending: try the win / lose endings and the credits in Play mode.</summary>
    public static class RunEndingMenu
    {
        private const string Root = "Tools/Donka Phi Pisa/Ending/";

        [MenuItem(Root + "Preview Win (this screen only)", priority = 0)]
        private static void PreviewWin() => RunEnding.PreviewLocal(true);

        [MenuItem(Root + "Preview Lose (this screen only)", priority = 1)]
        private static void PreviewLose() => RunEnding.PreviewLocal(false);

        [MenuItem(Root + "Roll Credits", priority = 2)]
        private static void Credits() => RunEnding.PlayCredits();

        [MenuItem(Root + "Win the Run Now (host: everyone, ends the game)", priority = 20)]
        private static void WinNow() => RunEnding.ServerEnd(true);

        [MenuItem(Root + "Lose the Run Now (host: everyone, ends the game)", priority = 21)]
        private static void LoseNow() => RunEnding.ServerEnd(false);

        [MenuItem(Root + "Preview Win (this screen only)", true)]
        [MenuItem(Root + "Preview Lose (this screen only)", true)]
        [MenuItem(Root + "Roll Credits", true)]
        private static bool Playing() => Application.isPlaying;

        [MenuItem(Root + "Win the Run Now (host: everyone, ends the game)", true)]
        [MenuItem(Root + "Lose the Run Now (host: everyone, ends the game)", true)]
        private static bool Hosting() => Application.isPlaying && NetworkServer.active;
    }
}
