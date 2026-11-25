using System.Collections.Generic;
using DonkaPhiPisa.Flashlight;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Junk
{
    // Server -> everyone: whose flashlights are the better ones (by player object)
    public struct FlashlightUpgradeMessage : NetworkMessage
    {
        public uint[] netIds;
    }

    /// <summary>
    /// The Better Flashlight from the van shop: a brighter, wider beam whose battery lasts twice as long. It's an upgrade
    /// to your own flashlight, not an item, and it stays with you for the whole run (remembered by connection, since
    /// your player is made fresh on every map). Every game makes upgraded players' beams stronger; the host makes their
    /// batteries last longer. Creates itself; no scene setup.
    /// </summary>
    public class FlashlightUpgrades : MonoBehaviour
    {
        public const float Brighter = 1.6f, Further = 1.4f, Wider = 1.3f, LastsLonger = 2f;

        private static FlashlightUpgrades _instance;
        private static readonly HashSet<int> Upgraded = new HashSet<int>();     // server: connection ids
        private static readonly HashSet<uint> UpgradedPlayers = new HashSet<uint>(); // everyone: player netIds
        private readonly HashSet<PlayerFlashlight> _applied = new HashSet<PlayerFlashlight>();
        private bool _clientHooked;
        private string _lastSent;
        private float _nextSend;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject("Flashlight Upgrades");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<FlashlightUpgrades>();
        }

        /// <summary>This game's player has the better flashlight.</summary>
        public static bool LocalHas => NetworkClient.localPlayer != null &&
            NetworkClient.localPlayer.GetComponentInChildren<PlayerFlashlight>() is PlayerFlashlight f && UpgradedPlayers.Contains(f.netId);

        public static bool ServerHas(NetworkConnectionToClient conn) => conn != null && Upgraded.Contains(conn.connectionId);

        [Server]
        public static void ServerGrant(NetworkConnectionToClient conn)
        {
            if (conn != null) Upgraded.Add(conn.connectionId);
        }

        public static void ServerReset() => Upgraded.Clear();

        private void Update()
        {
            if (NetworkServer.active) ServerUpdate();
            if (!NetworkClient.active)
            {
                _clientHooked = false;
                UpgradedPlayers.Clear();
                return;
            }
            if (!_clientHooked)
            {
                NetworkClient.ReplaceHandler<FlashlightUpgradeMessage>(msg =>
                {
                    UpgradedPlayers.Clear();
                    if (msg.netIds != null) UpgradedPlayers.UnionWith(msg.netIds);
                });
                _clientHooked = true;
            }
            ApplyToFlashlights();
        }

        /// <summary>Server: tells everyone whose flashlights are upgraded (player objects change every map).</summary>
        private void ServerUpdate()
        {
            var ids = new List<uint>();
            foreach (PlayerFlashlight f in PlayerFlashlight.ServerFlashlights)
            {
                if (f == null || f.connectionToClient == null || !Upgraded.Contains(f.connectionToClient.connectionId)) continue;
                ids.Add(f.netId);
            }
            ids.Sort();
            string key = string.Join(",", ids);
            if (key == _lastSent && Time.unscaledTime < _nextSend) return;
            _lastSent = key;
            _nextSend = Time.unscaledTime + 3f;
            var msg = new FlashlightUpgradeMessage { netIds = ids.ToArray() };
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null && conn.isAuthenticated) conn.Send(msg);
        }

        /// <summary>Every game: the upgraded players' flashlights get the stronger beam (once each); the host's, the longer battery.</summary>
        private void ApplyToFlashlights()
        {
            if (UpgradedPlayers.Count == 0) return;
            _applied.RemoveWhere(f => f == null);
            foreach (PlayerFlashlight f in FindObjectsByType<PlayerFlashlight>(FindObjectsSortMode.None))
            {
                if (f == null || _applied.Contains(f) || !UpgradedPlayers.Contains(f.netId)) continue;
                _applied.Add(f);
                f.intensity *= Brighter;
                f.range *= Further;
                f.spotAngle = Mathf.Min(120f, f.spotAngle * Wider);
                if (f.isServer) f.batteryLife *= LastsLonger;
                // the beam is already built: widen it too
                foreach (Light l in f.GetComponentsInChildren<Light>(true))
                {
                    if (l.type != LightType.Spot) continue;
                    l.range = f.range;
                    l.spotAngle = f.spotAngle;
                    l.innerSpotAngle = f.spotAngle * 0.55f;
                }
            }
        }
    }
}
