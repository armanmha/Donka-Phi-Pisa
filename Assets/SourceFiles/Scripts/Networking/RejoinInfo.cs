using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Networking
{
    /// <summary>
    /// How to get back into this game if you drop out (issue #267), shown at the bottom of the pause menu:
    ///   - Wi-Fi / IP game, hosting: your computer's address on the network (and the port if it isn't the usual one),
    ///     for friends to type into Join by IP.
    ///   - Wi-Fi / IP game, joined: the host's address you connected to.
    ///   - Online game: the lobby's name, to find again under Open Lobbies.
    /// </summary>
    public static class RejoinInfo
    {
        private static string _localIp;
        private static float _localIpAt = -999f;

        /// <summary>The line to show, or null when not in a game.</summary>
        public static string Line()
        {
            if (!NetworkClient.active && !NetworkServer.active) return null;

            if (!string.IsNullOrEmpty(OnlineLobbies.CurrentLobbyName))
                return $"Online lobby: {OnlineLobbies.CurrentLobbyName}  (rejoin from Open Lobbies)";

            string port = Transport.active is PortTransport p && p.Port != 7777 ? $":{p.Port}" : "";
            if (NetworkServer.active)
            {
                string ip = LocalIp();
                return ip != null ? $"Your address: {ip}{port}  (friends rejoin with Join by IP)" : null;
            }
            NetworkManager manager = NetworkManager.singleton;
            if (manager == null || string.IsNullOrEmpty(manager.networkAddress)) return null;
            string host = manager.networkAddress == "localhost" ? LocalIp() ?? "localhost" : manager.networkAddress;
            return $"Host's address: {host}{port}  (rejoin with Join by IP)";
        }

        /// <summary>This computer's IPv4 address on the local network (Wi-Fi or ethernet), looked up at most every 10 s.</summary>
        public static string LocalIp()
        {
            if (Time.unscaledTime - _localIpAt < 10f) return _localIp;
            _localIpAt = Time.unscaledTime;
            _localIp = null;
            try
            {
                string fallback = null;
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation a in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (a.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a.Address)) continue;
                        byte[] b = a.Address.GetAddressBytes();
                        if (b[0] == 169 && b[1] == 254) continue; // no network (self-assigned)
                        bool home = b[0] == 192 && b[1] == 168 || b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31;
                        if (home) { _localIp = a.Address.ToString(); return _localIp; }
                        fallback ??= a.Address.ToString();
                    }
                }
                _localIp = fallback;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Rejoin] Couldn't read this computer's address: {e.Message}");
            }
            return _localIp;
        }
    }
}
