using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 3: the bunker's own grade (brighter exposure, softer contrast than the snow-night grade), faded in while
    /// the camera is inside one of the bunker's boxes and out again on the way up. A global Volume whose weight follows the camera,
    /// so it needs no trigger collider (those would get in the way of the creatures' sight and hearing rays).
    /// </summary>
    [RequireComponent(typeof(Volume))]
    public sealed class TSF_C3_BunkerGrade : MonoBehaviour
    {
        [SerializeField] private Bounds[] areas = new Bounds[0];
        [SerializeField] private float blend = 4f;

        private Volume _volume;
        private Color _fog0; private float _density0; private bool _wasIn;
        private static readonly Color BunkerFog = new Color(0.07f, 0.055f, 0.05f);

        public void Configure(Bounds[] boxes, float blendMetres) { areas = boxes; blend = blendMetres; }

        private void Awake() { _volume = GetComponent<Volume>(); _volume.weight = 0f; _fog0 = RenderSettings.fogColor; _density0 = RenderSettings.fogDensity; }

        private void OnDisable() { if (_wasIn) { RenderSettings.fogColor = _fog0; RenderSettings.fogDensity = _density0; _wasIn = false; } }

        private void LateUpdate()
        {
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            // 1 inside the box, fading to 0 over `blend` metres outside it
            float d2 = float.MaxValue;
            foreach (Bounds b in areas) d2 = Mathf.Min(d2, b.SqrDistance(cam.transform.position));
            float d = Mathf.Sqrt(d2);
            float target = 1f - Mathf.Clamp01(d / Mathf.Max(0.01f, blend));
            _volume.weight = Mathf.MoveTowards(_volume.weight, target, Time.deltaTime * 1.5f);
            // the snowstorm's blue haze doesn't belong underground: a thin, warm-dark dust instead
            // (outside, other scripts own the fog: the weather's gusts, the dawn outro. Only touch it while in here.)
            if (_volume.weight <= 0f)
            {
                if (_wasIn) { RenderSettings.fogColor = _fog0; _wasIn = false; }
                _fog0 = RenderSettings.fogColor; _density0 = RenderSettings.fogDensity;
                return;
            }
            _wasIn = true;
            RenderSettings.fogColor = Color.Lerp(_fog0, BunkerFog, _volume.weight);
            RenderSettings.fogDensity = Mathf.Lerp(_density0, 0.012f, _volume.weight);
        }
    }
}
