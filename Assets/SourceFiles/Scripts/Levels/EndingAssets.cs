using UnityEngine;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// What the ending and credits (RunEnding) use from the title screen: its camcorder font (VT323), its title font
    /// (Bloodseeker) and the Rake's lurk sound. Lives at Resources/Ending/EndingAssets; filled in automatically
    /// (Editor/EndingAssetsSetup).
    /// </summary>
    [CreateAssetMenu(menuName = "Donka Phi Pisa/Ending Assets")]
    public class EndingAssets : ScriptableObject
    {
        public Font camcorderFont;
        public Font titleFont;
        public AudioClip lurkSound;
        [Tooltip("Tick this if the snapshots of the night show up upside down in the ending.")]
        public bool invertFootageFlip;

        private static EndingAssets _instance;
        private static bool _looked;

        public static EndingAssets Instance
        {
            get
            {
                if (_instance == null && !_looked)
                {
                    _looked = true;
                    _instance = Resources.Load<EndingAssets>("Ending/EndingAssets");
                }
                return _instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _looked = false;
        }
    }
}
