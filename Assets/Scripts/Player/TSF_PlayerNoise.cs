using TSF.Audio;
using UnityEngine;

namespace TSF.Player
{
    /// <summary>
    /// Emits TSF_SoundEvent footstep stimuli onto TSF_SoundEventBus based on horizontal
    /// grounded distance travelled relative to stance stride lengths (zero events when idle).
    /// </summary>
    [RequireComponent(typeof(TSF_PlayerMotor))]
    public sealed class TSF_PlayerNoise : MonoBehaviour
    {
        [Header("Stride Lengths (m)")]
        [SerializeField] private float crouchStrideLength = 1.5f;
        [SerializeField] private float walkStrideLength = 1.7f;
        [SerializeField] private float sprintStrideLength = 2.2f;

        [Header("Footstep Radius (m) & Loudness (0..1)")]
        [SerializeField] private float crouchRadius = 2.5f;
        [SerializeField] private float crouchLoudness = 0.2f;
        [SerializeField] private float walkRadius = 6.0f;
        [SerializeField] private float walkLoudness = 0.5f;
        [SerializeField] private float sprintRadius = 12.0f;
        [SerializeField] private float sprintLoudness = 1.0f;

        private TSF_PlayerMotor _motor;
        private Vector2 _lastXZ;
        private float _distanceAccum;
        private bool _initialized;

        public float CrouchStrideLength => crouchStrideLength;
        public float WalkStrideLength => walkStrideLength;
        public float SprintStrideLength => sprintStrideLength;
        public float CrouchRadius => crouchRadius;
        public float CrouchLoudness => crouchLoudness;
        public float WalkRadius => walkRadius;
        public float WalkLoudness => walkLoudness;
        public float SprintRadius => sprintRadius;
        public float SprintLoudness => sprintLoudness;

        public void ResetAccumulator()
        {
            Vector3 p = transform.position;
            _lastXZ = new Vector2(p.x, p.z);
            _distanceAccum = 0f;
            _initialized = true;
        }

        private void Awake()
        {
            _motor = GetComponent<TSF_PlayerMotor>();
            ResetAccumulator();
        }

        private void OnEnable()
        {
            ResetAccumulator();
        }

        private void LateUpdate()
        {
            Step();
        }

        public void Step()
        {
            if (_motor == null) _motor = GetComponent<TSF_PlayerMotor>();
            if (_motor == null) return;

            Vector3 pos = transform.position;
            Vector2 currXZ = new Vector2(pos.x, pos.z);
            if (!_initialized)
            {
                _lastXZ = currXZ;
                _initialized = true;
                return;
            }

            float deltaDist = Vector2.Distance(_lastXZ, currXZ);
            _lastXZ = currXZ;

            TSF_LocomotionState state = _motor.LocomotionState;
            if (!_motor.IsGrounded || state == TSF_LocomotionState.Idle || _motor.CurrentHorizontalSpeed <= 0.05f)
            {
                return;
            }

            GetAcousticParams(state, out float stride, out float radius, out float loudness);
            if (stride <= 0.001f) return;

            _distanceAccum += deltaDist;
            int sourceId = gameObject.GetEntityId().GetHashCode();
            while (_distanceAccum >= stride)
            {
                _distanceAccum -= stride;
                var evt = new TSF_SoundEvent(pos, loudness, radius, TSF_SoundCategory.Footstep, sourceId);
                TSF_SoundEventBus.Raise(in evt);
            }
        }

        private void GetAcousticParams(TSF_LocomotionState state, out float stride, out float radius, out float loudness)
        {
            switch (state)
            {
                case TSF_LocomotionState.Crouch:
                    stride = crouchStrideLength;
                    radius = crouchRadius;
                    loudness = crouchLoudness;
                    break;
                case TSF_LocomotionState.Sprint:
                    stride = sprintStrideLength;
                    radius = sprintRadius;
                    loudness = sprintLoudness;
                    break;
                default:
                    stride = walkStrideLength;
                    radius = walkRadius;
                    loudness = walkLoudness;
                    break;
            }
        }
    }
}
