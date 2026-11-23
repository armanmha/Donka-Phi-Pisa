using System.Linq;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.NPC.Minigames;
using NUnit.Framework;
using UnityEngine;

namespace DonkaPhiPisa.Tests
{
    /// <summary>
    /// Checks the data the game is built from, so a broken item asset or a minigame that wasn't registered
    /// fails here instead of in the middle of a playtest.
    /// </summary>
    public class GameDataTests
    {
        private static ItemData[] Items => Resources.LoadAll<ItemData>("Items");

        [Test]
        public void ThereAreItems() => Assert.IsNotEmpty(Items, "no ItemData found in any Resources/Items folder");

        [Test]
        public void EveryItemHasAUniqueId()
        {
            foreach (ItemData item in Items) Assert.IsNotEmpty(item.itemId, $"{item.name} has no itemId");
            var duplicates = Items.GroupBy(i => i.itemId).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.IsEmpty(duplicates, "duplicate itemIds: " + string.Join(", ", duplicates));
        }

        [Test]
        public void EveryItemHasANameAndStacksAtLeastOne()
        {
            foreach (ItemData item in Items)
            {
                Assert.IsNotEmpty(item.displayName, $"{item.name} has no displayName");
                Assert.GreaterOrEqual(item.maxStack, 1, $"{item.name} maxStack");
            }
        }

        [Test]
        public void ThrowableItemsHaveSomethingToThrow()
        {
            foreach (ItemData item in Items.Where(i => i.throwable))
                Assert.IsNotNull(item.worldPrefab, $"{item.name} is throwable but has no worldPrefab");
        }

        [Test]
        public void ItemWorldPrefabsCanBePickedBackUp()
        {
            foreach (ItemData item in Items.Where(i => i.worldPrefab != null))
                Assert.IsNotNull(item.worldPrefab.GetComponentInChildren<WorldItem>(true),
                    $"{item.name}'s worldPrefab has no WorldItem, so it can't be picked up after it's dropped");
        }

        [Test]
        public void EveryMinigameIsARealHazingMinigame()
        {
            Assert.Greater(HazingMinigames.Count, 0);
            foreach (System.Type type in HazingMinigames.All)
            {
                Assert.IsTrue(typeof(HazingMinigame).IsAssignableFrom(type), $"{type.Name} isn't a HazingMinigame");
                Assert.IsFalse(type.IsAbstract, $"{type.Name} is abstract");
            }
            Assert.AreEqual(HazingMinigames.All.Length, HazingMinigames.All.Distinct().Count(), "a minigame is listed twice");
        }

        [Test]
        public void MinigameLookupOutOfRangeIsNull()
        {
            Assert.IsNull(HazingMinigames.Get(-1));
            Assert.IsNull(HazingMinigames.Get(HazingMinigames.Count));
            Assert.IsNotNull(HazingMinigames.Get(0));
        }
    }
}
