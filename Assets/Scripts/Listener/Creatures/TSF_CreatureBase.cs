using TSF.Gameplay;
using TSF.Player;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Listener
{
    /// <summary>What a creature's body should be doing; TSF_CreatureAnimator turns this into clips.</summary>
    public enum TSF_CreaturePose { Idle, Move, Lie, Rise, LieDown, Scream, Attack }

    /// <summary>
    /// Shared base for the Chapter 2+ creatures (the Drowned, the Watcher, the Crawler). It owns what every hunter
    /// needs: NavMesh movement, patrol points, pausing while menus or the game-over card are up, the catch and its
    /// game-over card, a short hold (grace or a scripted pause), and the checkpoint respawn. Each creature only adds
    /// its own senses and decisions in Think(). The Chapter 1 Listener keeps its own brain and is not affected.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public abstract class TSF_CreatureBase : MonoBehaviour, TSF_ICreature
    {
        [SerializeField] protected Vector3[] patrolPoints = new Vector3[0];
        [SerializeField] protected float catchRange = 1.1f;
        [SerializeField] protected string catchTitle = "IT FOUND YOU";
        [SerializeField] protected string catchLine = "";

        protected NavMeshAgent Agent;
        protected Transform Player;
        protected TSF_GameOverScreen GameOver;
        protected float HoldTimer;
        private bool _caught;
        private int _lastPatrol = -1;

        private static readonly System.Collections.Generic.List<TSF_CreatureBase> All = new System.Collections.Generic.List<TSF_CreatureBase>();
        private static int _threatFrame = -1;

        public bool HasCaught => _caught;
        /// <summary>The body's current pose; Move means walk or run, chosen from the agent's speed.</summary>
        public TSF_CreaturePose Pose { get; protected set; } = TSF_CreaturePose.Idle;
        /// <summary>Held perfectly still, animation included (the Watcher while it is watched).</summary>
        public bool Frozen { get; protected set; }
        /// <summary>Chasing right now (louder breathing, run cycle).</summary>
        public virtual bool Hunting => false;
        /// <summary>Counts as a nearby threat for the hiding heartbeat and similar cues (a resting body does not).</summary>
        protected virtual bool ThreatActive => true;
        public NavMeshAgent NavAgent => Agent;

        public void ConfigureBase(Vector3[] points, string title, string line)
        {
            patrolPoints = points ?? new Vector3[0]; catchTitle = title; catchLine = line;
        }

        protected virtual void Awake() { Agent = GetComponent<NavMeshAgent>(); }
        protected virtual void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }

        // the nearest active creature is reported as the threat, once per frame for all of them
        private void LateUpdate()
        {
            if (_threatFrame == Time.frameCount || Player == null) return;
            _threatFrame = Time.frameCount;
            TSF_CreatureBase best = null; float bestD = float.PositiveInfinity;
            foreach (TSF_CreatureBase c in All)
            {
                if (c == null || !c.ThreatActive) continue;
                float d = (c.transform.position - Player.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = c; }
            }
            TSF_Threat.Report(best != null ? best.transform.position : transform.position, best != null);
        }

        protected virtual void Start()
        {
            GameOver = FindAnyObjectByType<TSF_GameOverScreen>();
            FindPlayer();
        }

        private void FindPlayer()
        {
            if (Player != null) return;
            var motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (motor != null) Player = motor.transform;
        }

        protected bool Paused => TSF_MainMenu.IsOpen || (GameOver != null && GameOver.IsShowing);

        private void Update()
        {
            FindPlayer();
            if (Player == null || Paused || _caught) { Stop(); return; }
            if (HoldTimer > 0f) { HoldTimer -= Time.deltaTime; Stop(); return; }
            Think(Time.deltaTime);
            if (!TSF_Hiding.IsHidden && FlatDistance(transform.position, Player.position) < catchRange && CanCatch()) Catch();
        }

        /// <summary>The creature's senses and decisions, once per frame while it is free to act.</summary>
        protected abstract void Think(float deltaTime);

        /// <summary>Whether touching the player right now ends the game (the Watcher, for one, only while unseen).</summary>
        protected virtual bool CanCatch() => true;

        protected void MoveTo(Vector3 point, float speed)
        {
            if (Agent == null || !Agent.isOnNavMesh) return;
            Agent.isStopped = false; Agent.speed = speed;
            Agent.SetDestination(point);
        }

        protected void Stop()
        {
            if (Agent != null && Agent.isOnNavMesh) { Agent.isStopped = true; Agent.velocity = Vector3.zero; }
        }

        protected bool Arrived(float radius = 1f) =>
            Agent != null && Agent.isOnNavMesh && !Agent.pathPending && Agent.remainingDistance <= Mathf.Max(radius, Agent.stoppingDistance);

        protected void Catch()
        {
            if (_caught) return;
            _caught = true; Stop();
            Pose = TSF_CreaturePose.Attack;
            OnCaught();
            if (GameOver != null) GameOver.Show(catchTitle, catchLine);
        }

        protected virtual void OnCaught() { }

        public virtual void RespawnAway(Vector3 playerPos, float graceSeconds)
        {
            _caught = false;
            Vector3 best = transform.position; float bestD = -1f;
            foreach (Vector3 p in patrolPoints)
            {
                float d = FlatDistance(p, playerPos);
                if (d > bestD) { bestD = d; best = p; }
            }
            if (Agent != null && NavMesh.SamplePosition(best, out NavMeshHit hit, 6f, NavMesh.AllAreas)) Agent.Warp(hit.position);
            Stop();
            HoldTimer = Mathf.Max(HoldTimer, graceSeconds);
            OnRespawn();
        }

        protected virtual void OnRespawn() { }

        protected Vector3 NextPatrolPoint()
        {
            if (patrolPoints.Length == 0) return transform.position;
            if (patrolPoints.Length == 1) return patrolPoints[0];
            int next;
            do next = Random.Range(0, patrolPoints.Length); while (next == _lastPatrol);
            _lastPatrol = next;
            return patrolPoints[next];
        }

        protected static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
