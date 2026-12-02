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
    public class VanShopItem : MonoBehaviour, IInteractable, ILocalInteractable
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
