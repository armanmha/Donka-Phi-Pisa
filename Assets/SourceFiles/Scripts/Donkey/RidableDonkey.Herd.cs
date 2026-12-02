using DonkaPhiPisa.Monsters;
using DonkaPhiPisa.NPC;
using DonkaPhiPisa.Objectives.OldPaddle;
using Mirror;
using UnityEngine;

namespace DonkaPhiPisa.Donkey
{
    /// <summary>
    /// A donkey's life when nobody's riding it, out in the woods (the herds DonkeySpawner puts out on the forest maps):
    ///   - Lying down: most of the time it's lying in the grass (low, easy to miss), now and then it gets up for a
    ///     while and wanders. It gets up when someone walks up to it; you can't get on until it's up.
    ///   - Skittish: sprint at it and it bolts (gallops off 15-25 m, staying inside the map). Walk up calmly.
    ///   - Braying: every minute or two it brays (hee-haw), which everyone nearby can hear from where it is, so a
    ///     herd can be found by ear. The Rake can hear it too, and comes to have a look (NoiseEvents).
    ///   - The Rake: when it comes near, the donkey panics: a nervous bray (an early warning for whoever's near, or
    ///     riding it) and, with nobody on it, it runs. Nervous brays don't call the Rake.
    /// The server decides all of it; every game shows it (lyingDown / standingUpUntil SyncVars, RpcBray).
    /// </summary>
    public partial class RidableDonkey
    {
        [Header("Lying down (no rider)")]
        [Tooltip("Chance it's lying down when it appears.")]
        [Range(0f, 1f)] public float startLyingChance = 0.65f;
        [Tooltip("How long it stays lying down (s, random between x and y)...")]
        public Vector2 lieDownFor = new Vector2(60f, 180f);
        [Tooltip("...and how long it stays up before lying down again.")]
        public Vector2 standFor = new Vector2(30f, 80f);
        [Tooltip("It gets up when a player comes this close (m).")]
        public float wakeDistance = 10f;
        public string lieDownAnimation = "laydown", sleepAnimation = "sleep", getUpAnimation = "wake up", callAnimation = "call";

        [Header("Skittish")]
        [Tooltip("A player this close (m)...")]
        public float spookDistance = 14f;
        [Tooltip("...moving at least this fast (m/s; walking is 2, sprinting 6.5) makes it bolt.")]
        public float spookPlayerSpeed = 4.5f;
        [Tooltip("How far it runs (m, random between x and y).")]
        public Vector2 fleeDistance = new Vector2(15f, 25f);
        [Tooltip("How fast it runs (m/s).")]
        public float fleeSpeed = 4.5f;

        [Header("Bray")]
        [Tooltip("A real bray recording. Empty = the built-in hee-haw (DonkeyBray).")]
        public AudioClip braySound;
        [Range(0f, 1f)] public float brayVolume = 0.9f;
        [Tooltip("How often it brays (s, random between x and y). A herd of 2-3 brays every half a minute or so.")]
        public Vector2 brayEvery = new Vector2(60f, 140f);
        [Tooltip("Full volume within this distance (m)...")]
        public float brayNearDistance = 6f;
        [Tooltip("...fading out to silent at this distance (m).")]
        public float brayFarDistance = 70f;
        [Tooltip("The Rake hears a bray within this range (m) x its Noise Lure Multiplier (1.5): about 60 m.")]
        public float brayNoiseRange = 40f;

        [Header("The Rake")]
        [Tooltip("It panics when the Rake comes this close (m).")]
        public float rakeSenseDistance = 28f;
        [Tooltip("At most one nervous bray this often (s).")]
        public float nervousBrayCooldown = 12f;

        /// <summary>Lying in the grass. Synced.</summary>
        [SyncVar] public bool lyingDown;
        /// <summary>Getting up until this NetworkTime. Synced.</summary>
        [SyncVar] public double standingUpUntil;

        /// <summary>On its feet (not lying down or getting up): it can walk, and be ridden.</summary>
        public bool Standing => !lyingDown && NetworkTime.time >= standingUpUntil;

        /// <summary>Server: lying down or getting up, so it doesn't walk.</summary>
        private bool HoldingStill => lyingDown || NetworkTime.time < standingUpUntil;

        // server
        private float _lieChangeAt, _nextBrayAt, _nextNervousAt, _nextCheckAt;
        private bool _fleeing, _fleePending;
        private Vector3 _fleeFrom;
        private MapBoundary _boundary;
        private WaterAreas _water;
        private bool _mapFound;

        // every game
        private AudioSource _brayAudio;
        private bool _wasLying, _brayAnimPending;

        // ---------------- server ----------------

        /// <summary>Server, on spawn: maybe starts it lying down, and staggers its first bray so a herd doesn't bray all at once.</summary>
        [Server]
        private void ServerHerdStart()
        {
            lyingDown = wander && Random.value < startLyingChance;
            _lieChangeAt = Time.time + (lyingDown ? Random.Range(lieDownFor.x, lieDownFor.y) : Random.Range(standFor.x, standFor.y));
            _nextBrayAt = Time.time + Random.Range(5f, brayEvery.y); // not all at once
        }

