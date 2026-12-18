using System.Collections.Generic;
using UnityEngine;

namespace TSF.Audio
{
    /// <summary>
    /// Plays radio voice-over: the player's handheld radio (dispatch: briefing, objectives) with a small subtitle,
    /// one line after another, plus 3D lines played from a place in the world (the console speaker: the tower).
    /// </summary>
    public sealed class TSF_VoiceOver : MonoBehaviour
    {
        [SerializeField] private TSF_VoiceBank bank;
        [SerializeField] private float handheldVolume = 0.85f;
        [SerializeField] private float gapSeconds = 0.35f;
        [SerializeField] private bool showSubtitles = true;

        public static TSF_VoiceOver Instance { get; private set; }

        private readonly Queue<TSF_VoiceLine> _queue = new Queue<TSF_VoiceLine>();
        private AudioSource _handheld;
        private TSF_VoiceLine _current;
        private float _remaining;
        private float _gap;
        private GUIStyle _style;
        private Texture2D _bg;

        public TSF_VoiceBank Bank => bank;
        public bool IsSpeaking => _current != null || _queue.Count > 0;
        public string CurrentSubtitle => _current != null ? _current.subtitle : "";
        public string CurrentId => _current != null ? _current.id : null;
        public int Queued => _queue.Count;

        public void Configure(TSF_VoiceBank voiceBank) { bank = voiceBank; }

        private void Awake()
        {
            Instance = this;
            var holder = new GameObject("TSF_VoiceOverHandheld");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            _handheld = holder.AddComponent<AudioSource>();
            _handheld.playOnAwake = false;
            holder.SetActive(true);
            _handheld.spatialBlend = 0f;
            _handheld.volume = handheldVolume;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Queue a handheld-radio line by id or key. Returns false if there is no such line.</summary>
        public bool Say(string keyOrId)
        {
            TSF_VoiceLine line = bank != null ? bank.Find(keyOrId) : null;
            if (line == null) return false;
            if (_current == line || _queue.Contains(line)) return true;
            _queue.Enqueue(line);
            return true;
        }

        /// <summary>Stop whatever is playing and drop the queue.</summary>
        public void Interrupt()
        {
            _queue.Clear();
            _current = null;
            if (_handheld != null) _handheld.Stop();
        }

        private static float _worldVoiceUntil = -1f;
        /// <summary>True while a line started by PlayAt (e.g. the tower) is still sounding.</summary>
        public static bool WorldVoiceActive => Time.time < _worldVoiceUntil;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _worldVoiceUntil = -1f; }

        /// <summary>Play a line from a point in the world (no subtitle). Returns its length in seconds.</summary>
        public float PlayAt(string keyOrId, Vector3 position, float volume = 1f)
        {
            TSF_VoiceLine line = bank != null ? bank.Find(keyOrId) : null;
            if (line == null || line.clip == null) return 0f;
            var go = new GameObject("TSF_VoiceAt_" + line.id);
            go.transform.position = position;
            var s = go.AddComponent<AudioSource>();
            s.clip = line.clip; s.spatialBlend = 0.7f; s.minDistance = 6f; s.maxDistance = 40f; s.rolloffMode = AudioRolloffMode.Linear;
            s.volume = volume; s.Play();
            Destroy(go, line.clip.length + 0.2f);
            _worldVoiceUntil = Mathf.Max(_worldVoiceUntil, Time.time + line.clip.length);
            return line.clip.length;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_current != null)
            {
                _remaining -= dt;
                if (_remaining <= 0f) { _current = null; _gap = gapSeconds; }
                return;
            }
            if (_gap > 0f) { _gap -= dt; return; }
            if (_queue.Count == 0) return;
            _current = _queue.Dequeue();
            _remaining = _current.clip != null ? _current.clip.length : 3f;
            if (_current.clip != null && _handheld != null) { _handheld.Stop(); _handheld.clip = _current.clip; _handheld.Play(); }
        }

        private void OnGUI()
        {
            if (TSF.Audio.TSF_ScreenGate.HideGameUi) return;
            if (!showSubtitles || !TSF_ScreenGate.SubtitlesEnabled || _current == null || string.IsNullOrEmpty(_current.subtitle)) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = true };
                _style.normal.textColor = new Color(0.92f, 0.9f, 0.82f);
            }
            if (_bg == null) { _bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; _bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f)); _bg.Apply(); }
            GUI.depth = -50;
            string text = "<color=#9fd8a0>" + _current.speaker + ":</color>  " + _current.subtitle;
            float w = Mathf.Min(760f, Screen.width - 40f);
            float h = _style.CalcHeight(new GUIContent(text), w - 24f) + 14f;
            var r = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 54f, w, h);
            GUI.DrawTexture(r, _bg);
            GUI.Label(new Rect(r.x + 12f, r.y + 7f, w - 24f, h - 14f), text, _style);
        }
    }
}
