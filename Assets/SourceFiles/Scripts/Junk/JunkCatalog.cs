using System;
using System.Collections.Generic;

namespace DonkaPhiPisa.Junk
{
    public enum JunkRarity { Common, Uncommon, Rare }

    /// <summary>One kind of party junk: what it's called and what it's worth to the brothers.</summary>
    public readonly struct JunkInfo
    {
        public readonly string id;
        public readonly string name;     // "Red Cup"
        public readonly string one;      // "a red cup" (for the wanted list)
        public readonly string many;     // "red cups"
        public readonly int rep;         // brought back normally
        public readonly int listRep;     // brought back while it's on tonight's wanted list
        public readonly JunkRarity rarity;
        public readonly bool spawns;     // scattered on the map (false = a frat cooler leftover that just counts)

        public JunkInfo(string id, string name, string one, string many, int rep, int listRep, JunkRarity rarity, bool spawns = true)
        {
            this.id = id;
            this.name = name;
            this.one = one;
            this.many = many;
            this.rep = rep;
            this.listRep = listRep;
            this.rarity = rarity;
            this.spawns = spawns;
        }
    }

    /// <summary>What buying something gives you.</summary>
    public enum ShopKind
    {
        Item,      // an item in your inventory
        Upgrade,   // a change to you that lasts the whole run (the better flashlight)
        LostPaddle, // a dead teammate's paddle that nobody carried out (the Camp's shop only)
    }

    /// <summary>Something the brothers sell in the van (the Pledge Commissary). Design: "Van Shop Items".</summary>
    public readonly struct ShopEntry
    {
        public readonly string itemId, name, why;
        public readonly int price;
        public readonly ShopKind kind;
        public readonly int count;         // how many you get (the walkie-talkies come as a pair)
        public readonly int stockPerRun;   // 0 = as many as you like; 1 = one for the whole team, all run
        public readonly bool swats;        // can be paid for in paddle swats when the team's short
        public readonly string looksLike;  // whose model goes on the shelf, if not its own (an upgrade has no item)
        public readonly bool campOnly;     // only on the Camp van's shelves

        public ShopEntry(string itemId, string name, int price, string why, ShopKind kind = ShopKind.Item, int count = 1,
            int stockPerRun = 0, bool swats = true, string looksLike = null, bool campOnly = false)
        {
            this.itemId = itemId;
            this.name = name;
            this.price = price;
            this.why = why;
            this.kind = kind;
            this.count = count;
            this.stockPerRun = stockPerRun;
            this.swats = swats;
            this.looksLike = looksLike;
            this.campOnly = campOnly;
        }

        /// <summary>Paddle swats it costs when the wallet can't cover it: cheap 1, mid-priced 2, expensive 3.</summary>
        public int Swats => JunkCatalog.SwatsFor(price);
    }

    /// <summary>One line of the brothers' wanted list: "3 red cups".</summary>
    [Serializable]
    public struct WantedEntry
    {
        public string itemId;
        public int count;
    }

    /// <summary>One line of the haul count on the ride: "Trophy (wanted) +45".</summary>
    [Serializable]
    public struct HaulLine
    {
        public string label;
        public int rep;
    }

    /// <summary>
    /// The party junk, the shop and the rep maths (design: "Party Junk, Rep &amp; the Van Shop").
    /// Pure data and pure functions, so it's unit-tested (JunkCatalogTests). Values are starting guesses for playtesting.
    /// </summary>
    public static class JunkCatalog
    {
        public const int ObjectiveRep = 20, FullListBonus = 25, AliveRep = 5;
        /// <summary>Rep for each hazing minigame a pledge passes (the brothers respect that).</summary>
        public const int HazingRep = 2;

        /// <summary>One swat takes this much of a player's max health.</summary>
        public const float SwatFraction = 0.2f;

        public const string SparePaddleId = "spare_paddle";

