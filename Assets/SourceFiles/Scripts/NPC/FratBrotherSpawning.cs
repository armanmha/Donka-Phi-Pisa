using UnityEngine;

namespace DonkaPhiPisa.NPC
{
    /// <summary>
    /// How frat brothers show up on the forest maps (FratBrotherSpawner). One asset, Resources/NPC/Frat Brother Spawning,
    /// made by Tools > Donka Phi Pisa > Frat Brother NPC > Apply Frat Bro Models + Animations. Tweak the numbers here.
    /// </summary>
    [CreateAssetMenu(menuName = "Donka Phi Pisa/Frat Brother Spawning", fileName = "Frat Brother Spawning")]
    public class FratBrotherSpawning : ScriptableObject
    {
        public const string ResourcePath = "NPC/Frat Brother Spawning";

        [Tooltip("The frat brother prefab to spawn.")]
        public GameObject prefab;

        [Header("How many")]
        [Tooltip("Brothers per living player, at least. The count is re-rolled between this and Max Per Player.")]
        [Min(0)] public int minPerPlayer = 1;
        [Tooltip("Brothers per living player, at most.")]
        [Min(0)] public int maxPerPlayer = 2;
        [Tooltip("Never more than this on a map at once.")]
        [Min(1)] public int maxBrothers = 8;
        [Tooltip("Seconds between re-rolls of how many there should be (so the count keeps changing).")]
        public Vector2 rerollEvery = new Vector2(90f, 180f);

        [Header("When")]
        [Tooltip("Seconds into the map before the first one shows up (a calm start).")]
        public Vector2 firstDelay = new Vector2(60f, 90f);
        [Tooltip("Seconds between one brother arriving and the next.")]
        public Vector2 spawnGap = new Vector2(25f, 50f);

        [Header("Where")]
        [Tooltip("How far from the player he's sent toward, in metres.")]
        public Vector2 spawnDistance = new Vector2(40f, 60f);
        [Tooltip("Never closer than this to ANY player.")]
        public float minFromPlayers = 35f;
        [Tooltip("Never closer than this to the team's spawn area, the van, or the spawn cooler.")]
        public float minFromSpawn = 30f;
        [Tooltip("Keep this far inside the map's invisible walls.")]
        public float minFromWalls = 8f;

        [Header("Keeping up")]
        [Tooltip("A brother this far from every player for a while is moved closer (where nobody can see).")]
        public float relocateDistance = 120f;
        [Tooltip("Seconds he has to be that far away before he's moved.")]
        public float relocateAfter = 40f;
    }
}
