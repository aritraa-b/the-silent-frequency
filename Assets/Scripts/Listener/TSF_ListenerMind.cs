using System;
using TSF.Audio;
using UnityEngine;

namespace TSF.Listener
{
    public enum ListenerState { Patrol, Investigate, Search, Chase, Caught }

    /// <summary>
    /// The Listener's decisions, with no scene objects: what it heard in, where it wants to go and how fast out.
    /// It is completely blind: it hunts only by sound. It catches the player only by reaching them.
    /// </summary>
    public sealed class TSF_ListenerMind
    {
        // Tuning (all in metres / seconds)
        public float HearingScale = 1f;            // multiplies every sound's radius
        public float MinLoudness = 0.05f;          // quieter than this is ignored
        public float LoudChaseLoudness = 0.85f;    // a sound this loud...
        public float LoudChaseDistance = 7f;       // ...this close, starts a chase
        public float CatchRange = 1.0f;            // touching distance
        public float ArriveRadius = 1.0f;
        public float SearchSeconds = 8f;           // stands and listens this long where the sound was
        public float LoseTrackSeconds = 4f;        // chase ends after this long without hearing anything
        public float GiveUpDistance = 16f;
        public float IgnoreSearchedSpotSeconds = 10f;   // after searching a spot, ignores quiet sounds there for a while
        public float SearchedSpotRadius = 2.5f;

        public float PatrolSpeed = 1.2f;
        public float InvestigateSpeed = 1.8f;
        public float ChaseSpeed = 2.8f;
        /// <summary>The player is hiding: it cannot catch them by touch (it has to hear them first; see the brain).</summary>
        public bool PlayerHidden;            // faster than walking (1.8), clearly slower than a sprint (3.6)

        public ListenerState State { get; private set; } = ListenerState.Patrol;
        public Vector3 Destination { get; private set; }
        public bool HasDestination { get; private set; }
        public float StateTime { get; private set; }
        public Vector3 LastHeard { get; private set; }

        public event Action<ListenerState, ListenerState> StateChanged;

        private float _investigateScore;
        private float _sinceHeard;
        private Vector3 _searchedSpot;
        private float _ignoreSpotTimer;

        public float Speed
        {
            get
            {
                switch (State)
                {
                    case ListenerState.Chase: return ChaseSpeed;
                    case ListenerState.Investigate: return InvestigateSpeed;
                    case ListenerState.Patrol: return PatrolSpeed;
                    default: return 0f;
                }
            }
        }

        /// <summary>True when it is on patrol and needs the next waypoint.</summary>
        public bool NeedsPatrolPoint => State == ListenerState.Patrol && !HasDestination;

        public void SetPatrolDestination(Vector3 point)
        {
            if (State != ListenerState.Patrol) return;
            Destination = point;
            HasDestination = true;
        }

        private void Enter(ListenerState next)
        {
            if (next == State) return;
            ListenerState previous = State;
            State = next;
            StateTime = 0f;
            StateChanged?.Invoke(previous, next);
        }

        /// <summary>A sound was made. Returns true if the Listener noticed it.</summary>
        public bool Hear(Vector3 listenerPosition, in TSF_SoundEvent sound)
        {
            if (State == ListenerState.Caught) return false;
            if (sound.Loudness < MinLoudness) return false;

            float distance = Vector3.Distance(listenerPosition, sound.WorldPosition);
            float reach = sound.Radius * HearingScale;
            if (distance > reach) return false;

            if (State == ListenerState.Chase)
            {
                // While chasing, every sound it hears steers it.
                LastHeard = sound.WorldPosition;
                Destination = sound.WorldPosition;
                HasDestination = true;
                _sinceHeard = 0f;
                return true;
            }

            if (sound.Loudness >= LoudChaseLoudness && distance <= LoudChaseDistance)
            {
                StartChase(sound.WorldPosition);
                return true;
            }

            // It already searched there and found nothing: a repeating quiet sound at the same spot is ignored for a while.
            if (_ignoreSpotTimer > 0f && Flat(sound.WorldPosition, _searchedSpot) <= SearchedSpotRadius) return false;

            // Louder and closer sounds win over the one it is already walking to.
            float score = sound.Loudness * (1f - distance / Mathf.Max(0.01f, reach));
            if (State == ListenerState.Investigate && score <= _investigateScore) return false;

            _investigateScore = score;
            LastHeard = sound.WorldPosition;
            Destination = sound.WorldPosition;
            HasDestination = true;
            Enter(ListenerState.Investigate);
            return true;
        }

