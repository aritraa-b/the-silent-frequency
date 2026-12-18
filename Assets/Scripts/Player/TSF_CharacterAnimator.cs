using UnityEngine;

namespace TSF.Player
{
    /// <summary>
    /// Drives Elias's Animator from how the body actually moves: local velocity (MoveX = right, MoveZ = forward, m/s),
    /// Speed (horizontal m/s) and Crouch. Reads TSF_PlayerMotor when one is found above it, otherwise measures the
    /// transform's own movement, so cutscenes that simply move the body also animate correctly.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TSF_CharacterAnimator : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform body;                 // whose movement is measured (defaults to this transform)
        [SerializeField] private float smoothing = 10f;          // how fast the blend follows (1/s)
        [SerializeField] private float walkClipSpeed = 1.8f;     // speed the walk / backwards / strafe clips are made for
        [SerializeField] private float sprintClipSpeed = 3.6f;   // speed of the forward run clip
        [Tooltip("Set by scripts that move the body without the player motor (cutscenes).")]
        public bool crouchOverride;

        private static readonly int MoveX = Animator.StringToHash("MoveX");
        private static readonly int MoveZ = Animator.StringToHash("MoveZ");
        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly int Crouch = Animator.StringToHash("Crouch");

        private TSF_PlayerMotor _motor;
        private Vector3 _lastPos;
        private Vector2 _move;
        private bool _hasLast;

        public Animator Animator => animator;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (body == null) body = transform;
            _motor = GetComponentInParent<TSF_PlayerMotor>();
        }

        private void OnEnable() { _hasLast = false; }

        private void LateUpdate()
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 pos = body.position;
            Vector3 v = _hasLast ? (pos - _lastPos) / dt : Vector3.zero;
            _lastPos = pos; _hasLast = true;
            v.y = 0f;
            if (v.magnitude > 8f) v = Vector3.zero;   // teleports (respawn, cutscene cuts) are not movement

            Vector3 local = body.InverseTransformDirection(v);
            var target = new Vector2(local.x, local.z);
            _move = Vector2.Lerp(_move, target, 1f - Mathf.Exp(-smoothing * dt));

            bool crouched = crouchOverride || (_motor != null && _motor.IsCrouching);
            // the backwards/sidestep clips are walks (1.8 m/s); when sprinting that way, play them faster so the
            // feet keep up instead of sliding (forward running has its own clip up to 3.6 m/s)
            float mag = _move.magnitude;
            float top = _move.y >= 0.7f * mag ? sprintClipSpeed : walkClipSpeed;
            animator.speed = mag > top ? Mathf.Min(mag / top, 1.9f) : 1f;

            animator.SetFloat(MoveX, _move.x);
            animator.SetFloat(MoveZ, _move.y);
            animator.SetFloat(Speed, _move.magnitude);
            animator.SetBool(Crouch, crouched);
        }
    }
}
