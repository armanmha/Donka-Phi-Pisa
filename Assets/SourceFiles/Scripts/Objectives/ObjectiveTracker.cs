using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Objectives
{
    /// <summary>One objective as every client sees it (synced).</summary>
    [Serializable]
    public struct ObjectiveState
    {
        public string id;
        public string title;
        public int progress;
        /// <summary>0 or 1 = a single thing to do; 2+ = a counter ("2/4").</summary>
        public int goal;
        public bool optional;
        public bool done;
        /// <summary>When set, the HUD shows how far the local player is from <see cref="target"/>.</summary>
        public bool hasTarget;
        public Vector3 target;
        /// <summary>The gameplay event that counts toward it (server uses it; synced so the HUD could show it).</summary>
        public string completeOn;
        /// <summary>Which objective this step belongs to (e.g. "The Old Paddle"): the HUD lists each group under its own
        /// heading. Empty = no heading (the tutorial's orders, "Find the exit").</summary>
        public string group;
    }

    /// <summary>An objective set up in the Inspector for this level.</summary>
    [Serializable]
    public class ObjectiveDefinition
    {
        [Tooltip("Stable id other scripts use to update it, e.g. \"keg\". Lowercase, no spaces.")]
        public string id = "objective";
        [Tooltip("What the HUD says, e.g. \"Bring the keg to the party\".")]
        public string title = "Do the thing";
        [Tooltip("0 or 1 = a single task; 2+ = a counter shown as 2/4.")]
        [Min(0)] public int goal = 1;
        [Tooltip("Optional orders don't need finishing to leave, and don't get a tally mark.")]
        public bool optional;
        [Tooltip("Gameplay event that counts toward this, e.g. \"consume:fermented_donkey_juice\". Systems report events " +
                 "with ObjectiveTracker.ServerReport(key); they never need to know which objectives exist.")]
        public string completeOn;
        [Tooltip("Optional: the HUD shows the distance to this (e.g. the drop-off point). In an ObjectivePool asset " +
                 "this can't be set (it's a scene object): put an ObjectiveTarget in the scene with the same id instead.")]
        public Transform target;
        [Tooltip("Optional: the objective this step is part of (e.g. \"The Old Paddle\"). Steps with the same group are " +
                 "listed together under that heading when Tab is held.")]
        public string group;

        public ObjectiveDefinition Clone() => (ObjectiveDefinition)MemberwiseClone();
    }

    /// <summary>How a level picks its orders.</summary>
    public enum ObjectiveSelection
    {
        /// <summary>Exactly the Starting Objectives list (e.g. the tutorial: drink the Fermented Donkey Juice).</summary>
        Fixed,
        /// <summary>A random set from an ObjectivePool, never the same objective twice (e.g. the forest maps).</summary>
        RandomFromPool,
    }

    /// <summary>
    /// Tonight's orders for this level. One per scene (with a NetworkIdentity). The server owns the list;
    /// every client gets it synced and ObjectivesHUD draws it.
    ///
    /// Each level picks its orders one of two ways (Selection): Fixed (the tutorial: drink the Fermented Donkey Juice)
    /// or Random From Pool (the forest: a few random objectives from an ObjectivePool asset, never repeating).
    /// Objectives count up when gameplay reports an event that matches their Complete On key:
    ///   ObjectiveTracker.ServerReport("consume:fermented_donkey_juice");
    ///
    /// Other scripts update it on the server, by id:
    ///   ObjectiveTracker.Instance.ServerAddProgress("list");   // found another scavenger item
    ///   ObjectiveTracker.Instance.ServerComplete("keg");       // keg delivered
    ///   ObjectiveTracker.Instance.ServerAdd("bonfire", "Light the bonfire"); // a new order mid-level
    /// When every non-optional order is done, <see cref="AllMainDone"/> turns true (the exit can open).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Donka Phi Pisa/Objective Tracker")]
    public class ObjectiveTracker : NetworkBehaviour
    {
        public static ObjectiveTracker Instance { get; private set; }

        /// <summary>Server: fired once when the last required order is finished.</summary>
        public static event Action ServerAllMainDone;
        /// <summary>Server: fired whenever an order is finished -> its id.</summary>
        public static event Action<string> ServerObjectiveCompleted;
        /// <summary>Server: fired once when everything required except "Find the exit" is done (the van can come).</summary>
        public static event Action ServerReadyToLeave;

        /// <summary>The id of the "Find the exit" order. It's always kept at the bottom of the list.</summary>
        public const string ExitId = "exit";

        [Header("Which orders")]
        [Tooltip("Fixed = exactly the Starting Objectives (tutorial). Random From Pool = a random set from the pool (forest).")]
        public ObjectiveSelection selection = ObjectiveSelection.Fixed;

        [Tooltip("Fixed: the orders the level starts with. Random: these are always added too, on top of the random ones.")]
        public ObjectiveDefinition[] startingObjectives = Array.Empty<ObjectiveDefinition>();

        [Tooltip("Random From Pool: the objectives to pick from.")]
        public ObjectivePool pool;
        [Tooltip("Random From Pool: how many required orders to pick (never the same one twice).")]
        [Min(0)] public int randomCount = 3;
        [Tooltip("Random From Pool: how many optional (side) orders to pick on top.")]
        [Min(0)] public int optionalCount = 1;
        [Tooltip("Random From Pool: prefer objectives that weren't picked last time this pool was used (this session).")]
        public bool avoidLastPicks = true;

        /// <summary>
        /// Objectives that are actually built and playable. While this is set, random picks only come from these, so the
        /// HUD never lists an order nobody can do. Add an objective's id here once it works.
        /// </summary>
        public static readonly HashSet<string> Playable = new HashSet<string> { "paddle" };

        /// <summary>
        /// Objectives defined in code (not in the pool asset) that every Random From Pool level can also roll, e.g.
        /// TP the Trees. Add one with <see cref="RegisterPoolObjective"/>; an id the pool asset already has is skipped.
        /// </summary>
        private static readonly List<ObjectiveDefinition> CodePool = new List<ObjectiveDefinition>();

        /// <summary>Adds an objective every random pool can roll (and marks it playable). Safe to call more than once.</summary>
        public static void RegisterPoolObjective(ObjectiveDefinition d)
        {
            if (d == null || string.IsNullOrEmpty(d.id)) return;
            CodePool.RemoveAll(x => x.id == d.id);
            CodePool.Add(d);
            Playable.Add(d.id);
        }

        /// <summary>
        /// One random objective per map (with its own steps on the list, e.g. find the pieces, place them, light the
        /// candles...), and no optional side orders for now. Overrides Random Count / Optional Count while true.
        /// </summary>
        public static bool OneObjectivePerMap = true;

        // per pool: what was picked last time, so the next level/night mixes it up
        private static readonly Dictionary<ObjectivePool, HashSet<string>> LastPicks = new Dictionary<ObjectivePool, HashSet<string>>();

        public readonly SyncList<ObjectiveState> objectives = new SyncList<ObjectiveState>();

        private readonly Dictionary<string, Transform> _targets = new Dictionary<string, Transform>();
        private float _nextTargetSync;
        private bool _allDoneFired, _readyFired;

        /// <summary>True when there's at least one required order and every required order is done.</summary>
        public bool AllMainDone
        {
            get
            {
                int main = 0;
                foreach (ObjectiveState o in objectives)
                {
                    if (o.optional) continue;
                    main++;
                    if (!o.done) return false;
                }
                return main > 0;
            }
        }

        /// <summary>True when everything required is done except "Find the exit" itself (the way out is open).</summary>
        public bool ReadyToLeave
        {
            get
            {
                int main = 0;
                foreach (ObjectiveState o in objectives)
                {
                    if (o.optional || o.id == ExitId) continue;
                    main++;
                    if (!o.done) return false;
                }
                return main > 0;
            }
        }

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnStartServer()
        {
            foreach (ObjectiveDefinition d in startingObjectives)
                if (d != null) ServerAdd(d);
            if (selection == ObjectiveSelection.RandomFromPool) ServerAddRandomFromPool();
        }

        /// <summary>Server: adds <see cref="randomCount"/> required + <see cref="optionalCount"/> optional orders from the pool,
        /// all different (and different from anything already on the list).</summary>
        [Server]
        public void ServerAddRandomFromPool()
        {
            if (pool == null || pool.objectives == null || pool.objectives.Length == 0)
            {
                Debug.LogWarning("[Objectives] Random From Pool is set but there's no pool (or it's empty).");
                return;
            }
            LastPicks.TryGetValue(pool, out HashSet<string> last);
            var picked = new HashSet<string>();
            // the pool asset's objectives, plus the ones defined in code
            var all = new List<ObjectiveDefinition>(pool.objectives);
            foreach (ObjectiveDefinition d in CodePool)
                if (!all.Exists(x => x != null && x.id == d.id)) all.Add(d);
            // the demo run always plays the same objective on each map (DemoRun)
            string forced = DonkaPhiPisa.Levels.DemoRun.ObjectiveForThisMap();
            if (!string.IsNullOrEmpty(forced) && all.Exists(x => x != null && x.id == forced))
                all.RemoveAll(x => x == null || x.id != forced || x.optional);
            PickFrom(all.ToArray(), false, OneObjectivePerMap ? 1 : randomCount, last, picked);
            PickFrom(all.ToArray(), true, OneObjectivePerMap ? 0 : optionalCount, last, picked);
            Debug.Log($"[Objectives] This map rolled: {string.Join(", ", picked)}.");
            LastPicks[pool] = picked;
        }

        /// <summary>Server: adds count random required (or optional) orders that are built and not on the list yet,
        /// using last map's picks only if there aren't enough new ones.</summary>
        private void PickFrom(ObjectiveDefinition[] all, bool optional, int count, HashSet<string> last, HashSet<string> picked)
        {
            if (count <= 0) return;
            var fresh = new List<ObjectiveDefinition>();
            var repeats = new List<ObjectiveDefinition>();
            var seen = new HashSet<string>();
            foreach (ObjectiveDefinition d in all)
            {
                if (d == null || string.IsNullOrEmpty(d.id) || d.optional != optional) continue;
                if (Playable != null && !Playable.Contains(d.id)) continue; // not built yet
                if (!seen.Add(d.id) || IndexOf(d.id) >= 0) continue; // never the same objective twice
                if (avoidLastPicks && last != null && last.Contains(d.id)) repeats.Add(d); else fresh.Add(d);
            }
            Shuffle(fresh);
            Shuffle(repeats);
            fresh.AddRange(repeats); // last time's picks only if we run out of new ones
            if (fresh.Count < count)
                Debug.LogWarning($"[Objectives] The pool only has {fresh.Count} {(optional ? "optional" : "required")} objectives, asked for {count}.");
            for (int i = 0; i < fresh.Count && i < count; i++)
            {
                ServerAdd(fresh[i]);
                picked.Add(fresh[i].id);
            }
        }

        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>Server: add an order from a definition (its target comes from an ObjectiveTarget in the scene if it has none).</summary>
        [Server]
        public void ServerAdd(ObjectiveDefinition d)
        {
            if (d == null) return;
            Transform target = d.target != null ? d.target : ObjectiveTarget.Find(d.id);
            ServerAdd(d.id, d.title, d.goal, d.optional, target);
            int i = IndexOf(d.id);
            if (i >= 0 && (!string.IsNullOrEmpty(d.completeOn) || !string.IsNullOrEmpty(d.group)))
            {
                ObjectiveState o = objectives[i];
                o.completeOn = d.completeOn;
                o.group = d.group;
                objectives[i] = o;
            }
        }

        // =====================================================================
        // Gameplay events (how systems count toward objectives without knowing them)
        // =====================================================================

        /// <summary>
        /// Server: something happened in the game, e.g. <c>ServerReport("consume:fermented_donkey_juice")</c>.
        /// Every unfinished order on the list whose Complete On matches gets <paramref name="amount"/> progress.
        /// Safe to call when the level has no tracker or no matching order.
        /// </summary>
        public static void ServerReport(string eventKey, int amount = 1)
        {
            ObjectiveTracker t = Instance;
            if (t == null || !t.isServer || string.IsNullOrEmpty(eventKey)) return;
            var matches = new List<string>();
            foreach (ObjectiveState o in t.objectives)
                if (!o.done && o.completeOn == eventKey) matches.Add(o.id);
            foreach (string id in matches) t.ServerAddProgress(id, amount);
        }

        // =====================================================================
        // Server API
        // =====================================================================

        public int IndexOf(string id)
        {
            for (int i = 0; i < objectives.Count; i++)
                if (objectives[i].id == id) return i;
            return -1;
        }

        public bool TryGet(string id, out ObjectiveState state)
        {
            int i = IndexOf(id);
            state = i >= 0 ? objectives[i] : default;
            return i >= 0;
        }

        /// <summary>Server: add an order (ignored if one with this id already exists).</summary>
        [Server]
        public void ServerAdd(string id, string title, int goal = 1, bool optional = false, Transform target = null)
        {
            if (string.IsNullOrEmpty(id) || IndexOf(id) >= 0) return;
            if (target != null) _targets[id] = target;
            objectives.Add(new ObjectiveState
            {
                id = id,
                title = title,
                goal = Mathf.Max(0, goal),
                optional = optional,
                hasTarget = target != null,
                target = target != null ? target.position : Vector3.zero,
            });
            if (!optional) _allDoneFired = _readyFired = false; // a new required order re-locks the exit
            KeepExitLast();
        }

        /// <summary>"Find the exit" always stays the last order, whatever objectives get added after it.</summary>
        private void KeepExitLast()
        {
            int exit = IndexOf(ExitId);
            if (exit < 0 || exit == objectives.Count - 1) return;
            ObjectiveState o = objectives[exit];
            objectives.RemoveAt(exit);
            objectives.Add(o);
        }

        /// <summary>Server: add an order straight after another one on the list (or at the end if that one isn't there).</summary>
        [Server]
        public void ServerInsertAfter(string afterId, ObjectiveDefinition d)
        {
            if (d == null || IndexOf(d.id) >= 0) return;
            ServerAdd(d);
            int from = IndexOf(d.id), anchor = IndexOf(afterId);
            if (from < 0 || anchor < 0 || anchor == from - 1) return;
            ObjectiveState o = objectives[from];
            objectives.RemoveAt(from);
            objectives.Insert(anchor < from ? anchor + 1 : anchor, o);
            KeepExitLast();
        }

        /// <summary>Server: put an order under an objective's heading (e.g. one that came from the pool without one).</summary>
        [Server]
        public void ServerSetGroup(string id, string group)
        {
            int i = IndexOf(id);
            if (i < 0 || objectives[i].group == group) return;
            ObjectiveState o = objectives[i];
            o.group = group;
            objectives[i] = o;
        }

        /// <summary>Server: change how many a counter order needs (e.g. a map only had room for 4 trees, not 5).</summary>
        [Server]
        public void ServerSetGoal(string id, int goal)
        {
            int i = IndexOf(id);
            if (i < 0) return;
            ObjectiveState o = objectives[i];
            o.goal = Mathf.Max(0, goal);
            objectives[i] = o;
            if (!o.done && o.goal > 0 && o.progress >= o.goal) ServerComplete(id);
        }

        /// <summary>Server: count progress on a counter order (e.g. another scavenger item found).</summary>
        [Server]
        public void ServerAddProgress(string id, int amount = 1)
        {
            int i = IndexOf(id);
            if (i < 0) return;
            ServerSetProgress(id, objectives[i].progress + amount);
        }

        /// <summary>Server: set a counter order's progress outright (capped at its goal); reaching the goal completes it.</summary>
        [Server]
        public void ServerSetProgress(string id, int value)
        {
            int i = IndexOf(id);
            if (i < 0) return;
            ObjectiveState o = objectives[i];
            if (o.done) return;
            o.progress = o.goal > 0 ? Mathf.Clamp(value, 0, o.goal) : Mathf.Max(0, value);
            objectives[i] = o;
            if (o.goal > 0 && o.progress >= o.goal) ServerComplete(id);
        }

        /// <summary>Server: change an order's wording (e.g. the brothers' wanted list counting up).</summary>
        [Server]
        public void ServerSetTitle(string id, string title)
        {
            int i = IndexOf(id);
            if (i < 0 || objectives[i].title == title) return;
            ObjectiveState o = objectives[i];
            o.title = title;
            objectives[i] = o;
        }

        /// <summary>Server: mark an order finished.</summary>
        [Server]
        public void ServerComplete(string id)
        {
            int i = IndexOf(id);
            if (i < 0 || objectives[i].done) return;
            ObjectiveState o = objectives[i];
            o.done = true;
            if (o.goal > 0) o.progress = o.goal;
            o.hasTarget = false;
            objectives[i] = o;
            _targets.Remove(id);

            ServerObjectiveCompleted?.Invoke(id);
            if (!_readyFired && ReadyToLeave)
            {
                _readyFired = true;
                ServerReadyToLeave?.Invoke();
            }
            if (!_allDoneFired && AllMainDone)
            {
                _allDoneFired = true;
                ServerAllMainDone?.Invoke();
            }
        }

        /// <summary>Server: point the distance readout at something (it follows it if it moves, e.g. the keg).</summary>
        [Server]
        public void ServerSetTarget(string id, Transform target)
        {
            int i = IndexOf(id);
            if (i < 0) return;
            if (target != null) _targets[id] = target; else _targets.Remove(id);
            ObjectiveState o = objectives[i];
            o.hasTarget = target != null;
            if (target != null) o.target = target.position;
            objectives[i] = o;
        }

        [Server]
        public void ServerRemove(string id)
        {
            int i = IndexOf(id);
            if (i < 0) return;
            objectives.RemoveAt(i);
            _targets.Remove(id);
        }

        // keep moving targets (a keg being carried) roughly up to date, without spamming the network
        private void Update()
        {
            if (!isServer || _targets.Count == 0 || Time.time < _nextTargetSync) return;
            _nextTargetSync = Time.time + 0.25f;
            foreach (KeyValuePair<string, Transform> kv in _targets)
            {
                if (kv.Value == null) continue;
                int i = IndexOf(kv.Key);
                if (i < 0) continue;
                ObjectiveState o = objectives[i];
                if ((o.target - kv.Value.position).sqrMagnitude < 0.25f) continue;
                o.target = kv.Value.position;
                objectives[i] = o;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => LastPicks.Clear();

        // ---------------- testing (play mode, host) ----------------

        [ContextMenu("Test: add sample orders")]
        private void TestSample()
        {
            if (!isServer) return;
            ServerAdd("keg", "Bring the keg to the party", 1, false, transform);
            ServerAdd("list", "Find what's on the list", 4);
            ServerAdd("cups", "Collect the red cups", 12, true);
        }

        [ContextMenu("Test: progress the first unfinished order")]
        private void TestProgress()
        {
            if (!isServer) return;
            foreach (ObjectiveState o in objectives)
                if (!o.done) { ServerAddProgress(o.id); return; }
        }

        [ContextMenu("Test: complete the first unfinished order")]
        private void TestComplete()
        {
            if (!isServer) return;
            foreach (ObjectiveState o in objectives)
                if (!o.done) { ServerComplete(o.id); return; }
        }

        [ContextMenu("Test: finish TP the Trees")]
        private void TestFinishTPTrees()
        {
            if (!isServer) return;
            ServerComplete(DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.ObjectiveId);
            ServerComplete(DonkaPhiPisa.Objectives.TPTrees.TPTreesObjective.TreesStepId);
        }

        [ContextMenu("Test: add a new order")]
        private void TestAddNew()
        {
            if (!isServer) return;
            ServerAdd("bonfire" + objectives.Count, "Light the bonfire");
        }
    }
}