        private void StartChase(Vector3 heardAt)
        {
            LastHeard = heardAt;
            Destination = heardAt;
            HasDestination = true;
            _sinceHeard = 0f;
            Enter(ListenerState.Chase);
        }

        /// <summary>Advance by one frame. It cannot see: the player position is only used to test touching distance.</summary>
        public void Tick(float deltaTime, Vector3 listenerPosition, Vector3 playerPosition)
        {
            if (State == ListenerState.Caught) return;
            StateTime += deltaTime;
            if (_ignoreSpotTimer > 0f) _ignoreSpotTimer -= deltaTime;

            float flatToPlayer = Flat(listenerPosition, playerPosition);
            if (!PlayerHidden && flatToPlayer <= CatchRange && Mathf.Abs(listenerPosition.y - playerPosition.y) < 2.5f)
            {
                HasDestination = false;
                Enter(ListenerState.Caught);
                return;
            }

            switch (State)
            {
                case ListenerState.Chase:
                    _sinceHeard += deltaTime;
                    if (HasDestination && Flat(listenerPosition, Destination) <= ArriveRadius)
                    {
                        HasDestination = false;
                        Enter(ListenerState.Search);      // reached the last sound: stops and listens
                    }
                    else if (_sinceHeard >= LoseTrackSeconds || flatToPlayer > GiveUpDistance)
                    {
                        Destination = LastHeard;
                        HasDestination = true;
                        _investigateScore = 0f;
                        Enter(ListenerState.Investigate);
                    }
                    break;

                case ListenerState.Investigate:
                    if (HasDestination && Flat(listenerPosition, Destination) <= ArriveRadius)
                    {
                        HasDestination = false;
                        Enter(ListenerState.Search);
                    }
                    break;

                case ListenerState.Search:
                    if (StateTime >= SearchSeconds)
                    {
                        _searchedSpot = listenerPosition;
                        _ignoreSpotTimer = IgnoreSearchedSpotSeconds;
                        HasDestination = false;
                        Enter(ListenerState.Patrol);
                    }
                    break;

                case ListenerState.Patrol:
                    if (HasDestination && Flat(listenerPosition, Destination) <= ArriveRadius)
                        HasDestination = false;
                    break;
            }
        }

        /// <summary>
        /// The body reports that it cannot get any closer to its destination (a closed door, a wall, off the walkable
        /// ground). Hunting: it stops and listens there. Patrolling: it picks another waypoint.
        /// </summary>
        public void CannotGetCloser()
        {
            if (!HasDestination) return;
            HasDestination = false;
            if (State == ListenerState.Investigate || State == ListenerState.Chase) Enter(ListenerState.Search);
        }

        /// <summary>It found the player in their hiding place.</summary>
        public void ForceCatch()
        {
            if (State == ListenerState.Caught) return;
            HasDestination = false;
            Enter(ListenerState.Caught);
        }

        /// <summary>The ending: it knows exactly where you are.</summary>
        public void ForceChase(Vector3 target)
        {
            if (State == ListenerState.Caught) return;
            if (State != ListenerState.Chase) StartChase(target);
            LastHeard = target; Destination = target; HasDestination = true; _sinceHeard = 0f;
        }

        /// <summary>Back to calm patrol (used on restart and when the ending begins).</summary>
        public void Reset()
        {
            HasDestination = false;
            _investigateScore = 0f;
            _sinceHeard = 0f;
            _ignoreSpotTimer = 0f;
            Enter(ListenerState.Patrol);
        }

        private static float Flat(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
