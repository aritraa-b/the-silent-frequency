using System;
using TSF.Audio;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Console toggle switch (PowerSwitch) rotating cleanly around its local Y hinge axis.
    /// </summary>
    public sealed class TSF_ToggleSwitch : TSF_Interactable
    {
        [Header("Toggle Motion")]
        [SerializeField] private Vector3 localPivotAxis = Vector3.up;
        [SerializeField] private float offAngle = -25f;
        [SerializeField] private float onAngle = 25f;
        [SerializeField] private float swingSpeedDegPerSec = 300f;
        [SerializeField] private bool startOn = false;

        private Quaternion _baseLocalRotation;
        private Vector3 _axisNormalized;
        private float _currentAngle;
        private float _targetAngle;
        private bool _initialized;

        public bool IsOn { get; private set; }
        public float CurrentAngle => _currentAngle;
        public float TargetAngle => _targetAngle;

        public event Action<bool> OnToggled;

        public override string PromptText => IsOn ? "Turn Power Off" : "Turn Power On";

        private void Reset()
        {
            soundCategory = TSF_SoundCategory.Object;
            soundLoudness = 0.3f;
            soundRadius = 5.0f;
        }

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void InitializeIfNeeded()
        {
            if (_initialized) return;
            _baseLocalRotation = transform.localRotation;
            _axisNormalized = localPivotAxis.sqrMagnitude > 1e-6f ? localPivotAxis.normalized : Vector3.up;
            soundCategory = TSF_SoundCategory.Object;
            if (soundLoudness <= 0f) soundLoudness = 0.3f;
            if (soundRadius <= 0f) soundRadius = 5.0f;

            IsOn = startOn;
            _currentAngle = IsOn ? onAngle : offAngle;
            _targetAngle = _currentAngle;
            ApplyAngle(_currentAngle);
            _initialized = true;
        }

        private void Update()
        {
            if (Mathf.Approximately(_currentAngle, _targetAngle)) return;

            _currentAngle = Mathf.MoveTowards(_currentAngle, _targetAngle, swingSpeedDegPerSec * Time.deltaTime);
            ApplyAngle(_currentAngle);
        }

        public void SetState(bool on, bool instant = false)
        {
            InitializeIfNeeded();
            bool changed = IsOn != on;
            IsOn = on;
            _targetAngle = on ? onAngle : offAngle;

            if (instant)
            {
                _currentAngle = _targetAngle;
                ApplyAngle(_currentAngle);
                Physics.SyncTransforms();
            }

            if (changed)
            {
                OnToggled?.Invoke(IsOn);
            }
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            SetState(!IsOn, instant: false);
            return true;
        }

        private void ApplyAngle(float angleDeg)
        {
            transform.localRotation = _baseLocalRotation * Quaternion.AngleAxis(angleDeg, _axisNormalized);
        }
    }
}
