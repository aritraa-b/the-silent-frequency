using System;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2's storm, as a gameplay system. The rain cycles Steady → Downpour → Steady → Lull, easing between
    /// phases over several seconds (the change starts a few seconds early, so the sound itself warns the player).
    /// <see cref="NoiseMultiplier"/> is how loud the player is to every hearing creature: a downpour hides most
    /// noise, a lull makes every step carry, and thunder covers almost anything for a moment.
    ///
    /// It also drives what the storm looks and sounds like: the rain and splash particles that follow the camera, the
    /// layered rain / roof / drips / gutter / wind audio (muffled indoors), lightning flashes with thunder, and the fog.
    /// Indoors is detected by looking straight up from the camera for a roof.
    /// </summary>
    public sealed class TSF_Weather : MonoBehaviour
    {
        public enum RainPhase { Steady, Downpour, Lull }

        public static TSF_Weather Instance { get; private set; }
        /// <summary>Multiplies the loudness of every sound the player makes, as creatures hear it (1 = no weather).</summary>
        public static float NoiseMultiplier => Instance != null ? Instance._noise : 1f;
        /// <summary>0 = dry, 1 = the heaviest downpour.</summary>
        public static float Intensity => Instance != null ? Instance._intensity : 0f;
        public static RainPhase Phase => Instance != null ? Instance._phase : RainPhase.Steady;
        public static bool Indoors => Instance != null && Instance._indoorBlend > 0.5f;
        /// <summary>Raised at the moment of a lightning flash (its brightness, 0..1). The Watcher uses it.</summary>
        public static event Action<float> LightningFlash;

        [Header("Particles")]
        [SerializeField] private ParticleSystem rain;
        [SerializeField] private ParticleSystem splashes;
        [SerializeField] private float maxRainRate = 5200f, maxSplashRate = 420f;

        [Header("Lights")]
        [SerializeField] private Light lightning;
        [SerializeField] private bool lightningEnabled = true;    // off for Chapter 3's snow
        [SerializeField] private float lightningPeak = 7f;

        [Header("Audio")]
        [SerializeField] private AudioClip rainOutdoor, rainRoof, drips, gutter, wind;
        [SerializeField] private AudioClip[] thunderNear = new AudioClip[0], thunderFar = new AudioClip[0];
        [Tooltip("A quiet dark bed under the rain (Chapter 1's tension drone); a little louder in the lulls.")]
        [SerializeField] private AudioClip ambienceBed;

        [Header("Cycle (seconds)")]
        [SerializeField] private Vector2 steadySeconds = new Vector2(60f, 90f);
        [SerializeField] private Vector2 downpourSeconds = new Vector2(40f, 70f);
        [SerializeField] private Vector2 lullSeconds = new Vector2(20f, 30f);
        [SerializeField] private float earlyTell = 6f;            // the next phase starts easing in this long before it begins
        [SerializeField] private float easeSeconds = 7f;

        private static readonly RainPhase[] Cycle = { RainPhase.Steady, RainPhase.Downpour, RainPhase.Steady, RainPhase.Lull };
        private int _cycleIndex;
        private RainPhase _phase = RainPhase.Steady;
        private float _phaseLeft, _intensity = 0.55f, _target = 0.55f, _noise = 1f;
        private float _indoorBlend, _indoorCheck;
        private float _nextLightning = 8f, _flash = -1f, _thunderAt = -1f, _thunderMaskUntil = -1f;
        private bool _thunderNearPending;
        private AudioSource _out, _roof, _drips, _gutter, _wind, _thunder, _bed;
        private AudioLowPassFilter _outMuffle, _thunderMuffle;
        private Color _ambSky, _ambEq, _ambGround, _fogColor;
        [SerializeField, Range(0f, 1f)] private float indoorAmbient = 0.3f;   // how much outdoor ambient light reaches inside
        private float _baseFog;
        private Camera _skyCam;
        private Color _skyBase;

        private void Awake()
        {
            Instance = this;
            _out = Loop(rainOutdoor, "Rain_Outdoor", out _outMuffle);
            _roof = Loop(rainRoof, "Rain_Roof", out _);
            _drips = Loop(drips, "Rain_Drips", out _);
            _gutter = Loop(gutter, "Gutter", out _);
            _wind = Loop(wind, "Wind", out _);
            _bed = Loop(ambienceBed, "AmbienceBed", out _);
            var tgo = new GameObject("Thunder"); tgo.transform.SetParent(transform, false);
            _thunder = tgo.AddComponent<AudioSource>(); _thunder.playOnAwake = false; _thunder.spatialBlend = 0f;
            _thunderMuffle = tgo.AddComponent<AudioLowPassFilter>(); _thunderMuffle.cutoffFrequency = 22000f;
            _ambSky = RenderSettings.ambientSkyColor; _ambEq = RenderSettings.ambientEquatorColor;
            _ambGround = RenderSettings.ambientGroundColor; _fogColor = RenderSettings.fogColor; _baseFog = RenderSettings.fogDensity;
            if (lightning != null) lightning.intensity = 0f;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            RenderSettings.ambientSkyColor = _ambSky; RenderSettings.ambientEquatorColor = _ambEq;
            RenderSettings.ambientGroundColor = _ambGround; RenderSettings.fogColor = _fogColor; RenderSettings.fogDensity = _baseFog;
        }

        private AudioSource Loop(AudioClip clip, string name, out AudioLowPassFilter muffle)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f;
            muffle = go.AddComponent<AudioLowPassFilter>(); muffle.cutoffFrequency = 22000f;
            if (clip != null) { s.time = UnityEngine.Random.Range(0f, clip.length * 0.9f); s.Play(); }
            return s;
        }

        private void Start() { BeginPhase(0); }

        private static float TargetOf(RainPhase p) => p == RainPhase.Downpour ? 1f : p == RainPhase.Lull ? 0.1f : 0.55f;

        private void BeginPhase(int index)
        {
            _cycleIndex = index % Cycle.Length;
            _phase = Cycle[_cycleIndex];
            Vector2 range = _phase == RainPhase.Downpour ? downpourSeconds : _phase == RainPhase.Lull ? lullSeconds : steadySeconds;
            _phaseLeft = UnityEngine.Random.Range(range.x, range.y);
            _target = TargetOf(_phase);
        }

        /// <summary>Skip to the next phase now (test key in the Editor, and for scripted moments).</summary>
        public void NextPhase() { BeginPhase(_cycleIndex + 1); }

        /// <summary>A strike right now, close (the thunder follows almost at once): for scripted moments.</summary>
        public void StrikeNow(float thunderDelay = 0.3f)
        {
            _flash = 0f;
            _thunderAt = Time.time + Mathf.Max(0.05f, thunderDelay);
            _thunderNearPending = true;
            _nextLightning = UnityEngine.Random.Range(14f, 26f);              // no random strike straight after it
            LightningFlash?.Invoke(1f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;      // paused

            // the cycle: ease toward the current phase, and toward the next one in its last few seconds
            _phaseLeft -= dt;
            if (_phaseLeft <= 0f) BeginPhase(_cycleIndex + 1);
            float goal = _phaseLeft < earlyTell ? TargetOf(Cycle[(_cycleIndex + 1) % Cycle.Length]) : _target;
            _intensity = Mathf.MoveTowards(_intensity, goal, dt / easeSeconds);

            // how loud the player is: lull 1.25, steady about 0.8, downpour 0.4; thunder covers almost everything
            float k = Mathf.InverseLerp(0.1f, 1f, _intensity);
            _noise = Mathf.Lerp(1.25f, 0.4f, k);
            if (Time.time < _thunderMaskUntil) _noise = Mathf.Min(_noise, 0.15f);

            Camera cam = ActiveCamera();
            UpdateIndoors(cam, dt);
            UpdateParticles(cam);
            UpdateAudio();
            UpdateLightning(dt);
            RenderSettings.fogDensity = _baseFog * Mathf.Lerp(0.85f, 1.35f, _intensity);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame) { NextPhase(); Debug.Log("[TSF Weather] Phase: " + _phase); }
            if (kb != null && kb.f10Key.wasPressedThisFrame) _nextLightning = 0f;
#endif
        }

        /// <summary>The camera actually drawing the game (the hybrid camera swaps between the head and third-person cameras).</summary>
        public static Camera ActiveCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.isActiveAndEnabled) return main;
            Camera best = null;
            foreach (Camera c in Camera.allCameras)
                if (c.isActiveAndEnabled && c.targetTexture == null && (best == null || c.depth > best.depth)) best = c;
            return best;
        }

        private void UpdateIndoors(Camera cam, float dt)
        {
            _indoorCheck -= dt;
            if (_indoorCheck <= 0f && cam != null)
            {
                _indoorCheck = 0.05f;
                bool roof = Physics.Raycast(cam.transform.position + Vector3.up * 0.2f, Vector3.up, 25f, ~0, QueryTriggerInteraction.Ignore);
                float target = roof ? 1f : 0f;
                if (target != _indoorTarget) OnRoofChanged(roof);
                _indoorTarget = target;
            }
            _indoorBlend = Mathf.MoveTowards(_indoorBlend, _indoorTarget, dt / 0.6f);
        }
        private float _indoorTarget;

        /// <summary>
        /// Under a roof the rain disappears at once (the drops already in the air are cleared, not left to finish
        /// falling); back outside the whole column around the camera fills at once instead of waiting for drops to
        /// fall from above. The sound still crossfades smoothly.
        /// </summary>
        private void OnRoofChanged(bool roof)
        {
            if (roof)
            {
                if (rain != null) rain.Clear();
                if (splashes != null) splashes.Clear();
            }
            else if (rain != null)
            {
                float life = rain.main.startLifetime.constantMax;
                rain.Emit(Mathf.RoundToInt(maxRainRate * _intensity * life));
            }
        }

        private void UpdateParticles(Camera cam)
        {
            if (cam == null) return;
            Vector3 c = cam.transform.position;
            float outside = 1f - _indoorTarget;
            if (rain != null)
            {
                rain.transform.position = new Vector3(c.x, c.y + 4f, c.z);      // a column from 3 m below to 11 m above the eye
                var e = rain.emission; e.rateOverTime = maxRainRate * _intensity * outside;
            }
            if (splashes != null)
            {
                Vector3 feet = c;
                if (Physics.Raycast(c, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)) feet = hit.point;
                splashes.transform.position = new Vector3(c.x, feet.y + 0.03f, c.z);
                var e = splashes.emission; e.rateOverTime = maxSplashRate * _intensity * outside;
            }
        }

        private void UpdateAudio()
        {
            float i = _intensity, inside = _indoorBlend;
            _out.volume = i * (1f - inside * 0.7f);
            _outMuffle.cutoffFrequency = Mathf.Lerp(22000f, 900f, inside);
            _roof.volume = i * inside * 0.95f;
            _drips.volume = (0.12f + (1f - i) * 0.55f) * (1f - inside * 0.4f);
            _gutter.volume = Mathf.Clamp01(i * 0.4f) * (1f - inside * 0.5f);
            _wind.volume = (0.12f + 0.35f * i) * (1f - inside * 0.6f);
            _thunderMuffle.cutoffFrequency = Mathf.Lerp(22000f, 1500f, inside);
            _bed.volume = 0.12f + 0.16f * (1f - i);
        }

        private void UpdateLightning(float dt)
        {
            // lightning never strikes in a lull; more often in a downpour
            if (_phase != RainPhase.Lull && lightningEnabled)
            {
                _nextLightning -= dt;
                if (_nextLightning <= 0f)
                {
                    _nextLightning = _phase == RainPhase.Downpour ? UnityEngine.Random.Range(8f, 20f) : UnityEngine.Random.Range(15f, 35f);
                    float delay = UnityEngine.Random.Range(0.3f, 2.6f);
                    _flash = 0f;
                    _thunderAt = Time.time + delay;
                    _thunderNearPending = delay < 1.1f;
                    LightningFlash?.Invoke(_thunderNearPending ? 1f : 0.85f);
                }
            }

            float bright = 0f;
            if (_flash >= 0f)
            {
                _flash += dt;
                // a double flicker: a strike, a gap, a second strike, then out
                float t = _flash;
                bright = Mathf.Exp(-t / 0.05f) + (t > 0.12f ? 0.8f * Mathf.Exp(-(t - 0.12f) / 0.08f) : 0f);
                if (t > 0.6f) { _flash = -1f; bright = 0f; }
            }
            float scale = _thunderNearPending ? 1f : 0.85f;
            if (lightning != null) lightning.intensity = lightningPeak * bright * scale * (1f - _indoorBlend * 0.6f);
            float a = Mathf.Clamp01(bright * scale);
            Color flashSky = new Color(0.85f, 0.9f, 1.05f);
            // indoors the daylight falls away: rooms, the basement and the stairwells stay dark
            float room = Mathf.Lerp(1f, indoorAmbient, _indoorBlend);
            RenderSettings.ambientSkyColor = Color.Lerp(_ambSky * room, flashSky, a);
            RenderSettings.ambientEquatorColor = Color.Lerp(_ambEq * room, flashSky * 0.75f, a);
            RenderSettings.ambientGroundColor = _ambGround * room;
            RenderSettings.fogColor = Color.Lerp(_fogColor, new Color(0.5f, 0.55f, 0.66f), a);
            // the sky itself lights up: the camera's background (it shows behind the fog) flashes with the strike
            Camera cam = ActiveCamera();
            if (cam != null)
            {
                if (cam != _skyCam) { _skyCam = cam; _skyBase = cam.backgroundColor; }
                cam.backgroundColor = Color.Lerp(_skyBase, new Color(0.55f, 0.6f, 0.75f), a * (1f - _indoorBlend * 0.5f));
            }

            if (_thunderAt > 0f && Time.time >= _thunderAt)
            {
                _thunderAt = -1f;
                AudioClip[] set = _thunderNearPending ? thunderNear : thunderFar;
                if (set != null && set.Length > 0)
                {
                    AudioClip clip = set[UnityEngine.Random.Range(0, set.Length)];
                    if (clip != null) { _thunder.PlayOneShot(clip, _thunderNearPending ? 1f : 0.7f); }
                }
                _thunderMaskUntil = Time.time + (_thunderNearPending ? 1.8f : 1.2f);
            }
        }

        public void ConfigureAmbience(AudioClip bed) { ambienceBed = bed; }

        /// <summary>Snow instead of rain: no lightning, and the cycle's timings (a gust is the Downpour phase).</summary>
        public void ConfigureSnow(Vector2 steady, Vector2 gust, Vector2 lull, float rate)
        {
            lightningEnabled = false; steadySeconds = steady; downpourSeconds = gust; lullSeconds = lull; maxRainRate = rate;
        }

        public void Configure(ParticleSystem rainSystem, ParticleSystem splashSystem, Light lightningLight,
            AudioClip outdoor, AudioClip roof, AudioClip dripClip, AudioClip gutterClip, AudioClip windClip,
            AudioClip[] near, AudioClip[] far)
        {
            rain = rainSystem; splashes = splashSystem; lightning = lightningLight;
            rainOutdoor = outdoor; rainRoof = roof; drips = dripClip; gutter = gutterClip; wind = windClip;
            thunderNear = near; thunderFar = far;
        }
    }
}
