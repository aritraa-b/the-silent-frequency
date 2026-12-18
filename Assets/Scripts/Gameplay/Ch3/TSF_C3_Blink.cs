using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Chapter 3: an aviation lamp on a mast, blinking slowly (a short flash every couple of seconds).</summary>
    public sealed class TSF_C3_Blink : MonoBehaviour
    {
        [SerializeField] private float period = 2.2f, onFraction = 0.25f, peak = 6f;
        [SerializeField] private Renderer glow;
        private Light _light;
        private float _offset;

        public void Configure(Renderer bulb, float seconds, float intensity) { glow = bulb; period = seconds; peak = intensity; }

        private void Awake() { _light = GetComponent<Light>(); _offset = Random.value * period; }

        private void Update()
        {
            bool on = Mathf.Repeat(Time.time + _offset, period) < period * onFraction;
            if (_light != null) _light.intensity = on ? peak : 0f;
            if (glow != null && glow.enabled != on) glow.enabled = on;
        }
    }
}
