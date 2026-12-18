using TSF.Gameplay;
using TSF.Player;
using UnityEngine;

namespace TSF.Listener
{
    /// <summary>
    /// F3c — music that follows the Listener. Three 32 s stems at 120 bpm start together and stay in sync; only their
    /// volumes move:
    ///  - drone: rises as the Listener comes within ~40 m while it patrols,
    ///  - pulse (heartbeat, ticks, tremolo): joins while it investigates or searches a noise,
    ///  - chase (drums, bass ostinato, string screeches): within a second of a chase starting.
    /// Rising is quick, falling is slow (you know it is still out there). Caught: everything cuts. Hiding: the chase layer
    /// drops back. Menus and the truck cinematic are silent; the escape run keeps its own heartbeat, so the pulse steps back.
    /// </summary>
    public sealed class TSF_TensionMusic : MonoBehaviour
    {
        [SerializeField] private AudioClip drone, pulse, chase;
        [SerializeField] private TSF_ListenerBrain brain;
        [SerializeField] private TSF_EndingSequence ending;
        [SerializeField, Range(0f, 1f)] private float master = 0.55f;
        [SerializeField] private float nearDistance = 10f, farDistance = 40f;

        // attack / release times (seconds for a full 0 → 1 or 1 → 0)
        private static readonly float[] Attack = { 2.5f, 1.5f, 0.6f };
        private static readonly float[] Release = { 8f, 6f, 4f };

        private readonly AudioSource[] _src = new AudioSource[3];
        private readonly float[] _level = new float[3];
        private readonly float[] _target = new float[3];
        private Transform _ear;

        public float DroneLevel => _level[0];
        public float PulseLevel => _level[1];
        public float ChaseLevel => _level[2];

        public void Configure(AudioClip droneClip, AudioClip pulseClip, AudioClip chaseClip, TSF_ListenerBrain listener, TSF_EndingSequence endingSequence)
        {
            drone = droneClip; pulse = pulseClip; chase = chaseClip; brain = listener; ending = endingSequence;
        }

        private void Awake()
        {
            var holder = new GameObject("TSF_TensionMusicAudio");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            AudioClip[] clips = { drone, pulse, chase };
            for (int i = 0; i < 3; i++)
            {
                var s = holder.AddComponent<AudioSource>();
                s.playOnAwake = false; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.clip = clips[i];
                s.priority = 32;   // music is never the voice that gets dropped
                _src[i] = s;
            }
            holder.SetActive(true);
        }

        private void Start()
        {
            if (brain == null) brain = FindAnyObjectByType<TSF_ListenerBrain>();
            if (ending == null) ending = FindAnyObjectByType<TSF_EndingSequence>();
            double at = AudioSettings.dspTime + 0.2;           // all three on the same sample: they stay in time
            foreach (var s in _src) if (s.clip != null) s.PlayScheduled(at);
        }

        private Transform Ear
        {
            get
            {
                if (_ear != null) return _ear;
                var look = FindAnyObjectByType<TSF_PlayerLook>();
                _ear = look != null && look.CameraTransform != null ? look.CameraTransform : (Camera.main != null ? Camera.main.transform : null);
                return _ear;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool caught = false;
            _target[0] = _target[1] = _target[2] = 0f;

            bool silent = TSF_MainMenu.IsOpen || (ending != null && ending.State == TSF_EndingSequence.EndingState.Escaped);
            if (!silent && brain != null && brain.isActiveAndEnabled && brain.IsActive && Ear != null)
            {
                float dist = Vector3.Distance(brain.transform.position, Ear.position);
                float near = 1f - Mathf.InverseLerp(nearDistance, farDistance, dist);   // 1 close, 0 far
                switch (brain.Mind.State)
                {
                    case ListenerState.Patrol:
                        _target[0] = 0.75f * near;
                        break;
                    case ListenerState.Investigate:
                    case ListenerState.Search:
                        _target[0] = 0.5f + 0.5f * near;
                        _target[1] = 0.4f + 0.6f * near;
                        break;
                    case ListenerState.Chase:
                        _target[0] = 0.7f; _target[1] = 0.8f; _target[2] = 1f;
                        break;
                    case ListenerState.Caught:
                        caught = true;
                        break;
                }
                if (TSF_Hiding.IsHidden) _target[2] *= 0.3f;
                if (ending != null && ending.State == TSF_EndingSequence.EndingState.Answered) _target[1] *= 0.4f;   // the escape has its own heartbeat
            }

            for (int i = 0; i < 3; i++)
            {
                float rate = caught || silent ? 1f / 0.3f : 1f / (_target[i] > _level[i] ? Attack[i] : Release[i]);
                _level[i] = Mathf.MoveTowards(_level[i], _target[i], rate * dt);
                if (_src[i] != null) _src[i].volume = master * _level[i] * _level[i];   // squared: a natural-sounding fade
            }
        }
    }
}
