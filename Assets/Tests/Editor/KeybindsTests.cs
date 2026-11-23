using System.Collections.Generic;
using System.Linq;
using DonkaPhiPisa.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DonkaPhiPisa.Tests
{
    public class KeybindsTests
    {
        // Keybinds saves to PlayerPrefs, which in the editor are this computer's real settings: put them back afterwards.
        private readonly Dictionary<string, int?> _saved = new Dictionary<string, int?>();

        private static string PrefKey(GameAction a) => "keybind." + a;

        [SetUp]
        public void SaveRealBindings()
        {
            _saved.Clear();
            foreach (GameAction a in Keybinds.All)
                _saved[PrefKey(a)] = PlayerPrefs.HasKey(PrefKey(a)) ? PlayerPrefs.GetInt(PrefKey(a)) : (int?)null;
            Keybinds.ResetToDefaults();
        }

        [TearDown]
        public void RestoreRealBindings()
        {
            foreach (var pair in _saved)
            {
                if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                else PlayerPrefs.DeleteKey(pair.Key);
            }
            PlayerPrefs.Save();
        }

        [Test]
        public void DefaultsMatchTheControlsScreen()
        {
            Assert.AreEqual(Key.E, Keybinds.Get(GameAction.Interact));
            Assert.AreEqual(Key.F, Keybinds.Get(GameAction.Flashlight));
            Assert.AreEqual(Key.T, Keybinds.Get(GameAction.Chat));
            Assert.AreEqual(Key.LeftShift, Keybinds.Get(GameAction.Sprint));
        }

        [Test]
        public void DefaultsNeverShareAKey()
        {
            var keys = Keybinds.All.Select(Keybinds.Get).ToList();
            Assert.AreEqual(keys.Count, keys.Distinct().Count(), "two actions start on the same key");
        }

        [Test]
        public void EveryActionHasALabel()
        {
            foreach (GameAction a in Keybinds.All) Assert.IsNotEmpty(Keybinds.Label(a), a.ToString());
        }

        [Test]
        public void TakingAnotherActionsKeySwapsThem()
        {
            Keybinds.Set(GameAction.Interact, Key.F); // F was Flashlight's

            Assert.AreEqual(Key.F, Keybinds.Get(GameAction.Interact));
            Assert.AreEqual(Key.E, Keybinds.Get(GameAction.Flashlight), "Flashlight should get Interact's old key");
        }

        [Test]
        public void RebindingToAFreeKeyChangesOnlyThatAction()
        {
            Keybinds.Set(GameAction.Chat, Key.Y);

            Assert.AreEqual(Key.Y, Keybinds.Get(GameAction.Chat));
            Assert.AreEqual(Key.E, Keybinds.Get(GameAction.Interact));
        }

        [Test]
        public void BindingToNoneIsIgnored()
        {
            Keybinds.Set(GameAction.Jump, Key.None);
            Assert.AreEqual(Key.Space, Keybinds.Get(GameAction.Jump));
        }

        [Test]
        public void RebindIsSaved()
        {
            Keybinds.Set(GameAction.Crouch, Key.Z);
            Assert.AreEqual((int)Key.Z, PlayerPrefs.GetInt(PrefKey(GameAction.Crouch)));
        }

        [Test]
        public void ResetPutsEverythingBack()
        {
            Keybinds.Set(GameAction.Interact, Key.F);
            Keybinds.Set(GameAction.Chat, Key.Y);
            Keybinds.ResetToDefaults();

            Assert.AreEqual(Key.E, Keybinds.Get(GameAction.Interact));
            Assert.AreEqual(Key.F, Keybinds.Get(GameAction.Flashlight));
            Assert.AreEqual(Key.T, Keybinds.Get(GameAction.Chat));
        }
    }
}
