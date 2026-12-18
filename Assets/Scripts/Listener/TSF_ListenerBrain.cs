using System;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>
    /// The Listener's body. It is blind. It walks the NavMesh between patrol points, goes to investigate any sound it
    /// hears (footsteps, doors, the radio, a wrong code), and chases if it hears something very loud close by.
    /// It cannot pass closed doors. Touching the player ends the game.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class TSF_ListenerBrain : MonoBehaviour, TSF_ICreature
    {
        [SerializeField] private Vector3[] patrolPoints = new Vector3[0];
        [SerializeField] private Transform player;
        [SerializeField] private TSF_GameOverScreen gameOver;
        [SerializeField] private TSF_EndingSequence ending;
        [SerializeField] private float startDelaySeconds = 20f;
        [SerializeField] private float searchTurnDegreesPerSecond = 50f;
        [SerializeField] private AudioClip chaseClip;     // scream when a chase starts
        [SerializeField] private AudioClip patrolClip;    // played each time it starts patrolling

        public TSF_ListenerMind Mind { get; } = new TSF_ListenerMind();
        public bool IsActive => _clock >= startDelaySeconds;
        public int PatrolPointCount => patrolPoints.Length;

        public event Action Caught;

        private NavMeshAgent _agent;
        private float _clock;
        private int _lastPatrol = -1;
        private bool _caughtRaised;
        private Vector3 _lastSentDestination;
        private bool _hasSentDestination;
        private AudioSource _voice;
        private AudioSource _patrolVoice;
        private bool _wasActive;
        private float _lastScream = -100f;

        public void Configure(Vector3[] points, TSF_GameOverScreen gameOverScreen, TSF_EndingSequence endingSequence)
        {
            patrolPoints = points ?? new Vector3[0];
            gameOver = gameOverScreen;
            ending = endingSequence;
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.speed = Mind.PatrolSpeed;
            _agent.acceleration = 6f;
            _agent.angularSpeed = 140f;
            _agent.stoppingDistance = 0.2f;

            _voice = MakeVoice(chaseClip, 1f, 4f, 45f);
            _patrolVoice = MakeVoice(patrolClip, 0.8f, 2f, 25f);
            Mind.StateChanged += OnStateChanged;
        }

        public void SetVoices(AudioClip chase, AudioClip patrol)
        {
            chaseClip = chase;
            patrolClip = patrol;
        }

        private AudioSource MakeVoice(AudioClip clip, float volume, float minDistance, float maxDistance)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = volume;
            return source;
        }

        private void OnStateChanged(ListenerState from, ListenerState to)
        {
            if (to == ListenerState.Chase)
            {
                if (_patrolVoice != null) _patrolVoice.Stop();
                if (_voice != null && _voice.clip != null && Time.time - _lastScream > 6f)
                {
                    _lastScream = Time.time;
                    _voice.Play();
                }
            }
            else if (to == ListenerState.Patrol)
            {
                PlayPatrol();
            }
            else if (to == ListenerState.Caught && _patrolVoice != null)
            {
                _patrolVoice.Stop();
            }
        }

        private void PlayPatrol()
        {
            if (_patrolVoice != null && _patrolVoice.clip != null && !_patrolVoice.isPlaying) _patrolVoice.Play();
        }

        private void OnEnable()
        {
            TSF_SoundEventBus.Subscribe(OnSound);
            TSF_Generator.Started += OnGeneratorStarted;
        }

        private void OnDisable()
        {
            TSF_SoundEventBus.Unsubscribe(OnSound);
            TSF_Generator.Started -= OnGeneratorStarted;
        }

        [SerializeField] private bool hasWakeSpawn;
        [SerializeField] private Vector3 wakeSpawn;

        /// <summary>Act 2: it sleeps until the generator roars (or the delay runs out), then comes out of the woods at wakeSpawn.</summary>
        public void ConfigureWake(float delaySeconds, Vector3 spawn)
        {
            startDelaySeconds = delaySeconds;
            wakeSpawn = spawn;
            hasWakeSpawn = true;
        }

        private void OnGeneratorStarted(Vector3 at)
        {
            if (IsActive) return;
            if (hasWakeSpawn && _agent != null && NavMesh.SamplePosition(wakeSpawn, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                _agent.Warp(hit.position);
            _clock = startDelaySeconds;
        }

        private float _heardHiddenAt = -99f;
        private bool _foundHidden;

        private void OnSound(TSF_SoundEvent sound)
        {
            if (!IsActive || Paused) return;
            bool heard = Mind.Hear(transform.position, in sound);
            // a sound from right where the player is hiding
            if (heard && TSF_Hiding.IsHidden && Vector3.Distance(sound.WorldPosition, TSF_Hiding.HidePoint) < 2.2f)
                _heardHiddenAt = Time.time;
        }

        /// <summary>Hidden players are safe unless it heard them from beside their hiding place (or knows where they are, in the ending).</summary>
        private bool FindsHiddenPlayer()
        {
            if (!TSF_Hiding.IsHidden) return false;
            Vector3 spot = TSF_Hiding.HidePoint;
            float d = new Vector2(transform.position.x - spot.x, transform.position.z - spot.z).magnitude;
            if (d > 1.9f) return false;
            return Time.time - _heardHiddenAt < 3f || _unleashed;
        }

        private bool Paused =>
            TSF_IntroNotes.AnyShowing ||
            TSF_Opening.Active ||
            (ending != null && ending.State == TSF_EndingSequence.EndingState.Escaped) ||
            (gameOver != null && gameOver.IsShowing);

        private void Update()
        {
            if (Paused)
            {
                Halt();
                TSF_Threat.Report(transform.position, false);
                return;
            }
            TSF_Threat.Report(transform.position, IsActive);

            _clock += Time.deltaTime;
            if (!IsActive) return;
            if (!_wasActive)
            {
                _wasActive = true;
                if (Mind.State == ListenerState.Patrol) PlayPatrol();   // first patrol of the night
            }

            if (player == null)
            {
                TSF_PlayerMotor motor = FindAnyObjectByType<TSF_PlayerMotor>();
                if (motor != null) player = motor.transform;
            }
            if (player == null) return;

            Vector3 playerPos = player.position;
            Mind.PlayerHidden = TSF_Hiding.IsHidden;
            if (Mind.State != ListenerState.Caught && FindsHiddenPlayer())
            {
                _foundHidden = true;
                if (TSF_Hiding.Instance != null) TSF_Hiding.Instance.Expose();
                Mind.ForceCatch();
            }
            UpdateUnleash(playerPos);
            Mind.Tick(Time.deltaTime, transform.position, playerPos);

            if (Mind.State == ListenerState.Caught)
            {
                Halt();
                if (!_caughtRaised)
                {
                    _caughtRaised = true;
                    Caught?.Invoke();
                    if (gameOver != null)
                    {
                        if (_foundHidden) gameOver.Show("IT FOUND YOU", "It heard you breathing.");
                        else gameOver.Show("IT HEARD YOU", "The Listener found you in the dark.");
                    }
                }
                return;
            }

            if (Mind.NeedsPatrolPoint && patrolPoints.Length > 0) Mind.SetPatrolDestination(NextPatrolPoint());

            Move();
        }

        private float _hold;
        private bool _unleashed;
        private float _unleashTimer;
        [SerializeField] private float unleashAfterSeconds = 12f;     // after the tower starts answering
        [SerializeField] private Vector3 unleashSpawn = new Vector3(0f, 0f, -14f);

        public bool Unleashed => _unleashed;

        /// <summary>When the tower has answered, the power dies and the Listener comes straight for the player.</summary>
        private void UpdateUnleash(Vector3 playerPos)
        {
            if (ending == null || ending.State != TSF_EndingSequence.EndingState.Answered) return;
            _unleashTimer += Time.deltaTime;
            if (!_unleashed && _unleashTimer >= unleashAfterSeconds)
            {
                _unleashed = true;
                TSF_PowerGrid grid = FindAnyObjectByType<TSF_PowerGrid>();
                if (grid != null) grid.Blackout();
                if (Vector3.Distance(transform.position, playerPos) > 22f && NavMesh.SamplePosition(unleashSpawn, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                    _agent.Warp(hit.position);
                _clock = Mathf.Max(_clock, startDelaySeconds);
            }
            if (_unleashed) Mind.ForceChase(playerPos);
        }

        /// <summary>While non-negative, replaces the state's speed (the escape run keeps the chase close but fair).</summary>
        [System.NonSerialized] public float SpeedOverride = -1f;

        /// <summary>Cinematic staging (used while the game is paused by the ending): put the Listener at a point on the NavMesh.</summary>
        public bool CinematicPlace(Vector3 point, Vector3 faceTowards)
        {
            if (_agent == null || !NavMesh.SamplePosition(point, out NavMeshHit hit, 6f, NavMesh.AllAreas)) return false;
            _agent.Warp(hit.position);
            CinematicFace(faceTowards);
            return true;
        }

        public void CinematicFace(Vector3 target)
        {
            Vector3 d = target - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(d);
        }

        /// <summary>Cinematic movement (agent stopped, moved directly along the NavMesh).</summary>
        public void CinematicMove(Vector3 delta)
        {
            if (_agent != null && _agent.isOnNavMesh) _agent.Move(delta);
            else transform.position += delta;
        }

        /// <summary>Stand still for a moment (the scream before a chase).</summary>
        public void Hold(float seconds)
        {
            _hold = Mathf.Max(_hold, seconds);
        }

        public bool IsHolding => _hold > 0f;

        /// <summary>
        /// Checkpoint respawn: calm again, its memory of the catch cleared, sent to whichever of its patrol points
        /// (or wake spawn) is farthest from where the player is coming back, and held still for a moment of grace.
        /// </summary>
        public void RespawnAway(Vector3 playerPos, float graceSeconds = 4f)
        {
            Mind.Reset();
            _caughtRaised = false; _foundHidden = false; _heardHiddenAt = -99f; _hasSentDestination = false;
            var spots = new System.Collections.Generic.List<Vector3>(patrolPoints);
            if (hasWakeSpawn) spots.Add(wakeSpawn);
            if (_unleashed) spots.Add(unleashSpawn);
            Vector3 best = transform.position; float bestD = -1f;
            foreach (Vector3 s in spots)
            {
                float d = FlatDistance(s, playerPos);
                if (d > bestD) { bestD = d; best = s; }
            }
            if (_agent != null && NavMesh.SamplePosition(best, out NavMeshHit hit, 6f, NavMesh.AllAreas)) _agent.Warp(hit.position);
            if (_agent != null && _agent.isOnNavMesh) { _agent.isStopped = true; _agent.velocity = Vector3.zero; }
            _hold = Mathf.Max(_hold, graceSeconds);
        }

        private void Move()
        {
            if (!_agent.isOnNavMesh) return;
            if (_hold > 0f)
            {
                _hold -= Time.deltaTime;
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
                _hasSentDestination = false;
                return;
            }

            if (Mind.HasDestination)
            {
                _agent.isStopped = false;
                _agent.speed = SpeedOverride >= 0f ? SpeedOverride : Mind.Speed;
                bool chasing = Mind.State == ListenerState.Chase;
                _agent.angularSpeed = chasing ? 420f : 140f;
                _agent.acceleration = chasing ? 14f : 6f;
                if (!_hasSentDestination || (Mind.Destination - _lastSentDestination).sqrMagnitude > 0.25f)
                {
                    _agent.SetDestination(Mind.Destination);
                    _lastSentDestination = Mind.Destination;
                    _hasSentDestination = true;
                }

                // Stuck short of the target (closed door, wall, off the NavMesh): give up on it.
                if (!_agent.pathPending && Mind.StateTime > 0.5f &&
                    _agent.remainingDistance <= _agent.stoppingDistance + 0.3f &&
                    FlatDistance(transform.position, Mind.Destination) > Mind.ArriveRadius)
                {
                    Mind.CannotGetCloser();
                }
            }
            else
            {
                _agent.isStopped = true;
                _hasSentDestination = false;
                if (Mind.State == ListenerState.Search)
                    transform.Rotate(0f, searchTurnDegreesPerSecond * Time.deltaTime, 0f);   // looks around
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void Halt()
        {
            if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = true;
        }

        private Vector3 NextPatrolPoint()
        {
            if (patrolPoints.Length == 1) return patrolPoints[0];
            int next;
            do
            {
                next = UnityEngine.Random.Range(0, patrolPoints.Length);
            } while (next == _lastPatrol);
            _lastPatrol = next;
            return patrolPoints[next];
        }
    }
}