        public static readonly JunkInfo[] Junk =
        {
            new JunkInfo("beer_can", "Beer Can", "a beer can", "beer cans", 2, 10, JunkRarity.Common),
            new JunkInfo("red_cup", "Red Cup", "a red cup", "red cups", 1, 6, JunkRarity.Common),
            new JunkInfo("energy_drink", "Energy Drink", "an energy drink", "energy drinks", 4, 15, JunkRarity.Uncommon),
            new JunkInfo("gatorade", "Gatorade", "a Gatorade", "Gatorades", 5, 15, JunkRarity.Uncommon),
            new JunkInfo("someones_wallet", "Someone's Wallet", "someone's wallet", "wallets", 8, 25, JunkRarity.Uncommon),
            new JunkInfo("frat_jacket", "Lost Frat Jacket", "a lost frat jacket", "frat jackets", 8, 30, JunkRarity.Uncommon),
            new JunkInfo("disposable_camera", "Disposable Camera", "a disposable camera", "disposable cameras", 10, 30, JunkRarity.Rare),
            new JunkInfo("trophy", "Trophy", "a trophy", "trophies", 15, 45, JunkRarity.Rare),

            // the frat cooler's party leftovers count too, for a little rep
            new JunkInfo("tp_roll", "TP Roll", "a TP roll", "TP rolls", 2, 8, JunkRarity.Common, spawns: false),
            new JunkInfo("ping_pong_ball", "Ping Pong Ball", "a ping pong ball", "ping pong balls", 1, 4, JunkRarity.Common, spawns: false),
            new JunkInfo("basketball", "Basketball", "a basketball", "basketballs", 3, 10, JunkRarity.Common, spawns: false),
            new JunkInfo("fermented_donkey_juice", "Donkey Juice", "a donkey juice", "donkey juices", 3, 10, JunkRarity.Common, spawns: false),
        };

        public const string BetterFlashlightId = "better_flashlight", FoundersPaddleId = "founders_paddle",
            WalkieTalkieId = "walkie_talkie", PaddleTapeId = "paddle_tape", FireworkId = "firework",
            LostPaddleId = "lost_paddle";

        /// <summary>The first version of the van shop (Paolo's "Van Shop Items": 8 items to build and balance first).</summary>
        public static readonly ShopEntry[] Shop =
        {
            new ShopEntry("battery", "Battery", 10, "Full flashlight charge"),
            new ShopEntry(BetterFlashlightId, "Better Flashlight", 60, "Brighter, wider beam that lasts longer. Yours all run",
                ShopKind.Upgrade, looksLike: "flashlight"),
            new ShopEntry(PaddleTapeId, "Paddle Tape", 15, "Duct tape that patches your paddle: heals some health"),
            new ShopEntry("energy_drink", "Energy Drink", 15, "Short sprint boost"),
            new ShopEntry("tp_roll", "TP Roll", 12, "Mark paths, slow things down"),
            new ShopEntry(WalkieTalkieId, "Walkie-Talkies", 40, "A pair: talk to whoever has the other one, anywhere on the map",
                count: 2),
            new ShopEntry(FireworkId, "Firework Launcher", 20, "20 firework rockets: left-click fires one. Scares off the Wendigo, dazes frat brothers",
                count: 20),
            new ShopEntry(FoundersPaddleId, "Founder's Paddle", 150, "Slam it down: every dead teammate rises, and everyone's fired up for 30 s",
                stockPerRun: 1, swats: false),
            new ShopEntry(LostPaddleId, "Lost Paddle", 40, "A dead teammate's paddle nobody carried out. Hang it on the Paddle Tree",
                ShopKind.LostPaddle, looksLike: "revive_paddle", campOnly: true),
        };

        public static bool TryGet(string id, out JunkInfo info)
        {
            foreach (JunkInfo j in Junk)
                if (j.id == id) { info = j; return true; }
            info = default;
            return false;
        }

        public static bool IsJunk(string id) => TryGet(id, out _);

        public static bool TryGetShop(string id, out ShopEntry entry)
        {
            foreach (ShopEntry s in Shop)
                if (s.itemId == id) { entry = s; return true; }
            entry = default;
            return false;
        }

        public static int SwatsFor(int price) => price <= 15 ? 1 : price <= 35 ? 2 : 3;

        /// <summary>Health a number of swats takes from a player with this much max health (at least 1 each).</summary>
        public static int SwatDamage(int swats, int maxHealth) => swats * Math.Max(1, (int)Math.Round(maxHealth * SwatFraction));

        /// <summary>Whether a player can pay with swats: nobody swats themselves to death, the shop stops at 1 health.</summary>
        public static bool CanTakeSwats(int health, int swats, int maxHealth) => health - SwatDamage(swats, maxHealth) >= 1;

        // ---------------- the wanted list ----------------

