using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    /// <summary>
    /// One of the goods on the shelves behind the van's back doors. Look at it and press E to buy it with the team's rep.
    /// If the team can't cover it, E offers paddle swats instead and a second E (within a few seconds) takes them.
    /// The host checks and does the buying (VanShop). Set out by VanShopShelves.
    /// </summary>
    public class VanShopItem : MonoBehaviour, IInteractable, ILocalInteractable, IHasDetails
    {
        private const float ConfirmSeconds = 4f;

        public ShopEntry entry;

        /// <summary>A lost paddle slot: the dead teammate it's for (set by VanShopShelves).</summary>
        public PlayerHealth forPlayer;

        private string What => forPlayer != null ? $"{DonkaPhiPisa.Networking.PlayerRoster.NameOf(forPlayer.GetComponentInParent<NetworkIdentity>())}'s Paddle"
            : entry.count > 1 ? $"{entry.name} (x{entry.count})" : entry.name;
        private uint ForNetId => forPlayer != null && forPlayer.GetComponentInParent<NetworkIdentity>() is NetworkIdentity id && id != null ? id.netId : 0;
        private float _askedAt = -100f;

        private bool Asking => Time.unscaledTime - _askedAt < ConfirmSeconds;
        private bool Affordable => TeamRep.Rep >= entry.price;

        public bool CanInteract(PlayerInteractor player) => VanShop.OpenVan() != null && !WantedNoteReader.Reading;

        /// <summary>The E prompt: the price if the team can afford it, otherwise rep only, the swats on offer, or the swat confirmation.</summary>
        public string GetPrompt(PlayerInteractor player)
        {
            string what = What;
            if (entry.kind == ShopKind.Upgrade && FlashlightUpgrades.LocalHas) return $"{entry.name}: you've already got it";
            if (Affordable) return $"Buy {what}: {entry.price} rep (team has {TeamRep.Rep})";
            if (!entry.swats) return $"{what}: {entry.price} rep (team has {TeamRep.Rep}). Rep only";
            string swats = VanShop.Swats(entry.Swats);
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null || health.isDead || !JunkCatalog.CanTakeSwats(health.health, entry.Swats, health.maxHealth))
                return $"{what}: {entry.price} rep (team has {TeamRep.Rep}). Your paddle can't take {swats}";
            if (Asking) return $"Take {swats} for the {entry.name}? Your paddle: {health.health}/{health.maxHealth}";
            return $"{what}: {entry.price} rep (team has {TeamRep.Rep}). Pay in {swats} instead";
        }

        public void ServerInteract(PlayerInteractor player) { } // buying goes through VanShop's own message

        /// <summary>The card while you look at it: what it does, how to use it, what it costs, and any limits.</summary>
        public bool GetDetails(PlayerInteractor player, out string title, out (string text, DetailKind kind)[] lines)
        {
            title = entry.count > 1 ? $"{entry.name}  x{entry.count}" : entry.name;
            var list = new System.Collections.Generic.List<(string, DetailKind)>();
            if (!string.IsNullOrEmpty(entry.why)) list.Add((entry.why + ".", DetailKind.Normal));
            string how = HowToUse(entry.itemId);
            if (how != null) list.Add((how, DetailKind.Hint));

            string cost = $"{entry.price} rep";
            if (entry.swats) cost += $"   or   {VanShop.Swats(entry.Swats)}";
            else cost += "   (rep only)";
            list.Add((cost, DetailKind.Price));
            if (entry.stockPerRun == 1) list.Add(("Only one for the whole team, all run.", DetailKind.Warning));
            if (entry.kind == ShopKind.Upgrade && FlashlightUpgrades.LocalHas) list.Add(("You've already got it.", DetailKind.Warning));
            lines = list.ToArray();
            return true;
        }

        /// <summary>How you use it, with your own keys.</summary>
        private static string HowToUse(string itemId)
        {
            string use = DonkaPhiPisa.UI.Keybinds.KeyName(DonkaPhiPisa.UI.GameAction.Flashlight);
            string swap = DonkaPhiPisa.UI.Keybinds.KeyName(DonkaPhiPisa.UI.GameAction.Reload);
            switch (itemId)
            {
                case "battery": return $"Press {swap} to swap it into your flashlight.";
                case JunkCatalog.BetterFlashlightId: return "An upgrade to your own flashlight, for the rest of the run.";
                case JunkCatalog.PaddleTapeId: return $"Hold it and hold {use} to patch up: +{JunkUses.PaddleTapeHeal} health.";
                case "energy_drink": return $"Hold it and hold {use} to drink: {JunkUses.EnergyBoostSeconds:0} s of sprinting that never tires you.";
                case "tp_roll": return $"Hold {use} to throw: leaves a paper trail, and the noise draws frat brothers.";
                case JunkCatalog.WalkieTalkieId: return "Give one to a teammate: you hear each other anywhere on the map.";
                case JunkCatalog.FireworkId: return "Left-click fires a rocket, right-click aims.";
                case JunkCatalog.FoundersPaddleId: return $"Hold it and hold {use} to slam it down (not while something's on you).";
                default: return null;
            }
        }

        /// <summary>
        /// E: buys with rep if the team can afford it; otherwise the first E asks about swats and a second E within a few seconds takes them.
        /// </summary>
        public void LocalInteract(PlayerInteractor player)
        {
            if (Affordable)
            {
                NetworkClient.Send(new ShopBuyMessage { itemId = entry.itemId, swats = false, forPlayer = ForNetId });
                return;
            }
            if (!entry.swats) return; // rep only
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null || health.isDead || !JunkCatalog.CanTakeSwats(health.health, entry.Swats, health.maxHealth)) return;
            if (!Asking)
            {
                _askedAt = Time.unscaledTime; // the brother holds it up: press E again to take the swats
                return;
            }
            _askedAt = -100f;
            NetworkClient.Send(new ShopBuyMessage { itemId = entry.itemId, swats = true, forPlayer = ForNetId });
        }
    }
}
