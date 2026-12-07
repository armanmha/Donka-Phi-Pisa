using DonkaPhiPisa.Inventory;
using NUnit.Framework;
using UnityEngine;

namespace DonkaPhiPisa.Tests
{
    /// The network only sends item IDs, every game turns an ID back into its ItemData
    
    public class ItemDatabaseTests
    {
        [Test]
        public void UnknownID_IsNotFound()
        {
            Assert.IsNull(ItemDatabase.Find("not a real item"));
        }

        [Test]
        public void EmptyID_IsNotFound()
        {
            Assert.IsNull(ItemDatabase.Find(""));
            Assert.IsNull(ItemDatabase.Find(null));
        }

        [Test]
        public void EveryItemAsset_IsFoundById()
        {
            foreach(ItemData item in Resources.LoadAll<ItemData>("Items"))
            {
                Assert.AreEqual(item, ItemDatabase.Find(item.itemId), $"{item.name} is not found by its ID {item.itemId}");
            }
        }
    }

}