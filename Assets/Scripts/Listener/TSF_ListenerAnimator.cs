using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>
    /// Brings the Listener's body to life: picks its animation from what the brain is doing and how fast it moves,
    /// plays its heavy footsteps exactly when a foot lands, and its breathing (slow and wet on patrol, fast and
    /// rasping while hunting). When a chase starts it stops dead and screams before it runs.
    /// Clips (legacy, from TSF_Listener_Rigged.fbx): Idle, Walk, Run, Listen, Scream.
    /// </summary>
    public sealed class TSF_ListenerAnimator : MonoBehaviour
    {
        [SerializeField] private Animation anim;
        [SerializeField] private TSF_ListenerBrain brain;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private AudioClip[] steps = new AudioClip[0];
        [SerializeField] private AudioClip breathCalm;
        [SerializeField] private AudioClip breathHunt;
        [SerializeField] private float walkClipSpeed = 1.2f;    // metres per second the Walk clip is made for
        [SerializeField] private float runClipSpeed = 2.8f;
        [SerializeField] private float screamHoldSeconds = 1.0f;

        public const string Idle = "Idle", Walk = "Walk", Run = "Run", Listen = "Listen", Scream = "Scream";

        private string _current;
        private ListenerState _lastState = ListenerState.Patrol;
        private float _screamTimer = -1f;
        private float _lastCycle = -1f;
        private AudioSource _stepSource, _breathA, _breathB;
        private bool _huntBreath;
        private int _lastStep = -1;

        public string Current => _current;

        /// <summary>While set, this clip plays regardless of state (cinematics). Null returns control to the brain.</summary>
        [System.NonSerialized] public string ForcedClip;
        public int StepsPlayed { get; private set; }

        public void Configure(Animation animation, TSF_ListenerBrain listenerBrain, NavMeshAgent navAgent,
            AudioClip[] stepClips, AudioClip calm, AudioClip hunt)
        {
            anim = animation; brain = listenerBrain; agent = navAgent;
            steps = stepClips ?? new AudioClip[0]; breathCalm = calm; breathHunt = hunt;
        }

        private void Start()
        {
            if (anim != null)
            {
                anim.playAutomatically = false;
                anim.cullingType = AnimationCullingType.AlwaysAnimate;
                foreach (AnimationState s in anim) s.wrapMode = s.name == Scream ? WrapMode.ClampForever : WrapMode.Loop;
            }
            _stepSource = MakeSource(false, 3f, 30f);
            _breathA = MakeSource(true, 1.5f, 16f);
            _breathB = MakeSource(true, 1.5f, 16f);
            if (breathCalm != null) { _breathA.clip = breathCalm; _breathA.volume = 0.55f; _breathA.Play(); }
            if (breathHunt != null) { _breathB.clip = breathHunt; _breathB.volume = 0f; _breathB.Play(); }
            PlayClip(Idle, 0f);
        }

        private AudioSource MakeSource(bool loop, float min, float max)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = min; s.maxDistance = max;
            return s;
        }

        private bool Has(string clip) => anim != null && anim[clip] != null;

        private void PlayClip(string clip, float fade)
        {
            if (clip == _current) return;
            _current = clip;
            _lastCycle = -1f;
            if (!Has(clip)) return;
            if (clip == Scream) anim[clip].time = 0f;
            if (fade <= 0f) anim.Play(clip); else anim.CrossFade(clip, fade);
        }

        /// <summary>Which clip fits a state and speed (also used by the tests).</summary>
        public static string ClipFor(ListenerState state, float speed, bool active)
        {
            if (state == ListenerState.Caught) return Scream;
            if (!active) return Idle;
            if (state == ListenerState.Search) return Listen;
            if (speed < 0.15f) return Idle;
            return state == ListenerState.Chase ? Run : Walk;
        }

        private void Update()
        {
            if (brain == null) return;
            ListenerState state = brain.Mind.State;
            float speed = agent != null ? new Vector3(agent.velocity.x, 0f, agent.velocity.z).magnitude : 0f;

            // a chase starts with a scream, standing still
            if (state == ListenerState.Chase && _lastState != ListenerState.Chase && brain.IsActive)
            {
                _screamTimer = 0f;
                brain.Hold(screamHoldSeconds);
            }
            _lastState = state;

            if (!string.IsNullOrEmpty(ForcedClip))
            {
                PlayClip(ForcedClip, 0.12f);
                if (Has(Run)) anim[Run].speed = 1.3f;
                Footsteps();
                Breathing(state, Time.deltaTime);
                return;
            }
            if (_screamTimer >= 0f)
            {
                _screamTimer += Time.deltaTime;
                PlayClip(Scream, 0.08f);
                if (_screamTimer >= screamHoldSeconds) _screamTimer = -1f;
            }
            else
            {
                string want = ClipFor(state, speed, brain.IsActive);
                PlayClip(want, want == Run ? 0.15f : 0.3f);
            }

            if (Has(Walk)) anim[Walk].speed = Mathf.Clamp(speed / walkClipSpeed, 0.5f, 1.7f);
            if (Has(Run)) anim[Run].speed = Mathf.Clamp(speed / runClipSpeed, 0.6f, 1.4f);

            Footsteps();
            Breathing(state, Time.deltaTime);
        }

        private void Footsteps()
        {
            if ((_current != Walk && _current != Run) || !Has(_current)) { _lastCycle = -1f; return; }
            // a foot lands at the start and the middle of every cycle
            float cycle = anim[_current].normalizedTime * 2f;
            if (_lastCycle >= 0f && Mathf.Floor(cycle) > Mathf.Floor(_lastCycle)) PlayStep(_current == Run ? 1f : 0.7f);
            _lastCycle = cycle;
        }

        private void PlayStep(float volume)
        {
            StepsPlayed++;
            if (steps == null || steps.Length == 0 || _stepSource == null) return;
            int i = Random.Range(0, steps.Length);
            if (steps.Length > 1 && i == _lastStep) i = (i + 1) % steps.Length;
            _lastStep = i;
            _stepSource.pitch = Random.Range(0.9f, 1.05f);
            if (steps[i] != null) _stepSource.PlayOneShot(steps[i], volume);
        }

        private void Breathing(ListenerState state, float dt)
        {
            if (_breathA == null) return;
            bool hunting = state == ListenerState.Chase || state == ListenerState.Investigate || state == ListenerState.Caught;
            _huntBreath = hunting;
            float k = 1f - Mathf.Exp(-dt * 2f);
            _breathA.volume = Mathf.Lerp(_breathA.volume, hunting ? 0f : 0.55f, k);
            _breathB.volume = Mathf.Lerp(_breathB.volume, hunting ? 0.9f : 0f, k);
        }
    }
}
