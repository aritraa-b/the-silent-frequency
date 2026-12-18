using System;
using TSF.Audio;
using TSF.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3: the blast door's hand crank. Press E to take the handle, then hold E to wind; letting go keeps the
    /// progress. Winding is loud: the ratchet carries a long way, so wait for a gust (TSF_Weather's Downpour phase
    /// lowers the noise multiplier for every creature). When wound, the door opens.
    /// </summary>
    public sealed class TSF_C3_Crank : TSF_Interactable
    {
        [SerializeField] private TSF_C3_Door door;
        [SerializeField] private Transform wheel;
        [SerializeField] private float seconds = 8f;
        [SerializeField] private AudioClip ratchet;
        [SerializeField] private float noiseRadius = 24f;

        public static event Action Wound;
        public static bool Done { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Done = false; Wound = null; }

        private float _progress, _nextNoise;
        private bool _cranking;
        private Transform _player;
        private AudioSource _src;
        private GUIStyle _style;

        public override string PromptText => "Wind the blast door crank (hold E)";
        public override bool CanInteract => isActiveAndEnabled && !Done && !_cranking;

        public void Configure(TSF_C3_Door target, Transform wheelTransform, AudioClip clip) { door = target; wheel = wheelTransform; ratchet = clip; }

        private void Awake()
        {
            Done = false;
            _src = gameObject.AddComponent<AudioSource>();
            _src.clip = ratchet; _src.loop = true; _src.playOnAwake = false; _src.spatialBlend = 1f; _src.minDistance = 3f; _src.maxDistance = 40f;
        }

        protected override bool ExecuteInteraction(TSF_InteractContext context)
        {
            _player = context.Interactor != null ? context.Interactor.transform : null;
            _cranking = true;
            return false;
        }

        private void Update()
        {
            if (!_cranking || Done) return;
            Keyboard kb = Keyboard.current;
            bool holding = kb != null && kb.eKey.isPressed && !TSF_PauseMenu.IsPaused;
            if (_player != null && Vector3.Distance(_player.position, transform.position) > 3.2f) { _cranking = false; _src.Pause(); return; }
            if (!holding) { if (_src.isPlaying) _src.Pause(); return; }
            _progress = Mathf.Min(1f, _progress + Time.deltaTime / seconds);
            if (!_src.isPlaying && ratchet != null) _src.Play();
            if (wheel != null) wheel.Rotate(0f, 0f, 220f * Time.deltaTime, Space.Self);
            _nextNoise -= Time.deltaTime;
            if (_nextNoise <= 0f)
            {
                _nextNoise = 0.8f;
                TSF_SoundEventBus.Raise(new TSF_SoundEvent(transform.position, 0.75f, noiseRadius, TSF_SoundCategory.Object, 0));
            }
            if (_progress >= 1f)
            {
                Done = true; _cranking = false; _src.Stop();
                if (door != null) door.Open();
                var hud = FindAnyObjectByType<TSF_GameHud>();
                if (hud != null) hud.ShowMessage("The blast door grinds up into the frame.", 4f);
                Wound?.Invoke();
            }
        }

        private void OnGUI()
        {
            if (!_cranking || Done || TSF_ScreenGate.HideGameUi) return;
            if (_style == null) _style = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(16), TSF_UIStyle.Ink, TextAnchor.MiddleCenter);
            float w = TSF_UIStyle.Px(320), h = TSF_UIStyle.Px(14);
            float x = (Screen.width - w) * 0.5f, y = Screen.height * 0.68f;
            bool gust = TSF_Weather.NoiseMultiplier < 0.6f;
            GUI.Label(new Rect(x - w, y - TSF_UIStyle.Px(28), w * 3f, TSF_UIStyle.Px(24)), gust ? "WINDING  -  the wind covers it  (hold E)" : "WINDING  -  it's loud  (hold E)", _style);
            TSF_UIStyle.Fill(new Rect(x, y, w, h), new Color(0f, 0f, 0f, 0.6f));
            TSF_UIStyle.Fill(new Rect(x, y, w * _progress, h), gust ? TSF_UIStyle.Warm : TSF_UIStyle.Accent);
        }
    }
}
