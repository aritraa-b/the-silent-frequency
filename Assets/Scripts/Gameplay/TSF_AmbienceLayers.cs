using System.Collections.Generic;
using TSF.Player;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// F3b — the night around the player, on top of the crickets bed (TSF_NightAmbience):
    ///  - wind moving through the pines (a 2D loop that swells in gusts; dull and quieter indoors),
    ///  - one-off sounds placed in 3D around the player at random times: trunks creaking high up, a branch snapping
    ///    somewhere in the dark, a great horned owl, the tower's steel groaning (at the tower), something small
    ///    rustling through the leaves close by,
    ///  - inside the station: the building settling (boards and beams), and the outdoor sounds muffled.
    /// Events never repeat the same clip twice in a row and pause while a menu is open.
    /// </summary>
    public sealed class TSF_AmbienceLayers : MonoBehaviour
    {
        [SerializeField] private AudioClip windLoop;
        [SerializeField] private AudioClip[] treeCreaks = new AudioClip[0];
        [SerializeField] private AudioClip[] branchSnaps = new AudioClip[0];
        [SerializeField] private AudioClip[] owls = new AudioClip[0];
        [SerializeField] private AudioClip[] towerGroans = new AudioClip[0];
        [SerializeField] private AudioClip[] rustles = new AudioClip[0];
        [SerializeField] private AudioClip[] houseCreaks = new AudioClip[0];
        [SerializeField] private TSF_StationInterior interior;
        [SerializeField] private Transform tower;

        [Header("Levels")]
        [SerializeField, Range(0f, 1f)] private float windLevel = 0.32f;
        [SerializeField, Range(0f, 1f)] private float windIndoorScale = 0.35f;
        [SerializeField, Range(0f, 1f)] private float eventLevel = 0.8f;
        [SerializeField, Range(200f, 5000f)] private float indoorCutoffHz = 700f;

        private sealed class Kind
        {
            public string name; public AudioClip[] clips; public Vector2 interval; public Vector2 distance; public Vector2 height;
            public float volume; public bool indoorOnly; public bool atTower; public float next; public int last = -1;
        }

        private readonly List<Kind> _kinds = new List<Kind>();
        private readonly List<AudioSource> _voices = new List<AudioSource>();
        private readonly List<AudioLowPassFilter> _filters = new List<AudioLowPassFilter>();
        private AudioSource _wind;
        private AudioLowPassFilter _windLp;
        private Transform _ear;
        private float _muffle;
        private int _nextVoice;

        public void Configure(AudioClip wind, AudioClip[] trees, AudioClip[] snaps, AudioClip[] owl, AudioClip[] groans,
                              AudioClip[] rustle, AudioClip[] house, TSF_StationInterior stationInterior, Transform radioTower)
        {
            windLoop = wind; treeCreaks = trees; branchSnaps = snaps; owls = owl; towerGroans = groans;
            rustles = rustle; houseCreaks = house; interior = stationInterior; tower = radioTower;
        }

        private void Awake()
        {
            // inactive holder: no source plays on awake with an empty clip
            var holder = new GameObject("TSF_AmbienceLayersAudio");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            _wind = holder.AddComponent<AudioSource>();
            _wind.playOnAwake = false; _wind.loop = true; _wind.spatialBlend = 0f; _wind.clip = windLoop; _wind.volume = 0f;
            _windLp = holder.AddComponent<AudioLowPassFilter>();
            _windLp.cutoffFrequency = 22000f;
            for (int i = 0; i < 5; i++)
            {
                var v = new GameObject("TSF_AmbienceVoice_" + i);
                v.transform.SetParent(holder.transform, false);
                var s = v.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 4f; s.maxDistance = 80f; s.dopplerLevel = 0f; s.spread = 40f;
                _voices.Add(s);
                _filters.Add(v.AddComponent<AudioLowPassFilter>());
            }
            holder.SetActive(true);

            float t = Time.time;
            Add("creak", treeCreaks, new Vector2(16f, 38f), new Vector2(14f, 35f), new Vector2(4f, 10f), 0.55f, false, false, t + 8f);
            Add("snap", branchSnaps, new Vector2(35f, 80f), new Vector2(18f, 45f), new Vector2(0f, 3f), 0.7f, false, false, t + 25f);
            Add("owl", owls, new Vector2(40f, 95f), new Vector2(30f, 60f), new Vector2(6f, 14f), 0.45f, false, false, t + 15f);
            Add("tower", towerGroans, new Vector2(45f, 110f), Vector2.zero, new Vector2(15f, 35f), 0.6f, false, true, t + 40f);
            Add("rustle", rustles, new Vector2(28f, 65f), new Vector2(6f, 12f), new Vector2(-1.4f, -1.2f), 0.5f, false, false, t + 30f);
            Add("house", houseCreaks, new Vector2(10f, 26f), new Vector2(2f, 5f), new Vector2(0.9f, 1.2f), 0.5f, true, false, t + 6f);
        }

        private void Add(string n, AudioClip[] clips, Vector2 interval, Vector2 dist, Vector2 height, float vol, bool indoorOnly, bool atTower, float first)
        {
            _kinds.Add(new Kind { name = n, clips = clips, interval = interval, distance = dist, height = height, volume = vol,
                                  indoorOnly = indoorOnly, atTower = atTower, next = first });
        }

        private void OnEnable() { if (_wind != null && _wind.clip != null && !_wind.isPlaying) _wind.Play(); }
        private void OnDisable() { if (_wind != null) _wind.Stop(); }

        private Transform Ear
        {
            get
            {
                if (_ear != null && _ear.gameObject.activeInHierarchy) return _ear;
                var look = FindAnyObjectByType<TSF_PlayerLook>();
                _ear = look != null && look.CameraTransform != null ? look.CameraTransform : (Camera.main != null ? Camera.main.transform : null);
                return _ear;
            }
        }

        private void Update()
        {
            bool inside = interior != null && interior.IsInside;
            float dt = Time.unscaledDeltaTime;
            _muffle = Mathf.MoveTowards(_muffle, inside ? 1f : 0f, dt / 0.8f);
            float cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(22000f), Mathf.Log(indoorCutoffHz), _muffle));
            if (_wind != null)
            {
                _wind.volume = windLevel * Mathf.Lerp(1f, windIndoorScale, _muffle);
                _windLp.cutoffFrequency = cutoff;
            }

            if (TSF_MainMenu.IsOpen || Time.timeScale <= 0f) return;
            Transform ear = Ear;
            if (ear == null) return;
            float now = Time.time;
            foreach (Kind k in _kinds)
            {
                if (now < k.next) continue;
                k.next = now + Random.Range(k.interval.x, k.interval.y);
                if (k.clips == null || k.clips.Length == 0) continue;
                if (k.indoorOnly && !inside) continue;
                if (!k.indoorOnly && inside && k.name == "rustle") continue;     // nothing scurries indoors
                Vector3 pos;
                if (k.atTower)
                {
                    if (tower == null) continue;
                    pos = tower.position + Vector3.up * Random.Range(k.height.x, k.height.y);
                    if (Vector3.Distance(pos, ear.position) > 130f) continue;
                }
                else
                {
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    float d = Random.Range(k.distance.x, k.distance.y);
                    pos = ear.position + new Vector3(Mathf.Cos(a) * d, Random.Range(k.height.x, k.height.y), Mathf.Sin(a) * d);
                }
                // outdoor sounds heard from inside are fainter and dull; house sounds are dry and close
                bool muffled = inside && !k.indoorOnly;
                Play(k, pos, k.volume * eventLevel * (muffled ? 0.45f : 1f), muffled ? 900f : 22000f);
            }
        }

        private void Play(Kind k, Vector3 pos, float volume, float cutoff)
        {
            int i = Random.Range(0, k.clips.Length);
            if (k.clips.Length > 1 && i == k.last) i = (i + 1) % k.clips.Length;
            k.last = i;
            if (k.clips[i] == null) return;
            AudioSource v = _voices[_nextVoice];
            _filters[_nextVoice].cutoffFrequency = cutoff;
            _nextVoice = (_nextVoice + 1) % _voices.Count;
            v.transform.position = pos;
            v.maxDistance = k.atTower ? 140f : (k.indoorOnly ? 12f : 80f);
            v.minDistance = k.indoorOnly ? 1.5f : 4f;
            v.pitch = Random.Range(0.93f, 1.07f);
            v.clip = k.clips[i];
            v.volume = volume;
            v.Play();
        }
    }
}
