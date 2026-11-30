using DonkaPhiPisa.Networking;
using NUnit.Framework;

public class PlayerRosterTests
{
    [Test]
    public void MakeUnique_KeepsAFreeName()
    {
        Assert.AreEqual("Aaron", PlayerRoster.MakeUnique("Aaron", new[] { "Paolo" }));
    }

    [Test]
    public void MakeUnique_NumbersDuplicates_IgnoringCase()
    {
        Assert.AreEqual("Aaron 2", PlayerRoster.MakeUnique("Aaron", new[] { "aaron" }));
        Assert.AreEqual("Aaron 3", PlayerRoster.MakeUnique("Aaron", new[] { "Aaron", "Aaron 2" }));
    }

    [Test]
    public void MakeUnique_StaysWithinTheNameLimit()
    {
        string longName = new string('x', PlayerName.MaxLength);
        string unique = PlayerRoster.MakeUnique(longName, new[] { longName });
        Assert.AreEqual(PlayerName.MaxLength, unique.Length);
        StringAssert.EndsWith(" 2", unique);
    }

    [Test]
    public void MakeUnique_EmptyBecomesFallback()
    {
        Assert.AreEqual(PlayerRoster.Fallback, PlayerRoster.MakeUnique("", new string[0]));
    }
}