        /// <summary>"a trophy, 3 red cups and a lost frat jacket".</summary>
        public static string Describe(IReadOnlyList<WantedEntry> wanted)
        {
            if (wanted == null || wanted.Count == 0) return "";
            var parts = new List<string>();
            foreach (WantedEntry w in wanted)
            {
                if (!TryGet(w.itemId, out JunkInfo j)) continue;
                parts.Add(w.count <= 1 ? j.one : $"{w.count} {j.many}");
            }
            if (parts.Count <= 1) return parts.Count == 1 ? parts[0] : "";
            return string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        public static int WantedTotal(IReadOnlyList<WantedEntry> wanted)
        {
            int total = 0;
            if (wanted != null) foreach (WantedEntry w in wanted) total += Math.Max(0, w.count);
            return total;
        }

        /// <summary>How many of the wanted items are covered by what the team has (each line counts up to its amount).</summary>
        public static int WantedHave(IReadOnlyList<WantedEntry> wanted, IDictionary<string, int> have)
        {
            int n = 0;
            if (wanted == null || have == null) return 0;
            foreach (WantedEntry w in wanted)
                if (have.TryGetValue(w.itemId, out int c)) n += Math.Min(c, w.count);
            return n;
        }

        /// <summary>
        /// The brothers name 2-4 of the junk that actually spawned on this map (so the list is always possible).
        /// Common junk can be asked for up to 3 at a time, if that many spawned.
        /// </summary>
        public static List<WantedEntry> RollWanted(IDictionary<string, int> spawned, Random rng)
        {
            var list = new List<WantedEntry>();
            if (spawned == null) return list;
            var candidates = new List<string>();
            foreach (JunkInfo j in Junk)
                if (j.spawns && spawned.TryGetValue(j.id, out int c) && c > 0) candidates.Add(j.id);
            if (candidates.Count == 0) return list;

            int want = Math.Min(candidates.Count, rng.Next(2, 5));
            for (int i = 0; i < want; i++)
            {
                int k = rng.Next(candidates.Count);
                string id = candidates[k];
                candidates.RemoveAt(k);
                TryGet(id, out JunkInfo j);
                int count = 1;
                if (j.rarity == JunkRarity.Common) count = rng.Next(1, Math.Min(3, spawned[id]) + 1);
                list.Add(new WantedEntry { itemId = id, count = count });
            }
            return list;
        }

        // ---------------- counting the haul ----------------

        /// <summary>
        /// The rep for what's in the van when it leaves, line by line (shown ticking up on the ride).
        /// <paramref name="haul"/> = junk id -> how many are in the van (in living players' pockets or set down inside).
        /// </summary>
        public static List<HaulLine> CountHaul(IDictionary<string, int> haul, IReadOnlyList<WantedEntry> wanted, bool objectiveDone,
            int alive, out int total)
        {
            var lines = new List<HaulLine>();
            var left = new Dictionary<string, int>();
            if (haul != null)
                foreach (KeyValuePair<string, int> pair in haul)
                    if (pair.Value > 0 && IsJunk(pair.Key)) left[pair.Key] = pair.Value;

            if (objectiveDone) lines.Add(new HaulLine { label = "Finished the night's work", rep = ObjectiveRep });

            // wanted items first, at their list value
            bool fullList = wanted != null && wanted.Count > 0;
            if (wanted != null)
                foreach (WantedEntry w in wanted)
                {
                    if (!TryGet(w.itemId, out JunkInfo j)) continue;
                    left.TryGetValue(w.itemId, out int have);
                    int delivered = Math.Min(have, w.count);
                    if (delivered < w.count) fullList = false;
                    if (delivered <= 0) continue;
                    left[w.itemId] = have - delivered;
                    lines.Add(new HaulLine { label = Label(j, delivered) + " (wanted)", rep = delivered * j.listRep });
                }
            if (fullList) lines.Add(new HaulLine { label = "The whole list", rep = FullListBonus });

            // everything else at its base value, in catalog order
            foreach (JunkInfo j in Junk)
            {
                if (!left.TryGetValue(j.id, out int n) || n <= 0) continue;
                lines.Add(new HaulLine { label = Label(j, n), rep = n * j.rep });
            }

            if (alive > 0) lines.Add(new HaulLine { label = alive == 1 ? "1 pledge made it" : $"{alive} pledges made it", rep = alive * AliveRep });

            total = 0;
            foreach (HaulLine l in lines) total += l.rep;
            return lines;
        }

        private static string Label(JunkInfo j, int n) => n == 1 ? j.name : $"{j.name} x{n}";
    }
}
