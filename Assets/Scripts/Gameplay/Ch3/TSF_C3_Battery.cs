using TSF.Audio;
using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3: the flashlight runs on a battery. It drains while the light is on (about four minutes from full),
    /// dims and stutters near the end, and goes out when empty; F does nothing until a spare is found. Spares
    /// (TSF_C3_BatteryPickup) top it up. A thin bar, bottom left, shows what is left.
    /// </summary>
    public sealed class TSF_C3_Battery : MonoBehaviour
    {
        [SerializeField] private float secondsFull = 330f;      // a full cell: 5.5 minutes of light (tuned Dec 18 2026)
        [SerializeField, Range(0f, 1f)] private float startCharge = 0.7f;

        public static TSF_C3_Battery Instance { get; private set; }
        public float Charge => _charge;

        private TSF_Flashlight _light;
        private float _charge, _base = -1f, _barShownUntil;
        private bool _warned;
        private GUIStyle _style;

        private void Awake() { Instance = this; _charge = startCharge; _light = GetComponent<TSF_Flashlight>(); }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void Add(float amount)
        {
            _charge = Mathf.Clamp01(_charge + amount);
            _warned = false; _barShownUntil = Time.time + 4f;
        }

        /// <summary>After a retry from a checkpoint the light always has something left: never a dead torch in the dark bunker.</summary>
        public void EnsureAtLeast(float charge)
        {
            if (_charge >= charge) return;
            _charge = charge; _warned = false; _barShownUntil = Time.time + 4f;
        }

        private void LateUpdate()
        {
            if (_light == null) return;
            Light l = _light.LightSource;
            // the base brightness, read once the look has settled it (TSF_CinematicLook scales it at start)
            if (_base < 0f) { if (Time.timeSinceLevelLoad < 0.5f) return; _base = l.intensity; }

            if (_light.IsOn)
            {
                _barShownUntil = Mathf.Max(_barShownUntil, Time.time + 1.5f);
                if (Time.deltaTime > 0f) _charge = Mathf.Max(0f, _charge - Time.deltaTime / secondsFull);
                if (_charge <= 0f)
                {
                    _light.SetOn(false);
                    var hud = FindAnyObjectByType<TSF_GameHud>();
                    if (hud != null) hud.ShowMessage("The flashlight is dead. Find a spare battery.", 3.5f);
                }
                else if (_charge < 0.15f && !_warned)
                {
                    _warned = true;
                    var hud = FindAnyObjectByType<TSF_GameHud>();
                    if (hud != null) hud.ShowMessage("The flashlight is fading.", 2.5f);
                }
            }
            // dimmer as it empties; under 15 % it stutters
            float k = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0f, 0.35f, _charge));
            if (_charge < 0.15f) k *= Mathf.PerlinNoise(Time.time * 9f, 0.7f) > 0.32f ? 1f : 0.15f;
            l.intensity = _base * k;
        }

        private void OnGUI()
        {
            if (TSF_ScreenGate.HideGameUi || TSF_PauseMenu.IsPaused || Time.time > _barShownUntil + 1f) return;
            if (_style == null) _style = TSF_UIStyle.Make(TSF_UIStyle.Mono, TSF_UIStyle.Px(13), TSF_UIStyle.Dim, TextAnchor.MiddleLeft);
            float a = Mathf.Clamp01(_barShownUntil + 1f - Time.time);
            Color c = GUI.color; GUI.color = new Color(1f, 1f, 1f, a);
            float x = TSF_UIStyle.Px(28), y = Screen.height - TSF_UIStyle.Px(44), w = TSF_UIStyle.Px(150), h = TSF_UIStyle.Px(6);
            GUI.Label(new Rect(x, y - TSF_UIStyle.Px(20), w, TSF_UIStyle.Px(18)), "BATTERY", _style);
            TSF_UIStyle.Fill(new Rect(x, y, w, h), new Color(0f, 0f, 0f, 0.55f));
            TSF_UIStyle.Fill(new Rect(x, y, w * _charge, h), _charge < 0.15f ? TSF_UIStyle.Accent : TSF_UIStyle.Warm);
            GUI.color = c;
        }
    }
}
