using TSF.Interaction;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// A climbable ladder (Chapter 2: the roof access ladder and the three stages of the relay mast). Press E on it to
    /// get on at whichever end is nearer. W climbs, S climbs down, but only while the player faces the ladder (hands and
    /// eyes on the rungs): looking round to check behind you means stopping. At the top the player steps off onto the
    /// landing; at the bottom, S steps off. Space lets go only at either end.
    /// </summary>
    public sealed class TSF_Ladder : TSF_Interactable
    {
        [SerializeField] private Vector3 bottom;         // feet position on the lowest rung
        [SerializeField] private Vector3 top;            // feet position on the highest rung
        [SerializeField] private Vector3 bottomExit;     // where the player stands after stepping off at the bottom
        [SerializeField] private Vector3 topExit;        // ...and at the top
        [SerializeField] private Vector3 facing = Vector3.forward;   // from the climber towards the rungs
        [SerializeField] private float climbSpeed = 1.2f;
        [SerializeField] private string label = "ladder";

        public static TSF_Ladder Current { get; private set; }
        public bool Climbing => _climbing;
        /// <summary>0 at the bottom, 1 at the top.</summary>
        public float Progress => _t;

        private bool _climbing;
        private float _t, _length, _startedAt;
        private TSF_PlayerMotor _motor;
        private CharacterController _cc;
        private Animator _anim;
        private static readonly int ClimbingId = Animator.StringToHash("Climbing");
        private static readonly int ClimbSpeedId = Animator.StringToHash("ClimbSpeed");
        private bool _hasClimbParams;
        private Quaternion _bodyLocalRot;

        public override string PromptText => "Climb the " + label;
        public override bool CanInteract => isActiveAndEnabled && !_climbing && Current == null;

        public void Configure(Vector3 bottomFeet, Vector3 topFeet, Vector3 exitBottom, Vector3 exitTop, Vector3 towardsRungs, string name)
        {
            bottom = bottomFeet; top = topFeet; bottomExit = exitBottom; topExit = exitTop; label = name;
            towardsRungs.y = 0f; facing = towardsRungs.sqrMagnitude > 0.001f ? towardsRungs.normalized : Vector3.forward;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            _motor = context.Interactor != null ? context.Interactor.GetComponentInParent<TSF_PlayerMotor>() : null;
            if (_motor == null) _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (_motor == null) return false;
            _cc = _motor.GetComponent<CharacterController>();
            var ca = _motor.GetComponentInChildren<TSF_CharacterAnimator>();
            _anim = ca != null ? ca.Animator : _motor.GetComponentInChildren<Animator>();
            _hasClimbParams = false;
            if (_anim != null) foreach (var prm in _anim.parameters) if (prm.nameHash == ClimbingId) _hasClimbParams = true;
            if (_hasClimbParams) { _anim.SetBool(ClimbingId, true); _anim.SetFloat(ClimbSpeedId, 0f); }
            if (_anim != null) _bodyLocalRot = _anim.transform.localRotation;
            _length = Mathf.Max(0.5f, Vector3.Distance(bottom, top));
            Vector3 p = _motor.transform.position;
            _t = (p - top).sqrMagnitude < (p - bottom).sqrMagnitude ? 1f : 0f;
            _climbing = true; Current = this; _startedAt = Time.time;
            _motor.enabled = false;
            if (_cc != null) _cc.enabled = false;
            var look = _motor.GetComponent<TSF_PlayerLook>();
            if (look != null) look.SetOrientation(Quaternion.LookRotation(facing).eulerAngles.y, 0f);   // face the rungs
            Place();
            return true;
        }

        /// <summary>Let go wherever the player is (a respawn or a catch); puts the controls back.</summary>
        public void Release()
        {
            if (!_climbing) return;
            _climbing = false;
            if (Current == this) Current = null;
            if (_hasClimbParams && _anim != null) { _anim.SetBool(ClimbingId, false); _anim.SetFloat(ClimbSpeedId, 0f); }
            if (_anim != null) _anim.transform.localRotation = _bodyLocalRot;
            if (_cc != null) _cc.enabled = true;
            if (_motor != null) _motor.enabled = true;
        }

        private void StepOff(Vector3 at)
        {
            Release();
            if (_motor != null) _motor.ResetVelocityAndPose(at, _motor.transform.eulerAngles.y);
        }

        private void Update()
        {
            if (!_climbing || _motor == null) return;
            if (TSF_PauseMenu.IsPaused) return;
            if (!_motor.gameObject.activeInHierarchy) { Release(); return; }
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            float dt = Time.deltaTime;

            float input = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            bool facingRungs = FacingRungs();
            if (input > 0f && !facingRungs) input = 0f;                      // eyes on the ladder to climb up
            float before = _t;
            _t = Mathf.Clamp01(_t + input * climbSpeed * dt / _length);
            Place();
            if (_hasClimbParams)                                             // hands and feet in time with the climb; still when stopped
            {
                float moved = (_t - before) * _length / Mathf.Max(dt, 0.0001f) / climbSpeed;
                _anim.SetFloat(ClimbSpeedId, Mathf.Lerp(_anim.GetFloat(ClimbSpeedId), moved * 1.1f, 1f - Mathf.Exp(-12f * dt)));
            }

            if (Time.time - _startedAt < 0.35f) return;                      // the E that got you on
            if (_t >= 1f && input > 0f) { StepOff(topExit); return; }
            if (_t <= 0f && input < 0f) { StepOff(bottomExit); return; }
            if (kb.spaceKey.wasPressedThisFrame && (_t >= 0.98f || _t <= 0.02f)) StepOff(_t > 0.5f ? topExit : bottomExit);
        }

        private bool FacingRungs()
        {
            Camera cam = TSF_Weather.ActiveCamera();
            Vector3 f = cam != null ? cam.transform.forward : _motor.transform.forward;
            f.y = 0f;
            return f.sqrMagnitude < 0.01f || Vector3.Angle(f, facing) < 100f;   // anything but turned right round
        }

        private void Place()
        {
            _motor.transform.position = Vector3.Lerp(bottom, top, _t);
        }

        // the body always faces the rungs, whichever way the player looks
        private void LateUpdate()
        {
            if (_climbing && _anim != null) _anim.transform.rotation = Quaternion.LookRotation(facing);
        }

        private void OnDisable() { Release(); }
    }
}
