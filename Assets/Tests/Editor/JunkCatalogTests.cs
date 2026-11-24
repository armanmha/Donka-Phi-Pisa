using System.Collections.Generic;
using DonkaPhiPisa.Junk;
using NUnit.Framework;

public class JunkCatalogTests
{
    private static int Total(List<HaulLine> lines)
    {
        int t = 0;
        foreach (HaulLine l in lines) t += l.rep;
        return t;
    }

    [Test]
    public void CountHaul_PaysBaseValueWhenNothingIsWanted()
    {
        var haul = new Dictionary<string, int> { { "beer_can", 2 }, { "trophy", 1 } };
        List<HaulLine> lines = JunkCatalog.CountHaul(haul, new List<WantedEntry>(), false, 0, out int total);
        Assert.AreEqual(2 * 2 + 15, total);
        Assert.AreEqual(total, Total(lines));
    }

    [Test]
    public void CountHaul_PaysListValueForWantedItemsAndBaseForExtras()
    {
        var haul = new Dictionary<string, int> { { "red_cup", 4 } };
        var wanted = new List<WantedEntry> { new WantedEntry { itemId = "red_cup", count = 3 } };
        JunkCatalog.CountHaul(haul, wanted, false, 0, out int total);
        // 3 wanted cups at 6, the 4th at 1, and the whole list is done (+25)
        Assert.AreEqual(3 * 6 + 1 + JunkCatalog.FullListBonus, total);
    }

    [Test]
    public void CountHaul_NoBonusForAPartList()
    {
        var haul = new Dictionary<string, int> { { "trophy", 1 } };
        var wanted = new List<WantedEntry>
        {
            new WantedEntry { itemId = "trophy", count = 1 },
            new WantedEntry { itemId = "someones_wallet", count = 1 },
        };
        JunkCatalog.CountHaul(haul, wanted, false, 0, out int total);
        Assert.AreEqual(45, total);
    }

    [Test]
    public void CountHaul_ObjectiveAndSurvivors()
    {
        JunkCatalog.CountHaul(new Dictionary<string, int>(), null, true, 3, out int total);
        Assert.AreEqual(JunkCatalog.ObjectiveRep + 3 * JunkCatalog.AliveRep, total);
    }

    [Test]
    public void CountHaul_IgnoresThingsThatArentJunk()
    {
        var haul = new Dictionary<string, int> { { "lighter", 1 }, { "paddle_piece_phi", 1 } };
        JunkCatalog.CountHaul(haul, null, false, 0, out int total);
        Assert.AreEqual(0, total);
    }

    [Test]
    public void RollWanted_OnlyNamesJunkThatSpawned()
    {
        var spawned = new Dictionary<string, int> { { "beer_can", 5 }, { "trophy", 1 }, { "gatorade", 1 } };
        for (int seed = 0; seed < 50; seed++)
        {
            List<WantedEntry> wanted = JunkCatalog.RollWanted(spawned, new System.Random(seed));
            Assert.That(wanted.Count, Is.InRange(2, 3));
            foreach (WantedEntry w in wanted)
            {
                Assert.IsTrue(spawned.ContainsKey(w.itemId));
                Assert.That(w.count, Is.InRange(1, spawned[w.itemId]));
            }
        }
    }

    [Test]
    public void RollWanted_EmptyWhenNothingSpawned()
    {
        Assert.AreEqual(0, JunkCatalog.RollWanted(new Dictionary<string, int>(), new System.Random(1)).Count);
    }

    [Test]
    public void Describe_ReadsLikeANote()
    {
        var wanted = new List<WantedEntry>
        {
            new WantedEntry { itemId = "trophy", count = 1 },
            new WantedEntry { itemId = "red_cup", count = 3 },
            new WantedEntry { itemId = "frat_jacket", count = 1 },
        };
        Assert.AreEqual("a trophy, 3 red cups and a lost frat jacket", JunkCatalog.Describe(wanted));
        Assert.AreEqual(5, JunkCatalog.WantedTotal(wanted));
    }

    [Test]
    public void WantedHave_CapsEachLineAtWhatsWanted()
    {
        var wanted = new List<WantedEntry> { new WantedEntry { itemId = "red_cup", count = 3 }, new WantedEntry { itemId = "trophy", count = 1 } };
        var have = new Dictionary<string, int> { { "red_cup", 7 } };
        Assert.AreEqual(3, JunkCatalog.WantedHave(wanted, have));
    }

    [Test]
    public void Swats_CheapMidAndExpensive()
    {
        Assert.AreEqual(1, JunkCatalog.SwatsFor(10));
        Assert.AreEqual(1, JunkCatalog.SwatsFor(15));
        Assert.AreEqual(2, JunkCatalog.SwatsFor(20));
        Assert.AreEqual(2, JunkCatalog.SwatsFor(35));
        Assert.AreEqual(3, JunkCatalog.SwatsFor(80));
        Assert.AreEqual(40, JunkCatalog.SwatDamage(2, 100));
    }

    [Test]
    public void Swats_NeverBelowOneHealth()
    {
        Assert.IsTrue(JunkCatalog.CanTakeSwats(21, 1, 100));
        Assert.IsFalse(JunkCatalog.CanTakeSwats(20, 1, 100));
        Assert.IsFalse(JunkCatalog.CanTakeSwats(55, 3, 100));
    }

    [Test]
    public void EveryShopItemIsPriced()
    {
        foreach (ShopEntry e in JunkCatalog.Shop) Assert.Greater(e.price, 0, e.name);
    }
}
