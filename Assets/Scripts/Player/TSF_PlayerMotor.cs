using UnityEngine;

namespace TSF.Player
{
    public enum TSF_LocomotionState
    {
        Idle = 0,
        Crouch = 1,
        Walk = 2,
        Sprint = 3,
    }

    /// <summary>
    /// First-person CharacterController locomotion: acceleration/deceleration, crouch height/eye
    /// interpolation with standing CapsuleCast clearance check, and downward slope snapping.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class TSF_PlayerMotor : MonoBehaviour
    {
        [Header("Speeds (m/s) & Accel (m/s^2)")]
        [SerializeField] private float crouchSpeed = 1.0f;
        [SerializeField] private float walkSpeed = 1.8f;
        [SerializeField] private float sprintSpeed = 3.6f;
        [SerializeField] private float acceleration = 12.0f;
        [SerializeField] private float deceleration = 16.0f;

        [Header("Stance & Eye Heights (m)")]
        [SerializeField] private float standingHeight = 1.80f;
        [SerializeField] private float standingEyeHeight = 1.62f;
        [SerializeField] private float crouchHeight = 1.10f;
        [SerializeField] private float crouchEyeHeight = 1.00f;
        [SerializeField] private float crouchTransitionDuration = 0.15f;
        [SerializeField] private LayerMask standClearanceMask = ~((1 << 2) | (1 << 5) | (1 << 6));

        [Header("Grounding & Slopes")]
        [SerializeField] private float gravity = -20.0f;
        [SerializeField] private float stickToGroundForce = -4.0f;
        [SerializeField] private float groundSnapMaxDistance = 0.30f;

        [SerializeField] private Transform cameraTransform;

        private CharacterController _cc;
        private ITSFPlayerInput _input;
        private readonly RaycastHit[] _castHits = new RaycastHit[8];

        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _crouchBlend; // 0 = standing, 1 = crouched
        private bool _groundedLastFrame;
        private bool _isCrouching;
        private bool _lastStandBlocked;

        public float CrouchSpeed => crouchSpeed;
        public float WalkSpeed => walkSpeed;
        public float SprintSpeed => sprintSpeed;
        public float Acceleration => acceleration;
        public float Deceleration => deceleration;
        public float StandingHeight => standingHeight;
        public float StandingEyeHeight => standingEyeHeight;
        public float CrouchHeight => crouchHeight;
        public float CrouchEyeHeight => crouchEyeHeight;
        public float CrouchTransitionDuration => crouchTransitionDuration;
        public LayerMask StandClearanceMask => standClearanceMask;
        public float GroundSnapMaxDistance => groundSnapMaxDistance;

        public CharacterController Controller => _cc;
        public Transform CameraTransform => cameraTransform;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public bool IsCrouching => _isCrouching;
        public bool IsSprinting { get; private set; }
        /// <summary>Set while carrying something heavy or noisy (Act 2 fuel can): no sprinting.</summary>
        public bool SprintBlocked { get; set; }
        public bool LastStandBlocked => _lastStandBlocked;
        public float CurrentHeight => _cc != null ? _cc.height : standingHeight;
        public float CurrentEyeHeight => cameraTransform != null ? cameraTransform.localPosition.y : standingEyeHeight;
        public float CurrentHorizontalSpeed => new Vector2(_horizontalVelocity.x, _horizontalVelocity.z).magnitude;
        public TSF_LocomotionState LocomotionState { get; private set; } = TSF_LocomotionState.Idle;

        public void SetInputProvider(ITSFPlayerInput input) => _input = input;
        public void SetCameraTransform(Transform camT) => cameraTransform = camT;

        public void ResetVelocityAndPose(Vector3 worldPos, float yawDegrees)
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _crouchBlend = 0f;
            _isCrouching = false;
            IsSprinting = false;
            _lastStandBlocked = false;
            LocomotionState = TSF_LocomotionState.Idle;
            ApplyStance(0f);

            _cc.enabled = false;
            transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDegrees, 0f));
            Physics.SyncTransforms();
            _cc.enabled = true;
            _groundedLastFrame = false;
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }
            if (_input == null) _input = GetComponent<ITSFPlayerInput>();
            ApplyStance(_crouchBlend);
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        public void Step(float dt)
        {
            if (dt <= 0f) return;
            if (_cc == null) _cc = GetComponent<CharacterController>();
            if (_input == null) _input = GetComponent<ITSFPlayerInput>();

            bool crouchHeld = _input != null && _input.CrouchHeld;
            bool sprintHeld = _input != null && _input.SprintHeld;
            Vector2 moveInput = _input != null ? _input.Move : Vector2.zero;
            if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();

            // 1. Stance / overhead clearance state machine
            bool wasCrouchedOrCrouching = _isCrouching || _crouchBlend > 0.01f;
            if (crouchHeld)
            {
                _isCrouching = true;
                _lastStandBlocked = false;
            }
            else if (wasCrouchedOrCrouching)
            {
                bool clearToStand = HasOverheadClearanceForStanding(out _);
                _lastStandBlocked = !clearToStand;
                _isCrouching = !clearToStand;
            }
            else
            {
                _isCrouching = false;
                _lastStandBlocked = false;
            }

            float targetBlend = _isCrouching ? 1f : 0f;
            float rate = crouchTransitionDuration > 0.0001f ? 1f / crouchTransitionDuration : 1000f;
            _crouchBlend = Mathf.MoveTowards(_crouchBlend, targetBlend, dt * rate);
            ApplyStance(_crouchBlend);

            // 2. Speed rules: sprint cannot start while crouched; sprinting into crouch drops to crouch speed
            bool hasMoveInput = moveInput.sqrMagnitude > 1e-4f;
            bool allowSprint = sprintHeld && !SprintBlocked && !_isCrouching && _crouchBlend < 0.01f && hasMoveInput;
            IsSprinting = allowSprint;

            float targetSpeed = 0f;
            if (hasMoveInput)
            {
                targetSpeed = _isCrouching ? crouchSpeed : (allowSprint ? sprintSpeed : walkSpeed);
            }

            Vector3 wishDir = (transform.right * moveInput.x + transform.forward * moveInput.y);
            wishDir.y = 0f;
            if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();
            Vector3 targetHorizVel = wishDir * targetSpeed;

            // Drop immediately down toward crouchSpeed ceiling if entering crouch from sprint?
            // Use deceleration (16 m/s^2) when slowing/stopping, acceleration (12 m/s^2) when speeding up.
            float currentHorizMag = _horizontalVelocity.magnitude;
            float accelRate = (targetHorizVel.sqrMagnitude > currentHorizMag * currentHorizMag && hasMoveInput)
                ? acceleration
                : deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHorizVel, accelRate * dt);

            // 3. Vertical velocity + CharacterController move + slope snap
            if (_cc.isGrounded && _verticalVelocity <= 0f)
            {
                _verticalVelocity = stickToGroundForce;
            }
            else
            {
                _verticalVelocity += gravity * dt;
            }

            bool wasGroundedBeforeMove = _groundedLastFrame || _cc.isGrounded;
            Vector3 motion = (_horizontalVelocity + Vector3.up * _verticalVelocity) * dt;
            _cc.Move(motion);

            if (wasGroundedBeforeMove && !_cc.isGrounded && _verticalVelocity <= 0.1f && groundSnapMaxDistance > 0f)
            {
                TrySnapToGround();
            }

            _groundedLastFrame = _cc.isGrounded;

            // 4. Report semantic locomotion state
            float speedNow = CurrentHorizontalSpeed;
            if (speedNow <= 0.05f)
                LocomotionState = TSF_LocomotionState.Idle;
            else if (_isCrouching || _crouchBlend > 0.5f)
                LocomotionState = TSF_LocomotionState.Crouch;
            else if (IsSprinting)
                LocomotionState = TSF_LocomotionState.Sprint;
            else
                LocomotionState = TSF_LocomotionState.Walk;
        }

        /// <summary>
        /// Checks via Physics.CapsuleCast if the standing capsule (height 1.8 m) is unobstructed above current crouched pose.
        /// </summary>
        public bool HasOverheadClearanceForStanding(out string blockerName)
        {
            blockerName = null;
            if (_cc == null) _cc = GetComponent<CharacterController>();

            float r = Mathf.Max(0.05f, _cc.radius - 0.01f);
            float baseHeight = _cc.height;
            float standDelta = Mathf.Max(0.01f, standingHeight - baseHeight);
            Vector3 bottomSphere = transform.position + Vector3.up * (r + 0.02f);
            Vector3 topSphereNow = transform.position + Vector3.up * Mathf.Max(r + 0.03f, baseHeight - r);

            int hits = Physics.CapsuleCastNonAlloc(
                bottomSphere,
                topSphereNow,
                r,
                Vector3.up,
                _castHits,
                standDelta,
                standClearanceMask,
                QueryTriggerInteraction.Ignore
            );

            for (int i = 0; i < hits; i++)
            {
                Collider col = _castHits[i].collider;
                if (col == null) continue;
                if (col == _cc || col.transform == transform || col.transform.IsChildOf(transform)) continue;
                blockerName = col.name;
                return false;
            }
            return true;
        }

        private void TrySnapToGround()
        {
            float sphereR = Mathf.Max(0.05f, _cc.radius * 0.9f);
            float lift = sphereR + 0.06f;
            Vector3 origin = transform.position + Vector3.up * lift;
            float maxCast = groundSnapMaxDistance + 0.06f;

            int hits = Physics.SphereCastNonAlloc(
                origin,
                sphereR,
                Vector3.down,
                _castHits,
                maxCast,
                standClearanceMask,
                QueryTriggerInteraction.Ignore
            );

            float closestDist = float.MaxValue;
            RaycastHit bestHit = default;
            bool found = false;
            float minWalkableY = Mathf.Cos(_cc.slopeLimit * Mathf.Deg2Rad);

            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = _castHits[i];
                if (h.collider == null) continue;
                if (h.collider == _cc || h.collider.transform == transform || h.collider.transform.IsChildOf(transform)) continue;
                if (h.normal.y < minWalkableY) continue;
                if (h.distance < closestDist)
                {
                    closestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }

            if (found)
            {
                float drop = bestHit.distance - 0.06f;
                if (drop > 0.0001f && drop <= groundSnapMaxDistance)
                {
                    _cc.Move(Vector3.down * (drop + _cc.skinWidth * 0.5f));
                }
            }
        }

        private void ApplyStance(float blend)
        {
            if (_cc != null)
            {
                float h = Mathf.Lerp(standingHeight, crouchHeight, blend);
                _cc.height = h;
                _cc.center = new Vector3(0f, h * 0.5f, 0f);
            }
            if (cameraTransform != null)
            {
                Vector3 lp = cameraTransform.localPosition;
                lp.y = Mathf.Lerp(standingEyeHeight, crouchEyeHeight, blend);
                cameraTransform.localPosition = lp;
            }
        }
    }
}
