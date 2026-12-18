using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>
    /// Gives a Chapter 2+ creature its body: turns TSF_CreatureBase.Pose and the agent's speed into legacy animation
    /// clips (Idle, Walk, Run, Scream, Rise, Attack), plays footsteps in time with its stride, a breathing loop that
    /// gets harsher while it hunts, and one-shot sounds for rising and screaming.
    /// Lie / LieDown use the Rise clip: frozen on its first frame, or played backwards.
    /// Without an Animation (the stand-in body) it tips and sways the body transform instead.
    /// </summary>
    public sealed class TSF_CreatureAnimator : MonoBehaviour
    {
        private const float RiseSpeed = 1.5f;   // Mixamo's stand-up is slow; the last quarter is just standing
        public const string Idle = "Idle", Walk = "Walk", Run = "Run", Scream = "Scream", Rise = "Rise", Attack = "Attack";

        [SerializeField] private Animation anim;
        [SerializeField] private Transform body;               // stand-in only: the pivot to tip over
        [SerializeField] private TSF_CreatureBase creature;
        [SerializeField] private AudioClip[] steps = new AudioClip[0];
        [SerializeField] private AudioClip breathCalm, breathHunt, screamClip, riseClip;
        [SerializeField] private float walkClipSpeed = 1.0f, runClipSpeed = 3.0f;   // m/s each cycle is made for
        [SerializeField] private float walkStride = 0.75f, runStride = 1.15f;
        [SerializeField] private float runAbove = 2.0f;
        [SerializeField] private float idleClipSpeed = 1f;      // the Crawler's idle is its crawl, almost frozen

        /// <summary>Locomotion tuning beyond Configure: idle clip speed, the speed above which it runs, stride lengths.</summary>
        public void ConfigureLocomotion(float idleSpeed, float runAboveSpeed, float walkStrideLength, float runStrideLength)
        {
            idleClipSpeed = idleSpeed; runAbove = runAboveSpeed; walkStride = walkStrideLength; runStride = runStrideLength;
        }

        private TSF_CreaturePose _pose = (TSF_CreaturePose)(-1);
        private string _clip;
        private AudioSource _steps, _breathA, _breathB, _oneShot;
        private float _stepTimer, _lieBlend, _swayT;
        private bool _frozen;

        public void Configure(Animation animation, Transform standInBody, TSF_CreatureBase owner, AudioClip[] stepClips,
            AudioClip calm, AudioClip hunt, AudioClip scream, AudioClip rise, float walkSpeed, float runSpeed)
        {
            anim = animation; body = standInBody; creature = owner; steps = stepClips ?? new AudioClip[0];
            breathCalm = calm; breathHunt = hunt; screamClip = scream; riseClip = rise;
            walkClipSpeed = walkSpeed; runClipSpeed = runSpeed;
        }

        public float ClipLength(string clip, float fallback)
        {
            if (anim == null) return fallback;
            AnimationState s = anim[clip];
            if (s == null || s.clip == null) return fallback;
            return clip == Rise ? s.clip.length / RiseSpeed * 0.75f : s.clip.length;
        }

        private void Start()
        {
            if (creature == null) creature = GetComponent<TSF_CreatureBase>();
            if (anim != null)
            {
                anim.playAutomatically = false;
                anim.cullingType = AnimationCullingType.AlwaysAnimate;
                foreach (AnimationState s in anim)
                    s.wrapMode = s.name == Idle || s.name == Walk || s.name == Run ? WrapMode.Loop : WrapMode.ClampForever;
            }
            _steps = MakeSource(false, 2f, 22f);
            _oneShot = MakeSource(false, 3f, 40f);
            _breathA = MakeSource(true, 1.5f, 14f);
            _breathB = MakeSource(true, 1.5f, 18f);
            if (breathCalm != null) { _breathA.clip = breathCalm; _breathA.time = Random.value * breathCalm.length; _breathA.Play(); }
            if (breathHunt != null) { _breathB.clip = breathHunt; _breathB.Play(); }
        }

        private AudioSource MakeSource(bool loop, float min, float max)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.loop = loop; src.spatialBlend = 1f; src.volume = loop ? 0f : 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic; src.minDistance = min; src.maxDistance = max; src.dopplerLevel = 0f;
            return src;
        }

        private void Update()
        {
            if (creature == null) return;
            float dt = Time.deltaTime;
            NavMeshAgent agent = creature.NavAgent;
            float speed = agent != null && agent.isOnNavMesh ? new Vector2(agent.velocity.x, agent.velocity.z).magnitude : 0f;
            // frozen: every clip stops exactly where it is (and picks up again from there)
            if (creature.Frozen)
            {
                if (!_frozen && anim != null) foreach (AnimationState st in anim) st.speed = 0f;
                _frozen = true;
                if (_breathA != null) _breathA.volume = Mathf.MoveTowards(_breathA.volume, 0f, dt * 2f);
                if (_breathB != null) _breathB.volume = Mathf.MoveTowards(_breathB.volume, 0f, dt * 2f);
                return;
            }
            if (_frozen && anim != null) foreach (AnimationState st in anim) if (st.speed == 0f && st.name != Rise) st.speed = 1f;
            _frozen = false;

            TSF_CreaturePose pose = creature.Pose;
            bool lying = pose == TSF_CreaturePose.Lie;

            if (pose != _pose) OnPoseChanged(pose);
            if (pose == TSF_CreaturePose.Move || pose == TSF_CreaturePose.Idle) Locomotion(speed);

            // breathing: silent while lying, calm on the move, rasping in a hunt
            float calmTarget = lying ? 0.08f : (creature.Hunting ? 0.15f : 0.6f);
            float huntTarget = creature.Hunting ? 0.85f : 0f;
            if (_breathA != null) _breathA.volume = Mathf.MoveTowards(_breathA.volume, calmTarget, dt * 0.8f);
            if (_breathB != null) _breathB.volume = Mathf.MoveTowards(_breathB.volume, huntTarget, dt * 1.5f);

            // footsteps in time with the stride
            if (speed > 0.25f && pose == TSF_CreaturePose.Move && steps.Length > 0)
            {
                float stride = speed > runAbove ? runStride : walkStride;
                _stepTimer -= dt * speed / stride;
                if (_stepTimer <= 0f)
                {
                    _stepTimer += 1f;
                    _steps.pitch = Random.Range(0.85f, 1.05f);
                    _steps.PlayOneShot(steps[Random.Range(0, steps.Length)], speed > runAbove ? 1f : 0.6f);
                }
            }

            if (anim == null) StandIn(pose, speed, dt);
        }

        private void OnPoseChanged(TSF_CreaturePose pose)
        {
            TSF_CreaturePose was = _pose;
            _pose = pose;
            switch (pose)
            {
                case TSF_CreaturePose.Lie:
                    if (anim != null && Has(Rise)) { AnimationState s = anim[Rise]; anim.Play(Rise); s.time = 0f; s.speed = 0f; _clip = Rise; }
                    break;
                case TSF_CreaturePose.Rise:
                    if (riseClip != null) _oneShot.PlayOneShot(riseClip, 0.9f);
                    if (anim != null && Has(Rise)) { AnimationState s = anim[Rise]; s.speed = RiseSpeed; if (was != TSF_CreaturePose.Lie) s.time = 0f; anim.Play(Rise); _clip = Rise; }
                    break;
                case TSF_CreaturePose.LieDown:
                    if (anim != null && Has(Rise)) { AnimationState s = anim[Rise]; anim.CrossFade(Rise, 0.3f); s.time = s.length * 0.75f; s.speed = -RiseSpeed; _clip = Rise; }
                    break;
                case TSF_CreaturePose.Scream:
                    if (screamClip != null) _oneShot.PlayOneShot(screamClip, 1f);
                    CrossFade(Has(Scream) ? Scream : Idle, 0.15f, true);
                    break;
                case TSF_CreaturePose.Attack:
                    CrossFade(Has(Attack) ? Attack : (Has(Scream) ? Scream : Idle), 0.1f, true);
                    break;
                default:
                    _clip = null;    // Locomotion picks the clip
                    break;
            }
        }

        private void Locomotion(float speed)
        {
            if (anim == null) return;
            string clip = speed < 0.15f ? Idle : (speed > runAbove && Has(Run) ? Run : Walk);
            if (!Has(clip)) clip = Idle;
            if (clip != _clip) CrossFade(clip, 0.25f, false);
            AnimationState s = anim[clip];
            if (s != null) s.speed = clip == Walk ? Mathf.Clamp(speed / walkClipSpeed, 0.6f, 2.2f)
                                 : clip == Run ? Mathf.Clamp(speed / runClipSpeed, 0.7f, 1.4f) : idleClipSpeed;
        }

        private void CrossFade(string clip, float fade, bool restart)
        {
            _clip = clip;
            if (anim == null || !Has(clip)) return;
            AnimationState s = anim[clip];
            s.speed = 1f;
            if (restart) s.time = 0f;
            anim.CrossFade(clip, fade);
        }

        private bool Has(string clip) => anim != null && anim[clip] != null;

        // the stand-in body: lie flat, get up, sway while walking, lean in when running
        private void StandIn(TSF_CreaturePose pose, float speed, float dt)
        {
            if (body == null) return;
            float lieTarget = pose == TSF_CreaturePose.Lie || pose == TSF_CreaturePose.LieDown ? 1f : 0f;
            float rate = pose == TSF_CreaturePose.Rise ? 0.45f : 0.7f;
            _lieBlend = Mathf.MoveTowards(_lieBlend, lieTarget, dt * rate);
            _swayT += dt * (1f + speed * 1.6f);
            float lean = speed > runAbove ? 22f : (pose == TSF_CreaturePose.Scream ? -12f : 8f);
            float sway = Mathf.Sin(_swayT * 2.2f) * (speed > 0.2f ? 6f : 2f);
            float lie = Mathf.SmoothStep(0f, 1f, _lieBlend) * 90f;
            body.localRotation = Quaternion.Euler(Mathf.Max(lean, lie), 0f, sway * (1f - _lieBlend));
            body.localPosition = new Vector3(0f, -0.05f * _lieBlend, 0f);
        }
    }
}
