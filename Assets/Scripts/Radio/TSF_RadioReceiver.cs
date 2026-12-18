using System;
using TSF.Audio;
using TSF.Interaction;
using UnityEngine;

namespace TSF.Radio
{
    /// <summary>
    /// Scene component that turns the radio console's three dials and power switch into a
    /// TSF_RadioTuner, and makes the radio audible to the world through the sound-event bus.
    ///
    /// Dial mapping (every dial has 36 detents, values 0..35):
    ///   Coarse dial: about 0.57 MHz per detent, 88.0 MHz at 0 up to 108.0 MHz at 35.
    ///   Fine dial:   0.1 MHz per detent, centred on 'fineDialCentre' (no offset at the centre).
    ///   Volume dial: 0 (silent) to 35 (full).
    /// Every frequency from 88.0 to 108.0 MHz can be reached with the coarse and fine dials.
    ///
    /// The radio is powered only while the console power switch is ON and main power is
    /// available (mainPowerAvailable; the power puzzle will drive it later).
    ///
    /// While powered and audible the radio raises a Radio-category TSF_SoundEvent every
    /// 'noiseIntervalSeconds': louder and further-reaching the higher the volume.
    /// </summary>
    public sealed class TSF_RadioReceiver : MonoBehaviour
    {
        public const int DialMaxValue = TSF_Dial.DetentCount - 1;

        [Header("Console controls")]
        [SerializeField] private TSF_Dial coarseDial;
        [SerializeField] private TSF_Dial fineDial;
        [SerializeField] private TSF_Dial volumeDial;
        [SerializeField] private TSF_ToggleSwitch powerSwitch;

        [Header("Tuning")]
        [SerializeField, Range(0, 35)] private int fineDialCentre = 18;
        [Tooltip("Placeholder signals at 91.3, 97.7 and 104.2 MHz until the transmissions are data-driven.")]
        [SerializeField] private bool addPlaceholderSignals = true;
        [Tooltip("The transmissions on the dial. When empty, the three placeholder signals are used instead.")]
        [SerializeField] private TSF_TransmissionSet transmissions;

        [Header("Power")]
        [Tooltip("The generator and breaker puzzle will switch this later.")]
        [SerializeField] private bool mainPowerAvailable = true;

        [Header("Radio noise (sound events)")]
        [SerializeField] private float noiseIntervalSeconds = 1.0f;
        [SerializeField, Range(0f, 1f)] private float minAudibleVolume = 0.05f;
        [SerializeField, Range(0f, 1f)] private float maxLoudness = 0.9f;
        [SerializeField] private float minRadius = 2.0f;
        [SerializeField] private float maxRadius = 14.0f;

        [Header("Temporary debug readout")]
        [SerializeField] private bool showDebugReadout = true;

        private TSF_RadioTuner _tuner;
        private float _noiseTimer;
        private string _readout = "";
        private GUIStyle _readoutStyle;
        private bool _subscribed;

        public TSF_RadioTuner Tuner
        {
            get
            {
                EnsureTuner();
                return _tuner;
            }
        }

        public bool MainPowerAvailable => mainPowerAvailable;
        public float NoiseLoudness => Tuner.Powered ? Tuner.Volume * maxLoudness : 0f;
        public float NoiseRadius => Mathf.Lerp(minRadius, maxRadius, Tuner.Volume);

        // ------------------------------------------------------------------ mapping

        /// <summary>Frequency in tenths of a MHz for the given coarse and fine dial values.</summary>
        public static int FrequencyTenthsFromDials(int coarse, int fine, int fineCentre = 18)
        {
            int baseTenths = TSF_RadioTuner.MinFrequencyTenths + Mathf.RoundToInt(coarse * 200f / DialMaxValue);
            int tenths = baseTenths + (fine - fineCentre);
            return Mathf.Clamp(tenths, TSF_RadioTuner.MinFrequencyTenths, TSF_RadioTuner.MaxFrequencyTenths);
        }

        /// <summary>Volume 0..1 for the volume dial value.</summary>
        public static float VolumeFromDial(int dialValue)
        {
            return Mathf.Clamp01(dialValue / (float)DialMaxValue);
        }

        // ------------------------------------------------------------------ setup

        /// <summary>Assign the console controls (used by the scene builder and by tests).</summary>
        public void Configure(TSF_Dial coarse, TSF_Dial fine, TSF_Dial volume, TSF_ToggleSwitch power)
        {
            bool live = Application.isPlaying && isActiveAndEnabled;
            if (live) Unsubscribe();

            coarseDial = coarse;
            fineDial = fine;
            volumeDial = volume;
            powerSwitch = power;

            if (live)
            {
                Subscribe();
                Refresh();
            }
        }

        public void SetMainPower(bool available)
        {
            if (mainPowerAvailable == available) return;
            mainPowerAvailable = available;
            if (Application.isPlaying) Refresh();
        }

        private void EnsureTuner()
        {
            if (_tuner != null) return;

            _tuner = new TSF_RadioTuner();
            _tuner.PowerChanged += OnTunerPowerChanged;
            RebuildSignals();
        }

        /// <summary>The transmission set on the dial (null while the placeholder signals are used).</summary>
        public TSF_TransmissionSet Transmissions => transmissions;

        public float MinAudibleVolume => minAudibleVolume;

        /// <summary>Use these transmissions on the dial (null returns to the three placeholder signals).</summary>
        public void SetTransmissions(TSF_TransmissionSet set)
        {
            transmissions = set;
            if (_tuner == null) return;

            RebuildSignals();
            if (Application.isPlaying) Refresh();
        }

        /// <summary>The transmission behind a signal id, or null if there is none.</summary>
        public TSF_Transmission FindTransmission(string signalId)
        {
            return transmissions != null ? transmissions.FindById(signalId) : null;
        }

