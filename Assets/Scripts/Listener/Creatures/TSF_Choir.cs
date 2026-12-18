using TSF.Audio;
using TSF.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>
    /// Chapter 3's creature: the Choir, what is left of Site North-9's crew. Blind; it hunts by sound, and it hears a
    /// radio from much further away than a footstep (the handheld's hiss, a voice through it, the phase console). It
    /// copies what it hears: a few seconds after a sound it sings it back from where it stands, in a voice from the
    /// night line ("Unit three?", "Over here."), to draw the listener in. Close enough, a steady hum gives it away.
    /// When the silence is sent (TSF_C3_Scope.Transmitted) every Choir knows where Elias is for a while and runs.
    /// </summary>
    public sealed class TSF_Choir : TSF_CreatureBase
    {
        public enum ChoirState { Drift, Listen, Investigate, Sing, Hunt, Return }

        [Header("Hearing")]
        [SerializeField] private float hearing = 1.0f;
        [SerializeField] private float radioBoost = 2.0f;        // a radio is heard this many times further (hiss: about 18 m)
        [SerializeField] private float indoorDamping = 0.6f;
        [SerializeField] private float investigateThreshold = 0.05f;
        [SerializeField] private float huntThreshold = 0.48f;
        [SerializeField] private float senseDistance = 3f;

        [Header("Speeds")]
        [SerializeField] private float driftSpeed = 0.8f, investigateSpeed = 1.7f, huntSpeed = 3.25f;

        [Header("Voice")]
        [SerializeField] private AudioClip[] mimic = new AudioClip[0];
        [SerializeField] private AudioClip hum, scream;
        [SerializeField] private float leash = 40f;

        private ChoirState _state = ChoirState.Drift;
        private float _stateTime, _wait, _lastHeard = -99f, _suspicion, _singAt = -1f, _nextSing, _finaleUntil = -1f;
        private Vector3 _target, _home;
        private AudioSource _voice, _hum;
        private int _playerId;

        public ChoirState State => _state;
        public override bool Hunting => _state == ChoirState.Hunt;

        public void Configure(Vector3[] patrol, AudioClip[] mimicLines, AudioClip humLoop, AudioClip screamClip)
        {
            mimic = mimicLines ?? new AudioClip[0]; hum = humLoop; scream = screamClip;
            ConfigureBase(patrol, "IT SANG YOUR NAME", "It only knows the voices it has heard. Don't answer.");
        }

        protected override void Awake()
        {
            base.Awake();
            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false; _voice.spatialBlend = 1f; _voice.minDistance = 4f; _voice.maxDistance = 45f; _voice.rolloffMode = AudioRolloffMode.Linear; _voice.dopplerLevel = 0f;
            _hum = gameObject.AddComponent<AudioSource>();
            _hum.playOnAwake = false; _hum.loop = true; _hum.spatialBlend = 1f; _hum.minDistance = 1.5f; _hum.maxDistance = 14f; _hum.volume = 0.5f; _hum.dopplerLevel = 0f;
        }

        protected override void Start()
        {
            base.Start();
            _home = transform.position;
            if (Player != null) _playerId = Player.gameObject.GetEntityId().GetHashCode();
            if (hum != null) { _hum.clip = hum; _hum.time = Random.value * hum.length; _hum.Play(); }
            _nextSing = Time.time + Random.Range(20f, 40f);
            Enter(ChoirState.Drift);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            TSF_SoundEventBus.Subscribe(OnSound);
            TSF_C3_Scope.Transmitted += OnTransmitted;
            if (TSF_C3_Scope.Sent && _finaleUntil < 0f && Time.timeSinceLevelLoad > 2f) OnTransmitted();   // switched on after the send: it joins the run
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            TSF_SoundEventBus.Unsubscribe(OnSound);
            TSF_C3_Scope.Transmitted -= OnTransmitted;
        }

        private void OnTransmitted()
        {
            _finaleUntil = Time.time + 45f;
            leash = 400f;
            huntSpeed = Mathf.Max(huntSpeed, 3.3f);
            HoldTimer = Random.Range(1.5f, 4f);          // a breath of quiet first
            if (Player != null) { _target = Player.position; _lastHeard = Time.time; }
            Scream();
            Enter(ChoirState.Hunt);
        }

        // ---- hearing ------------------------------------------------------------------------------------------

        private void OnSound(TSF_SoundEvent sound)
        {
            if (Player == null || HasCaught || Paused || HoldTimer > 0f) return;
            bool playerSound = IsPlayerSound(sound);
            float radius = sound.Radius * hearing * TSF_Weather.NoiseMultiplier;
            if (sound.Category == TSF_SoundCategory.Radio) radius *= radioBoost;
            if (playerSound && TSF_Weather.Indoors) radius *= indoorDamping;
            float d = Vector3.Distance(transform.position, sound.WorldPosition);
            if (radius <= 0.01f || d > radius) return;
            float perceived = sound.Loudness * (1f - d / radius);
            if (perceived < investigateThreshold) return;

            // it will sing this back in a while
            if (_singAt < 0f && Time.time > _nextSing - 15f) _singAt = Time.time + Random.Range(3f, 7f);

            if (_state == ChoirState.Hunt) { if (playerSound) { _target = sound.WorldPosition; _lastHeard = Time.time; } return; }
            if (playerSound)
            {
                _suspicion += perceived;
                if (perceived >= huntThreshold || _suspicion >= huntThreshold * 1.3f) { _target = sound.WorldPosition; _lastHeard = Time.time; _suspicion = 0f; Scream(); Enter(ChoirState.Hunt); return; }
            }
            Vector2 r = Random.insideUnitCircle * (d * 0.1f);
            _target = sound.WorldPosition + new Vector3(r.x, 0f, r.y);
            Enter(ChoirState.Listen);
        }

        private bool IsPlayerSound(in TSF_SoundEvent s) =>
            (s.Category == TSF_SoundCategory.Footstep || s.Category == TSF_SoundCategory.Radio || s.Category == TSF_SoundCategory.Object || s.Category == TSF_SoundCategory.Door) &&
            (s.SourceObjectId == 0 || s.SourceObjectId == _playerId || (s.WorldPosition - Player.position).sqrMagnitude < 9f ||
             s.Category == TSF_SoundCategory.Object || s.Category == TSF_SoundCategory.Door);

        // ---- decisions ----------------------------------------------------------------------------------------

        protected override void Think(float dt)
        {
            _stateTime += dt;
            _suspicion = Mathf.Max(0f, _suspicion - dt * 0.1f);
            float playerD = FlatDistance(transform.position, Player.position);
            bool finale = Time.time < _finaleUntil;
            if (finale && Player != null) { _target = Player.position; _lastHeard = Time.time; if (_state != ChoirState.Hunt) Enter(ChoirState.Hunt); }

            // the song: a copied voice from where it stands
            if (_singAt > 0f && Time.time >= _singAt && _state != ChoirState.Hunt) { _singAt = -1f; Enter(ChoirState.Sing); }
            else if (_state == ChoirState.Drift && Time.time > _nextSing && playerD < 40f) Enter(ChoirState.Sing);

            switch (_state)
            {
                case ChoirState.Drift:
                    if (_wait > 0f) { _wait -= dt; Stop(); Pose = TSF_CreaturePose.Idle; break; }
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_target, driftSpeed);
                    if (Arrived(1f) || _stateTime > 40f) { _wait = Random.Range(3f, 7f); _target = NextPatrolPoint(); _stateTime = 0f; }
                    break;

                case ChoirState.Listen:
                    Stop(); Pose = TSF_CreaturePose.Idle;
                    Face(_target, dt);
                    if (_stateTime > 1.4f) Enter(ChoirState.Investigate);
                    break;

                case ChoirState.Investigate:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_target, investigateSpeed);
                    if (!TSF_Hiding.IsHidden && playerD < senseDistance) { _target = Player.position; Scream(); Enter(ChoirState.Hunt); break; }
                    if (Arrived(1.2f) || _stateTime > 25f) { _wait = Random.Range(3f, 6f); Enter(ChoirState.Drift); }
                    break;

                case ChoirState.Sing:
                    Stop(); Pose = TSF_CreaturePose.Idle;
                    if (_stateTime < dt * 1.5f) SingNow();
                    if (_stateTime > 3.5f) Enter(ChoirState.Drift);
                    break;

                case ChoirState.Hunt:
                    Pose = TSF_CreaturePose.Move;
                    if (!TSF_Hiding.IsHidden && playerD < senseDistance) { _target = Player.position; _lastHeard = Time.time; }
                    MoveTo(_target, huntSpeed);
                    if (!finale && FlatDistance(transform.position, _home) > leash) { Enter(ChoirState.Return); break; }
                    if (!finale && (Time.time - _lastHeard > 5f || TSF_Hiding.IsHidden) && Arrived(1.5f)) { _wait = 4f; Enter(ChoirState.Listen); }
                    break;

                case ChoirState.Return:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(_home, driftSpeed * 1.4f);
                    if (Arrived(1.5f)) Enter(ChoirState.Drift);
                    break;
            }
        }

        private void Enter(ChoirState next)
        {
            _state = next; _stateTime = 0f;
            if (next == ChoirState.Drift && _wait <= 0f) _target = NextPatrolPoint();
            if (next == ChoirState.Hunt) Pose = TSF_CreaturePose.Scream;
        }

        private void SingNow()
        {
            _nextSing = Time.time + Random.Range(28f, 50f);
            if (mimic.Length == 0 || _voice == null) return;
            AudioClip c = mimic[Random.Range(0, mimic.Length)];
            if (c == null) return;
            _voice.pitch = Random.Range(0.94f, 1.04f);
            _voice.PlayOneShot(c, 1f);
        }

        private void Scream()
        {
            if (scream != null && _voice != null) _voice.PlayOneShot(scream, 0.9f);
        }

        private void Face(Vector3 point, float dt)
        {
            Vector3 dir = point - transform.position; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), dt * 3f);
        }

        protected override bool CanCatch() => _state == ChoirState.Hunt || _state == ChoirState.Investigate;

        public override void RespawnAway(Vector3 playerPos, float graceSeconds)
        {
            base.RespawnAway(playerPos, graceSeconds);
            _suspicion = 0f; _singAt = -1f; _lastHeard = -99f;
            if (Time.time < _finaleUntil) _finaleUntil = Time.time + 20f + graceSeconds;   // the run goes on after a retry, a little gentler
            _home = transform.position;
            Enter(ChoirState.Drift);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.7f, 0.85f, 1f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, 3f);
        }
    }
}
