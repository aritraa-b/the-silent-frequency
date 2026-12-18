using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Head motion for the player camera: a step-synced bob (dips on every footstep), a gentle side sway and roll,
    /// bigger when sprinting, smaller when crouched, and slow breathing when standing still.
    /// It runs early in the frame to take its last offset off (so look, crouch height and interaction rays all see the
    /// clean camera) and puts the new offset on after everything else has moved.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public sealed class TSF_CameraFeel : MonoBehaviour
    {
        [SerializeField] private TSF_PlayerMotor motor;
        [SerializeField] private float walkBob = 0.011f, sprintBob = 0.024f, crouchBob = 0.006f;
        [SerializeField] private float walkRoll = 0.35f, sprintRoll = 0.9f;
        [SerializeField] private float walkStride = 0.82f, sprintStride = 0.9f, crouchStride = 0.55f;

        private Vector3 _appliedPos;
        private Quaternion _appliedRot = Quaternion.identity;
        private float _phase, _weight;
        private Vector3 _lastPos;
        private bool _hasLast;

        public Vector3 CurrentOffset => _appliedPos;

        public void Configure(TSF_PlayerMotor playerMotor) { motor = playerMotor; }

        private void Update()
        {
            // take last frame's offset off before anything else uses the camera
            transform.localPosition -= _appliedPos;
            transform.localRotation = transform.localRotation * Quaternion.Inverse(_appliedRot);
            _appliedPos = Vector3.zero;
            _appliedRot = Quaternion.identity;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 p = motor != null ? motor.transform.position : transform.position;
            float moved = _hasLast ? new Vector2(p.x - _lastPos.x, p.z - _lastPos.z).magnitude : 0f;
            _lastPos = p; _hasLast = true;
            if (moved > 1f) moved = 0f;

            TSF_LocomotionState s = motor != null ? motor.LocomotionState : TSF_LocomotionState.Idle;
            bool grounded = motor == null || motor.IsGrounded;
            float speed = motor != null ? motor.CurrentHorizontalSpeed : 0f;
            float stride = s == TSF_LocomotionState.Sprint ? sprintStride : s == TSF_LocomotionState.Crouch ? crouchStride : walkStride;
            float amp = s == TSF_LocomotionState.Sprint ? sprintBob : s == TSF_LocomotionState.Crouch ? crouchBob : walkBob;
            float roll = s == TSF_LocomotionState.Sprint ? sprintRoll : walkRoll * (s == TSF_LocomotionState.Crouch ? 0.5f : 1f);

            _phase += moved / Mathf.Max(0.1f, stride) * Mathf.PI;        // half a cycle per step
            _weight = Mathf.MoveTowards(_weight, grounded && speed > 0.15f ? 1f : 0f, dt * 3f);

            float y = -Mathf.Abs(Mathf.Sin(_phase)) * amp * _weight;            // dip on each footfall
            float x = Mathf.Sin(_phase) * amp * 0.45f * _weight;                // weight shifts side to side
            float breathe = Mathf.Sin(Time.time * 1.4f) * 0.0018f * (1f - _weight);
            float r = Mathf.Sin(_phase) * roll * _weight;

            _appliedPos = new Vector3(x, y + breathe, 0f);
            _appliedRot = Quaternion.Euler(Mathf.Abs(Mathf.Sin(_phase)) * 0.25f * _weight, 0f, r);
            transform.localPosition += _appliedPos;
            transform.localRotation = transform.localRotation * _appliedRot;
        }
    }
}
