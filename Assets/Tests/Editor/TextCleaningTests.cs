using DonkaPhiPisa.Networking;
using NUnit.Framework;

namespace DonkaPhiPisa.Tests
{
    /// <summary>Player names and chat messages come from other players, so the cleaning code is the first line of defence.</summary>
    public class TextCleaningTests
    {
        [Test]
        public void PlayerName_Null_IsEmpty() => Assert.AreEqual("", PlayerName.Clean(null));

        [Test]
        public void PlayerName_TrimsWhitespace() => Assert.AreEqual("Aaron", PlayerName.Clean("   Aaron  "));

        [Test]
        public void PlayerName_KeepsLettersDigitsSpaceUnderscoreDashDot() =>
            Assert.AreEqual("Pledge_1-2.3 x", PlayerName.Clean("Pledge_1-2.3 x"));

        [Test]
        public void PlayerName_DropsMarkupAndSymbols()
        {
            Assert.AreEqual("Pledge", PlayerName.Clean("Pledge!@#$%^&*()"));
            Assert.AreEqual("bboldb", PlayerName.Clean("<b>bold</b>"), "tags lose their < / > so they can't style the name");
        }

        [Test]
        public void PlayerName_CutToMaxLength()
        {
            string name = PlayerName.Clean(new string('a', 40));
            Assert.AreEqual(PlayerName.MaxLength, name.Length);
        }

        [Test]
        public void PlayerName_OnlySymbols_IsEmpty() => Assert.AreEqual("", PlayerName.Clean("<<<>>>!!!"));

        [Test]
        public void Chat_NullOrEmpty_IsEmpty()
        {
            Assert.AreEqual("", TextChat.Clean(null));
            Assert.AreEqual("", TextChat.Clean(""));
        }

        [Test]
        public void Chat_StripsAngleBracketsSoRichTextCantInject() =>
            Assert.AreEqual("color=redhi/color", TextChat.Clean("<color=red>hi</color>"));

        [Test]
        public void Chat_HasNoAngleBracketsOrControlCharacters()
        {
            string cleaned = TextChat.Clean("a<b>\nc\td\u0007e");
            StringAssert.DoesNotContain("<", cleaned);
            StringAssert.DoesNotContain(">", cleaned);
            foreach (char c in cleaned) Assert.IsFalse(char.IsControl(c), $"control character {(int)c} kept");
        }

        [Test]
        public void Chat_CutToMaxLength() =>
            Assert.AreEqual(TextChat.MaxLength, TextChat.Clean(new string('x', TextChat.MaxLength + 50)).Length);
    }
}
