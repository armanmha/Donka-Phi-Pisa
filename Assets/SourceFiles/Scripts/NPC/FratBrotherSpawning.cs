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
        [Tooltip("Brothers on every forest map, however many pledges are playing: one of each frat bro model, so no two " +
                 "look the same. Capped at the number of models the prefab has (Frat Brother NPC > Add Missing Frat Bro Looks).")]
        [Min(1)] public int count = 4;

        [Header("Fair play (so they don't gang up on one pledge, see FratBrotherDirector)")]
        [Tooltip("Seconds after a pledge is let go from a scare or hazing before any brother may grab them again (random " +
                 "between x and y). They can still be stalked in the meantime.")]
        public Vector2 personalBreather = new Vector2(45f, 70f);
        [Tooltip("Seconds between any two jump scares across the whole team.")]
        public float teamGap = 12f;

        [Header("When")]
        [Tooltip("Seconds into the map before the first one shows up (a calm start).")]
        public Vector2 firstDelay = new Vector2(25f, 40f);
        [Tooltip("Seconds between one brother arriving and the next.")]
        public Vector2 spawnGap = new Vector2(12f, 25f);

        [Header("Where")]
        [Tooltip("How far from the player he's sent toward, in metres.")]
        public Vector2 spawnDistance = new Vector2(30f, 45f);
        [Tooltip("Never closer than this to ANY player.")]
        public float minFromPlayers = 25f;
        [Tooltip("Never closer than this to the team's spawn area, the van, or the spawn cooler.")]
        public float minFromSpawn = 30f;
        [Tooltip("Keep this far inside the map's invisible walls.")]
        public float minFromWalls = 8f;

        [Header("Forest tuning (the tutorial's brothers keep their own, smaller numbers)")]
        [Tooltip("How far he sees, in metres (tutorial: 22).")]
        public float sightRange = 38f;
        [Tooltip("How far he hears a sprinting player (tutorial: 18).")]
        public float sprintNoiseRange = 34f;
        [Tooltip("How far he hears a walking player (tutorial: 9).")]
        public float walkNoiseRange = 15f;
        [Tooltip("How far he hears a crouching player (tutorial: 3).")]
        public float crouchNoiseRange = 5f;
        [Tooltip("How far he hears players talking on voice chat (tutorial: 10).")]
        public float talkNoiseRange = 18f;
        [Tooltip("How far he hears players yelling (tutorial: 24).")]
        public float yellNoiseRange = 40f;
        [Tooltip("He senses anyone this close, seen or not (tutorial: 6).")]
        public float closeSenseRange = 8f;
        [Tooltip("Seconds he remembers where he last saw or heard someone (tutorial: 25).")]
        public float memoryTime = 35f;
        [Tooltip("Seconds without sensing anyone before he gets a rough hint where someone is (tutorial: 20).")]
        public float trackingHintAfter = 8f;
        [Tooltip("How rough that hint is, in metres: he searches the area, not the exact spot.")]
        public float trackingHintError = 12f;
        [Tooltip("Seconds of no hints about a player who got away from him.")]
        public float escapeGrace = 25f;
        [Tooltip("How far he roams while hiding and looking for people (tutorial: 25).")]
        public float roamRadius = 45f;
        [Tooltip("How far back he stalks his target from, at most (tutorial: 16).")]
        public float stalkMaxDistance = 22f;
        [Tooltip("Chase speed, m/s. Players sprint at 6.5, so a bit faster means stamina matters (tutorial: 6.5).")]
        public float runSpeed = 7f;
        [Tooltip("Speed while catching up to someone far away, m/s. Players walk at about 3.5 (tutorial: sneaks at 2.2 the whole way).")]
        public float travelSpeed = 4.5f;
        [Tooltip("How close he has to be before a player looking at him makes him bolt (tutorial: 25). Dark woods: lower.")]
        public float spottedRange = 14f;
        [Tooltip("Seconds a player has to look at him before he bolts (tutorial: 0.35).")]
        public float spottedTime = 0.8f;
        [Tooltip("Seconds he waits after bolting before trying again (tutorial: 8).")]
        public float spottedCooldown = 5f;
        [Tooltip("How far he runs off when spotted (tutorial: 20).")]
        public float fleeDistance = 14f;
        [Tooltip("Seconds he waits at each hiding spot before moving closer (tutorial: 3-7).")]
        public Vector2 lurkTime = new Vector2(2f, 4f);
        [Tooltip("How close he gets before he rushes you (tutorial: 7).")]
        public float ambushStartDistance = 9f;
        [Tooltip("Seconds between his scares (tutorial: 25-45).")]
        public Vector2 scareCooldown = new Vector2(18f, 30f);

        /// <summary>Puts the forest numbers on a brother about to spawn (server).</summary>
        public void ApplyTo(FratBrotherNPC npc)
        {
            npc.sightRange = sightRange;
            npc.sprintNoiseRange = sprintNoiseRange;
            npc.walkNoiseRange = walkNoiseRange;
            npc.crouchNoiseRange = crouchNoiseRange;
            npc.talkNoiseRange = talkNoiseRange;
            npc.yellNoiseRange = yellNoiseRange;
            npc.closeSenseRange = closeSenseRange;
            npc.memoryTime = memoryTime;
            npc.trackingHintAfter = trackingHintAfter;
            npc.trackingHintError = trackingHintError;
            npc.escapeGrace = escapeGrace;
            npc.roamRadius = roamRadius;
            npc.stalkMaxDistance = stalkMaxDistance;
            npc.runSpeed = runSpeed;
            npc.travelSpeed = travelSpeed;
            npc.spottedRange = spottedRange;
            npc.spottedTime = spottedTime;
            npc.spottedCooldown = spottedCooldown;
            npc.fleeDistance = fleeDistance;
            npc.lurkTime = lurkTime;
            npc.ambushStartDistance = ambushStartDistance;
            npc.scareCooldown = scareCooldown;
        }

        [Header("Keeping up")]
        [Tooltip("A brother this far from every player for a while is moved closer (where nobody can see).")]
        public float relocateDistance = 80f;
        [Tooltip("Seconds he has to be that far away before he's moved.")]
        public float relocateAfter = 20f;
    }
}
