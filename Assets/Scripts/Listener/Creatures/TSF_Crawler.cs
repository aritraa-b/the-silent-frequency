using TSF.Audio;
using TSF.Gameplay;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// The Crawler (Chapter 2): something on all fours in the exchange's flooded basement. It is blind and deaf; it
    /// feels vibration through the floor and the water. The rain means nothing down here. Standing still is safe,
    /// crouch-walking is felt only up close, walking further, running or a thrown object tell it exactly where you are.
    ///
    /// Lurk (still, half under the water) / Prowl (slow crawl between points) → a vibration → Track (crawls to it,
    /// growing surer with every new one) → sure and close → it rears up and screams the first time, then Lunges: a
    /// short, very fast burst to where it last felt you → Feel (frozen, waiting for the next vibration; one now means
    /// another lunge) → nothing for a while → Prowl. It never leaves the basement and its drain.
    /// The first time the player comes down, it slips away to the far end and leaves them alone for a few seconds.
    /// </summary>
    public sealed class TSF_Crawler : TSF_CreatureBase
    {
        public enum CrawlerState { Lurk, Prowl, Track, Scream, Lunge, Feel, Retreat }

        [Header("Territory")]
        [SerializeField] private Bounds basement = new Bounds(Vector3.zero, Vector3.one * 20f);
        [SerializeField] private float floorY;                  // the basement floor
        [SerializeField] private Vector3 introRetreatPoint;     // where it slips away to on the first meeting

        [Header("Feeling vibration")]
        [SerializeField] private float feel = 1.25f;             // scales every vibration's radius
        [SerializeField] private float waterBoost = 1.3f;       // steps in the basement water ripple further
        [SerializeField] private float objectBoost = 1.6f;      // a thrown object hitting the floor or the water
        [SerializeField] private float noticeThreshold = 0.05f;
        [SerializeField] private float lungeConfidence = 0.45f; // summed vibration strength before it is sure
        [SerializeField] private float lungeRange = 8.5f;

        [Header("Speeds")]
        [SerializeField] private float prowlSpeed = 0.7f;
        [SerializeField] private float trackSpeed = 1.7f;
        [SerializeField] private float lungeSpeed = 5.5f;
        [SerializeField] private float lungeSeconds = 1.6f;

        [Header("Timing")]
        [SerializeField] private float screamSeconds = 1.2f;
        [SerializeField] private float feelSeconds = 2.2f;
        [SerializeField] private float loseSeconds = 8f;
        [SerializeField] private float introGrace = 3.5f;

        private CrawlerState _state = CrawlerState.Lurk;
        private float _stateTime, _waitTimer, _confidence, _lastFelt = -99f, _encounterEnds = -99f;
        private Vector3 _target;
        private bool _met, _screamedThisEncounter;
        private float _downTime, _seenAt = -1f;

        public CrawlerState State => _state;
        public override bool Hunting => _state == CrawlerState.Lunge || _state == CrawlerState.Scream || _state == CrawlerState.Feel;

        public void Configure(Bounds area, float floor, Vector3[] patrol, Vector3 retreat)
        {
            basement = area; floorY = floor; introRetreatPoint = retreat;
            ConfigureBase(patrol, "IT FELT YOU", "Down there, only stillness is safe.");
            catchRange = 1.3f;
        }

        public bool InBasement(Vector3 p) =>
            p.x >= basement.min.x && p.x <= basement.max.x && p.z >= basement.min.z && p.z <= basement.max.z && p.y < floorY + 2.2f;

        protected override void Start()
        {
            base.Start();
            Enter(CrawlerState.Lurk);
        }

        protected override void OnEnable() { base.OnEnable(); TSF_SoundEventBus.Subscribe(OnSound); }
        protected override void OnDisable() { base.OnDisable(); TSF_SoundEventBus.Unsubscribe(OnSound); }

        // ---- feeling ------------------------------------------------------------------------------------------

        private void OnSound(TSF_SoundEvent sound)
        {
            if (Player == null || HasCaught || Paused || HoldTimer > 0f || !_met) return;
            if (_state == CrawlerState.Retreat) return;
            if (!InBasement(sound.WorldPosition)) return;                  // vibration travels through this floor only
            if (sound.Category == TSF_SoundCategory.Radio) return;

            float radius = sound.Radius * feel;
            if (sound.Category == TSF_SoundCategory.Object) radius *= objectBoost;
            else radius *= waterBoost;                                     // the whole floor is under water
            float d = Vector3.Distance(transform.position, sound.WorldPosition);
            if (d > radius) return;
            float strength = sound.Loudness * (1f - d / radius);
            if (strength < noticeThreshold) return;

            _target = sound.WorldPosition; _lastFelt = Time.time;
            _confidence += strength;
            if (sound.Category == TSF_SoundCategory.Object) _confidence += 0.5f;   // a splash is unmistakable

            switch (_state)
            {
                case CrawlerState.Lunge:
                    break;                                                 // it is already going
                case CrawlerState.Feel:
                    if (d < lungeRange + 2f) Enter(CrawlerState.Lunge);    // moved while it was waiting: again
                    break;
                default:
                    if (_confidence >= lungeConfidence && d < lungeRange) Enter(_screamedThisEncounter ? CrawlerState.Lunge : CrawlerState.Scream);
                    else if (_state != CrawlerState.Scream) Enter(CrawlerState.Track);
                    break;
            }
        }

        // ---- decisions ----------------------------------------------------------------------------------------

        protected override void Think(float dt)
        {
            _stateTime += dt;
            _confidence = Mathf.Max(0f, _confidence - dt * 0.08f);
            if (Time.time > _encounterEnds && _state != CrawlerState.Lunge && _state != CrawlerState.Feel && _state != CrawlerState.Scream)
                _screamedThisEncounter = false;

            // the first meeting: once the player is down here and looks at it (or after a while), it slips away
            if (!_met && InBasement(Player.position) && Player.position.y < floorY + 1.6f)
            {
                _downTime += dt;
                if (_seenAt < 0f && SeenByPlayer()) _seenAt = Time.time;          // caught in the light: it freezes a moment first
                if ((_seenAt >= 0f && Time.time - _seenAt > 0.7f) || _downTime > 8f) { _met = true; Enter(CrawlerState.Retreat); }
            }

            switch (_state)
            {
                case CrawlerState.Lurk:
                    Stop(); Pose = TSF_CreaturePose.Idle;
                    if (_met && _stateTime > _waitTimer) Enter(CrawlerState.Prowl);
                    break;

                case CrawlerState.Prowl:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_target, prowlSpeed);
                    if (Arrived(0.8f)) Enter(CrawlerState.Lurk);
                    break;

                case CrawlerState.Track:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_target, trackSpeed);
                    if (Arrived(0.8f)) Enter(CrawlerState.Feel);
                    if (Time.time - _lastFelt > loseSeconds) Enter(CrawlerState.Prowl);
                    break;

                case CrawlerState.Scream:
                    Stop(); Pose = TSF_CreaturePose.Scream;
                    Face(_target, dt);
                    if (_stateTime >= screamSeconds) Enter(CrawlerState.Lunge);
                    break;

                case CrawlerState.Lunge:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_target, lungeSpeed);
                    if (Arrived(0.6f) || _stateTime >= lungeSeconds) Enter(CrawlerState.Feel);
                    break;

                case CrawlerState.Feel:
                    Stop(); Pose = TSF_CreaturePose.Idle;
                    if (_stateTime >= _waitTimer) Enter(Time.time - _lastFelt > loseSeconds * 0.5f ? CrawlerState.Prowl : CrawlerState.Track);
                    break;

                case CrawlerState.Retreat:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(introRetreatPoint, trackSpeed * 1.6f);
                    if (Arrived(1f) || _stateTime > introGrace) { _confidence = 0f; Enter(CrawlerState.Lurk); _waitTimer = 1.2f; }   // back on the hunt quickly
                    break;
            }
        }

        private void Enter(CrawlerState next)
        {
            _state = next; _stateTime = 0f;
            switch (next)
            {
                case CrawlerState.Lurk: _waitTimer = Random.Range(3f, 7f); Pose = TSF_CreaturePose.Idle; break;
                case CrawlerState.Prowl: _target = NextPatrolPoint(); break;
                case CrawlerState.Feel: _waitTimer = feelSeconds * Random.Range(0.8f, 1.25f); Pose = TSF_CreaturePose.Idle; break;
                case CrawlerState.Scream: _screamedThisEncounter = true; Pose = TSF_CreaturePose.Scream; break;
                case CrawlerState.Lunge: _confidence = 0f; _encounterEnds = Time.time + 20f; break;
            }
            if (next == CrawlerState.Lunge || next == CrawlerState.Scream) _encounterEnds = Time.time + 20f;
        }

        /// <summary>On screen, within flashlight reach, and nothing solid in between.</summary>
        private bool SeenByPlayer()
        {
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) return false;
            Vector3 chest = transform.position + Vector3.up * 0.6f;
            if (Vector3.Distance(cam.transform.position, chest) > 20f) return false;
            Vector3 v = cam.WorldToViewportPoint(chest);
            if (v.z <= 0f || v.x < 0.15f || v.x > 0.85f || v.y < 0.1f || v.y > 0.9f) return false;
            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            return !Physics.Linecast(cam.transform.position, chest, mask, QueryTriggerInteraction.Ignore);
        }

        private void Face(Vector3 point, float dt)
        {
            Vector3 dir = point - transform.position; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), dt * 6f);
        }

        // it only catches what is down here with it
        protected override bool CanCatch() => _met && _state != CrawlerState.Retreat && InBasement(Player.position);

        public override void RespawnAway(Vector3 playerPos, float graceSeconds)
        {
            base.RespawnAway(playerPos, graceSeconds);
            _confidence = 0f; _lastFelt = -99f; _screamedThisEncounter = false;
            Enter(CrawlerState.Lurk);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.9f, 0.4f, 0.4f);
            Gizmos.DrawWireCube(basement.center, basement.size);
        }
    }
}
