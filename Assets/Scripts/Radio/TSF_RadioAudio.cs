using UnityEngine;

namespace TSF.Radio
{
    /// <summary>
    /// Plays the radio through a 3D AudioSource on the console. Static fills the speaker while the
    /// dial is off-signal and fades out as you tune in; a steady tone fades in with the signal and
    /// is clean at lock. Overall level follows the volume dial (perceptual curve, volume^1.5).
    /// Silent while the radio is off.
    ///
    /// The sound is synthesised in code (TSF_RadioSynth); the AudioSource only hosts it. The
    /// transmissions themselves (voices) are added in a later step.
    /// </summary>
    [RequireComponent(typeof(TSF_RadioReceiver))]
    public sealed class TSF_RadioAudio : MonoBehaviour
    {
        public const float MaxStaticAmplitude = 0.16f;
        /// <summary>Static is pulled down to this fraction while a voice (transmission or tower) is speaking.</summary>
        public const float VoiceDuck = 0.3f;
        public const float MaxToneAmplitude = 0.25f;

        [SerializeField] private float toneFrequencyHz = TSF_RadioSynth.DefaultToneHz;
        [SerializeField] private float minDistance = 1.0f;
        [SerializeField] private float maxDistance = 14.0f;

        private TSF_RadioReceiver _receiver;
        private TSF_TransmissionVoice _voice;
        private float _duck = 1f;
        private TSF_RadioSynth _synth;
        private AudioSource _source;
        private int _sampleRate = 48000;

        public AudioSource Source => _source;
        public TSF_RadioSynth Synth => _synth;

        /// <summary>Static and tone amplitudes (0..1) for the tuner's current state.</summary>
        public static void ComputeTargets(TSF_RadioTuner tuner, out float staticAmplitude, out float toneAmplitude)
        {
            if (!tuner.Powered)
            {
                staticAmplitude = 0f;
                toneAmplitude = 0f;
                return;
            }

            float gain = Mathf.Pow(tuner.Volume, 1.5f);
            staticAmplitude = tuner.StaticAmount * gain * MaxStaticAmplitude;
            toneAmplitude = tuner.SignalStrength * gain * MaxToneAmplitude;
        }

        private void Awake()
        {
            _receiver = GetComponent<TSF_RadioReceiver>();
            _voice = GetComponent<TSF_TransmissionVoice>();
            _sampleRate = AudioSettings.outputSampleRate;
            _synth = new TSF_RadioSynth(toneFrequencyHz);

            _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();

            // A silent looping clip keeps the source "playing" so Unity runs our filter every buffer.
            var carrier = AudioClip.Create("TSF_RadioCarrier", 1024, 1, _sampleRate, false);
            carrier.SetData(new float[1024], 0);

            _source.clip = carrier;
            _source.playOnAwake = false;
            _source.loop = true;
            _source.volume = 1f;
            _source.spatialBlend = 1f;
            _source.dopplerLevel = 0f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = minDistance;
            _source.maxDistance = maxDistance;
        }

        private void OnEnable()
        {
            if (_source != null && !_source.isPlaying) _source.Play();
        }

        private void OnDisable()
        {
            if (_source != null) _source.Stop();
        }

        private void Update()
        {
            ComputeTargets(_receiver.Tuner, out float staticAmplitude, out float toneAmplitude);
            bool speaking = (_voice != null && _voice.Speaking) || TSF.Audio.TSF_VoiceOver.WorldVoiceActive;
            _duck = Mathf.MoveTowards(_duck, speaking ? VoiceDuck : 1f, Time.deltaTime * 3f);
            _synth.TargetStatic = staticAmplitude * _duck;
            _synth.TargetTone = toneAmplitude;
        }

        // Runs on the audio thread: no Unity object access here.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            TSF_RadioSynth synth = _synth;
            if (synth == null) return;
            synth.Render(data, channels, _sampleRate);
        }
    }
}
