using DonkaPhiPisa.Networking;
using NUnit.Framework;

public class LobbyNotificationTests
{
    [TestCase(1, "1 player in the lobby")]
    [TestCase(2, "2 players in the lobby")]
    [TestCase(4, "4 players in the lobby")]
    public void InLobby_PluralisesThePlayerCount(int count, string expected)
    {
        Assert.AreEqual(expected, PlayerJoinNotifier.InLobby(count));
    }
}
