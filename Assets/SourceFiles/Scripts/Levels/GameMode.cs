using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;


namespace DonkaPhiPisa.Levels

{
    /// <summary>
    /// Choose the game version to be picked on the title screen
    /// Tutorial - starts at the frat house first, then the forest (normal game)
    /// Forest - straight to Forest1,  then the normal forest maps
    /// Demo
    /// </summary>
    
    public static class GameMode
    {
        public enum Mode { Tutorial, Forest, Demo }

        public const string TutorialScene = "FratHouse_Tutorial";
        public const string ForestScene = "Forest1";
        public const string DemoScene = "Forest1";

        //<summary> What the host picked </summary>
        public static Mode Current = Mode.Tutorial;

        /// <summary>The scene a game in <paramref name="mode"/> starts on: the frat house for the tutorial, otherwise Forest1.</summary>
        public static string FirstScene(Mode mode)
        {
            if (mode == Mode.Tutorial)
            {
                return TutorialScene;
            }
            if (mode == Mode.Demo)
            {
                return DemoScene;
            }
            return ForestScene;
        }
    }
}