        /// <summary>
        /// Server, 4 times a second: nervous brays when the Rake is near, then (with nobody on it) flees the Rake or a sprinting
        /// player, gets up when someone walks close, lies down / gets up on its timer, and brays now and then (which the Rake hears).
        /// </summary>
        [Server]
        private void ServerHerdUpdate()
        {
            if (_fleePending && Standing) StartFlee(_fleeFrom);
            if (Time.time < _nextCheckAt) return;
            _nextCheckAt = Time.time + 0.25f;

            // the Rake's close: panic (a nervous bray every so often, whoever's on it)
            Wendigo rake = NearestRake(transform.position, out float rakeDistance);
            bool rakeNear = rake != null && rakeDistance <= rakeSenseDistance;
            if (rakeNear && Time.time >= _nextNervousAt)
            {
                _nextNervousAt = Time.time + nervousBrayCooldown;
                RpcBray(true);
            }

            if (rider != null || !wander)
            {
                if (lyingDown) lyingDown = false;
                _fleeing = _fleePending = false;
                return;
            }

            // players around it: the nearest, and anyone sprinting at it
            PlayerHazing spooker = null;
            float nearest = float.MaxValue, spookerDistance = float.MaxValue;
            foreach (PlayerHazing p in PlayerHazing.ServerPlayers)
            {
                if (p == null || !p.IsAlive) continue;
                NetworkIdentity who = p.GetComponentInParent<NetworkIdentity>();
                if (who != null && IsRidingAny(who)) continue; // someone riding past is just another donkey
                float d = Flat(p.transform.position - transform.position).magnitude;
                nearest = Mathf.Min(nearest, d);
                if (d <= spookDistance && p.ServerSpeed >= spookPlayerSpeed && d < spookerDistance)
                {
                    spooker = p;
                    spookerDistance = d;
                }
            }

            if (rakeNear) Flee(rake.transform.position);
            else if (spooker != null) Flee(spooker.transform.position);
            else if (lyingDown && nearest <= wakeDistance) StandUp();
            else if (Time.time >= _lieChangeAt && !_fleeing && !_fleePending)
            {
                if (lyingDown) StandUp();
                else if (Standing && !_roaming) LieDown();
            }

            // bray now and then (only on its feet and calm); the Rake hears it too
            if (Time.time >= _nextBrayAt)
            {
                _nextBrayAt = Time.time + Random.Range(brayEvery.x, brayEvery.y);
                if (Standing && !_fleeing && !rakeNear)
                {
                    RpcBray(false);
                    NoiseEvents.ServerMake(transform.position, brayNoiseRange, gameObject);
                }
            }
        }

        /// <summary>Server: stops wandering and lies down for a random while.</summary>
        [Server]
        private void LieDown()
        {
            lyingDown = true;
            _roaming = false;
            _roamSpeedNow = 0f;
            _lieChangeAt = Time.time + Random.Range(lieDownFor.x, lieDownFor.y);
        }

        /// <summary>Server: gets up (it can't move or be ridden until the get-up animation finishes), then stays up for a random while.</summary>
        [Server]
        private void StandUp()
        {
            if (!lyingDown) return;
            lyingDown = false;
            float seconds = GetUpSeconds();
            standingUpUntil = NetworkTime.time + seconds;
            _lieChangeAt = Time.time + seconds + Random.Range(standFor.x, standFor.y);
            _pauseUntil = Mathf.Max(_pauseUntil, Time.time + seconds + Random.Range(1f, 4f));
        }

        /// <summary>Server: bolt away from this point (getting up first if it's lying down).</summary>
        [Server]
        private void Flee(Vector3 from)
        {
            if (_fleeing) return; // already running
            if (!Standing)
            {
                StandUp();
                _fleePending = true;
                _fleeFrom = from;
                return;
            }
            StartFlee(from);
        }

        /// <summary>
        /// Server: picks a spot 15-25 m away from <paramref name="from"/>, inside the map walls and out of the water, and
        /// gallops there. If there's nowhere to go it stays put.
        /// </summary>
        [Server]
        private void StartFlee(Vector3 from)
        {
            _fleePending = false;
            if (!_mapFound)
            {
                _mapFound = true;
                _boundary = MapBoundary.Find();
                _water = WaterAreas.Find();
            }

            Vector3 away = Flat(transform.position - from);
            if (away.sqrMagnitude < 0.01f) away = transform.forward;
            away.Normalize();
            Vector3 spawn = AltarPlacement.SpawnPosition(transform.position);
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector3 dir = Quaternion.Euler(0f, Random.Range(-55f, 55f), 0f) * away;
                Vector3 p = transform.position + dir * Random.Range(fleeDistance.x, fleeDistance.y);
                p.y = GroundAt(p);
                if (_boundary != null && _boundary.HasWalls && !_boundary.Inside(p, spawn)) continue;
                if (_water != null && _water.InWater(p, 1.5f, GroundAt)) continue;

                _roamTarget = p;
                _roaming = true;
                _fleeing = true;
                _pauseUntil = 0f;
                _stuckCheckPosition = transform.position;
                _stuckCheckTime = Time.time + 2f;
                return;
            }
            // nowhere to go (a wall or the lake behind it): it stands its ground
        }

