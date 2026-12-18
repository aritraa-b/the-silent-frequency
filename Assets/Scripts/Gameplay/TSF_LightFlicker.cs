using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// A misbehaving light. Flicker: a failing sodium lamp that stutters and drops out. Blink: a red aircraft light
    /// pulsing once every couple of seconds. Neon: a dying sign that buzzes and cuts out for long stretches. An optional
    /// emissive renderer (the lamp head, the sign) follows the light, so the fixture itself goes dark with it.
    /// </summary>
    public sealed class TSF_LightFlicker : MonoBehaviour
    {
        public enum Mode { Flicker, Blink, Neon }

        [SerializeField] private Mode mode = Mode.Flicker;
        [SerializeField] private Light target;
        [SerializeField] private Renderer emissive;
        [SerializeField] private Color emissionColor = new Color(1f, 0.6f, 0.3f);
        [SerializeField] private float emissionStrength = 4f;

        private float _base, _t, _offTimer, _next;
        private Material _mat;

        public void Configure(Mode m, Light light, Renderer glow, Color glowColor, float glowStrength)
        {
            mode = m; target = light; emissive = glow; emissionColor = glowColor; emissionStrength = glowStrength;
        }

        private void Start()
        {
            if (target == null) target = GetComponent<Light>();
            _base = target != null ? target.intensity : 1f;
            _t = Random.Range(0f, 10f);
            if (emissive != null) { _mat = emissive.material; _mat.EnableKeyword("_EMISSION"); }
        }

        private void Update()
        {
            float dt = Time.deltaTime; _t += dt;
            float k = 1f;
            switch (mode)
            {
                case Mode.Blink:
                    k = (_t % 2.2f) < 0.35f ? 1f : 0.02f;
                    break;
                case Mode.Flicker:
                    if (_offTimer > 0f) { _offTimer -= dt; k = 0.03f; break; }
                    _next -= dt;
                    if (_next <= 0f) { _next = Random.Range(0.6f, 5f); if (Random.value < 0.35f) _offTimer = Random.Range(0.05f, 0.9f); }
                    k = 0.75f + 0.25f * Mathf.PerlinNoise(_t * 7f, 0.3f);
                    if (Random.value < 0.02f) k = 0.15f;
                    break;
                case Mode.Neon:
                    if (_offTimer > 0f) { _offTimer -= dt; k = 0f; break; }
                    _next -= dt;
                    if (_next <= 0f) { _next = Random.Range(1.5f, 6f); _offTimer = Random.Range(0.4f, 4f); }
                    k = Random.value < 0.06f ? 0.2f : 1f;
                    break;
            }
            if (target != null) target.intensity = _base * k;
            if (_mat != null) _mat.SetColor("_EmissionColor", emissionColor * (emissionStrength * k));
        }
    }
}
