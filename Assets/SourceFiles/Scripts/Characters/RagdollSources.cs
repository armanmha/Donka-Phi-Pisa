namespace DonkaPhiPisa.Characters
{
    /// <summary>
    /// Names for the things that ragdoll a player (PlayerRagdoll.ServerRagdoll's "source").
    /// Add a constant here for each new feature so they don't clash, e.g. "slap", "passed_out", "fall".
    /// </summary>
    public static class RagdollSources
    {
        public const string Default = "knockdown";
        public const string Death = "death";
        public const string Debug = "debug";
    }
}
