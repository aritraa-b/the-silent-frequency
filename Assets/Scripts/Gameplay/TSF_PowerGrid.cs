using System;
using System.Collections;
using TSF.Audio;
using TSF.Interaction;
using TSF.Radio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The station's main power. It starts off: the interior lights are dark and the radio console
    /// has no power. Seating the fuse AND setting the six breakers to the required pattern restores
    /// it: the lights flicker on, the radio gets main power, and a noise is made (the Listener will
    /// hear it). Changing a breaker afterwards cuts the power again.
    /// </summary>
    public sealed class TSF_PowerGrid : MonoBehaviour
    {
        [SerializeField] private TSF_BreakerBank breakers;
        [SerializeField] private TSF_RadioReceiver radio;
        [SerializeField] private TSF_GameHud hud;
        [Tooltip("Required lever states, left to right: true = ON (up).")]
        [SerializeField] private bool[] requiredPattern = { true, false, true, true, false, true };
        [Tooltip("Lights that stay dark until power is restored.")]
        [SerializeField] private Light[] poweredLights = new Light[0];
        [Tooltip("Keep power on even if a breaker is flipped afterwards (off: flipping a breaker cuts power).")]
        [SerializeField] private bool stayOnOnceRestored = false;
        [SerializeField] private float flickerSeconds = 1.2f;
        [Tooltip("Act 2: the generator must be running before the grid can carry power (empty: no generator needed).")]
        [SerializeField] private TSF_Generator generator;

        private float[] _baseIntensity = new float[0];
        private bool _fuseInstalled;
        private bool _mainPower;
        private bool _initialized;
        private TSF_BreakerBank _subscribedBank;

        public bool FuseInstalled => _fuseInstalled;
        public bool GeneratorRunning => generator == null || generator.Running;
        /// <summary>True only when this grid has a generator and it is running (for checkpoints).</summary>
        public bool HasRunningGenerator => generator != null && generator.Running;

        public void SetGenerator(TSF_Generator gen) { generator = gen; }
        public bool MainPower => _mainPower;

        /// <summary>Raised with true when power is restored (and with false if it is ever lost).</summary>
        public event Action<bool> MainPowerChanged;

        public bool[] RequiredPattern
        {
            get
            {
                var copy = new bool[requiredPattern.Length];
                Array.Copy(requiredPattern, copy, copy.Length);
                return copy;
            }
        }

        // ------------------------------------------------------------------ setup

        public void Configure(TSF_BreakerBank bank, TSF_RadioReceiver radioReceiver, TSF_GameHud gameHud, Light[] lights)
        {
            Unsubscribe();
            breakers = bank;
            radio = radioReceiver;
            hud = gameHud;
            poweredLights = lights ?? new Light[0];
            _initialized = false;

            if (Application.isPlaying && isActiveAndEnabled)
            {
                Initialize();
                Subscribe();
            }
        }

        public void SetFlickerSeconds(float seconds)
        {
            flickerSeconds = seconds;
        }

        private void Awake()
        {
            Initialize();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            _baseIntensity = new float[poweredLights.Length];
            for (int i = 0; i < poweredLights.Length; i++)
            {
                if (poweredLights[i] != null) { TSF_LightTuning.Tune(poweredLights[i]); _baseIntensity[i] = poweredLights[i].intensity; }
            }

            SetLights(_mainPower);
            if (radio != null) radio.SetMainPower(_mainPower);
            RefreshObjective();
        }

        private void Subscribe()
        {
            if (breakers == null || _subscribedBank == breakers) return;
            Unsubscribe();
            breakers.OnStateChanged += OnBreakersChanged;
            _subscribedBank = breakers;
        }

        private void Unsubscribe()
        {
            if (_subscribedBank == null) return;
            _subscribedBank.OnStateChanged -= OnBreakersChanged;
            _subscribedBank = null;
        }

        // ------------------------------------------------------------------ rules

        public void InstallFuse()
        {
            if (_fuseInstalled) return;
            _fuseInstalled = true;
            if (hud != null) hud.ShowMessage("Fuse installed.", 3f);
            Evaluate();
        }

        /// <summary>Skip the puzzle (debug or demo): seat the fuse and restore power now.</summary>
        public void RestorePowerNow()
        {
            _fuseInstalled = true;
            if (!_mainPower) SetMainPower(true);
        }

        private void OnBreakersChanged(bool[] states)
        {
            Evaluate();
        }

        /// <summary>Re-check the fuse and breakers and change the power state if needed.</summary>
        private bool _dead;

        /// <summary>The ending: the station dies for good (lights flicker out, the breakers no longer matter).</summary>
        public void Blackout()
        {
            if (_dead) return;
            _dead = true;
            if (_mainPower) SetMainPower(false);
        }

        public bool IsDead => _dead;

        public void Evaluate()
        {
            if (_dead) return;
            if (_mainPower && stayOnOnceRestored) return;

            bool[] levers = breakers != null ? breakers.GetStatesSnapshot() : null;
            bool shouldBePowered = GeneratorRunning && TSF_PowerLogic.IsPowered(_fuseInstalled, levers, requiredPattern);

            if (shouldBePowered != _mainPower) SetMainPower(shouldBePowered);
            else RefreshObjective();
        }

        private void SetMainPower(bool on)
        {
            _mainPower = on;
            if (radio != null) radio.SetMainPower(on);
            MainPowerChanged?.Invoke(on);

            if (on)
            {
                if (hud != null) hud.ShowMessage("Power restored.", 5f);

                var evt = new TSF_SoundEvent(transform.position, 0.6f, 14f, TSF_SoundCategory.Object, gameObject.GetEntityId().GetHashCode());
                TSF_SoundEventBus.Raise(in evt);

                if (flickerSeconds > 0f && isActiveAndEnabled) StartCoroutine(PowerUpFlicker());
                else SetLights(true);
            }
            else
            {
                StopAllCoroutines();
                SetLights(false);
                if (hud != null) hud.ShowMessage("The power went out.", 4f);
            }

            RefreshObjective();
        }

        private IEnumerator PowerUpFlicker()
        {
            float elapsed = 0f;
            while (elapsed < flickerSeconds)
            {
                SetLights(UnityEngine.Random.value > 0.45f);
                float step = UnityEngine.Random.Range(0.05f, 0.14f);
                elapsed += step;
                yield return new WaitForSeconds(step);
            }
            SetLights(true);
        }

        private void SetLights(bool on)
        {
            for (int i = 0; i < poweredLights.Length; i++)
            {
                Light light = poweredLights[i];
                if (light == null) continue;
                light.enabled = on;
                if (on && i < _baseIntensity.Length) light.intensity = _baseIntensity[i];
            }
        }

        private void RefreshObjective()
        {
            if (hud == null) return;

            if (!_mainPower && !_dead && !GeneratorRunning)
                hud.Objective = generator.ObjectiveText;
            else if (_mainPower)
                hud.Objective = "Power is on. Go to the radio console in the control room and tune the signals.";
            else if (!_fuseInstalled)
                hud.Objective = "Restore power. Find a spare fuse (try the operator office) and seat it in the fuse box in the storage room.";
            else
                hud.Objective = "Restore power. Set the six breakers to match the maintenance schedule note.";
        }
    }
}
