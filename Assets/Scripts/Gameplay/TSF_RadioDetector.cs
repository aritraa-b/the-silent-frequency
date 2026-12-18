using TSF.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// The handheld radio picks up the Listener as interference: the hiss rises as it comes closer. Z switches the radio
    /// on and off: very loud hiss can be heard by it, so switch off when it is right next to you.
    /// </summary>
    public sealed class TSF_RadioDetector : MonoBehaviour
    {
        [SerializeField] private AudioClip interference;
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private float range = 26f;

        private AudioSource _src;
        private bool _on = true, _hinted;
        private float _level, _noise;
        private GUIStyle _style;

        public bool On => _on;
        public float Level => _level;

        public void Configure(AudioClip clip, TSF_GameHud gameHud) { interference = clip; hud = gameHud; }

        private void Awake()
        {
            // Chapter 1 only: the handheld tracks the Listener, which is not in Chapter 2.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "TSF_Ch2_Relay") { enabled = false; Destroy(this); return; }
            var go = new GameObject("TSF_RadioDetectorAudio");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _src = go.AddComponent<AudioSource>();
            _src.playOnAwake = false; _src.loop = true; _src.spatialBlend = 0f; _src.volume = 0f; _src.clip = interference;
            go.SetActive(true);
        }

        private void Start() { if (_src == null) return; if (interference != null) { _src.clip = interference; _src.Play(); } }

        private void Update()
        {
            float dt = Time.deltaTime;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.zKey.wasPressedThisFrame && !TSF_PauseMenu.IsPaused && !TSF_MainMenu.IsOpen)
            {
                _on = !_on;
                if (hud != null) hud.ShowMessage(_on ? "Radio on." : "Radio off.", 1.5f);
            }
            float d = TSF_Threat.DistanceTo(transform.position);
            float target = Mathf.Clamp01(1f - (d - 3f) / (range - 3f));
            _level = Mathf.MoveTowards(_level, target, dt * 0.8f);
            float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 6f, 0.3f);
            _src.volume = _on ? Mathf.Pow(_level, 1.4f) * 0.6f * flicker : 0f;
            _src.pitch = 0.9f + 0.3f * _level;

            if (_on && _level > 0.15f && !_hinted && hud != null)
            {
                _hinted = true;
                hud.ShowMessage("Your radio hisses when it is near. Z switches the radio off: loud hiss can give you away.", 7f);
            }
            if (_on && _level > 0.7f)
            {
                _noise -= dt;
                if (_noise <= 0f)
                {
                    _noise = 1.2f;
                    var evt = new TSF_SoundEvent(transform.position, 0.35f, 4.5f, TSF_SoundCategory.Radio, gameObject.GetEntityId().GetHashCode());
                    TSF_SoundEventBus.Raise(in evt);
                }
            }
        }

        private void OnGUI()
        {
            if (TSF_ScreenGate.HideGameUi || TSF_MainMenu.IsOpen) return;
            if (_style == null) _style = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(16), TSF_UIStyle.Dim, TextAnchor.MiddleLeft);
            float x = Screen.width - TSF_UIStyle.Px(250), y = Screen.height - TSF_UIStyle.Px(70);
            GUI.Label(new Rect(x, y, TSF_UIStyle.Px(240), TSF_UIStyle.Px(22)), _on ? "HANDHELD  ON     Z" : "HANDHELD  OFF    Z", _style);
            int bars = 12;
            float bw = TSF_UIStyle.Px(14), gap = 3f;
            for (int i = 0; i < bars; i++)
            {
                float on = (i + 0.5f) / bars <= _level ? 1f : 0f;
                Color c = i >= 9 ? TSF_UIStyle.Accent : (i >= 6 ? TSF_UIStyle.Warm : TSF_UIStyle.Ink);
                c.a = _on ? (0.18f + 0.75f * on) : 0.1f;
                TSF_UIStyle.Fill(new Rect(x + i * (bw + gap), y + TSF_UIStyle.Px(26), bw, TSF_UIStyle.Px(8)), c);
            }
        }
    }
}