        private void RebuildSignals()
        {
            _tuner.ClearSignals();

            if (transmissions != null && transmissions.Count > 0)
            {
                for (int i = 0; i < transmissions.Count; i++)
                {
                    TSF_Transmission t = transmissions.Items[i];
                    if (t == null) continue;
                    try
                    {
                        _tuner.AddSignal(new TSF_RadioSignal(t.Id, t.FrequencyTenths));
                    }
                    catch (ArgumentException e)
                    {
                        Debug.LogError("[TSF Radio] Skipping transmission '" + t.name + "': " + e.Message, this);
                    }
                }
            }
            else if (addPlaceholderSignals)
            {
                _tuner.AddSignal(new TSF_RadioSignal("signal_a", 913));
                _tuner.AddSignal(new TSF_RadioSignal("signal_b", 977));
                _tuner.AddSignal(new TSF_RadioSignal("signal_c", 1042));
            }
        }

        private void Awake()
        {
            EnsureTuner();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void Start()
        {
            Refresh();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            if (coarseDial != null) coarseDial.OnValueChanged += OnDialChanged;
            if (fineDial != null) fineDial.OnValueChanged += OnDialChanged;
            if (volumeDial != null) volumeDial.OnValueChanged += OnDialChanged;
            if (powerSwitch != null) powerSwitch.OnToggled += OnSwitchToggled;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            if (coarseDial != null) coarseDial.OnValueChanged -= OnDialChanged;
            if (fineDial != null) fineDial.OnValueChanged -= OnDialChanged;
            if (volumeDial != null) volumeDial.OnValueChanged -= OnDialChanged;
            if (powerSwitch != null) powerSwitch.OnToggled -= OnSwitchToggled;
            _subscribed = false;
        }

        // ------------------------------------------------------------------ state

        private void OnDialChanged(int _)
        {
            Refresh();
        }

        private void OnSwitchToggled(bool _)
        {
            Refresh();
        }

        private void OnTunerPowerChanged(bool powered)
        {
            // Make the first noise event fire on the next tick after power-on.
            if (powered) _noiseTimer = noiseIntervalSeconds;
        }

        private void Refresh()
        {
            EnsureTuner();

            int coarse = coarseDial != null ? coarseDial.Value : 0;
            int fine = fineDial != null ? fineDial.Value : fineDialCentre;
            _tuner.SetFrequencyTenths(FrequencyTenthsFromDials(coarse, fine, fineDialCentre));
            _tuner.SetVolume(volumeDial != null ? VolumeFromDial(volumeDial.Value) : 0.5f);
            _tuner.SetPowered(mainPowerAvailable && powerSwitch != null && powerSwitch.IsOn);

            RebuildReadout();
        }

        // ------------------------------------------------------------------ noise

        private void Update()
        {
            AdvanceNoiseTimer(Time.deltaTime);
        }

        /// <summary>Advance the radio-noise timer; raises one Radio sound event per interval while audible.</summary>
        public void AdvanceNoiseTimer(float deltaTime)
        {
            EnsureTuner();
            if (!_tuner.Powered || _tuner.Volume < minAudibleVolume) return;

            _noiseTimer += deltaTime;
            if (_noiseTimer < noiseIntervalSeconds) return;

            _noiseTimer = 0f;
            var evt = new TSF_SoundEvent(
                transform.position,
                NoiseLoudness,
                NoiseRadius,
                TSF_SoundCategory.Radio,
                gameObject.GetEntityId().GetHashCode());
            TSF_SoundEventBus.Raise(in evt);
        }

        // ------------------------------------------------------------------ temporary readout

        private bool _readoutDirty;
        private Vector2 _readoutSize;
        private Texture2D _readoutBackground;

        private void RebuildReadout()
        {
            if (!showDebugReadout || _tuner == null) return;

            if (!_tuner.Powered)
            {
                _readout = mainPowerAvailable
                    ? "RADIO OFF   (flip the console power switch)"
                    : "RADIO OFF   (no main power)";
            }
            else
            {
                string lockText = _tuner.IsLocked ? "   LOCKED: " + _tuner.LockedSignalId : "";
                _readout = "RADIO " + _tuner.FrequencyMHz.ToString("F1") + " MHz   VOL " +
                           Mathf.RoundToInt(_tuner.Volume * 100f) + "%   STATIC " +
                           Mathf.RoundToInt(_tuner.StaticAmount * 100f) + "%" + lockText;
            }
            _readoutDirty = true;
        }

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (!showDebugReadout || string.IsNullOrEmpty(_readout)) return;

            if (_readoutStyle == null)
            {
                _readoutStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold };
                _readoutStyle.normal.textColor = new Color(0.9f, 0.97f, 1f, 1f);
            }
            if (_readoutBackground == null)
            {
                _readoutBackground = new Texture2D(1, 1);
                _readoutBackground.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.65f));
                _readoutBackground.Apply();
                _readoutBackground.hideFlags = HideFlags.HideAndDontSave;
            }
            if (_readoutDirty)
            {
                _readoutSize = _readoutStyle.CalcSize(new GUIContent(_readout));
                _readoutDirty = false;
            }

            float boxWidth = _readoutSize.x + 20f;
            var box = new Rect(Screen.width - boxWidth - 16f, 16f, boxWidth, _readoutSize.y + 8f);   // top right, small
            GUI.DrawTexture(box, _readoutBackground);
            GUI.Label(new Rect(box.x + 10f, box.y + 4f, _readoutSize.x + 4f, _readoutSize.y), _readout, _readoutStyle);
        }

        private void OnDestroy()
        {
            if (_readoutBackground != null) Destroy(_readoutBackground);
        }
    }
}
