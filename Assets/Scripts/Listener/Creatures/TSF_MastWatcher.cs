using TSF.Gameplay;
using TSF.Player;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// The Watcher on the mast (Chapter 2, the climb). Once the relay is patched and the player is up the mast, a third
    /// Watcher stands on a rooftop across the street. Every few seconds it is not watched, it is suddenly one place
    /// closer: the rooftop edge, the exchange roof, the foot of the mast, then each platform. Staring it down (watched,
    /// lit, in clear sight) for a few seconds sends it back one place. When it reaches the player's level and is left
    /// unwatched once more, it takes them. Lightning lights it up wherever it is.
    /// Climbing needs the player's eyes on the ladder, so every stretch of ladder is time it is not being watched.
    /// </summary>
    public sealed class TSF_MastWatcher : MonoBehaviour, TSF_ICreature
    {
        [SerializeField] private Vector3[] places = new Vector3[0];     // far → near; the last ones are the platforms
        [SerializeField] private float[] facingYaw = new float[0];
        [SerializeField] private float activeAboveY = 12f;              // the player counts as "up the mast" above this
        [SerializeField] private float stepSeconds = 3.2f;              // unwatched this long → one place closer
        [SerializeField] private float stareSeconds = 2.4f;             // watched this long → one place back
        [SerializeField] private Animation anim;
        [SerializeField] private AudioClip gasp;

        private int _place;
        private float _unwatched, _watchedFor, _flashUntil = -1f;
        private bool _seenSinceMove = true, _caught;
        private Transform _player;
        private TSF_Flashlight _flashlight;
        private TSF_GameOverScreen _gameOver;
        private AudioSource _gaspSrc;
        private Renderer[] _renderers;

        public int Place => _place;
        public bool Active { get; private set; }

        public void Configure(Vector3[] spots, float[] yaws, float activeY, Animation animation, AudioClip gaspClip)
        {
            places = spots; facingYaw = yaws; activeAboveY = activeY; anim = animation; gasp = gaspClip;
        }

        private void Start()
        {
            var motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (motor != null) _player = motor.transform;
            _flashlight = FindAnyObjectByType<TSF_Flashlight>();
            _gameOver = FindAnyObjectByType<TSF_GameOverScreen>();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _gaspSrc = gameObject.AddComponent<AudioSource>();
            _gaspSrc.playOnAwake = false; _gaspSrc.spatialBlend = 0f; _gaspSrc.volume = 0.8f;
            if (anim != null) { anim.playAutomatically = false; anim.Stop(); }
            SetVisible(false);
            MoveTo(0);
        }

        private void OnEnable() { TSF_Weather.LightningFlash += OnLightning; }
        private void OnDisable() { TSF_Weather.LightningFlash -= OnLightning; }
        private void OnLightning(float s) { _flashUntil = Time.time + 0.6f; }

        private void Update()
        {
            if (_player == null || places.Length == 0) return;
            bool paused = TSF_MainMenu.IsOpen || TSF_PauseMenu.IsPaused || (_gameOver != null && _gameOver.IsShowing);
            bool up = _player.position.y > activeAboveY;
            bool shouldBeActive = TSF_PatchPanel.Patched && !TSF_DishCrank.Aligned && up && !_caught;
            if (shouldBeActive != Active)
            {
                Active = shouldBeActive;
                SetVisible(Active);
                if (!Active && !_caught && !up) MoveTo(0);     // back down on the roof: it waits across the street again
            }
            if (!Active || paused) return;

            float dt = Time.deltaTime;
            bool watched = IsWatched();
            if (watched)
            {
                _unwatched = 0f;
                _watchedFor += dt;
                if (!_seenSinceMove)
                {
                    _seenSinceMove = true;
                    if (gasp != null && Vector3.Distance(transform.position, _player.position) < 9f) _gaspSrc.PlayOneShot(gasp);
                }
                if (_watchedFor >= stareSeconds && _place > 0) { MoveTo(_place - 1); _watchedFor = 0f; }
                return;
            }

            _watchedFor = 0f;
            _unwatched += dt;
            bool atPlayer = places[_place].y > _player.position.y - 1.5f && _place >= places.Length - 3;
            if (atPlayer && _unwatched >= stepSeconds * 0.6f) { Take(); return; }
            if (_unwatched >= stepSeconds && _place < places.Length - 1) { MoveTo(_place + 1); _unwatched = 0f; }
        }

        private void MoveTo(int i)
        {
            _place = Mathf.Clamp(i, 0, places.Length - 1);
            transform.position = places[_place];
            float yaw = _place < facingYaw.Length ? facingYaw[_place] : 0f;
            if (_player != null)
            {
                Vector3 d = _player.position - places[_place]; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(d).eulerAngles.y;
            }
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _seenSinceMove = false;
            Pose();
        }

        /// <summary>A new frozen pose each time it moves: a frame from its walk or run, never the same twice.</summary>
        private void Pose()
        {
            if (anim == null) return;
            string clip = Random.value < 0.5f ? "Walk" : "Run";
            AnimationState s = anim[clip];
            if (s == null) return;
            anim.Play(clip);
            s.time = Random.value * s.length; s.speed = 0f;
            anim.Sample();
        }

        private void Take()
        {
            if (_caught) return;
            _caught = true;
            Vector3 d = _player.position - transform.position; d.y = 0f;
            transform.position = _player.position - (d.sqrMagnitude > 0.01f ? d.normalized : _player.forward) * -0.9f;   // right behind them
            if (TSF_Ladder.Current != null) TSF_Ladder.Current.Release();
            if (_gameOver != null) _gameOver.Show("IT WAS RIGHT BEHIND YOU", "Don't look away for long up there.");
        }

        public void RespawnAway(Vector3 playerPos, float graceSeconds)
        {
            if (TSF_Ladder.Current != null) TSF_Ladder.Current.Release();   // a respawn always takes the player off any ladder
            _caught = false; _unwatched = 0f; _watchedFor = 0f;
            Active = false; SetVisible(false);
            MoveTo(0);
        }

        private void SetVisible(bool on)
        {
            if (_renderers == null) return;
            foreach (Renderer r in _renderers) if (r != null) r.enabled = on;
        }

        private bool IsWatched()
        {
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) return false;
            Vector3 eye = cam.transform.position, chest = transform.position + Vector3.up * 1.4f;
            float d = Vector3.Distance(eye, chest);
            if (d > 70f) return false;
            Vector3 v = cam.WorldToViewportPoint(chest);
            if (v.z <= 0f || v.x < 0.05f || v.x > 0.95f || v.y < 0.05f || v.y > 0.95f) return false;
            bool lit = Time.time < _flashUntil || d < 38f;      // evening light: visible across the street, lost in the rain haze beyond
            if (!lit && _flashlight != null && _flashlight.IsOn)
            {
                Transform beam = _flashlight.LightSource != null ? _flashlight.LightSource.transform : cam.transform;
                Vector3 to = chest - beam.position;
                lit = to.magnitude < 30f && Vector3.Angle(beam.forward, to) < 24f;   // up here the beam carries across the street
            }
            if (!lit) return false;
            int mask = ~0;
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) mask &= ~(1 << playerLayer);
            return !Physics.Linecast(eye, chest, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
