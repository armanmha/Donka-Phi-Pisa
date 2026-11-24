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
        private float _askedAt = -100f;

        private bool Asking => Time.unscaledTime - _askedAt < ConfirmSeconds;
        private bool Affordable => TeamRep.Rep >= entry.price;

        public bool CanInteract(PlayerInteractor player) => VanShop.OpenVan() != null && !WantedNoteReader.Reading;

        public string GetPrompt(PlayerInteractor player)
        {
            string what = entry.itemId == JunkCatalog.SparePaddleId ? $"{entry.name} (one more revive next map)" : entry.name;
            if (Affordable) return $"Buy {what}: {entry.price} rep (team has {TeamRep.Rep})";
            string swats = VanShop.Swats(entry.Swats);
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null || health.isDead || !JunkCatalog.CanTakeSwats(health.health, entry.Swats, health.maxHealth))
                return $"{what}: {entry.price} rep (team has {TeamRep.Rep}). Your paddle can't take {swats}";
            if (Asking) return $"Take {swats} for the {entry.name}? Your paddle: {health.health}/{health.maxHealth}";
            return $"{what}: {entry.price} rep (team has {TeamRep.Rep}). Pay in {swats} instead";
        }

        public void ServerInteract(PlayerInteractor player) { } // buying goes through VanShop's own message

        public void LocalInteract(PlayerInteractor player)
        {
            if (Affordable)
            {
                NetworkClient.Send(new ShopBuyMessage { itemId = entry.itemId, swats = false });
                return;
            }
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null || health.isDead || !JunkCatalog.CanTakeSwats(health.health, entry.Swats, health.maxHealth)) return;
            if (!Asking)
            {
                _askedAt = Time.unscaledTime; // the brother holds it up: press E again to take the swats
                return;
            }
            _askedAt = -100f;
            NetworkClient.Send(new ShopBuyMessage { itemId = entry.itemId, swats = true });
        }
    }
}
