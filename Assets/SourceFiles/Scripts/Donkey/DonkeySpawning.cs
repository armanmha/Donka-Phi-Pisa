using UnityEngine;

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// Which prefabs DonkeySpawner puts out on the forest maps. Lives at Resources/Donkey/DonkeySpawning (made and kept
    /// up to date by Tools > Donka Phi Pisa > Donkey > Set Up Donkey Spawning, which also runs on its own when the editor
    /// opens if it's missing).
    /// </summary>
    [CreateAssetMenu(menuName = "Donka Phi Pisa/Donkey Spawning", fileName = "DonkeySpawning")]
    public class DonkeySpawning : ScriptableObject
    {
        [Tooltip("The ridable donkey (Prefabs/Donkey/RidableDonkey).")]
        public GameObject donkeyPrefab;
        [Tooltip("The sleeping easter-egg donkey, one per forest map (Prefabs/Donkey/SleepingDonkey). Needs a NetworkIdentity.")]
        public GameObject sleepingDonkeyPrefab;
    }
}
