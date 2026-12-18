using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>Slow pulse for the tower's red beacon lights (aviation-style: bright, then a long fade).</summary>
    [RequireComponent(typeof(Light))]
    public sealed class TSF_BeaconPulse : MonoBehaviour
    {
        [SerializeField] private float period = 1.8f;
        [SerializeField] private float phase = 0f;
        [SerializeField] private float low = 0.15f;

        private Light _light;
        private float _base;

        public void Configure(float seconds, float offset) { period = seconds; phase = offset; }

        private void Awake() { _light = GetComponent<Light>(); _base = _light.intensity; }

        private void Update()
        {
            if (_light == null || !_light.enabled) return;
            float t = Mathf.Repeat(Time.time / period + phase, 1f);
            float k = t < 0.12f ? t / 0.12f : Mathf.Exp(-(t - 0.12f) * 4.5f);
            _light.intensity = _base * Mathf.Lerp(low, 1f, k);
        }
    }
}
