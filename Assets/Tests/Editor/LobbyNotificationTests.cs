using DonkaPhiPisa.Networking;
using NUnit.Framework;

public class LobbyNotificationTests
{
    [TestCase(1, "1 in lobby")]
    [TestCase(2, "2 in lobby")]
    [TestCase(4, "4 in lobby")]
    public void InLobby_ShowsThePlayerCount(int count, string expected)
    {
        Assert.AreEqual(expected, PlayerJoinNotifier.InLobby(count));
    }
}
