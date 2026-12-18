using TSF.Gameplay;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// The Watcher (Chapter 2): it only moves while nobody is watching it. "Watched" means on the player's screen,
    /// nothing solid in between, and lit: inside the flashlight beam, close enough to make out in the dark, or during a
    /// lightning flash (which lights the whole street for a moment). While watched it is frozen mid-stride; the moment
    /// it is not, it comes for the player, silently and fast. It can only catch the player while unwatched.
    /// It wakes when the player comes within range of its post and gives up beyond its leash, walking back to it.
    /// </summary>
    public sealed class TSF_Watcher : TSF_CreatureBase
    {
        public enum WatcherState { Dormant, Stalk, Return }

        [Header("Post")]
        [SerializeField] private Vector3 home;
        [SerializeField] private float homeYaw;
        [SerializeField] private float wakeRadius = 32f;       // player this close to its post wakes it
        [SerializeField] private float leash = 55f;            // it gives up beyond this from its post

        [Header("Being watched")]
        [SerializeField] private float viewDistance = 45f;
        [SerializeField] private float beamRange = 16f;        // the flashlight reaches about this far
        [SerializeField] private float beamHalfAngle = 26f;
        [SerializeField] private float seeInDark = 28f;        // in the overcast evening light it can be made out this far without a torch
        [SerializeField] private float flashSeconds = 0.6f;    // a lightning flash counts as light this long

        [Header("Movement")]
        [SerializeField] private float stalkSpeed = 3.0f;      // the player sprints at 3.6, walks backwards at 1.8
        [SerializeField] private float closeSpeed = 4.2f;      // the last few metres
        [SerializeField] private AudioClip noticedClip;        // the player's gasp when it is suddenly close

        private WatcherState _state = WatcherState.Dormant;
        private float _snapIn = 1.5f;
        private float _flashUntil = -1f, _lastWatched = -99f, _gaspCooldown;
        private bool _watched, _wasWatched = true;
        private TSF_Flashlight _flashlight;
        private AudioSource _gasp;

        public WatcherState State => _state;
        public bool Watched => _watched;
        public override bool Hunting => _state == WatcherState.Stalk;
        protected override bool ThreatActive => _state == WatcherState.Stalk;

        public void Configure(Vector3 post, float yaw, AudioClip gasp)
        {
            home = post; homeYaw = yaw; noticedClip = gasp;
            ConfigureBase(new[] { post }, "IT WAS RIGHT BEHIND YOU", "Don't look away.");
            catchRange = 1.5f;
        }

        protected override void Start()
        {
            base.Start();
            _flashlight = FindAnyObjectByType<TSF_Flashlight>();
            if (noticedClip != null)
            {
                _gasp = gameObject.AddComponent<AudioSource>();
                _gasp.playOnAwake = false; _gasp.spatialBlend = 0f; _gasp.volume = 0.8f;
            }
            transform.rotation = Quaternion.Euler(0f, homeYaw, 0f);
        }

        protected override void OnEnable() { base.OnEnable(); TSF_Weather.LightningFlash += OnLightning; }
        protected override void OnDisable() { base.OnDisable(); TSF_Weather.LightningFlash -= OnLightning; }
        private void OnLightning(float strength) { _flashUntil = Time.time + flashSeconds * Mathf.Max(0.5f, strength); }

        protected override void Think(float dt)
        {
            _gaspCooldown -= dt;
            _watched = IsWatched();
            if (_watched) _lastWatched = Time.time;
            float toPlayer = FlatDistance(transform.position, Player.position);
            float fromHome = FlatDistance(Player.position, home);

            // frozen the instant it is watched: no movement, no animation
            Frozen = _watched;
            if (_watched)
            {
                Stop();
                if (!_wasWatched && toPlayer < 7f && _gaspCooldown <= 0f && _gasp != null)
                {
                    _gasp.PlayOneShot(noticedClip);      // you turn around and it is right there
                    _gaspCooldown = 8f;
                }
                _wasWatched = true;
                // still alive while it is held: every second or two it snaps round a little further to face you
                _snapIn -= dt;
                if (_snapIn <= 0f && toPlayer < 22f)
                {
                    _snapIn = Random.Range(1.1f, 2.6f);
                    Vector3 f = Player.position - transform.position; f.y = 0f;
                    if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(f), Random.Range(14f, 30f));
                }
                return;
            }
            _wasWatched = false;

            switch (_state)
            {
                case WatcherState.Dormant:
                    Stop(); Pose = TSF_CreaturePose.Idle;
                    if (fromHome < wakeRadius && !TSF_Hiding.IsHidden) _state = WatcherState.Stalk;
                    break;

                case WatcherState.Stalk:
                    Pose = TSF_CreaturePose.Move;
                    if (TSF_Hiding.IsHidden || fromHome > leash || FlatDistance(transform.position, home) > leash) { _state = WatcherState.Return; break; }
                    MoveTo(Player.position, toPlayer < 6f ? closeSpeed : stalkSpeed);
                    break;

                case WatcherState.Return:
                    Pose = TSF_CreaturePose.Move;
                    MoveTo(home, stalkSpeed * 0.7f);
                    if (fromHome < wakeRadius * 0.8f && !TSF_Hiding.IsHidden) _state = WatcherState.Stalk;
                    else if (Arrived(0.8f))
                    {
                        transform.rotation = Quaternion.Euler(0f, homeYaw, 0f);
                        _state = WatcherState.Dormant;
                    }
                    break;
            }
        }

        /// <summary>On screen, in sight and lit (beam, close, or lightning).</summary>
        private bool IsWatched()
        {
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) return false;
            Vector3 eye = cam.transform.position;
            Vector3 chest = transform.position + Vector3.up * 1.3f;
            float d = Vector3.Distance(eye, chest);
            if (d > viewDistance) return false;

            // third person: the camera sits behind Elias, so something right behind him can still be on screen.
            // Only what is in front of him counts as watched: he can't see behind his own back.
            if (Player != null)
            {
                Vector3 look = cam.transform.forward; look.y = 0f;
                Vector3 toIt = transform.position - Player.position; toIt.y = 0f;
                if (look.sqrMagnitude > 0.001f && Vector3.Dot(look.normalized, toIt) < 0.6f) return false;
            }
            Vector3 v = cam.WorldToViewportPoint(chest);
            if (v.z <= 0f || v.x < -0.02f || v.x > 1.02f || v.y < -0.05f || v.y > 1.05f) return false;

            bool lit = Time.time < _flashUntil || FlatDistance(transform.position, Player.position) < seeInDark;
            if (!lit && _flashlight != null && _flashlight.IsOn)
            {
                Transform beam = _flashlight.LightSource != null ? _flashlight.LightSource.transform : cam.transform;
                Vector3 toIt = chest - beam.position;
                lit = toIt.magnitude < beamRange && Vector3.Angle(beam.forward, toIt) < beamHalfAngle;
            }
            if (!lit) return false;

            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            // the head or the chest in clear sight is enough
            return !Physics.Linecast(eye, chest, mask, QueryTriggerInteraction.Ignore) ||
                   !Physics.Linecast(eye, transform.position + Vector3.up * 1.85f, mask, QueryTriggerInteraction.Ignore);
        }

        protected override bool CanCatch() => !_watched && _state == WatcherState.Stalk;

        public override void RespawnAway(Vector3 playerPos, float graceSeconds)
        {
            base.RespawnAway(playerPos, graceSeconds);
            if (Agent != null && Agent.isOnNavMesh) Agent.Warp(home);
            transform.rotation = Quaternion.Euler(0f, homeYaw, 0f);
            _state = WatcherState.Dormant; Frozen = false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.4f);
            Gizmos.DrawWireSphere(home, wakeRadius);
        }
    }
}
