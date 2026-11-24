using UnityEngine;

namespace DonkaPhiPisa.Objectives.TPTrees
{
    /// <summary>
    /// The forest's second objective: TP the trees around the map, the classic frat prank.
    ///
    /// For now this puts the order on the list ("TP the trees", 0/5) under its own heading when Tab is held.
    /// It counts a tree every time a thrown TP roll hits a TPTarget whose Target Id is <see cref="TreeTargetId"/>
    /// (ObjectiveEvents.TPHit), so the trees to TP only need a TPTarget on them; each one counts once.
    /// Placing those trees around the map is the next step.
    /// </summary>
    public static class TPTreesObjective
    {
        public const string ObjectiveId = "tp_trees";
        public const string ObjectiveTitle = "TP the trees";
        /// <summary>The heading this objective is listed under (Tab).</summary>
        public const string ObjectiveGroup = "TP the Forest";
        /// <summary>The TPTarget id every tree to TP uses.</summary>
        public const string TreeTargetId = "forest_tree";
        /// <summary>How many trees need TPing.</summary>
        public static int TreeCount = 5;

        /// <summary>
        /// Every forest map gets this objective for now (like the paddle), so both show up together. Turn off once
        /// objectives roll from the pool, so it only shows up when it rolls.
        /// </summary>
        public static bool AlwaysInclude = true;

        /// <summary>Server: puts "TP the trees" on this map's orders (once).</summary>
        public static void ServerAddTo(ObjectiveTracker tracker)
        {
            if (!AlwaysInclude || tracker == null || !tracker.isServer || tracker.IndexOf(ObjectiveId) >= 0) return;
            tracker.ServerAdd(new ObjectiveDefinition
            {
                id = ObjectiveId,
                title = ObjectiveTitle,
                goal = TreeCount,
                completeOn = ObjectiveEvents.TPHit(TreeTargetId),
                group = ObjectiveGroup,
            });
            Debug.Log($"[TPTrees] Added \"{ObjectiveTitle}\" (0/{TreeCount}) to this map's orders.");
        }
    }
}
