using TSF.Interaction;
using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// First-person arms (jacket sleeves, bare hands), driven entirely in code:
    ///  - right hand holds the flashlight: raised and aiming while it is on, lowered when off (F);
    ///    the flashlight's spot light rides on the lens, so the beam sways with the hand;
    ///  - left hand reaches forward whenever the player interacts (E), and swings while sprinting;
    ///  - both bob with walking / sprinting / crouching, sway behind mouse look, breathe when still,
    ///    and pull back when the player is pressed against a wall.
    /// </summary>
    public sealed class TSF_FirstPersonHands : MonoBehaviour
    {
        [SerializeField] private Transform armRight;
        [SerializeField] private Transform armLeft;
        [SerializeField] private Transform lensPoint;
        [SerializeField] private Transform tailPoint;
        [SerializeField] private TSF_Flashlight flashlight;
        [SerializeField] private TSF_PlayerMotor motor;
        [SerializeField] private TSF_InteractionRaycaster raycaster;

        [Header("Poses")]
        [SerializeField] private Vector3 rightLoweredOffset = new Vector3(0.015f, -0.035f, -0.025f);
        [SerializeField] private float rightLoweredPitch = 12f;
        [SerializeField] private Vector3 leftHiddenOffset = new Vector3(-0.04f, -0.32f, -0.08f);
        [SerializeField] private float leftHiddenPitch = 35f;
        [SerializeField] private float raiseSeconds = 0.28f;
        [SerializeField] private float reachSeconds = 0.75f;

        [Header("Motion")]
        [SerializeField] private float walkBob = 0.011f;
        [SerializeField] private float sprintBob = 0.024f;
        [SerializeField] private float crouchBob = 0.006f;
        [SerializeField] private float swayAmount = 0.0016f;
        [SerializeField] private float swayMax = 0.035f;
        [SerializeField] private float wallClearance = 0.62f;

        private Transform _pivotR, _pivotL;
        private Vector3 _baseR, _baseL;
        private float _raise;            // 0 lowered .. 1 aiming
        private float _reach = 1f;       // 0..1 progress of the current reach (1 = finished)
        private float _sprintArm;        // 0..1 left arm up for sprinting
        private float _bobPhase;
        private float _bobWeight;
        private Vector3 _sway;
        private Quaternion _lastCamRot;
        private float _wallPush;
        private Light _spill;
        private Material _lensMat;
        private bool _built;

        public float RaiseAmount => _raise;
        public bool IsReaching => _reach < 1f;
        public bool LeftArmVisible => _reach < 1f || _sprintArm > 0.05f;

        public void Configure(Transform right, Transform left, Transform lens, Transform tail,
            TSF_Flashlight torch, TSF_PlayerMotor playerMotor, TSF_InteractionRaycaster interaction)
        {
            armRight = right;
            armLeft = left;
            lensPoint = lens;
            tailPoint = tail;
            flashlight = torch;
            motor = playerMotor;
            raycaster = interaction;
        }

        private void Start()
        {
            Build();
        }

        private void OnEnable()
        {
            if (raycaster != null) raycaster.OnInteracted += OnInteracted;
        }

        private void OnDisable()
        {
            if (raycaster != null) raycaster.OnInteracted -= OnInteracted;
        }

        private void Build()
        {
            if (_built || armRight == null || armLeft == null) return;
            _built = true;

            _pivotR = MakePivot(armRight, "ArmR_Pivot");
            _pivotL = MakePivot(armLeft, "ArmL_Pivot");
            _baseR = _pivotR.localPosition;
            _baseL = _pivotL.localPosition;
            _lastCamRot = transform.parent != null ? transform.parent.rotation : transform.rotation;

            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                foreach (Material m in r.materials)
                {
                    if (m != null && m.name.Contains("Lens")) _lensMat = m;
                }
            }

            // The beam comes out of the torch in the hand.
            if (flashlight != null && lensPoint != null)
            {
                Light beam = flashlight.LightSource;
                beam.transform.SetParent(lensPoint, false);
                beam.transform.localPosition = Vector3.zero;
                Vector3 dir = tailPoint != null ? (lensPoint.position - tailPoint.position) : transform.forward;
                beam.transform.rotation = Quaternion.LookRotation(dir.normalized, transform.up);
            }

            // A faint spill so the hand itself is just visible in the torch light.
            if (lensPoint != null)
            {
                var spillGo = new GameObject("TSF_FlashlightSpill");
                spillGo.transform.SetParent(lensPoint, false);
                spillGo.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                _spill = spillGo.AddComponent<Light>();
                _spill.type = LightType.Point;
                _spill.range = 0.7f;
                _spill.intensity = 0.35f;
                _spill.color = new Color(1f, 0.93f, 0.82f);
                _spill.shadows = LightShadows.None;
                _spill.enabled = false;
            }

            _raise = flashlight != null && flashlight.IsOn ? 1f : 0f;
            Apply(0f);
        }

        private Transform MakePivot(Transform arm, string name)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(arm.parent, false);
            pivot.localPosition = arm.localPosition;
            pivot.localRotation = Quaternion.identity;
            arm.SetParent(pivot, true);
            return pivot;
        }

        private void OnInteracted(ITSFInteractable target)
        {
            _reach = 0f;
        }

        /// <summary>Start a reach with the left hand (also used by tests).</summary>
        public void Reach()
        {
            _reach = 0f;
        }

        private void LateUpdate()
        {
            if (!_built) Build();
            if (!_built) return;
            Apply(Time.deltaTime);
        }

        private void Apply(float dt)
        {
            bool torchOn = flashlight != null && flashlight.IsOn;
            _raise = Mathf.MoveTowards(_raise, torchOn ? 1f : 0f, dt / Mathf.Max(0.01f, raiseSeconds));
            if (_reach < 1f) _reach = Mathf.Min(1f, _reach + dt / Mathf.Max(0.01f, reachSeconds));

            if (_spill != null) _spill.enabled = torchOn;
            if (_lensMat != null)
            {
                _lensMat.EnableKeyword("_EMISSION");
                _lensMat.SetColor("_EmissionColor", torchOn ? new Color(2.2f, 2.0f, 1.7f) : Color.black);
            }

            // --- locomotion bob
            float speed = motor != null ? motor.CurrentHorizontalSpeed : 0f;
            TSF_LocomotionState state = motor != null ? motor.LocomotionState : TSF_LocomotionState.Idle;
            bool grounded = motor == null || motor.IsGrounded;
            float amp = state == TSF_LocomotionState.Sprint ? sprintBob : state == TSF_LocomotionState.Crouch ? crouchBob : walkBob;
            float targetWeight = grounded && speed > 0.1f ? 1f : 0f;
            _bobWeight = Mathf.MoveTowards(_bobWeight, targetWeight, dt * 4f);
            _bobPhase += dt * Mathf.Lerp(1.5f, 2.6f, Mathf.InverseLerp(1f, 3.6f, speed)) * Mathf.PI * 2f * Mathf.Clamp01(speed / 1.0f + 0.2f);
            float bx = Mathf.Sin(_bobPhase) * amp * _bobWeight;
            float by = -Mathf.Abs(Mathf.Cos(_bobPhase)) * amp * 0.9f * _bobWeight;
            float breathe = Mathf.Sin(Time.time * 1.6f) * 0.0025f * (1f - _bobWeight);
            float crouchDrop = motor != null && motor.IsCrouching ? -0.015f : 0f;

            _sprintArm = Mathf.MoveTowards(_sprintArm, state == TSF_LocomotionState.Sprint && speed > 2f ? 1f : 0f, dt * 3f);

            // --- sway behind mouse look
            Quaternion camRot = transform.parent != null ? transform.parent.rotation : transform.rotation;
            if (dt > 0f)
            {
                Quaternion delta = Quaternion.Inverse(_lastCamRot) * camRot;
                Vector3 e = delta.eulerAngles;
                float yaw = Mathf.DeltaAngle(0f, e.y), pitch = Mathf.DeltaAngle(0f, e.x);
                Vector3 target = new Vector3(-yaw, pitch, 0f) * swayAmount;
                target = Vector3.ClampMagnitude(target, swayMax);
                _sway = Vector3.Lerp(_sway, target, 1f - Mathf.Exp(-dt * 10f));
            }
            _lastCamRot = camRot;

            // --- pressed against a wall: pull the arms back
            float push = 0f;
            Transform cam = transform.parent != null ? transform.parent : transform;
            if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, wallClearance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (motor == null || !hit.transform.IsChildOf(motor.transform)) push = wallClearance - hit.distance;
            }
            _wallPush = Mathf.Lerp(_wallPush, push, 1f - Mathf.Exp(-dt * 12f));
            Vector3 wall = new Vector3(0f, -_wallPush * 0.35f, -_wallPush * 0.8f);

            Vector3 common = new Vector3(bx, by + breathe + crouchDrop, 0f) + _sway + wall;

            // --- right arm: flashlight
            float r = Smooth(_raise);
            _pivotR.localPosition = _baseR + Vector3.Lerp(rightLoweredOffset, Vector3.zero, r) + common;
            _pivotR.localRotation = Quaternion.Euler(Mathf.Lerp(rightLoweredPitch, 0f, r) + bx * 120f, 0f, bx * -60f);

            // --- left arm: reach, sprint swing, otherwise out of view
            float reach = _reach < 1f ? Mathf.Sin(_reach * Mathf.PI) : 0f;           // up and back down
            float swing = _sprintArm * (0.55f + 0.25f * Mathf.Sin(_bobPhase + Mathf.PI));
            float show = Mathf.Max(reach, swing);
            Vector3 reachForward = new Vector3(0.015f, 0.02f, 0.09f) * reach;
            _pivotL.localPosition = _baseL + Vector3.Lerp(leftHiddenOffset, Vector3.zero, Smooth(show)) + reachForward + common * 0.8f;
            _pivotL.localRotation = Quaternion.Euler(Mathf.Lerp(leftHiddenPitch, -6f * reach, Smooth(show)), 0f, -bx * 60f);
            armLeft.gameObject.SetActive(show > 0.01f);
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
