namespace DonkaPhiPisa.Objectives
{
    /// <summary>
    /// The gameplay event keys objectives listen for (an objective's Complete On). Build keys here so the
    /// systems that report them and the objectives that wait for them always spell them the same way.
    ///   ObjectiveTracker.ServerReport(ObjectiveEvents.Consume("fermented_donkey_juice"));
    /// </summary>
    public static class ObjectiveEvents
    {
        /// <summary>A player finished drinking/eating an item (reported by PlayerConsumer).</summary>
        public static string Consume(string itemId) => "consume:" + itemId;

        /// <summary>A player picked up this item from the world (reported by WorldItem), e.g. PickUp("basement_key").</summary>
        public static string PickUp(string itemId) => "pickup:" + itemId;

        /// <summary>A player walked into an AreaObjectiveTrigger for the first time, e.g. Reached("laundry").</summary>
        public static string Reached(string areaId) => "area:" + areaId;

        /// <summary>A pledge sat down in an InitiationChair (the basement hazing room).</summary>
        public const string SeatTaken = "seat:taken";

        /// <summary>A KeyLock door was unlocked, e.g. DoorUnlocked("basement").</summary>
        public static string DoorUnlocked(string doorId) => "door:unlocked:" + doorId;

        // TP roll (frat house tutorial)
        /// <summary>A player grabbed rolls from a TP pack (reported by TPPack).</summary>
        public const string TPGrabbed = "tp:grabbed";
        /// <summary>A thrown roll landed anywhere (reported by TPRoll).</summary>
        public const string TPThrown = "tp:thrown";
        /// <summary>A thrown roll hit this TPTarget for the first time, e.g. TPHit("donkey_head").</summary>
        public static string TPHit(string targetId) => "tp:hit:" + targetId;
        /// <summary>A bonus TPTarget (ceiling fan, composite photo...) was hit for the first time.</summary>
        public const string TPBonus = "tp:bonus";

        // forest objectives (not hooked to gameplay yet: whoever builds each one reports its key)
        public const string KegDelivered = "keg:delivered";
        public const string ScavengerItemFound = "scavenger:found";
        public const string BonfireLit = "bonfire:lit";
        public const string CandleLit = "candle:lit";
        public const string PledgePinFound = "pin:found";
        public const string RockPainted = "rock:painted";
        public const string PaddlePieceFound = "paddle_piece:found";
        public const string RedCupCollected = "cup:collected";
        public const string JacketFound = "jacket:found";
    }
}
