using TSF.Audio;
using TSF.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>
    /// The Drowned (Chapter 2): townspeople who lie face-down in the flooded south street. They are blind and hunt by
    /// sound. Every sound is weighed by the rain (TSF_Weather.NoiseMultiplier): a downpour or thunder covers footsteps,
    /// the quiet lulls carry them far. Steps taken in the flood water splash and carry further still.
    ///
    /// Resting (lying in the water) → a sound or a step right next to it → Rising → Investigate the sound → Search →
    /// Wander the flood. A loud, close footstep (or two quieter ones while it is already close) → Alert (it screams) →
    /// Chase. It loses you after a few seconds without hearing you, and it will not leave the water far (leash); after
    /// a long calm it lies back down at its resting place.
    /// </summary>
    public sealed class TSF_Drowned : TSF_CreatureBase
    {
        public enum DrownedState { Resting, Rising, Wander, Investigate, Search, Alert, Chase, Return, LyingDown }

        [Header("Territory")]
        [SerializeField] private Bounds flood = new Bounds(Vector3.zero, Vector3.one * 40f);
        [SerializeField] private Vector3 restPoint;
        [SerializeField] private float restYaw;
        [SerializeField] private float leash = 22f;            // how far beyond the water it will follow
        [SerializeField] private bool startResting = true;

        [Header("Hearing")]
        [SerializeField] private float hearing = 1.2f;         // scales every sound's radius
        [SerializeField] private float splashBoost = 1.6f;     // footsteps in the flood water
        [SerializeField] private float indoorDamping = 0.5f;   // the player is behind walls
        [SerializeField] private float wakeThreshold = 0.12f;
        [SerializeField] private float investigateThreshold = 0.06f;
        [SerializeField] private float chaseThreshold = 0.4f;
        [SerializeField] private float chaseHearDistance = 12f;
        [SerializeField] private float touchDistance = 1.8f;   // stepping right next to a body wakes it
        [SerializeField] private float senseDistance = 3.5f;   // during a chase it feels you this close, sound or not

        [Header("Speeds")]
        [SerializeField] private float wanderSpeed = 0.9f;
        [SerializeField] private float investigateSpeed = 1.5f;
        [SerializeField] private float chaseSpeed = 3.2f;      // the player sprints at 3.6

        [Header("Timing")]
        [SerializeField] private float riseSeconds = 2.6f;
        [SerializeField] private float lieDownSeconds = 2.0f;
        [SerializeField] private float screamSeconds = 1.3f;
        [SerializeField] private float loseSeconds = 4.5f;
        [SerializeField] private float calmBeforeRest = 70f;

        private DrownedState _state = DrownedState.Resting;
        private float _stateTime, _waitTimer, _lastHeard = -99f, _lastAlarm = -99f, _suspicion;
        private Vector3 _target;
        private bool _hasPendingSound;
        private int _playerId;

        public DrownedState State => _state;
        public override bool Hunting => _state == DrownedState.Chase || _state == DrownedState.Alert;
        protected override bool ThreatActive => _state != DrownedState.Resting && _state != DrownedState.LyingDown;
        public bool InFlood(Vector3 p) => p.x >= flood.min.x && p.x <= flood.max.x && p.z >= flood.min.z && p.z <= flood.max.z;

        public void Configure(Bounds floodBounds, Vector3 rest, float yaw, Vector3[] patrol, bool resting, float splash = 1.6f)
        {
            flood = floodBounds; restPoint = rest; restYaw = yaw; startResting = resting; splashBoost = splash;
            ConfigureBase(patrol, "PULLED UNDER", "They hear every step in the water.");
        }

        protected override void Start()
        {
            base.Start();
            if (Player != null) _playerId = Player.gameObject.GetEntityId().GetHashCode();
            var animator = GetComponent<TSF_CreatureAnimator>();
            if (animator != null)
            {
                riseSeconds = animator.ClipLength(TSF_CreatureAnimator.Rise, riseSeconds);
                lieDownSeconds = riseSeconds;
            }
            if (startResting) EnterRest(); else Enter(DrownedState.Wander);
        }

        protected override void OnEnable() { base.OnEnable(); TSF_SoundEventBus.Subscribe(OnSound); }
        protected override void OnDisable() { base.OnDisable(); TSF_SoundEventBus.Unsubscribe(OnSound); }

        // ---- hearing ------------------------------------------------------------------------------------------

        private void OnSound(TSF_SoundEvent sound)
        {
            if (Player == null || HasCaught || Paused || HoldTimer > 0f) return;
            if (_state == DrownedState.Rising || _state == DrownedState.Alert) { if (IsPlayerSound(sound)) _target = sound.WorldPosition; return; }

            bool playerSound = IsPlayerSound(sound);
            float radius = sound.Radius * hearing * TSF_Weather.NoiseMultiplier;
            if (playerSound && TSF_Weather.Indoors) radius *= indoorDamping;
            if (sound.Category == TSF_SoundCategory.Footstep && InFlood(sound.WorldPosition)) radius *= splashBoost;
            float d = Vector3.Distance(transform.position, sound.WorldPosition);
            if (radius <= 0.01f || d > radius) return;
            float perceived = sound.Loudness * (1f - d / radius);

            switch (_state)
            {
                case DrownedState.Resting:
                case DrownedState.LyingDown:
                    if (perceived < wakeThreshold) return;
                    _target = Blur(sound.WorldPosition, d); _hasPendingSound = true;
                    Enter(DrownedState.Rising);
                    return;

                case DrownedState.Chase:
                    if (playerSound) { _target = sound.WorldPosition; _lastHeard = Time.time; }
                    return;
            }

            if (perceived < investigateThreshold) return;
            bool close = d < chaseHearDistance;
            if (playerSound && close)
            {
                _suspicion += perceived;
                if (perceived >= chaseThreshold || _suspicion >= chaseThreshold * 1.25f) { _target = sound.WorldPosition; Alarm(); return; }
            }
            _target = Blur(sound.WorldPosition, d);
            Enter(DrownedState.Investigate);
        }

        private bool IsPlayerSound(in TSF_SoundEvent s) =>
            (s.Category == TSF_SoundCategory.Footstep || s.Category == TSF_SoundCategory.Radio) &&
            (s.SourceObjectId == 0 || s.SourceObjectId == _playerId || (Player != null && (s.WorldPosition - Player.position).sqrMagnitude < 4f));

        private static Vector3 Blur(Vector3 p, float distance)
        {
            Vector2 r = Random.insideUnitCircle * (distance * 0.12f);
            return p + new Vector3(r.x, 0f, r.y);
        }

        private void Alarm()
        {
            _lastHeard = Time.time; _lastAlarm = Time.time; _suspicion = 0f;
            Enter(DrownedState.Alert);
        }

        // ---- decisions ----------------------------------------------------------------------------------------

        protected override void Think(float dt)
        {
            _stateTime += dt;
            _suspicion = Mathf.Max(0f, _suspicion - dt * 0.12f);
            Vector3 me = transform.position;
            float playerD = FlatDistance(me, Player.position);
            bool playerVisibleToTouch = !TSF_Hiding.IsHidden;

            switch (_state)
            {
                case DrownedState.Resting:
                    Stop(); Pose = TSF_CreaturePose.Lie;
                    if (playerVisibleToTouch && playerD < touchDistance) { _target = Player.position; _hasPendingSound = true; Enter(DrownedState.Rising); }
                    break;

                case DrownedState.Rising:
                    Stop(); Pose = TSF_CreaturePose.Rise;
                    if (_stateTime >= riseSeconds)
                    {
                        if (playerVisibleToTouch && playerD < touchDistance + 0.6f) { _target = Player.position; Alarm(); }
                        else Enter(_hasPendingSound ? DrownedState.Investigate : DrownedState.Wander);
                        _hasPendingSound = false;
                    }
                    break;

                case DrownedState.Wander:
                    if (_waitTimer > 0f) { _waitTimer -= dt; Stop(); Pose = TSF_CreaturePose.Idle; }
                    else
                    {
                        Pose = TSF_CreaturePose.Move;
                        MoveTo(_target, wanderSpeed);
                        if (Arrived(0.8f)) { _waitTimer = Random.Range(2f, 5.5f); _target = NextPatrolPoint(); }
                    }
                    if (Time.time - _lastAlarm > calmBeforeRest && _stateTime > 20f) Enter(DrownedState.Return);
                    break;

                case DrownedState.Investigate:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_target, investigateSpeed);
                    if (Arrived(1f) || _stateTime > 25f) Enter(DrownedState.Search);
                    break;

                case DrownedState.Search:
                    Stop(); Pose = TSF_CreaturePose.Idle;
                    transform.Rotate(0f, Mathf.Sin(_stateTime * 0.9f) * 40f * dt, 0f);   // head turning, listening
                    if (_stateTime > _waitTimer) Enter(Distance(me) > 2f ? DrownedState.Return : DrownedState.Wander);
                    break;

                case DrownedState.Alert:
                    Stop(); Pose = TSF_CreaturePose.Scream;
                    Face(_target, dt);
                    if (_stateTime >= screamSeconds) Enter(DrownedState.Chase);
                    break;

                case DrownedState.Chase:
                    Pose = TSF_CreaturePose.Move;
                    if (playerVisibleToTouch && playerD < senseDistance) { _target = Player.position; _lastHeard = Time.time; }
                    MoveTo(_target, chaseSpeed);
                    if (Distance(me) > leash || Distance(Player.position) > leash + 6f) { Enter(DrownedState.Return); break; }
                    if (Time.time - _lastHeard > loseSeconds || TSF_Hiding.IsHidden) { _target = Blur(_target, 8f); Enter(DrownedState.Investigate); }
                    break;

                case DrownedState.Return:
                    Pose = TSF_CreaturePose.Move;
                    bool goRest = Time.time - _lastAlarm > calmBeforeRest;
                    Vector3 home = goRest ? restPoint : NearestPatrolPoint(me);
                    MoveTo(home, wanderSpeed * 1.2f);
                    if (Arrived(goRest ? 0.5f : 1f))
                    {
                        if (goRest) Enter(DrownedState.LyingDown);
                        else Enter(DrownedState.Wander);
                    }
                    break;

                case DrownedState.LyingDown:
                    Stop(); Pose = TSF_CreaturePose.LieDown;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, restYaw, 0f), dt * 3f);
                    if (_stateTime >= lieDownSeconds) Enter(DrownedState.Resting);
                    break;
            }
        }

        private void Enter(DrownedState next)
        {
            _state = next; _stateTime = 0f;
            switch (next)
            {
                case DrownedState.Wander: _target = NextPatrolPoint(); _waitTimer = Random.Range(0.5f, 2f); break;
                case DrownedState.Search: _waitTimer = Random.Range(4f, 6.5f); break;
                case DrownedState.Investigate: _lastAlarm = Mathf.Max(_lastAlarm, Time.time - calmBeforeRest + 25f); break;
                case DrownedState.Resting: Pose = TSF_CreaturePose.Lie; _suspicion = 0f; break;
                case DrownedState.Rising: Pose = TSF_CreaturePose.Rise; break;
                case DrownedState.LyingDown: Pose = TSF_CreaturePose.LieDown; break;
                case DrownedState.Alert: Pose = TSF_CreaturePose.Scream; break;
            }
        }

        private void EnterRest()
        {
            if (Agent != null && NavMesh.SamplePosition(restPoint, out NavMeshHit hit, 4f, NavMesh.AllAreas)) Agent.Warp(hit.position);
            transform.rotation = Quaternion.Euler(0f, restYaw, 0f);
            _lastAlarm = Time.time - calmBeforeRest;     // a fresh body may lie back down soon if nothing disturbs it
            Enter(DrownedState.Resting);
            Stop();
        }

        private void Face(Vector3 point, float dt)
        {
            Vector3 dir = point - transform.position; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), dt * 6f);
        }

        /// <summary>Flat distance from a point to the flood water (0 inside it).</summary>
        private float Distance(Vector3 p)
        {
            float dx = Mathf.Max(flood.min.x - p.x, 0f, p.x - flood.max.x);
            float dz = Mathf.Max(flood.min.z - p.z, 0f, p.z - flood.max.z);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private Vector3 NearestPatrolPoint(Vector3 p)
        {
            if (patrolPoints.Length == 0) return restPoint;
            Vector3 best = patrolPoints[0]; float bestD = float.MaxValue;
            foreach (Vector3 q in patrolPoints) { float d = FlatDistance(p, q); if (d < bestD) { bestD = d; best = q; } }
            return best;
        }

        protected override bool CanCatch() =>
            _state != DrownedState.Resting && _state != DrownedState.Rising && _state != DrownedState.LyingDown;

        public override void RespawnAway(Vector3 playerPos, float graceSeconds)
        {
            base.RespawnAway(playerPos, graceSeconds);
            _lastHeard = -99f; _suspicion = 0f; _hasPendingSound = false;
            EnterRest();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.4f);
            Gizmos.DrawWireCube(flood.center, new Vector3(flood.size.x, 0.2f, flood.size.z));
            Gizmos.color = Color.red; Gizmos.DrawSphere(restPoint, 0.3f);
        }
    }
}
