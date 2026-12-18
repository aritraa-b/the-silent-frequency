using System;
using TSF.Audio;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Rotary console dial stepping 10 degrees per detent (0..35 wrapping).
    /// Shift+E (context.ReverseModifierHeld) steps backward.
    /// </summary>
    public sealed class TSF_Dial : TSF_Interactable
    {
        public const int DetentCount = 36;
        public const float DetentDegrees = 10f;

        [Header("Dial Motion")]
        [SerializeField] private Vector3 localPivotAxis = Vector3.forward;
        [SerializeField] private float turnSpeedDegPerSec = 240f;
        [SerializeField, Range(0, 35)] private int initialValue = 0;

        private Quaternion _baseLocalRotation;
        private Vector3 _axisNormalized;
        private float _currentAngle;
        private float _targetAngle;
        private bool _initialized;

        public int Value { get; private set; }
        public float CurrentAngle => _currentAngle;
        public float TargetAngle => _targetAngle;

        public event Action<int> OnValueChanged;

        public override string PromptText => "Turn Dial";

        private void Reset()
        {
            soundCategory = TSF_SoundCategory.Object;
            soundLoudness = 0.2f;
            soundRadius = 3.0f;
        }

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void InitializeIfNeeded()
        {
            if (_initialized) return;
            _baseLocalRotation = transform.localRotation;
            _axisNormalized = localPivotAxis.sqrMagnitude > 1e-6f ? localPivotAxis.normalized : Vector3.forward;
            soundCategory = TSF_SoundCategory.Object;
            if (soundLoudness <= 0f) soundLoudness = 0.2f;
            if (soundRadius <= 0f) soundRadius = 3.0f;

            Value = WrapValue(initialValue);
            _currentAngle = Value * DetentDegrees;
            _targetAngle = _currentAngle;
            ApplyAngle(_currentAngle);
            _initialized = true;
        }

        private void Update()
        {
            if (Mathf.Approximately(Mathf.DeltaAngle(_currentAngle, _targetAngle), 0f)) return;

            _currentAngle = Mathf.MoveTowardsAngle(_currentAngle, _targetAngle, turnSpeedDegPerSec * Time.deltaTime);
            ApplyAngle(_currentAngle);
        }

        public void SetValue(int newValue, bool instant = false)
        {
            InitializeIfNeeded();
            int wrapped = WrapValue(newValue);
            bool changed = Value != wrapped;
            Value = wrapped;
            _targetAngle = wrapped * DetentDegrees;

            if (instant)
            {
                _currentAngle = _targetAngle;
                ApplyAngle(_currentAngle);
                Physics.SyncTransforms();
            }

            if (changed)
            {
                OnValueChanged?.Invoke(Value);
            }
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            int delta = context.ReverseModifierHeld ? -1 : 1;
            SetValue(Value + delta, instant: false);
            return true;
        }

        private static int WrapValue(int v)
        {
            int m = v % DetentCount;
            return m < 0 ? m + DetentCount : m;
        }

        private void ApplyAngle(float angleDeg)
        {
            transform.localRotation = _baseLocalRotation * Quaternion.AngleAxis(angleDeg, _axisNormalized);
        }
    }
}
