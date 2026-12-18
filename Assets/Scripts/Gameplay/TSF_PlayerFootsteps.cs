using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// The player's own footstep sounds, chosen by what is underfoot (F3a):
    ///  - wood floor inside the station (the original recorded steps),
    ///  - porch and stairs (the same steps through hollow boards, the odd creak),
    ///  - forest floor (needles and leaf litter) and gravel / stones, read from the terrain's paint layers.
    /// Walking sets for walking (quieter for crouching), running sets for sprinting; steps follow the distance walked.
    /// This is only what the player hears: what the Listener hears is still TSF_PlayerNoise.
    /// </summary>
    [RequireComponent(typeof(TSF_PlayerMotor))]
    public sealed class TSF_PlayerFootsteps : MonoBehaviour
    {
        public enum Surface { Wood, Porch, Forest, Gravel, Water }

        [SerializeField] private AudioClip[] walkSteps = new AudioClip[0];      // wood floor (indoors)
        [SerializeField] private AudioClip[] runSteps = new AudioClip[0];
        [SerializeField] private AudioClip[] porchWalk = new AudioClip[0];
        [SerializeField] private AudioClip[] porchRun = new AudioClip[0];
        [SerializeField] private AudioClip[] forestWalk = new AudioClip[0];
        [SerializeField] private AudioClip[] forestRun = new AudioClip[0];
        [SerializeField] private AudioClip[] gravelWalk = new AudioClip[0];
        [SerializeField] private AudioClip[] gravelRun = new AudioClip[0];
        [SerializeField] private AudioClip[] waterWalk = new AudioClip[0];      // wading (flooded basement and streets)
        [SerializeField] private AudioClip[] waterRun = new AudioClip[0];
        [SerializeField] private float crouchStride = 0.55f;
        [SerializeField] private float walkStride = 0.82f;
        [SerializeField] private float sprintStride = 0.9f;
        [SerializeField] private float crouchVolume = 0.25f;
        [SerializeField] private float walkVolume = 0.6f;
        [SerializeField] private float sprintVolume = 0.85f;
        [SerializeField] private LayerMask groundMask = ~0;

        private TSF_PlayerMotor _motor;
        private AudioSource _source;
        private Vector2 _lastXZ;
        private float _distance;
        private int _lastIndex = -1;
        private TSF_StationInterior _interior;
        private readonly RaycastHit[] _hits = new RaycastHit[8];

        public int StepsPlayed { get; private set; }
        public bool LastStepWasRun { get; private set; }
        public Surface LastSurface { get; private set; }

        public void Configure(AudioClip[] walk, AudioClip[] run)
        {
            walkSteps = walk ?? new AudioClip[0];
            runSteps = run ?? new AudioClip[0];
        }

        public void ConfigureSurfaces(AudioClip[] pWalk, AudioClip[] pRun, AudioClip[] fWalk, AudioClip[] fRun, AudioClip[] gWalk, AudioClip[] gRun)
        {
            porchWalk = pWalk ?? new AudioClip[0]; porchRun = pRun ?? new AudioClip[0];
            forestWalk = fWalk ?? new AudioClip[0]; forestRun = fRun ?? new AudioClip[0];
            gravelWalk = gWalk ?? new AudioClip[0]; gravelRun = gRun ?? new AudioClip[0];
        }

        public void ConfigureWater(AudioClip[] walk, AudioClip[] run)
        {
            waterWalk = walk ?? new AudioClip[0]; waterRun = run ?? new AudioClip[0];
        }

        private Bounds[] _water = new Bounds[0];

        /// <summary>Standing in floodwater: feet inside a WATER_ surface's footprint and below its level.</summary>
        private bool InWater()
        {
            Vector3 f = transform.position;
            foreach (Bounds b in _water)
                if (f.x > b.min.x && f.x < b.max.x && f.z > b.min.z && f.z < b.max.z && f.y < b.max.y + 0.06f && f.y > b.max.y - 2.5f) return true;
            return false;
        }

        public float StrideFor(TSF_LocomotionState state)
        {
            switch (state)
            {
                case TSF_LocomotionState.Crouch: return crouchStride;
                case TSF_LocomotionState.Sprint: return sprintStride;
                default: return walkStride;
            }
        }

        public float VolumeFor(TSF_LocomotionState state)
        {
            switch (state)
            {
                case TSF_LocomotionState.Crouch: return crouchVolume;
                case TSF_LocomotionState.Sprint: return sprintVolume;
                default: return walkVolume;
            }
        }

        private void Awake()
        {
            _motor = GetComponent<TSF_PlayerMotor>();
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _lastXZ = new Vector2(transform.position.x, transform.position.z);
        }

        private void Start()
        {
            _interior = FindAnyObjectByType<TSF_StationInterior>();
            var list = new System.Collections.Generic.List<Bounds>();
            foreach (Renderer r in FindObjectsByType<Renderer>())
                if (r.name.StartsWith("WATER_")) list.Add(r.bounds);
            _water = list.ToArray();
        }

        private void LateUpdate()
        {
            Vector2 xz = new Vector2(transform.position.x, transform.position.z);
            float moved = Vector2.Distance(_lastXZ, xz);
            _lastXZ = xz;

            if (_motor == null || !_motor.IsGrounded || _motor.LocomotionState == TSF_LocomotionState.Idle ||
                _motor.CurrentHorizontalSpeed <= 0.05f || moved > 2f)   // a teleport is not a step
            {
                return;
            }

            TSF_LocomotionState state = _motor.LocomotionState;
            _distance += moved;
            if (_distance < StrideFor(state)) return;
            _distance = 0f;
            PlayStep(state == TSF_LocomotionState.Sprint, VolumeFor(state));
        }

        // ------------------------------------------------------------------ what is underfoot

        public Surface DetectSurface()
        {
            if (_water.Length > 0 && InWater()) return Surface.Water;
            Vector3 origin = transform.position + Vector3.up * 0.4f;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, 1.4f, groundMask, QueryTriggerInteraction.Ignore);
            Collider best = null; float bestDist = float.MaxValue; Vector3 point = transform.position;
            for (int i = 0; i < n; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (_hits[i].distance < bestDist) { bestDist = _hits[i].distance; best = c; point = _hits[i].point; }
            }
            bool inside = _interior != null && _interior.Contains(transform.position + Vector3.up * 1.0f);
            if (best == null) return inside ? Surface.Wood : Surface.Forest;

            if (best is TerrainCollider tc) return TerrainSurface(tc.GetComponent<Terrain>(), point);

            for (Transform t = best.transform; t != null; t = t.parent)
            {
                string nm = t.name;
                if (nm.Contains("Porch") || nm.Contains("Stair") || nm.Contains("Step") || nm.Contains("Deck")) return Surface.Porch;
                if (nm.Contains("Floor") || nm.Contains("Int_")) return Surface.Wood;
                if (nm.Contains("Rock") || nm.Contains("Boulder") || nm.Contains("Gravel") || nm.Contains("Road")) return Surface.Gravel;
                if (nm.Contains("Log") || nm.Contains("Plank") || nm.Contains("Pallet")) return Surface.Porch;
            }
            return inside ? Surface.Wood : Surface.Forest;
        }

        private static Surface TerrainSurface(Terrain terrain, Vector3 p)
        {
            if (terrain == null || terrain.terrainData == null) return Surface.Forest;
            TerrainData td = terrain.terrainData;
            Vector3 tp = terrain.transform.position;
            int res = td.alphamapResolution;
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - tp.x) / td.size.x * (res - 1)), 0, res - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt((p.z - tp.z) / td.size.z * (res - 1)), 0, res - 1);
            float[,,] w = td.GetAlphamaps(x, z, 1, 1);
            TerrainLayer[] layers = td.terrainLayers;
            float stone = 0f;
            for (int i = 0; i < w.GetLength(2) && i < layers.Length; i++)
            {
                string nm = layers[i] != null ? layers[i].name : "";
                if (nm.Contains("Gravel")) stone += w[0, 0, i];
                else if (nm.Contains("Road")) stone += w[0, 0, i] * 0.6f;   // packed dirt road: half way to gravel
            }
            return stone > 0.45f ? Surface.Gravel : Surface.Forest;
        }

        private void PlayStep(bool run, float volume)
        {
            Surface s = DetectSurface();
            LastSurface = s;
            AudioClip[] set;
            switch (s)
            {
                case Surface.Porch: set = run ? porchRun : porchWalk; volume *= 1.0f; break;
                case Surface.Forest: set = run ? forestRun : forestWalk; volume *= 0.9f; break;
                case Surface.Gravel: set = run ? gravelRun : gravelWalk; volume *= 0.95f; break;
                case Surface.Water: set = run ? waterRun : waterWalk; volume *= 1.1f; break;
                default: set = run ? runSteps : walkSteps; break;
            }
            if (set == null || set.Length == 0) set = run && runSteps.Length > 0 ? runSteps : walkSteps;   // fallback: the wood steps
            if (set == null || set.Length == 0) return;

            int index = Random.Range(0, set.Length);
            if (set.Length > 1 && index == _lastIndex) index = (index + 1) % set.Length;
            _lastIndex = index;
            if (set[index] == null) return;

            _source.pitch = Random.Range(0.95f, 1.05f);
            _source.PlayOneShot(set[index], volume * Random.Range(0.9f, 1.05f));
            LastStepWasRun = run;
            StepsPlayed++;
        }
    }
}
