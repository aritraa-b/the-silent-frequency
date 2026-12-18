using TSF.Audio;
using TSF.Interaction;
using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Act 2: the half-full fuel can by the storage shed. Picking it up stops the player from sprinting,
    /// and every step sloshes (a sound the Listener can hear; crouch-walking is quieter). It hangs from
    /// Elias's right hand in third person and at the player's hip in first person, until it is poured
    /// into the generator.
    /// </summary>
    [DefaultExecutionOrder(1000)]   // after the hybrid camera and the animator have posed the body
    public sealed class TSF_Jerrycan : TSF_Interactable
    {
        [SerializeField] private AudioClip[] sloshClips = new AudioClip[0];
        [SerializeField] private float walkSloshLoudness = 0.3f, walkSloshRadius = 7f;
        [SerializeField] private float crouchSloshLoudness = 0.12f, crouchSloshRadius = 3f;
        [SerializeField] private Vector3 handleOffset = new Vector3(0f, -0.06f, 0f);  // from the wrist down to the handle (the can pivot)

        public bool Carried { get; private set; }
        public bool Used { get; private set; }

        private TSF_PlayerMotor _motor;
        private Animator _elias;
        private Transform _hand;
        private AudioSource _source;
        private Collider[] _colliders;
        private float _stepDistance;
        private Vector3 _lastPos;
        private int _lastClip = -1;

        public void Configure(AudioClip[] slosh)
        {
            sloshClips = slosh ?? new AudioClip[0];
        }

        public override string PromptText => "Take the fuel can";
        public override bool CanInteract => isActiveAndEnabled && !Carried && !Used;

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (_motor == null) return false;
            Carried = true;
            _motor.SprintBlocked = true;
            _colliders = GetComponentsInChildren<Collider>();
            foreach (var c in _colliders) c.enabled = false;
            _lastPos = _motor.transform.position;
            _stepDistance = 0f;
            var hud = FindAnyObjectByType<TSF_GameHud>();
            if (hud != null) hud.ShowMessage("Fuel can. It sloshes. Walk, don't run.", 4f);
            Slosh(0.6f);
            var gen = FindAnyObjectByType<TSF_Generator>();
            if (gen != null) gen.NotifyChanged();
            return false;
        }

        /// <summary>Poured into the generator: the can is set down and stays empty.</summary>
        public void UseUp(Vector3 restPosition, Quaternion restRotation)
        {
            Carried = false;
            Used = true;
            if (_motor != null) _motor.SprintBlocked = false;
            transform.SetPositionAndRotation(restPosition, restRotation);
            if (_colliders != null) foreach (var c in _colliders) c.enabled = true;
        }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 1f;
            _source.maxDistance = 14f;
            _source.volume = 0.8f;
        }

        private void OnDisable()
        {
            if (Carried && _motor != null) _motor.SprintBlocked = false;
        }

        private void LateUpdate()
        {
            if (!Carried || _motor == null) return;
            Pose();

            // slosh once per stride
            Vector3 p = _motor.transform.position;
            Vector3 d = p - _lastPos; d.y = 0f;
            _lastPos = p;
            _stepDistance += d.magnitude;
            float stride = _motor.IsCrouching ? 0.9f : 1.3f;
            if (_stepDistance >= stride)
            {
                _stepDistance = 0f;
                Slosh(_motor.IsCrouching ? 0.35f : 0.8f);
                if (_motor.IsCrouching) EmitSound(TSF_SoundCategory.Object, crouchSloshLoudness, crouchSloshRadius, transform.position);
                else EmitSound(TSF_SoundCategory.Object, walkSloshLoudness, walkSloshRadius, transform.position);
            }
        }

        private void Pose()
        {
            var cam = TSF_HybridCamera.Instance;
            bool third = cam != null && cam.DrawingThirdPerson;
            if (third)
            {
                if (_hand == null)
                {
                    if (_elias == null)
                    {
                        foreach (var a in _motor.GetComponentsInChildren<Animator>())
                            if (a.isHuman) { _elias = a; break; }
                    }
                    if (_elias != null) _hand = _elias.GetBoneTransform(HumanBodyBones.RightHand);
                }
                if (_hand != null)
                {
                    Transform bodyT = _elias.transform;
                    Vector3 fwd = Vector3.ProjectOnPlane(bodyT.forward, Vector3.up).normalized;
                    Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);
                    transform.SetPositionAndRotation(_hand.position + rot * handleOffset, rot);
                    return;
                }
            }

            // first person: hanging at the right hip, turning with the view
            Transform head = _motor.CameraTransform != null ? _motor.CameraTransform : _motor.transform;
            Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (f.sqrMagnitude < 1e-4f) f = _motor.transform.forward;
            f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 pos = head.position + r * 0.3f + f * 0.3f + Vector3.down * 0.85f;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(f, Vector3.up));
        }

        private void Slosh(float volume)
        {
            if (sloshClips == null || sloshClips.Length == 0) return;
            int i = Random.Range(0, sloshClips.Length);
            if (sloshClips.Length > 1 && i == _lastClip) i = (i + 1) % sloshClips.Length;
            _lastClip = i;
            _source.pitch = Random.Range(0.92f, 1.08f);
            _source.PlayOneShot(sloshClips[i], volume);
        }
    }
}
