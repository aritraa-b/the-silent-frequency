using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The background night sound: one looping recording (crickets with an owl calling now and then).
    /// It plays as a 2D sound (it follows the player). When the player is inside the station it gets
    /// quieter and dull (low-pass filter), and eases back when they step outside.
    /// </summary>
    public sealed class TSF_NightAmbience : MonoBehaviour
    {
        public const float OpenCutoffHz = 22000f;

        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0f, 1f)] private float outdoorLevel = 0.5f;
        [SerializeField, Range(0f, 1f)] private float indoorLevelScale = 0.35f;
        [SerializeField, Range(200f, 5000f)] private float indoorCutoffHz = 600f;
        [SerializeField, Min(0.05f)] private float transitionSeconds = 0.8f;
        [SerializeField] private TSF_StationInterior interior;

        private AudioSource _source;
        private AudioLowPassFilter _lowPass;
        private float _level;
        private float _muffle;
        private bool _initialised;

        public AudioSource Source => _source;
        public AudioLowPassFilter LowPass => _lowPass;
        public AudioClip Clip => clip;
        public float TargetLevel { get; private set; }
        public float TargetMuffle { get; private set; }
        public float CurrentLevel => _level;
        public float CurrentMuffle => _muffle;
        public float IndoorCutoffHz => indoorCutoffHz;

        /// <summary>Level and muffling for the player's position.</summary>
        public static void ComputeTargets(bool inside, float outdoor, float indoorScale, out float level, out float muffle)
        {
            level = outdoor * (inside ? indoorScale : 1f);
            muffle = inside ? 1f : 0f;
        }

        /// <summary>Filter cutoff for a muffle amount 0 (open air) to 1 (inside), blended on a log scale.</summary>
        public static float CutoffFor(float muffle, float indoorCutoff)
        {
            float m = Mathf.Clamp01(muffle);
            return Mathf.Exp(Mathf.Lerp(Mathf.Log(OpenCutoffHz), Mathf.Log(indoorCutoff), m));
        }

        public void Configure(TSF_StationInterior stationInterior, AudioClip nightClip = null)
        {
            interior = stationInterior;
            if (nightClip != null) SetClip(nightClip);
        }

        public void SetClip(AudioClip nightClip)
        {
            clip = nightClip;
            if (_source == null) return;
            bool wasPlaying = _source.isPlaying;
            _source.clip = clip;
            if (clip != null && (wasPlaying || isActiveAndEnabled)) _source.Play();
        }

        private void Awake()
        {
            // own child holder (built inactive): no play-on-awake with an empty clip, and the low-pass filter
            // only muffles the night sound, not the other sources on the systems object
            var holder = new GameObject("TSF_NightAmbienceAudio");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            _source = holder.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _lowPass = holder.AddComponent<AudioLowPassFilter>();
            holder.SetActive(true);

            _source.clip = clip;
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.volume = 0f;
            _lowPass.cutoffFrequency = OpenCutoffHz;

            if (clip == null)
                Debug.LogWarning("[TSF] TSF_NightAmbience has no clip. Rebuild the scene (TSF > U3a > Build TSF_U3a_RadioTest Scene) with Assets/Audio/TSF_NightAmbience.ogg in the project.");
        }

        private void OnEnable()
        {
            if (_source != null && _source.clip != null && !_source.isPlaying) _source.Play();
        }

        private void OnDisable()
        {
            if (_source != null) _source.Stop();
        }

        private void Update()
        {
            Evaluate(Time.unscaledDeltaTime);
        }

        /// <summary>Works out the targets and eases the real volume and filter towards them.</summary>
        public void Evaluate(float deltaTime)
        {
            bool inside = interior != null && interior.IsInside;
            ComputeTargets(inside, outdoorLevel, indoorLevelScale, out float level, out float muffle);
            TargetLevel = level;
            TargetMuffle = muffle;

            if (!_initialised)
            {
                _level = level;                       // start at the right place, no fade from silence
                _muffle = muffle;
                _initialised = true;
            }
            else
            {
                float step = Mathf.Max(0f, deltaTime) / transitionSeconds;
                _level = Mathf.MoveTowards(_level, level, step * Mathf.Max(outdoorLevel, 0.0001f));
                _muffle = Mathf.MoveTowards(_muffle, muffle, step);
            }

            if (_source != null) _source.volume = _level;
            if (_lowPass != null) _lowPass.cutoffFrequency = CutoffFor(_muffle, indoorCutoffHz);
        }
    }
}
