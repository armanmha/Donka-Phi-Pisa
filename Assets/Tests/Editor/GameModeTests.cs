using DonkaPhiPisa.Levels;
using NUnit.Framework;

namespace DonkaPhiPisa.Tests
{
    /// tests for the title screens game mode buttons
    
    public class GameModeTests
    {
        [Test]
        public void Tutorial_Test()
        {
            Assert.AreEqual("FratHouse_Tutorial", GameMode.FirstScene(GameMode.Mode.Tutorial));
        }

        [Test]
        public void Forest1_Test()
        {
            Assert.AreEqual("Forest1", GameMode.FirstScene(GameMode.Mode.Forest));
        }

        [Test]
        public void Demo_Test()
        {
            Assert.AreEqual("Forest1", GameMode.FirstScene(GameMode.Mode.Demo));
        }
    }

}