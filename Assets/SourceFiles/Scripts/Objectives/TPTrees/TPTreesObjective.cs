using System.Collections.Generic;
using UnityEngine;

namespace DonkaPhiPisa.Objectives.TPTrees
{
    /// <summary>
    /// TP the Trees: one of the forest's objectives (a map rolls either this or The Old Paddle), the classic frat prank.
    ///
    /// When it rolls, Tab lists it under its own heading:
    ///   1. Grab TP rolls from the cooler   (the cooler at spawn has 10 piles of 3 on this objective: one on the lid, the rest on the ground around it)
    ///   2. TP the marked trees  0/5         (the brothers marked 5 trees around the map)
    ///   3. Find the exit                    (shared by every objective, always last)
    /// A tree counts every time a thrown TP roll hits a TPTarget whose Target Id is <see cref="TreeTargetId"/>
    /// (ObjectiveEvents.TPHit), so the trees only need a TPTarget on them; each one counts once.
    ///
    /// It's defined here in code and registered with every random objective pool, so the forest maps can roll it
    /// without changing the pool asset.
    /// </summary>
    public static class TPTreesObjective
    {
        /// <summary>The id that rolls (its first step, grabbing the TP).</summary>
        public const string ObjectiveId = "tp_trees";
        public const string TreesStepId = "tp_trees_marked";
        /// <summary>The heading this objective is listed under (Tab).</summary>
        public const string ObjectiveGroup = "TP the Trees";
        /// <summary>The TPTarget id every marked tree uses.</summary>
        public const string TreeTargetId = "forest_tree";
        public const string TPRollItemId = "tp_roll";
        /// <summary>How many trees are marked (and need TPing).</summary>
        public const int TreeCount = 5;
        /// <summary>The cooler has this many separate piles of TP on this objective (one on the lid, the rest beside it)...</summary>
        public const int PilesAtCooler = 10;
        /// <summary>...with this many rolls in each pile (30 in all: plenty for everyone, and for misses).</summary>
        public const int RollsPerPile = 3;

        public static ObjectiveDefinition Definition() => new ObjectiveDefinition
        {
            id = ObjectiveId,
            title = "Grab TP rolls from the cooler",
            goal = 1,
            completeOn = ObjectiveEvents.PickUp(TPRollItemId),
            group = ObjectiveGroup,
        };

        /// <summary>Registers it with the objective pools as the game starts, before any level rolls its objectives.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => ObjectiveTracker.RegisterPoolObjective(Definition());

        /// <summary>True when this map rolled TP the Trees (server or client).</summary>
        public static bool IsActive => ObjectiveTracker.Instance != null && ObjectiveTracker.Instance.IndexOf(ObjectiveId) >= 0;

        /// <summary>
        /// Server, once the map's objectives have rolled: if TP the Trees is one of them, puts its later steps on the list
        /// and returns true (the cooler then gets the TP rolls).
        /// </summary>
        public static bool ServerSetUp(ObjectiveTracker tracker)
        {
            if (tracker == null || !tracker.isServer || tracker.IndexOf(ObjectiveId) < 0) return false;
            tracker.ServerSetGroup(ObjectiveId, ObjectiveGroup);
            tracker.ServerInsertAfter(ObjectiveId, new ObjectiveDefinition
            {
                id = TreesStepId,
                title = "TP the marked trees",
                goal = TreeCount,
                completeOn = ObjectiveEvents.TPHit(TreeTargetId),
                group = ObjectiveGroup,
            });
            return true;
        }

        /// <summary>The cooler's TP: <see cref="PilesAtCooler"/> separate piles (add these to its tools)...</summary>
        public static IEnumerable<string> CoolerTools()
        {
            for (int i = 0; i < PilesAtCooler; i++) yield return TPRollItemId;
        }

        /// <summary>...of <see cref="RollsPerPile"/> rolls each.</summary>
        public static Dictionary<string, int> CoolerAmounts() => new Dictionary<string, int> { { TPRollItemId, RollsPerPile } };
    }
}
