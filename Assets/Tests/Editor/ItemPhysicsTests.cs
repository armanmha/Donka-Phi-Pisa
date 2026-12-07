using System.Security.Permissions;
using DonkaPhiPisa.Inventory;
using GLTFast.Schema;
using NUnit.Framework;

namespace DonkaPhiPisa.Tests
{
    //Each item falls by its own weight, tests how the items is picked up/dropped

    public class ItemPhysicsTests
    {
        private const float Tolerance = 0.001f;

        [Test]
        public void NormalWeightNormalGravity_Test()
        {
            Assert.AreEqual(1f, ItemPhysics.GravityScale(ItemPhysics.NormalWeight), Tolerance);
        }

        [Test]
        public void WeightLessLightestGravity_Test()
        {
            Assert.AreEqual(ItemPhysics.LightestGravity, ItemPhysics.GravityScale(0f), Tolerance);
        }
        [Test]
        public void HeavyWeightHeaviestGravity_Test()
        {
            Assert.AreEqual(ItemPhysics.HeaviestGravity, ItemPhysics.GravityScale(ItemPhysics.HeavyWeight), Tolerance);
        }

        [Test]
        public void HeaviestWeightHeaviestGravity_Test()
        {
            Assert.AreEqual(ItemPhysics.HeaviestGravity, ItemPhysics.GravityScale(50f), Tolerance);
        }

        [Test]
        public void NegativeWeightWeightLess_Test()
        {
            Assert.AreEqual(ItemPhysics.LightestGravity, ItemPhysics.GravityScale(-1f), Tolerance);
        }

        [Test]
        public void HeavierItemsTest()
        {
            for (float weight = 0f; weight < 5f; weight += 0.25f)
            {
                Assert.LessOrEqual(ItemPhysics.GravityScale(weight), ItemPhysics.GravityScale(weight + 0.25f),
                $"an item of {weight + 0.25f} kg falls slower than one of {weight} kg");
            }
        }
    }
}