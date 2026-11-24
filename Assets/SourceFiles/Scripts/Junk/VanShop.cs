using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Inventory;
using DonkaPhiPisa.Networking;
using DonkaPhiPisa.Props;
using DonkaPhiPisa.UI;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    // Client -> server
    public struct ShopBuyMessage : NetworkMessage
    {
        public string itemId;
        public bool swats; // pay with paddle swats instead of rep
    }

    // Server -> everyone: something was just bought at the van (the till rings)
    public struct ShopSoldMessage : NetworkMessage { }

    // Server -> the buyer: they just took this many swats (crack, flash)
    public struct ShopSwatMessage : NetworkMessage
    {
        public int swats;
    }

    /// <summary>
    /// The Pledge Commissary: the brothers' shop behind the Pledge Van's back doors. It opens at the start of every map,
    /// once the van has dropped the team off (PledgeVan's phases), and closes when everyone has walked off.
    ///  - What you can spend is the rep you earned last round: junk in your pockets is handed over when you board the
    ///    van at the exit (wanted items at list value, the full-list bonus once it's all in).
    ///  - Look at something on the shelves and press E to buy it with the team's rep. Broke? Press E twice to take
    ///    paddle swats instead (about 20% of your max health each; never below 1 health).
    ///  - Bought things go straight into your inventory, and what you hold rides with you to the next map.
    /// The host checks everything; this has the messages, the server side, the swat's crack and flash, and the
    /// centre-screen notices ("THE SHOP IS OPEN"). The goods are VanShopShelves / VanShopItem. Creates itself.
    /// </summary>
    public class VanShop : MonoBehaviour
    {
        /// <summary>How close to the back of the van you have to be to shop (m).</summary>
        public const float Reach = 4.5f;

        private static VanShop _instance;
        private bool _serverHooked, _clientHooked;
        private static float _flashAt = -100f;
        private static AudioClip _crack;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Van Shop");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<VanShop>();
        }

        /// <summary>The van whose shop is open right now (every game), or null.</summary>
        public static PledgeVan OpenVan()
        {
            PledgeVan van = FindAnyObjectByType<PledgeVan>();
            return van != null && van.ShopOpen ? van : null;
        }

        private void Update()
        {
            if (!NetworkServer.active) _serverHooked = false;
            else if (!_serverHooked)
            {
                NetworkServer.ReplaceHandler<ShopBuyMessage>(OnBuy);
                _serverHooked = true;
            }

            if (!NetworkClient.active) _clientHooked = false;
            else if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<ShopSwatMessage>(OnSwat);
                NetworkClient.ReplaceHandler<ShopSoldMessage>(_ => OnSold());
                _clientHooked = true;
            }
        }

        // =====================================================================
        // Server
        // =====================================================================

        /// <summary>The player behind a connection, if they're alive and at the back of an open shop.</summary>
        private static bool AtShop(NetworkConnectionToClient conn, out PledgeVan van, out PlayerHealth health, out PlayerInventory inventory)
        {
            van = OpenVan();
            health = conn.identity != null ? conn.identity.GetComponentInChildren<PlayerHealth>() : null;
            inventory = health != null ? health.GetComponent<PlayerInventory>() : null;
            if (van == null || health == null || inventory == null || health.isDead) return false;
            return Vector3.Distance(health.transform.position, van.ShopPoint) <= Reach;
        }

        private static void OnBuy(NetworkConnectionToClient conn, ShopBuyMessage msg)
        {
            if (!AtShop(conn, out _, out PlayerHealth health, out PlayerInventory inventory)) return;
            if (!JunkCatalog.TryGetShop(msg.itemId, out ShopEntry entry)) return;
            bool spare = entry.itemId == JunkCatalog.SparePaddleId;
            ItemData item = spare ? null : ItemDatabase.Get(entry.itemId);
            if (!spare && (item == null || !HasRoom(inventory, item)))
            {
                inventory.TargetShowMessage(item == null ? "The brothers are out of that." : "No room in your pockets.");
                return;
            }

            string who = PlayerRoster.ServerNameOf(conn);
            int swats = entry.Swats;
            if (!msg.swats)
            {
                if (!TeamRep.ServerTrySpend(entry.price))
                {
                    inventory.TargetShowMessage($"Not enough rep ({TeamRep.ServerRep}/{entry.price}).");
                    return;
                }
            }
            else
            {
                if (!JunkCatalog.CanTakeSwats(health.health, swats, health.maxHealth))
                {
                    inventory.TargetShowMessage($"Your paddle can't take {Swats(swats)}.");
                    return;
                }
                health.health -= JunkCatalog.SwatDamage(swats, health.maxHealth);
                conn.Send(new ShopSwatMessage { swats = swats });
            }

            if (spare)
            {
                MapCarryOver.ServerAddSpareHook();
                inventory.TargetShowMessage("Spare paddle: one more hook on the next Paddle Tree.");
            }
            else
            {
                inventory.TryAdd(item, 1);
                inventory.TargetShowMessage(msg.swats ? $"{entry.name}: paid in swats." : $"{entry.name}: {entry.price} rep.");
            }
            NetworkServer.SendToAll(new ShopSoldMessage()); // the till rings at the van, for everyone nearby
            Debug.Log($"[Shop] {who} bought {entry.name} " + (msg.swats ? $"for {Swats(swats)}." : $"for {entry.price} rep ({TeamRep.ServerRep} left)."));
        }

        /// <summary>Server: takes every piece of junk out of an inventory and turns it into rep. Returns the rep.</summary>
        [Server]
        public static int ServerHandIn(PlayerInventory inventory, out List<HaulLine> lines)
        {
            var junk = new Dictionary<string, int>();
            for (int i = 0; i < inventory.slots.Count; i++)
            {
                InventorySlot slot = inventory.slots[i];
                if (slot.IsEmpty || !JunkCatalog.IsJunk(slot.itemId)) continue;
                junk.TryGetValue(slot.itemId, out int n);
                junk[slot.itemId] = n + slot.count;
                inventory.TryRemoveFromSlot(i, slot.count);
            }
            lines = TeamRep.ServerHandIn(junk, out int total);
            return total;
        }

        /// <summary>Server: the van is leaving. Junk still in the pockets of everyone inside is handed over.</summary>
        [Server]
        public static void ServerHandInEveryone(PledgeVan van)
        {
            foreach (PlayerHealth p in PlayerHealth.ServerPlayers)
            {
                if (p == null || p.isDead || !van.InZone(p.transform.position + Vector3.up * 0.9f)) continue;
                if (p.GetComponent<PlayerInventory>() is PlayerInventory inventory) ServerHandIn(inventory, out _);
            }
        }

        private static bool HasRoom(PlayerInventory inventory, ItemData item)
        {
            foreach (InventorySlot slot in inventory.slots)
            {
                if (slot.IsEmpty) return true;
                if (slot.itemId == item.itemId && slot.count < Mathf.Max(1, item.maxStack)) return true;
            }
            return false;
        }

        public static string Swats(int n) => n == 1 ? "1 swat" : $"{n} swats";

        // =====================================================================
        // Client: notices, and a swat stings
        // =====================================================================

        private static string _noticeTitle, _noticeDetail;
        private static float _noticeAt = -100f;
        private const float NoticeSeconds = 5f;

        /// <summary>A big notice in the middle of the screen for a few seconds ("THE SHOP IS OPEN").</summary>
        public static void ShowNotice(string title, string detail)
        {
            _noticeTitle = title;
            _noticeDetail = detail;
            _noticeAt = Time.unscaledTime;
        }

        /// <summary>The cash register rings at the back of the van (Resources/Sounds/Shop/CashRegister).</summary>
        private static void OnSold()
        {
            PledgeVan van = FindAnyObjectByType<PledgeVan>();
            if (van != null) DonkaPhiPisa.Sound.SoundBank.Play("Shop/CashRegister", van.ShopPoint, 0.8f, 2f, 30f, delay: 0.15f);
        }

        private static void OnSwat(ShopSwatMessage msg)
        {
            _flashAt = Time.unscaledTime;
            _crack ??= MakeCrack();
            AudioSource.PlayClipAtPoint(_crack, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 1f);
        }

        private void OnGUI()
        {
            float f = 1f - (Time.unscaledTime - _flashAt) / 0.45f;
            if (f > 0f && !GameSettings.ReduceFlashing)
                HudTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(1f, 0.85f, 0.8f, 0.5f * f));

            float age = Time.unscaledTime - _noticeAt;
            if (age >= NoticeSeconds || PauseMenu.IsOpen || string.IsNullOrEmpty(_noticeTitle)) return;
            // fades in quickly, holds, fades out
            float a = Mathf.Clamp01(age / 0.4f) * Mathf.Clamp01((NoticeSeconds - age) / 0.8f);
            float s = HudTheme.Scale, y = Screen.height * 0.3f;
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            HudTheme.Text(new Rect(0, y, Screen.width, 60f * s), _noticeTitle, HudTheme.Heading(52f), HudTheme.White, 0.6f);
            if (!string.IsNullOrEmpty(_noticeDetail))
                HudTheme.Text(new Rect(0, y + 62f * s, Screen.width, 32f * s), _noticeDetail, HudTheme.Body(26f), HudTheme.WhiteDim);
            GUI.color = old;
        }

        /// <summary>A paddle swat: a sharp wooden crack with a thump under it.</summary>
        private static AudioClip MakeCrack()
        {
            const int rate = 44100;
            const float length = 0.5f;
            int n = (int)(rate * length);
            var data = new float[n];
            var rng = new System.Random(13);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float snap = white * Mathf.Exp(-t * 55f);
                float wood = Mathf.Sin(t * Mathf.PI * 2f * 420f) * Mathf.Exp(-t * 30f) * 0.6f;
                float thump = Mathf.Sin(t * Mathf.PI * 2f * 90f) * Mathf.Exp(-t * 14f) * 0.7f;
                data[i] = Mathf.Clamp((snap + wood + thump) * 0.9f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("PaddleSwat", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
