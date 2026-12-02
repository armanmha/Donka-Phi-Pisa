using System.Collections.Generic;
using DonkaPhiPisa.Health;
using DonkaPhiPisa.Networking;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DonkaPhiPisa.Levels
{
    /// <summary>
    /// Server: the numbers for the end of a run (RunEnding shows them): how many forests the team got through, rep,
    /// objectives done, and for each player: how far they walked, deaths, times revived, jump scares, hazing
    /// minigames won / lost, and what got them the last time they died. Kept by connection, so a player keeps their
    /// numbers from map to map. Reset when a game ends (TeamRep, with the rest of the run's state).
    /// </summary>
    public static class RunStats
    {
        /// <summary>Leaving this many forest maps wins the game.</summary>
        public const int ForestsToWin = 2;

        public class Player
        {
            public string name = "Pledge";
            public float distance;
            public int deaths, revived, scares, gamesWon, gamesLost;
            public string lastCause; // "rake", "blackout", "ravine", "frat", "drink", "woods" or null
            public bool alive = true;
        }

        public static int ForestsCleared { get; private set; }
        public static int ObjectivesDone { get; private set; }
        public static string LastMap { get; private set; } = "";

        private static readonly Dictionary<int, Player> Players = new Dictionary<int, Player>();
        private static readonly Dictionary<int, Vector3> LastPositions = new Dictionary<int, Vector3>();
        private static bool _hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Players.Clear();
            LastPositions.Clear();
            ForestsCleared = 0;
            ObjectivesDone = 0;
            LastMap = "";
            _hooked = false;
        }

        /// <summary>Server: a new game (or the old one's over): everything back to zero.</summary>
        public static void ServerReset()
        {
            Players.Clear();
            LastPositions.Clear();
            ForestsCleared = 0;
            ObjectivesDone = 0;
            LastMap = "";
        }

        /// <summary>Server: listen for deaths, revives, scares, minigames and objectives. Safe to call again.</summary>
        public static void ServerHook()
        {
            if (_hooked) return;
            _hooked = true;
            PlayerHealth.ServerDied += OnDied;
            PlayerHealth.ServerRevived += OnRevived;
            PlayerHazing.ServerScared += OnScared;
            PlayerHazing.ServerMinigameFinished += OnMinigame;
            ObjectiveTracker.ServerObjectiveCompleted += OnObjective;
        }

        public static bool IsForest(string scene) => scene.StartsWith("Forest");

        /// <summary>Server: the team is leaving the map it's on. True if that was a forest (one more cleared).</summary>
        public static bool ServerLeftMap()
        {
            string scene = SceneManager.GetActiveScene().name;
            LastMap = scene;
            SnapshotAlive();
            if (!IsForest(scene)) return false;
            ForestsCleared++;
            return true;
        }

        /// <summary>Server, every frame: how far everyone's walked (teleports and map changes don't count).</summary>
        public static void ServerTick()
        {
            if (!NetworkServer.active) return;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || p.connectionToClient == null) continue;
                int id = p.connectionToClient.connectionId;
                Vector3 pos = p.transform.position;
                if (LastPositions.TryGetValue(id, out Vector3 last) && p.IsAlive)
                {
                    float step = new Vector2(pos.x - last.x, pos.z - last.z).magnitude;
                    if (step < 3f) Get(p.connectionToClient).distance += step; // bigger = a teleport, not walking
                }
                LastPositions[id] = pos;
            }
        }

        /// <summary>Server: a new map loaded (everyone's somewhere new).</summary>
        public static void ServerMapLoaded()
        {
            LastPositions.Clear();
            string scene = SceneManager.GetActiveScene().name;
            if (IsForest(scene)) LastMap = scene;
        }

        /// <summary>Server: who's alive right now (survivors of the win), and everyone's current name.</summary>
        public static void SnapshotAlive()
        {
            foreach (PlayerHealth h in PlayerHealth.ServerPlayers)
            {
                if (h == null || h.connectionToClient == null) continue;
                Get(h.connectionToClient).alive = !h.isDead;
            }
        }

        /// <summary>Server: everyone's numbers, in join order (the host first).</summary>
        public static List<Player> ServerSnapshot()
        {
            // only people still in the game, plus anyone who played and left
            foreach (NetworkConnectionToClient conn in NetworkServer.connections.Values)
                if (conn != null) Get(conn);
            var list = new List<Player>();
            var ids = new List<int>(Players.Keys);
            ids.Sort();
            foreach (int id in ids) list.Add(Players[id]);
            return list;
        }

        private static Player Get(NetworkConnectionToClient conn)
        {
            int id = conn.connectionId;
            if (!Players.TryGetValue(id, out Player p)) Players[id] = p = new Player();
            string name = PlayerRoster.ServerNameOf(conn);
            if (!string.IsNullOrEmpty(name) && name != "Player") p.name = name;
            else if (p.name == "Pledge") p.name = id == 0 ? "Host" : $"Pledge {id}";
            return p;
        }

        private static void OnDied(PlayerHealth h, string cause)
        {
            if (h == null || h.connectionToClient == null) return;
            Player p = Get(h.connectionToClient);
            p.deaths++;
            p.lastCause = cause;
            p.alive = false;
        }

        private static void OnRevived(PlayerHealth h)
        {
            if (h == null || h.connectionToClient == null) return;
            Player p = Get(h.connectionToClient);
            p.revived++;
            p.alive = true;
        }

        private static void OnScared(PlayerHazing h)
        {
            if (h != null && h.connectionToClient != null) Get(h.connectionToClient).scares++;
        }

        private static void OnMinigame(PlayerHazing h, int index, bool won)
        {
            if (h == null || h.connectionToClient == null) return;
            if (won) Get(h.connectionToClient).gamesWon++;
            else Get(h.connectionToClient).gamesLost++;
        }

        private static void OnObjective(string id) => ObjectivesDone++;
    }
}