        private void EndFlee()
        {
            _fleeing = false;
            _home = transform.position; // this is where it lives now
        }

        private float GetUpSeconds()
        {
            string name = Resolve(getUpAnimation);
            float length = name != null ? _animation[name].length : 1.5f;
            return Mathf.Clamp(length, 0.5f, 4f);
        }

        private static float GroundAt(Vector3 p)
        {
            float h = WaterAreas.TerrainHeight(p);
            return float.IsNaN(h) ? p.y : h;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        // the Rake(s) on this map, looked up once a second for all donkeys
        private static Wendigo[] _rakes = new Wendigo[0];
        private static float _rakesFoundAt = -10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHerdStatics()
        {
            _rakes = new Wendigo[0];
            _rakesFoundAt = -10f;
        }

        /// <summary>The closest Rake that's already out (not still starting), or null. The list of Rakes is refreshed once a second.</summary>
        private static Wendigo NearestRake(Vector3 from, out float distance)
        {
            if (Time.time - _rakesFoundAt > 1f || Time.time < _rakesFoundAt)
            {
                _rakes = FindObjectsByType<Wendigo>(FindObjectsSortMode.None);
                _rakesFoundAt = Time.time;
            }
            Wendigo best = null;
            distance = float.MaxValue;
            foreach (Wendigo w in _rakes)
            {
                if (w == null || w.state == Wendigo.State.Starting) continue;
                float d = Vector3.Distance(from, w.transform.position);
                if (d < distance) { distance = d; best = w; }
            }
            return best;
        }

        // ---------------- every game ----------------

        [ClientRpc]
        private void RpcBray(bool nervous) => PlayBray(nervous);

        /// <summary>Plays a bray from the donkey (and the braying animation, if it's standing still with nobody on it).</summary>
        public void PlayBray(bool nervous)
        {
            if (_brayAudio == null)
            {
                _brayAudio = gameObject.AddComponent<AudioSource>();
                _brayAudio.playOnAwake = false;
                _brayAudio.spatialBlend = 1f;
                _brayAudio.rolloffMode = AudioRolloffMode.Linear;
                _brayAudio.minDistance = brayNearDistance;
                _brayAudio.maxDistance = brayFarDistance;
                _brayAudio.dopplerLevel = 0f;
            }
            AudioClip clip = braySound != null ? braySound : DonkeyBray.Get(nervous);
            if (clip == null) return;
            _brayAudio.pitch = nervous ? Random.Range(1.08f, 1.22f) : Random.Range(0.92f, 1.08f);
            _brayAudio.PlayOneShot(clip, brayVolume * (nervous ? 1f : 0.9f));
            _brayAnimPending = true;
        }

        /// <summary>Every game: the lying-down / getting-up / braying animations. True if it picked the clip.</summary>
        private bool AnimateHerd()
        {
            if (lyingDown)
            {
                _wasLying = true;
                _brayAnimPending = false;
                if (_currentClip == null) { Play(sleepAnimation, 0f, 1f, once: false); return true; } // joined late: already down
                if (_currentClip != lieDownAnimation && _currentClip != sleepAnimation)
                {
                    if (Has(lieDownAnimation)) PlayHold(lieDownAnimation, 0.3f);
                    else Play(sleepAnimation, 0.4f, 1f, once: false);
                    return true;
                }
                if (_currentClip == lieDownAnimation && !Finished(lieDownAnimation)) return true;
                Play(sleepAnimation, 0.3f, 1f, once: false);
                return true;
            }

            if (_wasLying)
            {
                _wasLying = false;
                if (Has(getUpAnimation)) { PlayHold(getUpAnimation, 0.2f); return true; }
            }
            if (_currentClip == getUpAnimation && !Finished(getUpAnimation)) return true;

            if (_brayAnimPending)
            {
                _brayAnimPending = false;
                if (rider == null && _observedSpeed < 0.25f && Has(callAnimation)) { PlayHold(callAnimation, 0.25f); return true; }
            }
            if (_currentClip == callAnimation && !Finished(callAnimation) && _observedSpeed < 0.25f) return true;
            return false;
        }

        /// <summary>Plays a clip once and holds its last frame (lying down, getting up, braying) until something else plays.</summary>
        private void PlayHold(string clip, float fade)
        {
            string name = Resolve(clip);
            if (name == null) return;
            AnimationState state = _animation[name];
            state.speed = 1f;
            state.wrapMode = WrapMode.ClampForever;
            state.time = 0f;
            _animation.CrossFade(name, fade);
            _currentClip = clip;
        }

        private bool Finished(string clip)
        {
            string name = Resolve(clip);
            if (name == null) return true;
            AnimationState state = _animation[name];
            return !_animation.IsPlaying(name) || state.time >= state.length;
        }
    }
}
