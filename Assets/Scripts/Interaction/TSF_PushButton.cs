using System;
using TSF.Audio;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Momentary console push button depressing inward for 0.1 s and returning to rest position.
    /// Raises Pressed once per activation and emits an Object sound event.
    /// </summary>
    public sealed class TSF_PushButton : TSF_Interactable
    {
        [Header("Button Motion")]
        [SerializeField] private Vector3 localPressAxis = Vector3.back;
        [SerializeField] private float pressDistance = 0.012f;
        [SerializeField] private float pressDuration = 0.10f;

        private Vector3 _restLocalPos;
        private Vector3 _axisNormalized;
        private float _timer;
        private bool _initialized;

        public bool IsDepressing => _timer > 0f;

        public event Action Pressed;

        public override string PromptText => "Press Button";

        private void Reset()
        {
            soundCategory = TSF_SoundCategory.Object;
            soundLoudness = 0.25f;
            soundRadius = 4.0f;
        }

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void InitializeIfNeeded()
        {
            if (_initialized) return;
            _restLocalPos = transform.localPosition;
            _axisNormalized = localPressAxis.sqrMagnitude > 1e-6f ? localPressAxis.normalized : Vector3.back;
            soundCategory = TSF_SoundCategory.Object;
            if (soundLoudness <= 0f) soundLoudness = 0.25f;
            if (soundRadius <= 0f) soundRadius = 4.0f;
            _initialized = true;
        }

        private void Update()
        {
            if (_timer <= 0f) return;

            _timer = Mathf.Max(0f, _timer - Time.deltaTime);
            float duration = Mathf.Max(0.01f, pressDuration);
            float elapsed = duration - _timer;
            float t = Mathf.Clamp01(elapsed / duration);
            float frac = 1f - Mathf.Abs(t * 2f - 1f);
            transform.localPosition = _restLocalPos + _axisNormalized * (pressDistance * frac);

            if (_timer <= 0f)
            {
                transform.localPosition = _restLocalPos;
            }
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            InitializeIfNeeded();
            _timer = Mathf.Max(0.01f, pressDuration);
            Pressed?.Invoke();
            return true;
        }
    }
}
