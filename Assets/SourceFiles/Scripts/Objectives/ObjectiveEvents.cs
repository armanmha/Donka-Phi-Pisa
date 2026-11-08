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
